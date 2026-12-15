# Changelog

All notable changes to this project are recorded here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). The version number is set in `Directory.Build.props`. Every pull request adds a section here. Changes users can't see (tests, build, tooling, contributor docs) are listed under **Internal**.

## [Unreleased]

## [0.8.0] - 2026-12-15

### Added

- **About page.** The settings window has a new **About** page showing which app opened it (the wallpaper app, the screen saver or the settings app), its version, when it was built, and the commit it was built from. Each app shows its own build date, so one that wasn't updated with the others stands out. Open it from the new **About...** item in the tray menu, or with `PhotoWallpaperSettings.exe about`.
- TV app 0.4.0: **About** at the bottom of Settings, with the app's version and when it was built.

### Internal

- `Directory.Build.props` stamps a `BuildDate` (UTC) into every assembly; the new `BuildInfo` (Core) reads it with the version and commit, with tests. The TV app's `scripts/build.js` writes `js/build-info.js` with the version from `appinfo.json` and the build time.

## [0.7.0] - 2026-12-15

### Added

- **Copies of a photo are shown once.** A photo kept in more than one place used to come up once for each copy: in two of your folders, on this PC and in OneDrive, or as `IMG_0001 (1).jpg` or `IMG_0001 - Copy.jpg` next to `IMG_0001.jpg`. Two photos now count as the same when their names match (ignoring the extension and a copy marker) and their dates taken are equal to the second, or, when a date is missing, they're the same format and size. A name alone is never enough, since cameras reuse numbers. The copy shown is one on this PC before one in OneDrive, and a JPG before a HEIC. Local copies are found as their dates are read for **On this day**. No setting; it's always on.
- TV app 0.3.0: the same for copies in different OneDrive folders.

### Changed

- **On this day shows each matching photo once a day.** The matches used to take 80% of all picks all day long, so with a handful of matches the same few photos came back over and over. They're now shown first, each once, and then the rest of your library takes over until the next day. `onThisDay.percent` (default `80`) now sets the share only until every match has been shown that day. Restarting the wallpaper app or the screen saver starts the day's matches over. TV app 0.3.0 does the same.

### Internal

- New `DuplicatePhotos` (Core) and `js/lib/duplicates.js` (TV app) with the same rules and the same test cases; `RotationPlanner.SkipDuplicates`, and `RotationPlanner.RefreshOnThisDay` renamed `RefreshPhotoDates` since it now finds copies again too. `PhotoDateIndex.EntryOf` gives a photo's saved size and date. The TV app now asks OneDrive for each photo's size.

## [0.6.2] - 2026-12-10

### Fixed

- **The date and place no longer hide under the taskbar after a display scale change.** At a larger scale such as 150% the taskbar gets taller, but the wallpaper app kept placing the caption for the old, shorter taskbar, so the text ended up underneath it. The app now asks Windows for each monitor's work area and the taskbar's position in physical pixels every time it draws, keeps the caption clear of the taskbar even when Windows reports a stale work area or the taskbar auto-hides, and checks every 30 seconds whether the scale or the taskbar changed so it can redraw the current photos.

### Internal

- New `CaptionArea` (Core) works out the caption's free area from the monitor, the work area and the taskbar, with tests; `ScreenAreas` (Windows) reads those rectangles from Win32 instead of WinForms' cached `Screen` values.
- Added a built copy of the TV app packaged for Tizen (Samsung TVs) under `tv/tizen/build/app`, and the VS Code workspace setting for the Tizen extension.

## [0.6.1] - 2026-12-10

### Internal

- The **Changelog and version** check (`.github/workflows/pr-checks.yml`) now runs only on open pull requests. Editing the description of a pull request that was already merged used to rerun it against a base branch that already had that pull request's version and changelog, so it failed for no reason.

## [0.6.0] - 2026-12-10

### Added

