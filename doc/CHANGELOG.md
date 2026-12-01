# Changelog

All notable changes to this project are recorded here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). The version number is set in `Directory.Build.props`.

## [Unreleased]

## [0.1.0] - 2026-12-01

First labelled version.

### Added

- **Settings window** for the whole configuration, with Photo folders, Wallpaper, HEIC photos and Screen saver pages. It opens from the tray menu, from the screen saver's **Settings...** button, or as the standalone `PhotoWallpaperSettings.exe` (an optional argument picks the page). It has OK / Cancel / Apply, asks before discarding unsaved changes, warns about missing folders or out-of-range intervals, and saves only the fields you changed.
- **Screen saver** (`PhotoScreenSaver.scr`) using the same folder list, with its own seconds-per-photo, shuffle, Fit/Fill and file-name caption settings. It supports full screen (`/s`), the Screen Saver Settings preview (`/p`) and settings (`/c`), follows EXIF rotation, shows HEIC photos without converting them, and publishes as one file you can right-click to install.
- **A different photo on each monitor**, for both the wallpaper and the screen saver. The wallpaper's **Span** style still puts one photo across all monitors.
- **Optional HEIC to JPG conversion** (`convertHeicToJpg`, off by default, plus `heicJpegQuality`). A JPG is written next to each HEIC that has none; existing JPGs and the originals are never changed.
- **Local photo folders**, each scanned with all of its subfolders, with periodic and on-demand rescans. First run defaults to the Pictures folder.
- Tray app with configurable interval, shuffle, wallpaper style and **Start with Windows**.
- xUnit tests for the core library and a Windows CI build that publishes all three apps.

### Changed

- Projects renamed from `GooglePhotosWallpaper` to `PhotoWallpaper`.
- Every read and write of `settings.json` now holds one named mutex in the `Global\` namespace (falling back to `Local\` when access is denied), so the wallpaper app, the screen saver and the settings window can't read the file in the middle of another one's update, including across Remote Desktop sessions. Saves go through a uniquely named temp file that is cleaned up on failure.

### Removed

- All Google Photos access: OAuth sign-in, the Photos Library and Picker API clients, the download cache and the `Google.Apis.Auth` dependency.

[Unreleased]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/releases/tag/v0.1.0
