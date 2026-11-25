# GooglePhotosScreenSaver

**Google Photos Wallpaper** is a Windows tray app written in C#. It connects to Google Photos, lists your collections and changes the Windows desktop background on an interval you choose.

## Features

- Signs in with your Google account (OAuth, browser-based; the refresh token is stored locally).
- Lists collections from Google Photos and lets you tick which ones to use.
- Configurable change interval: seconds, minutes, hours or days (10 seconds to 7 days).
- Shuffle mode (each photo once per cycle, never the same photo twice in a row) or in-order mode.
- Picture position: Fill, Fit, Stretch, Tile, Center or Span.
- Tray menu: **Next wallpaper**, **Pause/Resume**, **Sync now**, **Settings**, **Exit**.
- Photos are cached locally, so rotation keeps working offline.
- Optional **Start with Windows**, plus automatic album re-sync every N hours.

## About Google Photos "collections" (important)

On **31 March 2025** Google changed the Photos Library API. Apps can no longer read a user's whole library or list albums they didn't create. ([Google's announcement](https://developers.google.com/photos/support/updates))

This app supports both ways Google still allows:

| Collection type | Where it comes from | Kept in sync? |
|---|---|---|
| **Album** | Albums created by this app's OAuth client (Photos Library API, `photoslibrary.readonly.appcreateddata`) | Yes. Re-synced on start, every N hours, and from **Sync now** |
| **Picked** | Photos you choose in the **Google Photos Picker** (Picker API, `photospicker.mediaitems.readonly`). The picker lets you browse all of your own albums. | No. A picked collection is a snapshot: pick again to add photos |

For most people, **Pick photos from Google Photos...** is how you'll use your own albums. Open an album in the picker, select all, press Done, and that set becomes a named collection.

## Setup

### 1. Create a Google OAuth client (one time)

1. Go to <https://console.cloud.google.com/> and create or choose a project.
2. **APIs & Services → Library**: enable **Photos Library API** and **Photos Picker API**.
3. **APIs & Services → OAuth consent screen**: configure it as *External*, and add your Google account as a **test user** while the app is in testing.
4. **APIs & Services → Credentials → Create credentials → OAuth client ID**, application type **Desktop app**.
5. Download the JSON file. Either:
   - save it as `%AppData%\GooglePhotosWallpaper\client_secret.json`, **or**
   - put `client_secret.json` next to the `.exe`, **or**
   - choose it with **Browse...** in Settings.

Keep this file private and don't commit it.

### 2. Build and run

Requires Windows 10/11 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet build -c Release
dotnet run --project src/GooglePhotosWallpaper
# or produce a folder you can copy anywhere:
dotnet publish src/GooglePhotosWallpaper -c Release -r win-x64 --self-contained false -o publish
```

### 3. Use it

1. The app starts in the notification area and opens **Settings** the first time.
2. Click **Sign in** and approve access in the browser.
3. Click **Pick photos from Google Photos...**, give the collection a name, and choose photos in the browser tab that opens. Or tick any app-created **Album**.
4. Set **Change every**, picture position and the other options, then click **Save**.

Double-click the tray icon to reopen Settings at any time.

## Where data is stored

| What | Location |
|---|---|
| Settings, collection index | `%AppData%\GooglePhotosWallpaper\settings.json`, `collections.json` |
| OAuth token | `%AppData%\GooglePhotosWallpaper\tokens\` |
| Downloaded photos | `%LocalAppData%\GooglePhotosWallpaper\collections\` |

**Sign out** revokes the token and deletes it. **Remove** deletes a collection's downloaded photos; nothing in Google Photos is ever changed.

## Project layout

```
src/GooglePhotosWallpaper.Core   Cross-platform logic: OAuth, Library + Picker API clients, cache, rotation
src/GooglePhotosWallpaper        WinForms tray app: settings UI, timers, wallpaper (SystemParametersInfo)
tests/GooglePhotosWallpaper.Tests  xUnit tests for the core (run on any OS: dotnet test)
```