- **On this day.** Photos taken around today's date, in any year (this one included), now make up most of what the wallpaper, the screen saver and the TV app show. By default a photo matches when its month and day fall from 3 days before today's date to 7 days after (on December 10: December 7 to 17), and 80% of the photos shown are picked from the matches; the other 20% come from the rest of your photos. With no matches, nothing changes. The range follows the date by itself, across New Year too.
  - Set it on the new **On this day** page of the settings window (`PhotoWallpaperSettings.exe onthisday`), or in a new `onThisDay` section of `settings.json`: `enabled` (default `true`), `daysBefore` (default `3`), `daysAfter` (default `7`), each `0`-`60`, and `percent` (default `80`). It's on for existing settings files too; turn it off there or with `"enabled": false`.
  - It uses the date the camera recorded: the EXIF date for photos on your PC and the date OneDrive reports for OneDrive photos. Photos without one never match.
  - The wallpaper app reads each local photo's date once after a scan and keeps the dates in `%LocalAppData%\PhotoWallpaper\photo-dates.json`, so the first scan after updating takes longer for a large library; photos join in as their dates are read. The screen saver uses the same file. Online-only files in a OneDrive-synced folder are skipped rather than downloaded, so they match only once they're on this PC; adding the folder on the OneDrive page includes them without downloads.
  - TV app 0.2.0: the same feature, under **On this day** in its Settings (From, To, Show them).

### Internal

- `RotationPlanner` (and the TV app's `Rotation`) can keep a featured set of photos in a cycle of its own and take a set share of the picks from it. Tests cover the date window (New Year, Feb 29), the share, date changes, multi-monitor batches with few matches, the date cache, and settings merging.

## [0.5.0] - 2026-12-09

### Added

- **Photo Slideshow for webOS TVs** (`tv/webos`): a TV app for LG TVs and TVs "powered by webOS Hub" (for example Sansui) that shows a full-screen slideshow of OneDrive photos.
  - **Sign in on your phone:** the TV shows a code to enter at microsoft.com/devicelogin. Access is read-only.
  - **OneDrive folders** are chosen with a folder browser, using the remote; subfolders are included.
  - **Only what's shown is downloaded:** each photo is fetched just before it's shown, sized for the screen by OneDrive (which also converts HEIC), plus the next one so it can fade in without a wait.
  - **Same captions as the Windows apps:** the date taken (bottom left) and the place (bottom right), with the place looked up offline on the TV.
  - **Settings on the TV:** speed (5 seconds to 10 minutes), whole photo or fill, shuffle or in order, date and place on or off.
  - **Remote:** ← → for previous and next, OK to pause, ↑ for the file name, BACK for Settings.
  - It's an app you start from the Apps list, not the TV's own screen saver; webOS doesn't allow replacing that. While running, it asks the TV not to start its screen saver.
  - Installed through the TV's Developer Mode app; see `tv/webos/README.md`. It's built and installed with LG's current **webOS CLI** (`@webos-tools/cli`), which needs Node.js 20 or later. If you have LG's deprecated webOS TV CLI or webOS OSE CLI (`@webosose/ares-cli`), remove it first; the README says how.

### Internal

- New `tv-webos` workflow: runs the TV app's tests (`npm test`) and packages the `.ipk` with LG's command-line tools when `tv/webos` or the shared place list changes.
- `AGENTS.md` describes the TV app's rules (plain JavaScript, logic in `js/lib`, shared place list, download only what's shown).

## [0.4.0] - 2026-12-09

### Added

- **Photos from OneDrive.** The wallpaper and the screen saver can now use OneDrive folders as well as the folders on your PC, mixed into the same rotation. Set it up on the new **OneDrive** page of the settings window (`PhotoWallpaperSettings.exe onedrive`):
  - **Sign in** with a Microsoft account in your browser, once. The sign-in is saved in a token cache encrypted for your Windows user, and the wallpaper app and the screen saver use it without asking again.
  - **Choose OneDrive folders** with a folder picker, or type a path. Subfolders are included.
  - **Only the photo list is read** when folders are scanned. Each photo is downloaded just before it's shown and kept in a cache. When the cache is full, the least recently shown photos are removed (`oneDrive.cacheSizeMB`, default 1024 MB, with a **Clear** button).
  - **Read-only access** (`Files.Read`): nothing in OneDrive is changed.
  - **Offline or signed out:** cached OneDrive photos keep showing, and the tray app says once if you need to sign in again.
  - **Show current photo** opens a OneDrive photo in OneDrive in your browser.
  - **Local and OneDrive take turns.** When both have photos, the wallpaper and the screen saver show one from your PC, then one from OneDrive, 1:1, so a large OneDrive library doesn't crowd out the photos on your PC (or the other way round). Each source keeps its own cycle, shuffled or in order. Turn it off on the **OneDrive** page (`oneDrive.alternateWithLocal`) to mix all photos into one cycle.
