# AGENTS.md

Guidance for AI coding agents working in this repository. Human-facing documentation is in [README.md](README.md); the change history is in [doc/CHANGELOG.md](doc/CHANGELOG.md).

## What this is

Two Windows apps plus a settings app, all reading one `settings.json`:

- `PhotoWallpaper.exe`: tray app that rotates the desktop wallpaper, one photo per monitor.
- `PhotoScreenSaver.scr`: screen saver with `/s`, `/p <hwnd>` and `/c[:hwnd]` modes.
- `PhotoWallpaperSettings.exe`: standalone settings window (the same window the other two open).

Photos come from a list of local folders, scanned recursively, and optionally from OneDrive folders (Microsoft Graph). There is no Google Photos access any more, despite the repository name.

## Layout

| Project | Role | Target |
| --- | --- | --- |
| `src/PhotoWallpaper.Core` | Settings, folder scanning, HEIC conversion, rotation, screen saver arguments, OneDrive (Graph client, sign-in, download cache). No UI. | `net10.0` |
| `src/PhotoWallpaper.Windows` | Shared WinForms: settings window, folder list editor, startup registration | `net10.0-windows` |
| `src/PhotoWallpaper` | Tray app, `IDesktopWallpaper` per-monitor wallpaper | `net10.0-windows` |
| `src/PhotoWallpaper.Settings` | Standalone settings app | `net10.0-windows` |
| `src/PhotoWallpaper.ScreenSaver` | Screen saver | `net10.0-windows` |
| `tests/PhotoWallpaper.Tests` | xUnit tests for Core | `net10.0` |
| `tv/webos` | Photo Slideshow, a webOS TV app (LG and webOS Hub TVs): OneDrive slideshow with captions. Plain JavaScript; see below. | webOS 23+ (Chromium-based) |

Put logic in Core where it can be tested; keep the WinForms projects thin.

## Build and test

```powershell
dotnet build PhotoWallpaper.sln -c Release
dotnet test PhotoWallpaper.sln -c Release
```

CI (`.github/workflows/build.yml`) runs the same on `windows-latest` with the .NET 10 SDK, then publishes all three apps. On pull requests, `.github/workflows/pr-checks.yml` also runs the **Changelog and version** check (see Pull requests). Keep the build at zero warnings, including the xUnit analyzers (use `async` tests instead of `Task.Wait()` / `.Result`).

## Rules for the settings file

`%AppData%\PhotoWallpaper\settings.json` is shared by three processes that can run at the same time. These rules keep them from losing each other's changes:

