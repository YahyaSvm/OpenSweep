# OpenSweep - Professional System Optimizer

<div align="center">

![OpenSweep](https://img.shields.io/badge/OpenSweep-Professional%20Edition-2979FF?style=for-the-badge)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=.net)
![WPF](https://img.shields.io/badge/WPF-Windows-0078D4?style=for-the-badge&logo=windows)
![License](https://img.shields.io/badge/License-MIT-4CB050?style=for-the-badge)

**A modern, feature-rich Windows system optimization tool built with WPF and .NET 8.0**

[Features](#-features) • [Installation](#-installation) • [Usage](#-usage) • [Contributing](#-contributing)

</div>

---

## 🚀 Features

### 📊 Real-Time System Monitoring
- **CPU Usage** - Live tracking with historical graphs, core count, and frequency display
- **Memory Usage** - RAM utilization with used/available breakdown
- **GPU Monitoring** - Graphics card detection and usage tracking
- **Disk I/O** - Real-time disk read/write speed monitoring
- **Network Activity** - Upload/download speed tracking with live graphs

### 🧹 Deep System Cleaner
- Clean system temporary files
- Remove user temporary files
- Clear Windows prefetch cache
- Browser cache cleaning (Chrome/Edge)
- Recycle Bin management
- Intelligent file analysis before cleaning

### 💾 Storage Visualizer
- Interactive treemap visualization of disk usage
- Folder size analysis
- Quick identification of space-consuming files
- Custom path scanning

### ⚡ Startup Manager
- View all startup applications
- Enable/disable startup items
- Remove unwanted startup entries
- Registry and startup folder management

### 🗑️ Advanced Uninstaller
- Complete program inventory
- Hidden system component visibility
- Force uninstall with leftover removal
- Open install locations
- Registry entry access
- Online uninstall guide search

## 🎨 Design

- **Modern Dark Theme** - Easy on the eyes with professional aesthetics
- **Responsive Layout** - Clean 2-column dashboard design
- **Intuitive Navigation** - Sidebar navigation with icon-based menu
- **Smooth Animations** - Polished user experience
- **Custom Scrollbars** - Styled to match the dark theme

## 📋 Requirements

- **OS**: Windows 10/11 (x64)
- **Framework**: .NET 8.0 Runtime
- **RAM**: 100MB minimum
- **Permissions**: Administrator rights recommended for full functionality

## 💻 Installation

### Option 1: Download Release
1. Download the latest release from the [Releases](https://github.com/YahyaSvm/OpenSweep/releases) page
2. Extract the ZIP file
3. Run `OpenSweep.exe`

### Option 2: Build from Source
```bash
# Clone the repository
git clone https://github.com/YahyaSvm/OpenSweep.git

# Navigate to the project directory
cd OpenSweep

# Restore dependencies
dotnet restore

# Build the project
dotnet build

# Run the application
dotnet run
```

## 🔧 Usage

### Dashboard
The main dashboard provides an overview of your system's health with real-time metrics:
- Click on any monitoring card to expand its graph view
- Monitor CPU, RAM, GPU, Disk, and Network in real-time
- View detailed system information in the right panel

### Deep Cleaner
1. Select the categories you want to clean
2. Click **Analyze** to scan for junk files
3. Review the scan results
4. Click **Clean Now** to remove selected items

### Storage Visualizer
1. Enter a path or use the default (C:)
2. Click **Scan Folder**
3. Explore the treemap visualization
4. Hover over blocks to see folder sizes

### Startup Manager
1. View all startup applications
2. Select programs you want to disable
3. Click **Remove Selected** to disable them

### Uninstaller
1. Browse installed programs
2. Right-click on any program for options:
   - Uninstall
   - Force Uninstall (removes leftovers)
   - Open Install Location
   - Open Registry Entry
   - Search Online for Uninstall Guide

## 🛠️ Technology Stack

- **Framework**: .NET 8.0 (WPF)
- **Language**: C# 12
- **UI**: XAML with custom styles
- **Performance Monitoring**: Windows Performance Counters
- **System Info**: WMI (Windows Management Instrumentation)
- **Registry Access**: Microsoft.Win32

## Running as Administrator

For full functionality (especially the cleaner and uninstaller features), run OpenSweep with administrator privileges:

**PowerShell:**
```powershell
Start-Process "OpenSweep.exe" -Verb RunAs
```

**Right-click method:**
1. Right-click `OpenSweep.exe`
2. Select "Run as administrator"

## UI Design

- **Deep Dark Theme**: #121212 background with #1E1E1E cards
- **Borderless Window**: Modern, custom-styled window with drag support
- **Minimalist Navigation**: Clean sidebar with Dashboard and Cleaner sections
- **Responsive Layout**: Adapts to window resizing

## Safety Features

- ✓ Skips system-critical files
- ✓ Handles locked files gracefully
- ✓ Confirms before deletion
- ✓ Only scans safe directories (temp folders)
- ✓ Excludes recent log files (< 7 days old)

## 🤝 Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

1. Fork the repository
2. Create your feature branch (`git checkout -b feature/AmazingFeature`)
3. Commit your changes (`git commit -m 'Add some AmazingFeature'`)
4. Push to the branch (`git push origin feature/AmazingFeature`)
5. Open a Pull Request

## 📝 License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## ⚠️ Disclaimer

This software is provided "as is" without warranty of any kind. Use at your own risk. Always back up your data before performing system cleaning operations.

## 👨‍💻 Author

**YahyaSvm**
- GitHub: [@YahyaSvm](https://github.com/YahyaSvm)

## 🙏 Acknowledgments

- Icons: Segoe MDL2 Assets
- Inspiration: Modern system optimization tools
- Community feedback and contributions

---

<div align="center">

**Made with ❤️ by YahyaSvm**

⭐ Star this repo if you find it helpful!

</div>
