# Photos ScreenSaver

Two Windows apps, written in C#, that show photos from the same list of local folders, and optionally from **OneDrive**:

- **Photo Wallpaper**: a tray app that changes the desktop background on an interval you choose.
- **Photo Screen Saver**: a Windows screen saver (`PhotoScreenSaver.scr`) with its own speed setting.

Both are **multi-monitor aware: each monitor shows a different photo.** Both can show **when and where each photo was taken**: the date at the bottom left and the place at the bottom right. One settings window (**Photo Wallpaper Settings**) edits the configuration for both.

There's also a **TV app**: [Photo Slideshow for webOS TVs](tv/webos/README.md) (LG, and TVs "powered by webOS Hub" such as Sansui). It shows a slideshow of your OneDrive photos with the same date and place captions, and downloads each photo only as it's shown.

## Date and place on photos

Both the wallpaper and the screen saver can write two lines on each photo:

| Bottom left | Bottom right |
|---|---|
| The date the photo was taken, e.g. **July 4, 2023** | Where it was taken: **Seattle, Washington** in the USA, or **Paris, Ile-de-France, France** elsewhere |

- **The date** comes from the photo's EXIF "date taken". If the photo has none (scans, screenshots, some edited files), the file's own date is used instead: the earlier of created and modified, because copying a file resets "created".
- **The place** comes from the photo's GPS position. It's looked up **offline** against a built-in list of about 144,000 towns and cities (GeoNames, every place with 1,000+ people), so your photos' locations are never sent anywhere. Photos without GPS simply show no place. Bigger cities count for more, so a photo taken in Manhattan says "Manhattan, New York" rather than naming a closer small town across the river.
- **Limitations:** the lookup finds the nearest town, so a photo in a national park shows the nearest town to it, and the lookup ignores borders, so a photo right on a border can show the town on the other side. Place names are in plain English letters, e.g. "Zurich" rather than "Zürich".
- **Turning it off:** use **Text on photos** on the Wallpaper and Screen saver pages of the settings window (`showDate`, `showLocation`). It's on by default.
- **Appearance:** white text with a dark outline, sized to the screen (about 1/40 of its height), so it's readable on any photo and the same size on 1080p and 4K.

