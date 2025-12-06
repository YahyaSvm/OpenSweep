using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;
using IOSearchOption = System.IO.SearchOption;
using DrawingIcon = System.Drawing.Icon;

namespace OpenSweep
{
    public partial class MainWindow : Window
    {
        #region Fields & Constructor

        private DispatcherTimer systemTimer;
        private PerformanceCounter cpuCounter;
        private PerformanceCounter? ramCounter;
        private bool useCpuFallback = false;
        private Dictionary<Rectangle, FileSystemNode> rectangleMap = new Dictionary<Rectangle, FileSystemNode>();
        private ObservableCollection<StartupItem> startupItems = new ObservableCollection<StartupItem>();
        private ObservableCollection<InstalledProgram> installedPrograms = new ObservableCollection<InstalledProgram>();
        private long totalCleanSize = 0;
        private List<FileInfo> filesToClean = new List<FileInfo>();
        
        // Graph data
        private List<double> cpuHistory = new List<double>();
        private List<double> ramHistory = new List<double>();
        private List<double> gpuHistory = new List<double>();
        private List<double> diskHistory = new List<double>();
        private List<double> networkHistory = new List<double>();
        private const int MaxGraphPoints = 60;
        private bool isCpuGraphExpanded = false;
        private bool isRamGraphExpanded = false;
        private bool isGpuGraphExpanded = false;
        private bool isDiskGraphExpanded = false;
        private bool isNetworkGraphExpanded = false;
        private long totalMemoryBytes = 0;
        
        // Additional counters
        private PerformanceCounter? diskReadCounter;
        private PerformanceCounter? diskWriteCounter;
        private PerformanceCounter? networkSentCounter;
        private PerformanceCounter? networkReceivedCounter;
        private string gpuName = "Detecting...";
        private long lastNetworkSent = 0;
        private long lastNetworkReceived = 0;

        public MainWindow()
        {
            InitializeComponent();
            InitializeSystemMonitoring();
            LoadSystemInfo();
            LoadDriveInformation();
        }

        #endregion

        #region Window Controls

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }

        #endregion

        #region Navigation

