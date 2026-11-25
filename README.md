# GooglePhotosScreenSaver

**Photo Wallpaper** is a Windows tray app written in C#. It changes the desktop background on an interval you choose, using photos from local folders.

## Features

- Uses a configured list of folders. Every photo in each folder **and all of its subfolders** is included.
- Configurable change interval: seconds, minutes, hours or days (10 seconds to 7 days).
- Shuffle mode (each photo once per cycle, never the same photo twice in a row) or in-order mode.
- Picture position: Fill, Fit, Stretch, Tile, Center or Span.
- Rescans the folders every N minutes, so photos you add or delete are picked up automatically.
- Tray menu: **Next wallpaper**, **Pause/Resume**, **Rescan folders**, **Show current photo in folder**, **Settings**, **Exit**.
- Optional **Start with Windows**.

Supported image types: `.jpg`, `.jpeg`, `.jfif`, `.jpe`, `.png`, `.bmp`, `.dib`, `.tif`, `.tiff`. Hidden and system files and folders are skipped, as are folders you don't have permission to read.

## Build and run

Requires Windows 10/11 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet build -c Release
dotnet run --project src/PhotoWallpaper
# or produce a folder you can copy anywhere:
dotnet publish src/PhotoWallpaper -c Release -r win-x64 --self-contained false -o publish
```

The app starts in the notification area. On first run it uses your **Pictures** folder. Double-click the tray icon to open Settings, where you can add or remove folders, see how many photos they contain, and set the interval.

## Configuration

Settings are stored in `%AppData%\PhotoWallpaper\settings.json`. You can edit them in the Settings window, or edit the file directly while the app is closed:

```json
{
  "intervalValue": 30,
  "intervalUnit": "Minutes",
  "folders": [
    "C:\\Users\\me\\Pictures",
    "D:\\Photos\\Holidays",
    "%USERPROFILE%\\OneDrive\\Pictures"
  ],
  "wallpaperStyle": "Fill",
  "shuffle": true,
  "startWithWindows": false,
  "rescanMinutes": 60
}
```

| Setting | Meaning |
|---|---|
| `folders` | Folders to use, each including all of its subfolders. Environment variables such as `%USERPROFILE%` are expanded. If folders overlap, each photo is still used only once. Missing folders are reported in the tray tooltip and skipped. |
| `intervalValue`, `intervalUnit` | Time between changes. Unit is `Seconds`, `Minutes`, `Hours` or `Days`. |
| `wallpaperStyle` | `Fill`, `Fit`, `Stretch`, `Tile`, `Center` or `Span`. |
| `shuffle` | `true` for random order, `false` for alphabetical by path. |
| `startWithWindows` | Adds the app to your Windows startup list. |
| `rescanMinutes` | How often to rescan the folders for changes. `0` turns it off (use **Rescan folders** instead). |

Backslashes in JSON paths must be doubled (`\\`).

## Project layout

```
src/PhotoWallpaper.Core     Cross-platform logic: settings, folder scanning, rotation order
src/PhotoWallpaper          WinForms tray app: settings UI, timers, wallpaper (SystemParametersInfo)
tests/PhotoWallpaper.Tests  xUnit tests for the core (run on any OS: dotnet test)
```