- **New settings:** `oneDrive.clientId` (none by default), `oneDrive.tenant` (`common`), `oneDrive.folders` (empty), `oneDrive.alternateWithLocal` (`true`) and `oneDrive.cacheSizeMB` (1024). OneDrive needs a free, one-time app registration with Microsoft; its client ID goes in `oneDrive.clientId`. The README's OneDrive section has the steps.

### Changed

- HEIC photos are always drawn into a JPG for the wallpaper, even with the date and place turned off, because Windows can't show HEIC as wallpaper. This matters for HEIC photos from OneDrive, which aren't converted ahead of time.

### Internal

- New dependencies: Microsoft.Identity.Client and Microsoft.Identity.Client.Extensions.Msal (MSAL, MIT), for the OneDrive sign-in and its encrypted token cache.
- New `PhotoWallpaper.Core.OneDrive` namespace: `OneDriveClient` (Microsoft Graph listing and downloads, paging, retry on throttling), `OneDrivePhotoCache`, `OneDriveIndex` (the saved photo list), `OneDriveAuth` and `OneDriveService`. Tests use a fake Graph handler.
- `AGENTS.md` has a new OneDrive section, and `THIRD-PARTY-NOTICES.md` lists MSAL.
- The tests can see Core's internals again (`InternalsVisibleTo`).
- All projects now target .NET 10 (from .NET 8), and CI builds with the .NET 10 SDK. Running the apps from a release build needs the .NET 10 Desktop Runtime.
- `RotationPlanner` keeps one cycle per photo source and takes turns between them; new tests cover the alternation.
- README: the OneDrive setup steps link to the settings window section and say how to open its OneDrive page.

## [0.3.1] - 2026-12-07

### Fixed

- **The screen saver now starts while a Miracast session is open.** Windows keeps the display on during a Miracast session (`MiracastPowerManager.exe` holds a "display required" request), so it never starts the screen saver. The wallpaper app now starts it instead: once the computer has been idle for the wait time in Windows' Screen Saver Settings, plus 5 seconds so Windows gets the first chance. It uses the screen saver chosen there, starts it once per idle stretch, and doesn't start it over a full-screen app, game or presentation, or while the computer is locked. If "On resume, display logon screen" is on, the computer locks when the screen saver closes, as it would if Windows had started it. This only works while the wallpaper app is running.

### Internal

- `ScreenSaverFallback` (Core) decides when to start the screen saver; `IdleScreenSaverStarter` (Windows) checks every 5 seconds and starts it. New tests in `ScreenSaverFallbackTests`.

## [0.3.0] - 2026-12-02

### Added