- **Go through `SettingsStore`.** Never read or write `settings.json` directly. `Load`, `Save` and `Update` all hold a named mutex (`Global\PhotoWallpaper.Settings.<sha256 of path>`, falling back to `Local\` if the global namespace is denied).
- **Write with `Update`, not `Save`.** `Update` re-reads the file, applies your change and saves under one lock, so a field another app changed meanwhile is kept. The settings window goes further and writes only the fields the user edited (`SettingsEditing.ApplyChanges`).
- **Don't call `Load`/`Save`/`Update` from inside an `Update` callback.** Use the value passed in.
- `JsonFileStore.Save` writes to a uniquely named temp file and then replaces the target, so a reader never sees a half-written file. Keep it that way.
- `Load` falls back to defaults on a corrupt file and to an unlocked read if the lock times out (10 s). Writes throw `TimeoutException` instead.
- New settings need a sensible default in `AppSettings`, because older files won't have them. Document new fields in the README's Configuration table.

## Theming

- Colors come from `ThemePalette` (Core) via `WindowsColors.PaletteFor(mode)`; paint with `ThemeApplier.Apply`. Don't hard-code `SystemColors` or named colors in UI code: tag secondary labels `ThemeRole.Muted` and the default button `ThemeRole.Primary`.
- Palette text, link and warning colors must keep a WCAG contrast of at least 4.5 on both backgrounds; `ThemingTests` checks this.
- Subscribe to Windows changes through `ThemeWatcher` and dispose it (SystemEvents keeps subscribers alive).
- Setting the accent color and reading slideshow state rely on undocumented registry values and `IDesktopWallpaper::GetStatus`. Keep them best-effort: catch, log with `Debug.WriteLine`, never crash the tray app.
- Anything that can change the wallpaper must respect the "paused because Windows took over" state in `TrayApplicationContext`.

## OneDrive

- The rotation holds strings: a local file path, or a OneDrive key (`onedrive://{driveId}/{itemId}/{name}`, see `OneDrivePhotoKey`). Turn any entry into a file with `OneDriveService.GetLocalFileAsync` just before showing it, and check availability with `OneDriveService.IsAvailable`, not `File.Exists`.
- **Download only what's about to be shown.** Scans list metadata only. Never download a whole folder or prefetch the rotation. Downloads go through `OneDrivePhotoCache`, which keeps to `oneDrive.cacheSizeMB`.
- **Read-only.** Request only the `Files.Read` scope, and never write to OneDrive.
- **Only the settings window signs in interactively.** The tray app and the screen saver use `GetAccessTokenAsync` (silent) and must cope with `OneDriveSignInRequiredException` by falling back to local or cached photos, never by opening a browser.
- When OneDrive can't be reached, keep using the saved list (`index.json`) so cached photos keep showing.
- The Graph client is tested with a fake HTTP handler (`FakeGraph` in the tests); keep new Graph calls testable the same way.

## webOS TV app (`tv/webos`)

- **Plain JavaScript, no build step or modules.** webOS loads apps from local files, where ES modules can't be loaded. Each file in `js/lib/` registers itself on `window.PhotoTv` (and exports itself under Node), and `index.html` loads them with `<script>` tags in dependency order.
- **Logic goes in `js/lib/`**, free of DOM and TV APIs, so `npm test` (Node's test runner, with fake `fetch`) can cover it. `js/app.js` is the UI only.
- **Download only what's shown:** the photo on screen and the next one, at screen size via OneDrive thumbnails (which also turn HEIC into JPEG). Never fetch the rotation ahead.
- **Sign-in is the device code flow** with the read-only `Files.Read` (+ `offline_access`) scope. The app registration needs "Allow public client flows".
- **The place list is shared:** `scripts/build.js` copies `src/PhotoWallpaper.Core/Geo/places.tsv.gz` into the package. Don't commit a second copy. Caption rules (date format, "City, State" vs "City, Region, Country", population reach) must match the Windows apps; the tests check the same landmarks.
- Calls to the TV's own services (`js/lib/tvpower.js`, the screen saver hold) are best effort and must never break the app outside webOS.
- **Its version is its own:** set it in both `appinfo.json` and `package.json` (and the `install-tv` script's file name). Bump it when the TV app changes; the pull request rules (changelog, `Directory.Build.props`) still apply as for any change.
- Test it with `npm test`. To see the UI, run `npm run build` and open `build/app/index.html` in Chromium with `--allow-file-access-from-files`.

## Other conventions

- Nullable reference types and implicit usings are on everywhere.
- HEIC conversion never overwrites an existing JPG and never touches the original HEIC. Preserve that.
- The screen saver must exit on any key, click, or mouse movement beyond a small threshold, and must not write to the photo folders.
- Build output (`publish/`, `publish-scr/`, `bin/`, `obj/`) is ignored; don't commit it.
- Add an entry under **Unreleased** in `doc/CHANGELOG.md` for each change as you work. When you create a pull request, those entries move into the new version's section (see Pull requests).
- The version for every project is set once, in `Directory.Build.props`. Releases are tagged `vX.Y.Z`.

## Pull requests

**Every pull request updates the changelog and increases the version.** Do both in a commit on the pull request's branch before you create it. If you add commits to an open pull request, update its changelog section to match before pushing them.

The **Changelog and version** check (`.github/workflows/pr-checks.yml`, running `tools/ci/check_pull_request.py`) fails a pull request that breaks these rules. It reruns when the title or description is edited. It can't tell whether every change has an entry, so step 1.1 is still up to you. Run it before creating the pull request:

```bash
git fetch origin main
python3 tools/ci/check_pull_request.py --base origin/main --title "Your title (vX.Y.Z)"
python3 -m unittest discover -s tools/ci   # after changing the check itself
```

### 1. Update `doc/CHANGELOG.md` (always)

No pull request is exempt, including ones that only touch docs, tests, the build or this file.

1. **Check what the pull request contains**, not just what you remember changing: `git log origin/main..HEAD` and `git diff --stat origin/main...HEAD`. Every change in that list needs an entry.
2. **Write the entries** in a new `## [X.Y.Z] - YYYY-MM-DD` section (the new version from step 2 below, today's date), under the [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) headings that apply:
   - `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed`, `### Security` for anything a user of the apps can notice;
   - `### Internal` for changes users can't see: tests, build and CI, tooling, dependencies, refactoring, and contributor docs such as this file.
3. **Write for the reader of the changelog:** say what changed and why it matters, in plain language. Name new or changed settings by their `settings.json` key and say what their default is. Mention anything a user must do, such as a setting an existing settings file keeps.
4. **Move any entries already under `## [Unreleased]`** into the new section, and leave an empty `## [Unreleased]` heading above it.
5. **Update the compare links** at the bottom: `[Unreleased]` compares `vX.Y.Z...HEAD`, and a new `[X.Y.Z]` link compares the previous tag with `vX.Y.Z`.

### 2. Increase the version in `Directory.Build.props`

Bump `<Version>` following [Semantic Versioning](https://semver.org/). While the version is `0.x`:

- **Minor** (`0.2.0` → `0.3.0`): new features, changed behaviour or defaults, new settings, or anything that changes `settings.json`.
- **Patch** (`0.2.0` → `0.2.1`): bug fixes, documentation, tests, build or internal changes only.
- From `1.0.0` on, a change that breaks existing settings files or removes a feature is a **major** bump.

Name the version in the pull request title or description, e.g. "(v0.3.0)".

If `main`'s version changes before your pull request merges (another one merged first), bump again from `main`'s new version and rename your changelog section to match. Tagging `vX.Y.Z` happens after the merge, on `main`.