**How the wallpaper does it:** Windows can only show an image file, so with text turned on, the app draws each monitor's picture itself, at that monitor's exact resolution, with the picture position applied. It saves the result to `%LocalAppData%\PhotoWallpaper\cache\wallpaper\` and gives that to Windows. This means the text is never cropped by Fill and is the same size on every monitor. With **Span**, one picture covers all monitors: the date goes on the leftmost and the place on the rightmost. Your original photos are never changed.

## OneDrive

Both apps can show photos from **OneDrive folders** as well as the folders on your PC, mixed into the same rotation.

- **Local and OneDrive take turns.** When both have photos, the wallpaper and the screen saver alternate 1:1: one photo from your PC, then one from OneDrive, however many photos each has. Each source keeps its own cycle, shuffled or in order. To mix all photos into one cycle instead, clear **Alternate 1:1 with photos from the folders on your PC** on the **OneDrive** page of the settings window (`oneDrive.alternateWithLocal`).

- **Only the list is read when scanning.** Each scan reads the names, sizes and dates of the photos in your OneDrive folders (subfolders included), but never their contents.
- **Each photo is downloaded only when it's about to be shown**, then kept in a cache (`%LocalAppData%\PhotoWallpaper\cache\onedrive\photos`). When the cache reaches its size limit (1 GB by default, `oneDrive.cacheSizeMB`), the photos shown least recently are removed. They're downloaded again if they come up later.
- **Read-only.** The app asks only for permission to read your files (`Files.Read`), and nothing in OneDrive is ever changed.
- **Sign in once**, on the **OneDrive** page of the settings window. Sign-in happens in your browser. Afterwards the wallpaper app and the screen saver use the saved sign-in without asking again. It's stored in a token cache that Windows encrypts for your user account.
- **Offline or signed out?** The last list of OneDrive photos is kept, so photos already in the cache keep showing. Photos that would need a download are skipped until OneDrive is reachable again. If the sign-in expires, the tray app tells you once.
- **Date, place and HEIC.** The date and place captions work the same as for local photos, read from the downloaded file. HEIC photos from OneDrive are shown too: the wallpaper app draws them into a JPG, and the screen saver decodes them directly.
- **Opening a photo.** **Show current photo** in the tray menu opens a OneDrive photo in OneDrive in your browser.

### One-time setup: register the app with Microsoft

Microsoft only lets an app sign in to OneDrive once it's registered. You register this app once, for free, and paste its ID into the settings window. You need a Microsoft account; if you've never used the Entra admin center, signing in to it with your account sets things up.

1. Go to the [Microsoft Entra admin center](https://entra.microsoft.com) and open **Applications → App registrations → New registration**. You can also use **App registrations** in the [Azure portal](https://portal.azure.com).
2. **Name:** anything, e.g. `Photo Wallpaper`.
3. **Supported account types:** **Accounts in any organizational directory and personal Microsoft accounts**. (If you choose *Personal Microsoft accounts only*, also set `"tenant": "consumers"` in the `oneDrive` section of `settings.json`.)
4. **Redirect URI:** choose the platform **Public client/native (mobile & desktop)**, and enter `http://localhost`.
5. Click **Register**, then copy the **Application (client) ID** from the overview page.
6. Open the **OneDrive** page of the [settings window](#settings-window): right-click the tray icon and choose **Settings**, or run `PhotoWallpaperSettings.exe onedrive`. Paste it into **Client ID** and click **Sign in...**. Approve the permission to read your files in the browser.
7. Click **Add folder...** to pick OneDrive folders (or type a path such as `/Pictures/Camera Roll` and click **Add path**), then **Apply**.

The app has no client secret and needs no other API permissions. Microsoft shows the read-files permission when you first sign in.

## Wallpaper features

- Uses a configured list of folders. Every photo in each folder **and all of its subfolders** is included.
- Configurable change interval: seconds, minutes, hours or days (10 seconds to 7 days).
- Shuffle mode (each photo once per cycle, never the same photo twice in a row) or in-order mode.
- **No copies:** the same photo kept in two places (two folders, this PC and OneDrive, or `IMG_0001 (1).jpg` next to `IMG_0001.jpg`) is shown once (see [Copies of a photo](#copies-of-a-photo)).
- Picture position: Fill, Fit, Stretch, Tile, Center or Span.
- A different photo on each monitor. With **Span**, one photo stretches across all monitors instead.
- Rescans the folders every N minutes, so photos you add or delete are picked up automatically.
- Tray menu: **Next wallpaper**, **Pause/Resume**, **Rescan folders**, **Show current photo(s) in folder** (one entry per monitor), **Settings**, **About**, **Exit**.
- Optional **Start with Windows**.
- Optional **HEIC to JPG conversion** for iPhone photos (see below).
- **On this day** (see below): photos taken around today's date, in any year, are shown first, each once a day.

Supported image types: `.jpg`, `.jpeg`, `.jfif`, `.jpe`, `.png`, `.bmp`, `.dib`, `.tif`, `.tiff`. Hidden and system files and folders are skipped, as are folders you don't have permission to read.

## Screen saver features

- Uses the **same folders** as the wallpaper. Edit them in either app's settings; the other app picks up the change.
- Its **own speed**: 2 to 3600 seconds per photo (default 10), separate from the wallpaper's interval.
- Opens one full-screen window per monitor, and each monitor shows a **different photo** at the same time.
- **Fit** (whole photo, black bars) or **Fill** (fills the screen, crops the edges).
- Shuffle or in order. Shows the date taken and the place on each photo, and optionally the file name.
- Follows the EXIF rotation from cameras and phones.
- HEIC photos with no JPG are shown directly. They're decoded in memory, and nothing is written to your folders.
- Works in the small preview in Windows' Screen Saver Settings, and its **Settings...** button opens the screen saver's options.
- Closes on any key press, click, or mouse movement of more than a few pixels.

## On this day

Photos taken around today's date in earlier years (and this one) are shown first, in the wallpaper, the screen saver and the TV app, and each of them **once a day**. By default a photo matches when its month and day fall from **3 days before** today's date to **7 days after**: on December 10, photos from December 7 to December 17 of any year. **80%** of the photos shown are picked from the matches and the rest from all the other photos until every match has been shown once that day; after that, all the photos shown come from the rest of your library, and the matches come back the next day. With no matches, nothing changes. Restarting the app or the screen saver starts the day's matches over.

- The date is the one the camera recorded: the EXIF date for photos on your PC, and the date OneDrive reports for OneDrive photos. Photos without one (scans, screenshots, some downloads) never match; the file's own date isn't used, because it usually says when the file was copied.
- The wallpaper app reads each local photo's date once, after a scan, and keeps the dates in `%LocalAppData%\PhotoWallpaper\photo-dates.json`. The first time, that can take a few minutes for a large library, and photos join in as their dates are read. After that only new or changed photos are read. The screen saver uses the same file and reads any photos it doesn't list in the background.
- **Online-only files are skipped.** In a folder synced by OneDrive (or another cloud service) with Files On-Demand, a photo that's only in the cloud would be downloaded just to read its date, so it isn't read and can't match until it's on this PC (for example after it has been shown, or with **Always keep on this device**). To include those photos, add the folder on the **OneDrive** page instead: OneDrive reports their dates without downloading anything.
- The window moves with the date by itself, including across New Year. A photo from February 29 counts as February 28 in other years.
- Turn it off, or change the range and the share, on the **On this day** page of the settings window (`onThisDay` in `settings.json`), or under **On this day** in the TV app's Settings.

## Copies of a photo

A photo kept in more than one place is shown only once: in two of your folders, on this PC and in OneDrive, or as `IMG_0001 (1).jpg` or `IMG_0001 - Copy.jpg` next to `IMG_0001.jpg`. Two photos count as the same when their names match (ignoring the extension and a copy marker such as ` (1)` or ` - Copy`) and either their dates taken are equal to the second, or a date is missing and they're the same format and size. A name alone is never enough, because cameras reuse numbers after `IMG_9999`. A JPG converted from a HEIC keeps its date taken, so it matches its HEIC original.

The copy that's shown is one on this PC before one in OneDrive (nothing to download), then a JPG or other format before a HEIC. For local photos this uses the size and date read for **On this day**, so copies are found as those dates are read. The TV app does the same for copies in different OneDrive folders.

## Settings window

All settings are edited in one window with eight pages, listed down the left side:

| Page | What you set |
| --- | --- |
| **Photo folders** | The shared folder list (subfolders included). Add, remove, and count the photos. Missing folders are marked *(not found)*. |
| **OneDrive** | Client ID, sign in and out, OneDrive folders (with a folder picker), whether local and OneDrive photos alternate 1:1, and the download cache's size (with **Clear**) |
| **Wallpaper** | Change interval, picture position, rescan interval, shuffle, Start with Windows |
| **HEIC photos** | Convert HEIC to JPG on or off, and the JPG quality |
| **Screen saver** | Seconds per photo, Fit/Fill, shuffle, file-name caption, a **Preview** button, and a link to Windows Screen Saver Settings |
| **On this day** | On or off, how many days before and after today's date count, and what share of the photos come from them (see [On this day](#on-this-day)) |
| **Windows theme** | Light/dark appearance, accent color from the photo, pausing for Windows themes, and **Save as Windows theme** (see below) |
| **About** | Nothing to set: which app opened the window, its version, when it was built, and the commit it was built from |

You can open it in three ways:

- **`PhotoWallpaperSettings.exe`**, the standalone settings app. It works whether or not the wallpaper app is running. You can open a specific page with `PhotoWallpaperSettings.exe screensaver` (or `folders`, `onedrive`, `wallpaper`, `heic`, `onthisday`, `theme`, `about`).
- **Settings...** in the wallpaper app's tray menu, or double-click the tray icon.
- **Settings...** for PhotoScreenSaver in Windows Screen Saver Settings. This opens on the Screen saver page.

How saving works:

- **Apply** saves and keeps the window open. **OK** saves and closes. Closing with unsaved changes asks whether to save them.
- Problems such as a missing folder or an out-of-range interval are shown as you edit, and you're asked to confirm before saving.
- Only the settings you changed are written. If another app changed a different setting in the meantime, that change is kept.
- A running wallpaper app picks up saved changes straight away. **Settings file: ...** at the bottom of the window shows `settings.json` in Explorer.

## Windows themes

The apps fit in with Windows' own personalization settings:

- **Light and dark.** The settings window and the tray menu follow Windows' app mode (Settings > Personalization > Colors), including a dark title bar, and switch as soon as you change it. You can also pin them to Light or Dark.
- **Accent color.** Links, the selected page and the default button use your Windows accent color, and follow it when it changes.
- **Accent color from the photo** (off by default). After each wallpaper change, the main color of the photo on your main monitor becomes the Windows accent color (Start, taskbar, highlights). Black-and-white photos leave the accent alone. Windows has no public API for this, so the app writes the same registry values the Settings app does and tells Windows they changed. Turning the option off keeps the last color.
- **Stepping aside for themes** (on by default). If you apply a Windows theme, turn on Windows' own slideshow, or another app sets the background, the wallpaper app pauses instead of replacing that background at its next change. The tray tooltip says why. **Resume** or **Next wallpaper** takes the desktop back.
- **Save as Windows theme.** Writes a `.theme` file with the current wallpaper photo, Photo Screen Saver, and your current light/dark mode and accent color. It's saved to `%LOCALAPPDATA%\Microsoft\Windows\Themes`, so it's listed under Settings > Personalization > Themes. You can apply it straight away, switch back to it later, or share it. You can also have the theme use a Windows slideshow of your first photo folder instead, for when the wallpaper app isn't running.

## Build and run

Requires Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet build -c Release
dotnet run --project src/PhotoWallpaper
dotnet run --project src/PhotoWallpaper.Settings   # settings window only
# or produce a folder you can copy anywhere:
dotnet publish src/PhotoWallpaper -c Release -r win-x64 --self-contained false -o publish
dotnet publish src/PhotoWallpaper.Settings -c Release -r win-x64 --self-contained false -o publish
```

Publish both into the same folder. The settings app then finds `PhotoWallpaper.exe` next to it and can set it to start with Windows.

### Install the screen saver

```powershell
dotnet publish src/PhotoWallpaper.ScreenSaver -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish-scr
```

This produces a single file, `publish-scr\PhotoScreenSaver.scr`. Copy it somewhere permanent, such as `C:\Program Files\PhotoScreenSaver\`. Then right-click it and choose **Install**, which opens Screen Saver Settings with it selected. You can also open Screen Saver Settings from the wallpaper app's settings window.

To try it without installing, run `PhotoScreenSaver.scr /s` (full screen) or `PhotoScreenSaver.scr /c` (settings).

The app starts in the notification area. On first run it uses your **Pictures** folder. Double-click the tray icon to open Settings, where you can add or remove folders, see how many photos they contain, and set the interval.

## Configuration

Settings are stored in `%AppData%\PhotoWallpaper\settings.json`. You can edit them in the settings window (above) or directly in the file. A running wallpaper app notices when the file is saved.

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
  "rescanMinutes": 60,
  "showDate": true,
  "showLocation": true,
  "convertHeicToJpg": true,
  "heicJpegQuality": 90,
  "heicConvertToTempFolder": true,
  "screenSaver": {
    "intervalSeconds": 10,
    "shuffle": true,
    "fit": "Fit",
    "showDate": true,
    "showLocation": true,
    "showFileName": false
  },
  "windowsTheme": {
    "appearance": "System",
    "accentFromPhoto": false,
    "pauseWhenWindowsChangesWallpaper": true
  },
  "oneDrive": {
    "clientId": "00000000-0000-0000-0000-000000000000",
    "tenant": "common",
    "folders": [ "/Pictures/Camera Roll" ],
    "alternateWithLocal": true,
    "cacheSizeMB": 1024
  },
  "onThisDay": {
    "enabled": true,
    "daysBefore": 3,
    "daysAfter": 7,
    "percent": 80
  }
}
```

| Setting | Meaning |
| --- | --- |
| `folders` | Folders to use, each including all of its subfolders. Environment variables such as `%USERPROFILE%` are expanded. If folders overlap, each photo is still used only once. Missing folders are reported in the tray tooltip and skipped. |
| `intervalValue`, `intervalUnit` | Time between changes. Unit is `Seconds`, `Minutes`, `Hours` or `Days`. |
| `wallpaperStyle` | `Fill`, `Fit`, `Stretch`, `Tile`, `Center` or `Span`. |
| `shuffle` | `true` for random order, `false` for alphabetical by path. |
| `startWithWindows` | Adds the app to your Windows startup list. |
| `rescanMinutes` | How often to rescan the folders for changes. `0` turns it off (use **Rescan folders** instead). |
| `showDate`, `showLocation` | Show the date taken (bottom left) and the place (bottom right) on the wallpaper. |
| `convertHeicToJpg` | Convert HEIC/HEIF photos that have no JPG of the same name, so the wallpaper can use them. On by default. |
| `heicJpegQuality` | JPEG quality for converted photos, `1`-`100`. |
| `heicConvertToTempFolder` | Save converted JPGs in `%TEMP%\PhotoWallpaper\ConvertedHeic` (on by default, so your photo folders aren't touched). `false` saves them next to the HEIC instead. |
| `screenSaver.intervalSeconds` | Screen saver speed: seconds per photo, `2`-`3600`. |
| `screenSaver.shuffle` | Random or in-order for the screen saver. |
| `screenSaver.fit` | `Fit` (whole photo) or `Fill` (crop to fill the screen). |
| `screenSaver.showDate`, `screenSaver.showLocation` | The same, for the screen saver. |
| `screenSaver.showFileName` | Show the file name above the date. |
| `windowsTheme.appearance` | `System` (follow Windows' app mode), `Light` or `Dark`, for the settings window and tray menu. |
| `windowsTheme.accentFromPhoto` | `true` to set the Windows accent color from the photo on the main monitor after each change. |
| `windowsTheme.pauseWhenWindowsChangesWallpaper` | `true` to pause when a Windows theme, Windows' slideshow or another app changes the background. |
| `oneDrive.clientId` | The **Application (client) ID** of your app registration (see [OneDrive](#onedrive)). Not set by default; OneDrive isn't used without it. |
| `oneDrive.tenant` | Which accounts can sign in: `common` (default: personal and work/school), `consumers` (personal only), `organizations`, or a tenant ID. Must match the app registration. |
| `oneDrive.folders` | OneDrive folders to use, e.g. `/Pictures/Camera Roll`, each including its subfolders. Empty by default. |
| `oneDrive.alternateWithLocal` | When there are both local and OneDrive photos, show them in turn, 1:1: one from the local folders, then one from OneDrive, and so on, in the wallpaper and the screen saver. Each source keeps its own cycle (shuffled or in order), so the smaller one repeats sooner. `true` by default; `false` mixes all photos into one cycle, so the source with more photos shows up more often. |
| `oneDrive.cacheSizeMB` | Most disk space downloaded OneDrive photos may use, `100` to `100000` (default `1024`). |
| `onThisDay.enabled` | Show photos taken around today's date (in any year) more often, in the wallpaper and the screen saver. `true` by default. See [On this day](#on-this-day). |
| `onThisDay.daysBefore`, `onThisDay.daysAfter` | The range around today's month and day that counts, `0`-`60` days each way (defaults `3` and `7`). |
| `onThisDay.percent` | Share of the photos shown that come from the matches, `0`-`100` (default `80`), until each match has been shown once that day. |

The top-level settings (other than `folders`) apply to the wallpaper; the `screenSaver` section applies to the screen saver; `onThisDay` applies to both; `windowsTheme` applies to all of the apps. Each app saves only what it changed, plus the shared folder list, so none overwrites another.

Backslashes in JSON paths must be doubled (`\\`).

## HEIC photos

Windows can't use HEIC/HEIF files (the iPhone's default format) as wallpaper, so the app converts them to JPG. This is **on by default** (`convertHeicToJpg`), and by default the JPGs go to a **Temp folder** (`heicConvertToTempFolder`), so your photo folders are never written to. Each scan:

1. Finds every `.heic` / `.heif` file in the folders and their subfolders.
2. Checks whether a `.jpg` or `.jpeg` with the same name exists in the same folder, e.g. `IMG_0001.HEIC` → `IMG_0001.jpg`. If one does, the HEIC is skipped.
3. When the scan finishes, converts each HEIC that has no JPG and adds the new JPGs to the rotation. The JPGs are saved in `%TEMP%\PhotoWallpaper\ConvertedHeic`, or next to the original if you turn off the Temp folder option.

Details:

- The original HEIC is never changed or deleted, and an existing JPG is never overwritten.
- Converted files keep the HEIC's modified date, so photo tools still sort them correctly.
- Conversion uses [Magick.NET](https://github.com/dlemstra/Magick.NET) (ImageMagick with libheif built in), so you don't need Microsoft's "HEIF Image Extensions" installed.
- A file that fails to convert is reported once and isn't retried until it changes.
- **The Temp folder** (`heicConvertToTempFolder`, the default) keeps your photo folders untouched. Each JPG gets its own subfolder in `%TEMP%\PhotoWallpaper\ConvertedHeic` so same-named files from different folders don't clash. Before converting, the app checks that folder and reuses a JPG made from the current version of the HEIC. The wallpaper and the screen saver show the converted JPGs from there. If Windows cleans up the Temp folder, the photos are just converted again.
- **Next to the original** (turn off **Save converted JPGs in a Temp folder**) keeps the JPGs permanently with your photos, where other programs can use them too. This needs write access to the photo folders.
- To turn conversion off completely, untick **Convert HEIC photos to JPG**. The screen saver still shows HEIC photos directly either way.
- While conversion runs, the tray tooltip shows progress (`converting HEIC 12/40`). After the first run only new photos are converted.

## Project layout

```text
src/PhotoWallpaper.Core         Cross-platform logic: settings, folder scanning, HEIC conversion,
                                rotation order (one distinct photo per monitor), screen saver arguments,
                                theme colors, accent picking, .theme files, wallpaper ownership checks,
                                photo date/GPS reading and offline place lookup (Geo/places.tsv.gz)
src/PhotoWallpaper.Windows      Shared WinForms pieces: the settings window, folder list editor, startup registration,
                                per-monitor wallpaper (IDesktopWallpaper), Windows colors and theming,
                                photo renderer and caption drawing
src/PhotoWallpaper.Settings     Standalone settings app (PhotoWallpaperSettings.exe)
src/PhotoWallpaper              Wallpaper tray app: timers, rescans, stepping aside for Windows themes
src/PhotoWallpaper.ScreenSaver  Screen saver: /s, /p and /c modes, one window per monitor
tests/PhotoWallpaper.Tests  xUnit tests for the core (run on any OS: dotnet test)
```

## Credits

Place names come from [GeoNames](https://www.geonames.org/) (CC BY 4.0). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for details. To rebuild the place list, run `tools/geodata/build_places.py` (instructions are at the top of the script).
