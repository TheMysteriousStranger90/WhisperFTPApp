[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET Version](https://img.shields.io/badge/.NET-9.0-purple.svg)](https://dotnet.microsoft.com/download)
[![Platform](https://img.shields.io/badge/Platform-Windows-blue.svg)](https://www.microsoft.com/windows)

# AzioWhisper FTP

![Image 1](Screenshots/Screen1.png)
AzioWhisper FTP is app designed for seamless file management and transfer operations.

## Key Features

### File Management
- **Dual-Pane Interface** - Navigate local and remote files simultaneously
- **Multi-Selection** - Select and transfer multiple files at once

### FTP Operations
- **Full FTP/FTPS Support** - Secure and standard FTP connections powered by FluentFTP
- **Advanced Protocol Support** - Reliable FTP/FTPS connectivity with automatic fallback
- **Resume Transfers** - Continue interrupted downloads/uploads
- **Recursive Operations** - Upload/download entire directory trees
- **Progress Tracking** - Real-time transfer progress indicators
- **Intelligent Retry** - Automatic retry mechanism for failed operations
- **Connection Pooling** - Efficient connection management for better performance

### Network Scanner
- **Hybrid Scan Mode** - Passive WiFi discovery + Active FTP scanning
- **Real-Time Discovery** - Continuous network monitoring

### User Experience
- **Custom Backgrounds** - Personalize your workspace
- **Multi-Language** - English and Russian support
- **Session History** - Recent connections with quick access
- **Comprehensive Logging** - Track all operations
- **Responsive UI** - Smooth animations and transitions

## Application Data Directory

AzioWhisper FTP keeps its data in your local application data folder, which is not synced by OneDrive:

**Application Data Directory:**
```
%LOCALAPPDATA%\AzioWhisperFTP\
```

**Database Location:**
```
%LOCALAPPDATA%\AzioWhisperFTP\Data\DatabaseAzioWhisperFTP.db
```
- Stores saved connections (passwords are encrypted with Windows DPAPI for your user account) and trusted server certificates
- SQLite database format, updated automatically with migrations
- Automatically created on first run

**Settings:** `%LOCALAPPDATA%\AzioWhisperFTP\Data\settings.json` (language and background)

**Log Files Location:**
```
%LOCALAPPDATA%\AzioWhisperFTP\Logs\aziowhisperFTP_YYYYMMDD.log
```
- Daily log files with timestamp (e.g., `aziowhisperFTP_20251201.log`)
- Contains detailed operation logs, errors, and debug information
- A new file is started every day
- Safe to delete old log files to free up space
- **Settings → Open log folder** opens the data folder in Explorer

**Microsoft Store (MSIX) version:** Windows stores the data of packaged apps in the package's private folder,
`%LOCALAPPDATA%\Packages\<package family name>\LocalCache\Local\AzioWhisperFTP\`, and removes it when the app is
uninstalled. Use **Open log folder** to get there.

**Upgrading from version 1.4 or earlier:** older versions stored everything in `%USERPROFILE%\Documents\AzioWhisperFTP\`.
On the first start the database and settings are copied to the new folder automatically. The old folder is left untouched;
you can delete it once you have checked that your saved connections are there.


![Image 2](Screenshots/Screen2.png)
![Image 3](Screenshots/Screen3.png)
![Image 4](Screenshots/Screen4.png)
![Image 5](Screenshots/Screen5.png)
![Image 6](Screenshots/Screen6.png)

## Technical Stack

| Component | Technology |
|-----------|-----------|
| **Framework** | .NET 10.0 |
| **UI Framework** | Avalonia UI 11.x |
| **Architecture** | MVVM Pattern |
| **FTP Client** | FluentFTP |
| **Reactive Programming** | ReactiveUI + System.Reactive |
| **Database** | SQLite + Entity Framework Core |
| **Networking** | Native WiFi API (ManagedWifi) |
| **Dependency Injection** | Microsoft.Extensions.DependencyInjection |
| **Code Analysis** | SonarAnalyzer, Roslyn Analyzers |

## Contributing

Contributions are welcome. Please fork the repository and create a pull request with your changes.

## Author

Bohdan Harabadzhyu (Bogdan Garabagiu)

## License

[MIT](https://choosealicense.com/licenses/mit/)

## Microsoft Store

[![Get it from Microsoft Store](https://get.microsoft.com/images/en-us%20dark.svg)](https://apps.microsoft.com/detail/9N73GM6JPBXZ)

## SourceForge
[![Download WhisperFTPApp](https://a.fsdn.com/con/app/sf-download-button)](https://sourceforge.net/projects/whisperftpapp/files/latest/download)

## YouTube Review
<details>
<summary>Watch Video Review</summary>

[![YouTube](http://i.ytimg.com/vi/uSTPpDcKVKc/hqdefault.jpg)](https://www.youtube.com/watch?v=uSTPpDcKVKc)
</details>
