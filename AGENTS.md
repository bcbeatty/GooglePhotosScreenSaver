# AGENTS.md

Guidance for AI coding agents working in this repository. Human-facing documentation is in [README.md](README.md); the change history is in [doc/CHANGELOG.md](doc/CHANGELOG.md).

## What this is

Two Windows apps plus a settings app, all reading one `settings.json`:

- `PhotoWallpaper.exe`: tray app that rotates the desktop wallpaper, one photo per monitor.
- `PhotoScreenSaver.scr`: screen saver with `/s`, `/p <hwnd>` and `/c[:hwnd]` modes.
- `PhotoWallpaperSettings.exe`: standalone settings window (the same window the other two open).

Photos come from a list of local folders, scanned recursively. There is no Google Photos access any more, despite the repository name.

## Layout

| Project | Role | Target |
| --- | --- | --- |
| `src/PhotoWallpaper.Core` | Settings, folder scanning, HEIC conversion, rotation, screen saver arguments. No UI. | `net8.0` |
| `src/PhotoWallpaper.Windows` | Shared WinForms: settings window, folder list editor, startup registration | `net8.0-windows` |
| `src/PhotoWallpaper` | Tray app, `IDesktopWallpaper` per-monitor wallpaper | `net8.0-windows` |
| `src/PhotoWallpaper.Settings` | Standalone settings app | `net8.0-windows` |
| `src/PhotoWallpaper.ScreenSaver` | Screen saver | `net8.0-windows` |
| `tests/PhotoWallpaper.Tests` | xUnit tests for Core | `net8.0` |

Put logic in Core where it can be tested; keep the WinForms projects thin.

## Build and test

```powershell
dotnet build PhotoWallpaper.sln -c Release
dotnet test PhotoWallpaper.sln -c Release
```

CI (`.github/workflows/build.yml`) runs the same on `windows-latest` with the .NET 8 SDK, then publishes all three apps. Keep the build at zero warnings, including the xUnit analyzers (use `async` tests instead of `Task.Wait()` / `.Result`).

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

## Other conventions

- Nullable reference types and implicit usings are on everywhere.
- HEIC conversion never overwrites an existing JPG and never touches the original HEIC. Preserve that.
- The screen saver must exit on any key, click, or mouse movement beyond a small threshold, and must not write to the photo folders.
- Build output (`publish/`, `publish-scr/`, `bin/`, `obj/`) is ignored; don't commit it.
- Add an entry under **Unreleased** in `doc/CHANGELOG.md` for any user-visible change while you work. When you create a pull request, those entries move into the new version's section (see Versioning).

## Versioning

The version for every project is set once, in `Directory.Build.props`. Releases are tagged `vX.Y.Z`.

**Every pull request increases the version.** When you create a pull request, include these in a commit on its branch:

1. **Bump `<Version>` in `Directory.Build.props`**, following [Semantic Versioning](https://semver.org/). While the version is `0.x`:
   - **Minor** (`0.2.0` → `0.3.0`): new features, changed behaviour or defaults, new settings, or anything that changes `settings.json`.
   - **Patch** (`0.2.0` → `0.2.1`): bug fixes, documentation, tests, build or internal changes only.
   - From `1.0.0` on, a change that breaks existing settings files or removes a feature is a **major** bump.
2. **Move the Unreleased entries in `doc/CHANGELOG.md`** into a new `## [X.Y.Z] - YYYY-MM-DD` section, using today's date, and leave an empty `## [Unreleased]` heading above it. A pull request with no user-visible change still gets a section, with a one-line entry such as "Internal changes only."
3. **Update the compare links** at the bottom of the changelog: `[Unreleased]` compares `vX.Y.Z...HEAD`, and a new `[X.Y.Z]` link compares the previous tag with `vX.Y.Z`.
4. **Name the version** in the pull request title or description, e.g. "(v0.3.0)".

If `main`'s version changes before your pull request merges (another one merged first), bump again from `main`'s new version and rename your changelog section to match. Tagging `vX.Y.Z` happens after the merge, on `main`.