- **Date and place on photos**, for both the wallpaper and the screen saver (on by default; `showDate`, `showLocation`, `screenSaver.showDate`, `screenSaver.showLocation`, and **Text on photos** in the settings window):
  - Bottom left: the date the photo was taken, as "Month day, year" (e.g. "July 4, 2023"), from EXIF, or from the file's date if the photo has none.
  - Bottom right: where it was taken, from the photo's GPS: "City, State" in the USA, "City, Region, Country" elsewhere. It's looked up offline in a built-in list of about 144,000 GeoNames places, and bigger cities count for more so a photo in Manhattan isn't named after a town across the river. Photo locations are never sent anywhere.
  - The wallpaper app draws each monitor's picture at that monitor's exact resolution, with the caption, and hands that image to Windows, so the text is never cropped and is the same size on every monitor. With Span, the date goes on the leftmost monitor and the place on the rightmost.
  - On the wallpaper, the date and place sit above the Windows taskbar, inside the area it leaves free, wherever it is docked (with an auto-hiding taskbar they stay at the screen's edge). When the taskbar is moved, resized or set to auto-hide, or a monitor is added, removed or resized, the wallpaper is redrawn with the same photos so the text follows.
- `THIRD-PARTY-NOTICES.md`, crediting GeoNames (CC BY 4.0) and the libraries used.

### Changed

- The screen saver's file-name caption now sits above the date instead of in the corner by itself.
- **HEIC to JPG conversion is now on by default, saving to the Temp folder** (`convertHeicToJpg` and `heicConvertToTempFolder` both default to `true`), so iPhone photos show up as wallpaper without any setup and without writing to your photo folders. This applies to new installs and to settings files that don't mention these options. A settings file that already has them keeps its values.

### Internal

- New dependency: [MetadataExtractor](https://github.com/drewnoakes/metadata-extractor-dotnet) (Apache 2.0) reads the date taken and GPS position from photos.
- The photo renderer moved from the screen saver into the shared `PhotoWallpaper.Windows` library, so the wallpaper app can use it too.
- The wallpaper app tracks the captioned images it hands to Windows, so the "Windows took over the desktop" check doesn't mistake them for another app's pictures.
- `tools/geodata/build_places.py` rebuilds the built-in place list (`src/PhotoWallpaper.Core/Geo/places.tsv.gz`) from GeoNames data.
- `AGENTS.md` now requires every pull request to update this changelog (including internal-only changes like these) and to increase the version.
- A new **Changelog and version** check on pull requests (`.github/workflows/pr-checks.yml`, running `tools/ci/check_pull_request.py`) enforces that rule. It fails if the version isn't higher than the target branch's, the changelog is unchanged, the new version has no dated section with entries, entries are left under Unreleased, the compare links weren't updated, or the version isn't named in the pull request's title or description. The check has its own tests in `tools/ci`. `.gitignore` now also ignores Python's `__pycache__` folders.
- New tests cover the place lookup, caption formatting, reading EXIF dates and GPS, the "Windows took over" check with captions, and the new HEIC defaults.

## [0.2.0] - 2026-12-01

### Added

- **Windows theme integration**, on a new **Windows theme** settings page (`PhotoWallpaperSettings.exe theme`):
  - The settings window and tray menu follow Windows' light/dark app mode and accent color, including a dark title bar, and update live when either changes. The appearance can also be pinned to Light or Dark (`windowsTheme.appearance`).
  - Optional **accent color from the photo** (`windowsTheme.accentFromPhoto`, off by default) sets the Windows accent color from the photo on the main monitor after each wallpaper change.
  - The wallpaper app **pauses when a Windows theme, Windows' slideshow or another app changes the background** (`windowsTheme.pauseWhenWindowsChangesWallpaper`, on by default) instead of overwriting it, and says why in the tray. Resume or Next wallpaper takes the desktop back.
  - **Save as Windows theme** writes a `.theme` file (current photo or a Windows slideshow, Photo Screen Saver, current colors) to the Themes folder so it appears in Settings > Personalization > Themes, and can apply it.
- **Save converted HEIC photos in a Temp folder** (`heicConvertToTempFolder`, off by default). Converted JPGs go to `%TEMP%\PhotoWallpaper\ConvertedHeic` instead of the photo folders. A JPG already there for the current version of the HEIC is reused rather than converted again, and the wallpaper and the screen saver show the photos from there.

### Changed

- The settings window lists its pages down the left side, like Windows Settings, instead of using tabs.
- The per-monitor wallpaper code moved from the tray app into the shared `PhotoWallpaper.Windows` library (`DesktopWallpaper`), so the settings window can read the current background.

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

[Unreleased]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.8.0...HEAD
[0.8.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.6.2...v0.7.0
[0.6.2]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.6.1...v0.6.2
[0.6.1]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.3.1...v0.4.0
[0.3.1]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.3.0...v0.3.1
[0.3.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/bcbeatty/GooglePhotosScreenSaver/releases/tag/v0.1.0