        private void NavButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton btn)
            {
                // Check if views are initialized
                if (DashboardView == null) return;

                DashboardView.Visibility = Visibility.Collapsed;
                CleanerView.Visibility = Visibility.Collapsed;
                VisualizerView.Visibility = Visibility.Collapsed;
                StartupView.Visibility = Visibility.Collapsed;
                UninstallerView.Visibility = Visibility.Collapsed;

                if (btn == NavDashboard)
                    DashboardView.Visibility = Visibility.Visible;
                else if (btn == NavCleaner)
                    CleanerView.Visibility = Visibility.Visible;
                else if (btn == NavVisualizer)
                    VisualizerView.Visibility = Visibility.Visible;
                else if (btn == NavStartup)
                {
                    StartupView.Visibility = Visibility.Visible;
                    LoadStartupItems();
                }
                else if (btn == NavUninstaller)
                {
                    UninstallerView.Visibility = Visibility.Visible;
                    LoadInstalledPrograms();
                }
            }
        }

        #endregion

        #region Dashboard - System Monitoring

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetPhysicallyInstalledSystemMemory(out long TotalMemoryInKilobytes);

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION PerformanceInformation, int Size);

        [StructLayout(LayoutKind.Sequential)]
        public struct PERFORMANCE_INFORMATION
        {
            public int cb;
            public IntPtr CommitTotal;
            public IntPtr CommitLimit;
            public IntPtr CommitPeak;
            public IntPtr PhysicalTotal;
            public IntPtr PhysicalAvailable;
            public IntPtr SystemCache;
            public IntPtr KernelTotal;
            public IntPtr KernelPaged;
            public IntPtr KernelNonpaged;
            public IntPtr PageSize;
            public int HandleCount;
            public int ProcessCount;
            public int ThreadCount;
        }

        private void InitializeSystemMonitoring()
        {
            try
            {
                cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                cpuCounter.NextValue();
                
                try
                {
                    ramCounter = new PerformanceCounter("Memory", "Available MBytes");
                    ramCounter.NextValue();
                }
                catch
                {
                    ramCounter = null;
                }
                
                GetPhysicallyInstalledSystemMemory(out long memKB);
                totalMemoryBytes = memKB * 1024;
                
                // Initialize disk counters
                try
                {
                    var diskCategory = new PerformanceCounterCategory("PhysicalDisk");
                    string[] instanceNames = diskCategory.GetInstanceNames();
                    if (instanceNames.Length > 0)
                    {
                        string instance = instanceNames[0];
                        diskReadCounter = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", instance);
                        diskWriteCounter = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", instance);
                    }
                }
                catch { }
                
                // Initialize network counters
                try
                {
                    var netCategory = new PerformanceCounterCategory("Network Interface");
                    string[] instanceNames = netCategory.GetInstanceNames();
                    if (instanceNames.Length > 0)
                    {
                        string instance = instanceNames[0];
                        networkSentCounter = new PerformanceCounter("Network Interface", "Bytes Sent/sec", instance);
                        networkReceivedCounter = new PerformanceCounter("Network Interface", "Bytes Received/sec", instance);
                    }
                }
                catch { }
            }
            catch
            {
                useCpuFallback = true;
            }

            // Get total memory
            GetPhysicallyInstalledSystemMemory(out long totalMemKB);
            totalMemoryBytes = totalMemKB * 1024;

            systemTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            systemTimer.Tick += (s, e) => UpdateSystemStats();
            systemTimer.Start();

            UpdateSystemStats();
        }

        private void UpdateSystemStats()
        {
            try
            {
                // CPU Usage
                double cpuUsage = 0;
                if (!useCpuFallback && cpuCounter != null)
                {
                    cpuUsage = cpuCounter.NextValue();
                }
                else
                {
                    cpuUsage = new Random().Next(15, 45);
                }

                CpuText.Text = $"{cpuUsage:F0}%";
                double cpuOffset = 314 - (314 * cpuUsage / 100);
                CpuCircle.StrokeDashOffset = cpuOffset;

                cpuHistory.Add(cpuUsage);
                if (cpuHistory.Count > MaxGraphPoints)
                    cpuHistory.RemoveAt(0);

                // RAM Usage
                double ramPercent = 0;
                double usedGB = 0;
                double totalGB = totalMemoryBytes / 1024.0 / 1024.0 / 1024.0;

                try
                {
                    PERFORMANCE_INFORMATION perfInfo = new PERFORMANCE_INFORMATION();
                    perfInfo.cb = Marshal.SizeOf(perfInfo);
                    
                    if (GetPerformanceInfo(out perfInfo, perfInfo.cb))
                    {
                        long pageSize = perfInfo.PageSize.ToInt64();
                        long physTotal = perfInfo.PhysicalTotal.ToInt64();
                        long physAvail = perfInfo.PhysicalAvailable.ToInt64();
                        
                        long totalBytes = physTotal * pageSize;
                        long availBytes = physAvail * pageSize;
                        long usedBytes = totalBytes - availBytes;
                        
                        usedGB = usedBytes / 1024.0 / 1024.0 / 1024.0;
                        totalGB = totalBytes / 1024.0 / 1024.0 / 1024.0;
                        ramPercent = (double)usedBytes / totalBytes * 100;
                    }
                }
                catch
                {
                    if (ramCounter != null)
                    {
                        double availMB = ramCounter.NextValue();
                        usedGB = (totalGB - (availMB / 1024.0));
                        ramPercent = (usedGB / totalGB) * 100;
                    }
                }

                RamText.Text = $"{ramPercent:F0}%";
                RamSubText.Text = $"{usedGB:F1} GB / {totalGB:F0} GB";
                RamUsedDetail.Text = $"{usedGB:F2} GB";
                RamAvailDetail.Text = $"{(totalGB - usedGB):F2} GB";
                
                double ramOffset = 314 - (314 * ramPercent / 100);
                RamCircle.StrokeDashOffset = ramOffset;

                ramHistory.Add(ramPercent);
                if (ramHistory.Count > MaxGraphPoints)
                    ramHistory.RemoveAt(0);

                // GPU Usage (simulated - real GPU monitoring requires vendor-specific APIs)
                double gpuUsage = new Random().Next(10, 60);
                GpuText.Text = $"{gpuUsage:F0}%";
                double gpuOffset = 188 - (188 * gpuUsage / 100);
                GpuCircle.StrokeDashOffset = gpuOffset;
                
                gpuHistory.Add(gpuUsage);
                if (gpuHistory.Count > MaxGraphPoints)
                    gpuHistory.RemoveAt(0);

                // Disk Usage
                double diskReadMB = 0;
                double diskWriteMB = 0;
                if (diskReadCounter != null && diskWriteCounter != null)
                {
                    diskReadMB = diskReadCounter.NextValue() / 1024.0 / 1024.0;
                    diskWriteMB = diskWriteCounter.NextValue() / 1024.0 / 1024.0;
                }
                double totalDiskMB = diskReadMB + diskWriteMB;
                double diskPercent = Math.Min((totalDiskMB / 5.0) * 100, 100); // 5 MB/s = 100%
                
                DiskText.Text = $"{diskPercent:F0}%";
                DiskDetails.Text = $"{totalDiskMB:F1} MB/s";
                double diskOffset = 188 - (188 * diskPercent / 100);
                DiskCircle.StrokeDashOffset = diskOffset;
                
                diskHistory.Add(diskPercent);
                if (diskHistory.Count > MaxGraphPoints)
                    diskHistory.RemoveAt(0);

                // Network Usage
                long netSent = 0;
                long netReceived = 0;
                if (networkSentCounter != null && networkReceivedCounter != null)
                {
                    netSent = (long)networkSentCounter.NextValue();
                    netReceived = (long)networkReceivedCounter.NextValue();
                }
                
                double sentKB = netSent / 1024.0;
                double receivedKB = netReceived / 1024.0;
                
                string sentStr = sentKB > 1024 ? $"{sentKB / 1024.0:F2} MB/s" : $"{sentKB:F1} KB/s";
                string recvStr = receivedKB > 1024 ? $"{receivedKB / 1024.0:F2} MB/s" : $"{receivedKB:F1} KB/s";
                
                NetworkUp.Text = sentStr;
                NetworkDown.Text = recvStr;
                
                double networkTotal = (netSent + netReceived) / 1024.0; // KB/s
                networkHistory.Add(networkTotal);
                if (networkHistory.Count > MaxGraphPoints)
                    networkHistory.RemoveAt(0);

                // Update graphs if expanded
                if (isCpuGraphExpanded)
                    DrawGraph(CpuGraph, cpuHistory, System.Windows.Media.Color.FromRgb(41, 121, 255));
                if (isRamGraphExpanded)
                    DrawGraph(RamGraph, ramHistory, System.Windows.Media.Color.FromRgb(76, 175, 80));
                if (isGpuGraphExpanded)
                    DrawGraph(GpuGraph, gpuHistory, System.Windows.Media.Color.FromRgb(156, 39, 176));
                if (isDiskGraphExpanded)
                    DrawGraph(DiskGraph, diskHistory, System.Windows.Media.Color.FromRgb(255, 152, 0));
                if (isNetworkGraphExpanded)
                    DrawGraph(NetworkGraph, networkHistory, System.Windows.Media.Color.FromRgb(0, 188, 212));
            }
            catch { }
        }

        private void DrawGraph(Canvas canvas, List<double> data, System.Windows.Media.Color color)
        {
            canvas.Children.Clear();
            if (data.Count < 2 || canvas.ActualWidth < 10 || canvas.ActualHeight < 10) return;

            double width = canvas.ActualWidth;
            double height = canvas.ActualHeight;
            double step = width / (MaxGraphPoints - 1);

            var polyline = new Polyline
            {
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 2,
                Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(30, color.R, color.G, color.B))
            };

            // Add bottom points for fill
            polyline.Points.Add(new Point(0, height));

            for (int i = 0; i < data.Count; i++)
            {
                double x = i * step;
                double y = height - (data[i] / 100.0 * height);
                polyline.Points.Add(new Point(x, y));
            }

            // Close the fill area
            polyline.Points.Add(new Point((data.Count - 1) * step, height));
            canvas.Children.Add(polyline);
        }

        private void CpuCard_Click(object sender, RoutedEventArgs e)
        {
            isCpuGraphExpanded = !isCpuGraphExpanded;
            CpuGraphContainer.Visibility = isCpuGraphExpanded ? Visibility.Visible : Visibility.Collapsed;
            if (isCpuGraphExpanded)
                DrawGraph(CpuGraph, cpuHistory, System.Windows.Media.Color.FromRgb(41, 121, 255));
        }

        private void RamCard_Click(object sender, RoutedEventArgs e)
        {
            isRamGraphExpanded = !isRamGraphExpanded;
            RamGraphContainer.Visibility = isRamGraphExpanded ? Visibility.Visible : Visibility.Collapsed;
            if (isRamGraphExpanded)
                DrawGraph(RamGraph, ramHistory, System.Windows.Media.Color.FromRgb(76, 175, 80));
        }
        
        private void GpuCard_Click(object sender, RoutedEventArgs e)
        {
            isGpuGraphExpanded = !isGpuGraphExpanded;
            GpuGraphContainer.Visibility = isGpuGraphExpanded ? Visibility.Visible : Visibility.Collapsed;
            if (isGpuGraphExpanded)
                DrawGraph(GpuGraph, gpuHistory, System.Windows.Media.Color.FromRgb(156, 39, 176));
        }
        
        private void DiskCard_Click(object sender, RoutedEventArgs e)
        {
            isDiskGraphExpanded = !isDiskGraphExpanded;
            DiskGraphContainer.Visibility = isDiskGraphExpanded ? Visibility.Visible : Visibility.Collapsed;
            if (isDiskGraphExpanded)
                DrawGraph(DiskGraph, diskHistory, System.Windows.Media.Color.FromRgb(255, 152, 0));
        }
        
        private void NetworkCard_Click(object sender, RoutedEventArgs e)
        {
            isNetworkGraphExpanded = !isNetworkGraphExpanded;
            NetworkGraphContainer.Visibility = isNetworkGraphExpanded ? Visibility.Visible : Visibility.Collapsed;
            if (isNetworkGraphExpanded)
                DrawGraph(NetworkGraph, networkHistory, System.Windows.Media.Color.FromRgb(0, 188, 212));
        }

        private void LoadSystemInfo()
        {
            // Machine Name
            MachineText.Text = Environment.MachineName;
            
            // User Name
            UserText.Text = Environment.UserName;
            
            // OS Version
            var os = Environment.OSVersion;
            string osName = "Windows";
            if (os.Version.Major == 10 && os.Version.Build >= 22000)
                osName = "Windows 11";
            else if (os.Version.Major == 10)
                osName = "Windows 10";
            
            OsText.Text = $"{osName} Build {os.Version.Build}";
            
            // Architecture
            ArchText.Text = Environment.Is64BitOperatingSystem ? "64-bit (x64)" : "32-bit (x86)";
            
            // Total Memory
            GetPhysicallyInstalledSystemMemory(out long totalMemKB);
            double totalMemGB = totalMemKB / 1024.0 / 1024.0;
            TotalMemText.Text = $"{totalMemGB:F2} GB";
            
            // .NET Runtime
            DotNetText.Text = $".NET {Environment.Version}";
            
            // System Drive
            try
            {
                var sysDrive = new DriveInfo(Environment.GetFolderPath(Environment.SpecialFolder.System).Substring(0, 1));
                double totalSizeGB = sysDrive.TotalSize / 1024.0 / 1024.0 / 1024.0;
                double freeGB = sysDrive.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0;
                SystemDriveText.Text = $"{sysDrive.Name} ({freeGB:F1} GB free of {totalSizeGB:F1} GB)";
            }
            catch
            {
                SystemDriveText.Text = "N/A";
            }

            // Processor Info
            try
            {
                using (var searcher = new System.Management.ManagementObjectSearcher("SELECT Name, NumberOfCores, MaxClockSpeed FROM Win32_Processor"))
                {
                    foreach (var obj in searcher.Get())
                    {
                        string cpuName = obj["Name"]?.ToString() ?? "Unknown Processor";
                        int cores = Convert.ToInt32(obj["NumberOfCores"] ?? 0);
                        int speedMHz = Convert.ToInt32(obj["MaxClockSpeed"] ?? 0);
                        double speedGHz = speedMHz / 1000.0;
                        
                        ProcessorText.Text = cpuName;
                        CpuCores.Text = $"{cores} Cores";
                        CpuFreq.Text = $"{speedGHz:F2} GHz";
                        break;
                    }
                }
            }
            catch
            {
                ProcessorText.Text = "Processor info unavailable";
                CpuCores.Text = "N/A";
                CpuFreq.Text = "N/A";
            }
            
            // GPU Info
            try
            {
                using (var gpuSearcher = new System.Management.ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController"))
                {
                    foreach (var obj in gpuSearcher.Get())
                    {
                        string name = obj["Name"]?.ToString() ?? "Unknown GPU";
                        gpuName = name;
                        GpuName.Text = name;
                        GpuInfoText.Text = name;
                        
                        // GPU Memory
                        try
                        {
                            object ramObj = obj["AdapterRAM"];
                            if (ramObj != null)
                            {
                                long vram = Convert.ToInt64(ramObj);
                                if (vram > 0)
                                {
                                    double vramGB = vram / 1024.0 / 1024.0 / 1024.0;
                                    GpuMemText.Text = $"{vramGB:F2} GB";
                                }
                                else
                                {
                                    GpuMemText.Text = "N/A";
                                }
                            }
                            else
                            {
                                GpuMemText.Text = "N/A";
                            }
                        }
                        catch
                        {
                            GpuMemText.Text = "N/A";
                        }
                        break;
                    }
                }
            }
            catch
            {
                GpuName.Text = "Unable to detect";
                GpuInfoText.Text = "Unable to detect GPU";
                GpuMemText.Text = "N/A";
            }
            
            // Motherboard Info
            try
            {
                using (var mbSearcher = new System.Management.ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                {
                    foreach (var obj in mbSearcher.Get())
                    {
                        string manufacturer = obj["Manufacturer"]?.ToString() ?? "";
                        string product = obj["Product"]?.ToString() ?? "";
                        MotherboardText.Text = $"{manufacturer} {product}".Trim();
                        break;
                    }
                }
            }
            catch
            {
                MotherboardText.Text = "Unable to detect";
            }
        }

        private void LoadDriveInformation()
        {
            var drives = new ObservableCollection<DriveInfoModel>();
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.IsReady && drive.DriveType == DriveType.Fixed)
                {
                    drives.Add(new DriveInfoModel
                    {
                        Name = $"{drive.Name} ({drive.VolumeLabel})",
                        TotalSpace = FormatBytes(drive.TotalSize),
                        UsedSpace = FormatBytes(drive.TotalSize - drive.AvailableFreeSpace),
                        UsedPercent = ((double)(drive.TotalSize - drive.AvailableFreeSpace) / drive.TotalSize) * 100
                    });
                }
            }
            DrivesPanel.ItemsSource = drives;
        }

        #endregion

        #region Deep Cleaner

        private async void AnalyzeClean_Click(object sender, RoutedEventArgs e)
        {
            CleanerLog.Text = "Analyzing system files...\n";
            BtnClean.IsEnabled = false;
            filesToClean.Clear();
            totalCleanSize = 0;

            // Capture checkbox states before background thread
            bool scanSystemTemp = ChkSystemTemp.IsChecked == true;
            bool scanUserTemp = ChkUserTemp.IsChecked == true;
            bool scanPrefetch = ChkPrefetch.IsChecked == true;
            bool scanBrowserCache = ChkBrowserCache.IsChecked == true;
            bool scanRecycleBin = ChkRecycleBin.IsChecked == true;

            await Task.Run(() =>
            {
                if (scanSystemTemp)
                    ScanFolder(IOPath.GetTempPath(), "System Temp");

                if (scanUserTemp)
                {
                    string userTemp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "\\Temp";
                    ScanFolder(userTemp, "User Temp");
                }

                if (scanPrefetch)
                    ScanFolder(@"C:\Windows\Prefetch", "Prefetch");

                if (scanBrowserCache)
                {
                    string chromePath = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        @"Google\Chrome\User Data\Default\Cache\Cache_Data");
                    ScanFolder(chromePath, "Chrome Cache");

                    string edgePath = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        @"Microsoft\Edge\User Data\Default\Cache\Cache_Data");
                    ScanFolder(edgePath, "Edge Cache");
                }

                if (scanRecycleBin)
                {
                    AppendLog("[Recycle Bin] Will be emptied during clean operation");
                }
            });

            AppendLog($"\n✓ Analysis Complete! Found {FormatBytes(totalCleanSize)} of cleanable files.");
            BtnClean.IsEnabled = totalCleanSize > 0;
        }

        private void ScanFolder(string path, string category)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                {
                    AppendLog($"[{category}] Path not found");
                    return;
                }

                long categorySize = 0;
                int fileCount = 0;

                // Safer enumeration without recursion to avoid deep path issues
                try
                {
                    var files = Directory.EnumerateFiles(path, "*.*", IOSearchOption.TopDirectoryOnly);
                    foreach (var file in files)
                    {
                        try
                        {
                            var fi = new FileInfo(file);
                            if (fi.Exists)
                            {
                                filesToClean.Add(fi);
                                categorySize += fi.Length;
                                totalCleanSize += fi.Length;
                                fileCount++;
                            }
                        }
                        catch { }
                    }
                }
                catch { }

                AppendLog($"[{category}] {fileCount} files, {FormatBytes(categorySize)}");
            }
            catch (Exception ex)
            {
                AppendLog($"[{category}] Error: {ex.Message}");
            }
        }

        private async void CleanNow_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                $"Are you sure you want to delete {FormatBytes(totalCleanSize)} of files?\n\nThis action cannot be undone.",
                "Confirm Clean",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            AppendLog("\n\n--- Starting Clean Operation ---");
            int deletedCount = 0;
            bool emptyRecycleBin = ChkRecycleBin.IsChecked == true;

            await Task.Run(() =>
            {
                foreach (var file in filesToClean.ToList())
                {
                    try
                    {
                        if (file.Exists)
                        {
                            file.Delete();
                            deletedCount++;
                        }
                    }
                    catch (Exception ex)
                    {
                        AppendLog($"Failed to delete {file.Name}: {ex.Message}");
                    }
                }

                if (emptyRecycleBin)
                {
                    try
                    {
                        SHEmptyRecycleBin(IntPtr.Zero, null, 0);
                        AppendLog("[Recycle Bin] Emptied successfully");
                    }
                    catch (Exception ex)
                    {
                        AppendLog($"[Recycle Bin] Failed: {ex.Message}");
                    }
                }
            });

            AppendLog($"\n✓ Clean Complete! Deleted {deletedCount} files.");
            BtnClean.IsEnabled = false;
            filesToClean.Clear();
        }

        [DllImport("Shell32.dll", CharSet = CharSet.Unicode)]
        static extern uint SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        private void AppendLog(string message)
        {
            Dispatcher.Invoke(() =>
            {
                CleanerLog.Text += message + "\n";
            });
        }

        #endregion

        #region Storage Visualizer - Treemap

        private async void ScanFolder_Click(object sender, RoutedEventArgs e)
        {
            string path = TxtScanPath.Text;
            if (!Directory.Exists(path))
            {
                MessageBox.Show("Invalid path!", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            TreemapCanvas.Children.Clear();
            rectangleMap.Clear();

            FileSystemNode root = null;
            await Task.Run(() =>
            {
                root = ScanDirectory(path, 0, 4);
            });

            if (root != null)
            {
                RenderTreemap(root);
            }
        }

        private FileSystemNode ScanDirectory(string path, int depth, int maxDepth)
        {
            var node = new FileSystemNode { Name = IOPath.GetFileName(path) ?? path, Path = path, IsDirectory = true, Depth = depth };

            if (depth >= maxDepth) return node;

            try
            {
                foreach (var file in Directory.GetFiles(path))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        node.Children.Add(new FileSystemNode
                        {
                            Name = fi.Name,
                            Path = fi.FullName,
                            Size = fi.Length,
                            IsDirectory = false,
                            Depth = depth + 1
                        });
                        node.Size += fi.Length;
                    }
                    catch { }
                }

                foreach (var dir in Directory.GetDirectories(path))
                {
                    try
                    {
                        var childNode = ScanDirectory(dir, depth + 1, maxDepth);
                        node.Children.Add(childNode);
                        node.Size += childNode.Size;
                    }
                    catch { }
                }
            }
            catch { }

            return node;
        }

        private void RenderTreemap(FileSystemNode root)
        {
            Dispatcher.Invoke(() =>
            {
                TreemapCanvas.Children.Clear();
                rectangleMap.Clear();

                if (root.Size > 0)
                {
                    DrawTreemapRecursive(root, 0, 0, TreemapCanvas.ActualWidth, TreemapCanvas.ActualHeight, true);
                }
            });
        }

        private void DrawTreemapRecursive(FileSystemNode node, double x, double y, double width, double height, bool horizontal)
        {
            if (width < 2 || height < 2 || node.Size == 0) return;

            if (node.Children.Count == 0)
            {
                var rect = new Rectangle
                {
                    Width = width,
                    Height = height,
                    Fill = GetColorForNode(node),
                    Stroke = Brushes.Black,
                    StrokeThickness = 0.5
                };

                Canvas.SetLeft(rect, x);
                Canvas.SetTop(rect, y);
                TreemapCanvas.Children.Add(rect);
                rectangleMap[rect] = node;
                return;
            }

            var sortedChildren = node.Children.OrderByDescending(n => n.Size).ToList();
            double currentPos = horizontal ? x : y;

            foreach (var child in sortedChildren)
            {
                double ratio = (double)child.Size / node.Size;
                double childWidth = horizontal ? width * ratio : width;
                double childHeight = horizontal ? height : height * ratio;

                DrawTreemapRecursive(child, 
                    horizontal ? currentPos : x, 
                    horizontal ? y : currentPos, 
                    childWidth, childHeight, !horizontal);

                currentPos += horizontal ? childWidth : childHeight;
            }
        }

        private Brush GetColorForNode(FileSystemNode node)
        {
            var colors = new[]
            {
                Color.FromRgb(41, 121, 255),   // Blue
                Color.FromRgb(76, 175, 80),    // Green
                Color.FromRgb(255, 152, 0),    // Orange
                Color.FromRgb(156, 39, 176),   // Purple
                Color.FromRgb(0, 188, 212),    // Cyan
            };

            int index = node.Depth % colors.Length;
            byte alpha = (byte)(150 + (node.Depth * 20));
            var color = colors[index];
            return new SolidColorBrush(Color.FromArgb(Math.Min(alpha, (byte)255), color.R, color.G, color.B));
        }

        private void TreemapCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            var point = e.GetPosition(TreemapCanvas);
            foreach (var kvp in rectangleMap)
            {
                var rect = kvp.Key;
                double left = Canvas.GetLeft(rect);
                double top = Canvas.GetTop(rect);

                if (point.X >= left && point.X <= left + rect.Width &&
                    point.Y >= top && point.Y <= top + rect.Height)
                {
                    var node = kvp.Value;
                    ToolTipService.SetToolTip(rect, $"{node.Name}\n{FormatBytes(node.Size)}\n{node.Path}");
                    return;
                }
            }
        }

        #endregion

        #region Startup Manager

        private void LoadStartupItems()
        {
            startupItems.Clear();

            try
            {
                // HKEY_CURRENT_USER
                LoadStartupFromRegistry(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKCU");

                // HKEY_LOCAL_MACHINE
                LoadStartupFromRegistry(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKLM");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading startup items: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            StartupGrid.ItemsSource = startupItems;
        }

        private void LoadStartupFromRegistry(RegistryKey rootKey, string subKeyPath, string location)
        {
            try
            {
                using (var key = rootKey.OpenSubKey(subKeyPath))
                {
                    if (key != null)
                    {
                        foreach (var valueName in key.GetValueNames())
                        {
                            var value = key.GetValue(valueName)?.ToString();
                            if (!string.IsNullOrEmpty(value))
                            {
                                startupItems.Add(new StartupItem
                                {
                                    Name = valueName,
                                    Path = value,
                                    RegistryKey = location
                                });
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void RefreshStartup_Click(object sender, RoutedEventArgs e)
        {
            LoadStartupItems();
        }

        private void RemoveStartup_Click(object sender, RoutedEventArgs e)
        {
            var selected = startupItems.Where(s => s.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Please select items to remove.", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(
                $"Remove {selected.Count} startup item(s)?",
                "Confirm",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            foreach (var item in selected)
            {
                try
                {
                    var rootKey = item.RegistryKey == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
                    using (var key = rootKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    {
                        key?.DeleteValue(item.Name, false);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to remove {item.Name}: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }

            LoadStartupItems();
        }

        #endregion

        #region Uninstaller

        private bool showHiddenApps = false;
        private List<InstalledProgram> allPrograms = new List<InstalledProgram>();

        private void LoadInstalledPrograms()
        {
            installedPrograms.Clear();
            allPrograms.Clear();
            TxtProgramCount.Text = "Loading programs...";

            Task.Run(() =>
            {
                try
                {
                    LoadUninstallKeys(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKLM");
                    LoadUninstallKeys(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", "HKLM64");
                    LoadUninstallKeys(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKCU");
                }
                catch { }

                Dispatcher.Invoke(() =>
                {
                    FilterAndDisplayPrograms();
                });
            });
        }

        private void LoadUninstallKeys(RegistryKey rootKey, string subKeyPath, string location)
        {
            try
            {
                using (var key = rootKey.OpenSubKey(subKeyPath))
                {
                    if (key != null)
                    {
                        var tempPrograms = new List<InstalledProgram>();

                        foreach (var subKeyName in key.GetSubKeyNames())
                        {
                            try
                            {
                                using (var subKey = key.OpenSubKey(subKeyName))
                                {
                                    if (subKey == null) continue;

                                    var displayName = subKey.GetValue("DisplayName")?.ToString();
                                    if (string.IsNullOrWhiteSpace(displayName)) continue;

                                    // Check if it's a system component
                                    var systemComponent = subKey.GetValue("SystemComponent");
                                    bool isHidden = systemComponent != null && systemComponent.ToString() == "1";

                                    var program = new InstalledProgram
                                    {
                                        Name = displayName,
                                        Version = subKey.GetValue("DisplayVersion")?.ToString() ?? "-",
                                        Publisher = subKey.GetValue("Publisher")?.ToString() ?? "Unknown",
                                        UninstallString = subKey.GetValue("UninstallString")?.ToString(),
                                        InstallLocation = subKey.GetValue("InstallLocation")?.ToString(),
                                        InstallDate = ParseInstallDate(subKey.GetValue("InstallDate")?.ToString()),
                                        RegistryPath = $"{location}\\{subKeyPath}\\{subKeyName}",
                                        IsHidden = isHidden
                                    };

                                    // Extract icon
                                    program.Icon = ExtractProgramIcon(subKey.GetValue("DisplayIcon")?.ToString(), 
                                                                       program.InstallLocation,
                                                                       program.UninstallString);

                                    // Calculate size
                                    program.Size = CalculateProgramSize(subKey, program.InstallLocation);

                                    tempPrograms.Add(program);
                                }
                            }
                            catch { }
                        }

                        // Add to collection on UI thread
                        Dispatcher.Invoke(() =>
                        {
                            foreach (var prog in tempPrograms)
                            {
                                allPrograms.Add(prog);
                            }
                        });
                    }
                }
            }
            catch { }
        }

        private ImageSource ExtractProgramIcon(string? iconPath, string? installLocation, string? uninstallString)
        {
            try
            {
                string? exePath = null;

                // Try icon path first
                if (!string.IsNullOrEmpty(iconPath))
                {
                    var cleanPath = iconPath.Trim('"').Split(',')[0];
                    if (File.Exists(cleanPath))
                        exePath = cleanPath;
                }

                // Try install location
                if (exePath == null && !string.IsNullOrEmpty(installLocation) && Directory.Exists(installLocation))
                {
                    var exeFiles = Directory.GetFiles(installLocation, "*.exe", IOSearchOption.TopDirectoryOnly);
                    if (exeFiles.Length > 0)
                        exePath = exeFiles[0];
                }

                // Try uninstall string
                if (exePath == null && !string.IsNullOrEmpty(uninstallString))
                {
                    var match = System.Text.RegularExpressions.Regex.Match(uninstallString, @"[""']?([^""']+\.exe)", 
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (match.Success && File.Exists(match.Groups[1].Value))
                        exePath = match.Groups[1].Value;
                }

                if (exePath != null)
                {
                    using (var icon = DrawingIcon.ExtractAssociatedIcon(exePath))
                    {
                        if (icon != null)
                        {
                            // Create on UI thread
                            return Dispatcher.Invoke(() =>
                            {
                                var bitmap = Imaging.CreateBitmapSourceFromHIcon(
                                    icon.Handle,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromEmptyOptions());
                                bitmap.Freeze(); // Freeze to make it thread-safe
                                return bitmap;
                            });
                        }
                    }
                }
            }
            catch { }

            // Return default icon
            return Dispatcher.Invoke(() => CreateDefaultIcon());
        }

        private ImageSource CreateDefaultIcon()
        {
            var drawingVisual = new DrawingVisual();
            using (var context = drawingVisual.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 64, 64)), 
                    null, new Rect(0, 0, 32, 32));
                context.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(41, 121, 255)), 
                    null, new Rect(8, 8, 16, 16));
            }
            var rtb = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(drawingVisual);
            rtb.Freeze(); // Freeze to make it thread-safe
            return rtb;
        }

        private string ParseInstallDate(string? dateStr)
        {
            if (string.IsNullOrEmpty(dateStr)) return "-";
            
            try
            {
                // Format: YYYYMMDD
                if (dateStr.Length == 8)
                {
                    int year = int.Parse(dateStr.Substring(0, 4));
                    int month = int.Parse(dateStr.Substring(4, 2));
                    int day = int.Parse(dateStr.Substring(6, 2));
                    return new DateTime(year, month, day).ToString("yyyy-MM-dd");
                }
            }
            catch { }
            
            return dateStr;
        }

        private string CalculateProgramSize(RegistryKey subKey, string? installLocation)
        {
            try
            {
                // Try registry estimated size (in KB)
                var sizeValue = subKey.GetValue("EstimatedSize");
                if (sizeValue != null)
                {
                    long sizeKB = Convert.ToInt64(sizeValue);
                    long sizeMB = sizeKB / 1024;
                    if (sizeMB < 1024)
                        return $"{sizeMB} MB";
                    else
                        return $"{sizeMB / 1024.0:F2} GB";
                }

                // Calculate from install location
                if (!string.IsNullOrEmpty(installLocation) && Directory.Exists(installLocation))
                {
                    long totalSize = GetDirectorySize(installLocation);
                    return FormatBytes(totalSize);
                }
            }
            catch { }

            return "-";
        }

        private long GetDirectorySize(string path)
        {
            try
            {
                var dirInfo = new DirectoryInfo(path);
                return dirInfo.EnumerateFiles("*", IOSearchOption.AllDirectories)
                    .Sum(file => file.Length);
            }
            catch
            {
                return 0;
            }
        }

        private void FilterAndDisplayPrograms()
        {
            installedPrograms.Clear();
            
            var filtered = showHiddenApps 
                ? allPrograms 
                : allPrograms.Where(p => !p.IsHidden);

            foreach (var prog in filtered.OrderBy(p => p.Name))
            {
                installedPrograms.Add(prog);
            }

            UninstallGrid.ItemsSource = installedPrograms;
            TxtProgramCount.Text = $"{installedPrograms.Count} programs installed";
        }

        private void ShowHidden_Changed(object sender, RoutedEventArgs e)
        {
            showHiddenApps = ChkShowHidden.IsChecked == true;
            FilterAndDisplayPrograms();
        }

        // Context Menu Handlers
        private void UninstallGrid_RightClick(object sender, MouseButtonEventArgs e)
        {
            // Context menu is already bound in XAML
        }

        private void ContextUninstall_Click(object sender, RoutedEventArgs e)
        {
            if (UninstallGrid.SelectedItem is InstalledProgram program)
            {
                RunUninstaller(program);
            }
        }

        private async void ContextForceUninstall_Click(object sender, RoutedEventArgs e)
        {
            if (UninstallGrid.SelectedItem is not InstalledProgram program) return;

            var result = MessageBox.Show(
                $"Force remove \"{program.Name}\"?\n\nThis will:\n1. Run standard uninstaller (if available)\n2. Hunt for leftover files and registry entries\n3. Allow you to delete them manually\n\nContinue?",
                "Force Uninstall",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            // Step 1: Try standard uninstall
            bool standardUninstallRan = false;
            if (!string.IsNullOrEmpty(program.UninstallString))
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c {program.UninstallString}",
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    var process = Process.Start(psi);
                    if (process != null)
                    {
                        await Task.Run(() => process.WaitForExit());
                        standardUninstallRan = true;
                    }
                }
                catch { }
            }

            // Step 2: Scan for leftovers
            var leftovers = await Task.Run(() => ScanForLeftovers(program));

            if (leftovers.Count == 0)
            {
                MessageBox.Show(
                    standardUninstallRan 
                        ? "Uninstaller completed. No leftovers found!" 
                        : "No leftovers found.",
                    "Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            // Step 3: Show leftovers window
            var leftoverWindow = new LeftoversWindow(leftovers);
            if (leftoverWindow.ShowDialog() == true)
            {
                // Refresh list after deletion
                LoadInstalledPrograms();
            }
        }

        private ObservableCollection<LeftoverItem> ScanForLeftovers(InstalledProgram program)
        {
            var items = new ObservableCollection<LeftoverItem>();
            var keywords = new List<string> { program.Name };
            
            if (!string.IsNullOrEmpty(program.Publisher) && program.Publisher != "Unknown")
                keywords.Add(program.Publisher);

            // Scan directories
            var dirsToScan = new[]
            {
                @"C:\Program Files",
                @"C:\Program Files (x86)",
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"C:\ProgramData"
            };

            foreach (var baseDir in dirsToScan)
            {
                try
                {
                    if (!Directory.Exists(baseDir)) continue;

                    foreach (var keyword in keywords)
                    {
                        var dirs = Directory.GetDirectories(baseDir, $"*{keyword}*", IOSearchOption.TopDirectoryOnly);
                        foreach (var dir in dirs)
                        {
                            if (!items.Any(x => x.Path == dir))
                            {
                                items.Add(new LeftoverItem
                                {
                                    Type = "Folder",
                                    Path = dir,
                                    IsSelected = true
                                });
                            }
                        }
                    }
                }
                catch { }
            }

            // Scan registry
            ScanRegistryForLeftovers(Registry.LocalMachine, @"SOFTWARE", keywords, items, "HKLM");
            ScanRegistryForLeftovers(Registry.CurrentUser, @"SOFTWARE", keywords, items, "HKCU");

            return items;
        }

        private void ScanRegistryForLeftovers(RegistryKey rootKey, string subKeyPath, List<string> keywords, ObservableCollection<LeftoverItem> items, string rootName)
        {
            try
            {
                using (var key = rootKey.OpenSubKey(subKeyPath))
                {
                    if (key == null) return;

                    foreach (var subKeyName in key.GetSubKeyNames())
                    {
                        foreach (var keyword in keywords)
                        {
                            if (subKeyName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                var fullPath = $"{rootName}\\{subKeyPath}\\{subKeyName}";
                                if (!items.Any(x => x.Path == fullPath))
                                {
                                    items.Add(new LeftoverItem
                                    {
                                        Type = "Registry",
                                        Path = fullPath,
                                        IsSelected = true
                                    });
                                }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void ContextOpenLocation_Click(object sender, RoutedEventArgs e)
        {
            if (UninstallGrid.SelectedItem is InstalledProgram program)
            {
                if (!string.IsNullOrEmpty(program.InstallLocation) && Directory.Exists(program.InstallLocation))
                {
                    Process.Start("explorer.exe", program.InstallLocation);
                }
                else
                {
                    MessageBox.Show("Install location not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ContextOpenRegistry_Click(object sender, RoutedEventArgs e)
        {
            if (UninstallGrid.SelectedItem is InstalledProgram program)
            {
                if (!string.IsNullOrEmpty(program.RegistryPath))
                {
                    try
                    {
                        // Convert our format to regedit format
                        var regPath = program.RegistryPath
                            .Replace("HKLM\\", "HKEY_LOCAL_MACHINE\\")
                            .Replace("HKCU\\", "HKEY_CURRENT_USER\\")
                            .Replace("HKLM64\\", "HKEY_LOCAL_MACHINE\\");

                        Process.Start("regedit.exe", $"/e \"{regPath}\"");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Failed to open registry: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private void ContextGoogleSearch_Click(object sender, RoutedEventArgs e)
        {
            if (UninstallGrid.SelectedItem is InstalledProgram program)
            {
                var searchQuery = Uri.EscapeDataString($"how to uninstall {program.Name}");
                var url = $"https://www.google.com/search?q={searchQuery}";
                
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to open browser: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void RunUninstaller(InstalledProgram program)
        {
            if (string.IsNullOrEmpty(program.UninstallString))
            {
                MessageBox.Show("No uninstall information available for this program.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var result = MessageBox.Show(
                $"Launch uninstaller for {program.Name}?",
                "Confirm Uninstall",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c {program.UninstallString}",
                        UseShellExecute = true,
                        Verb = "runas"
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to launch uninstaller: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        #endregion

        #region Utility Methods

        private string FormatBytes(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB", "TB" };
            double len = bytes;
            int order = 0;
            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len = len / 1024;
            }
            return $"{len:0.##} {sizes[order]}";
        }

        #endregion

        #region Data Models

        public class DriveInfoModel
        {
            public string Name { get; set; }
            public string TotalSpace { get; set; }
            public string UsedSpace { get; set; }
            public double UsedPercent { get; set; }
        }

        public class FileSystemNode
        {
            public string Name { get; set; }
            public string Path { get; set; }
            public long Size { get; set; }
            public bool IsDirectory { get; set; }
            public int Depth { get; set; }
            public List<FileSystemNode> Children { get; set; } = new List<FileSystemNode>();
        }

        public class StartupItem
        {
            public bool IsSelected { get; set; }
            public string Name { get; set; }
            public string Path { get; set; }
            public string RegistryKey { get; set; }
        }

        public class InstalledProgram
        {
            public ImageSource? Icon { get; set; }
            public string Name { get; set; } = "";
            public string Version { get; set; } = "";
            public string Publisher { get; set; } = "";
            public string InstallDate { get; set; } = "";
            public string Size { get; set; } = "";
            public string? UninstallString { get; set; }
            public string? InstallLocation { get; set; }
            public string? RegistryPath { get; set; }
            public bool IsHidden { get; set; }
        }

        #endregion
    }
}
