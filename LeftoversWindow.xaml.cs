using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace OpenSweep
{
    public partial class LeftoversWindow : Window
    {
        private ObservableCollection<LeftoverItem> leftovers;

        public LeftoversWindow(ObservableCollection<LeftoverItem> items)
        {
            InitializeComponent();
            leftovers = items;
            LeftoversGrid.ItemsSource = leftovers;
            TxtLeftoverCount.Text = items.Count.ToString();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in leftovers)
                item.IsSelected = true;
            LeftoversGrid.Items.Refresh();
        }

        private void DeselectAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in leftovers)
                item.IsSelected = false;
            LeftoversGrid.Items.Refresh();
        }

        private void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = leftovers.Where(x => x.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("No items selected.", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(
                $"Permanently delete {selected.Count} item(s)?\n\nThis action cannot be undone!",
                "Confirm Deletion",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            int successCount = 0;
            int failCount = 0;

            foreach (var item in selected)
            {
                try
                {
                    if (item.Type == "File")
                    {
                        if (File.Exists(item.Path))
                        {
                            File.Delete(item.Path);
                            successCount++;
                        }
                    }
                    else if (item.Type == "Folder")
                    {
                        if (Directory.Exists(item.Path))
                        {
                            Directory.Delete(item.Path, true);
                            successCount++;
                        }
                    }
                    else if (item.Type == "Registry")
                    {
                        DeleteRegistryKey(item.Path);
                        successCount++;
                    }
                }
                catch
                {
                    failCount++;
                }
            }

            MessageBox.Show(
                $"Deletion complete!\n\nSuccessfully deleted: {successCount}\nFailed: {failCount}",
                "Results",
                MessageBoxButton.OK,
                failCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void DeleteRegistryKey(string fullPath)
        {
            // Parse registry path: HKLM\SOFTWARE\...
            var parts = fullPath.Split(new[] { '\\' }, 2);
            if (parts.Length < 2) return;

            RegistryKey? rootKey = parts[0] switch
            {
                "HKLM" => Registry.LocalMachine,
                "HKCU" => Registry.CurrentUser,
                "HKCR" => Registry.ClassesRoot,
                "HKU" => Registry.Users,
                _ => null
            };

            if (rootKey != null)
            {
                try
                {
                    rootKey.DeleteSubKeyTree(parts[1], false);
                }
                catch { }
            }
        }
    }

    public class LeftoverItem
    {
        public bool IsSelected { get; set; } = true;
        public string Type { get; set; } = "";
        public string Path { get; set; } = "";
    }
}
