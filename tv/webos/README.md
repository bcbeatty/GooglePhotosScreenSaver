# Photo Slideshow for webOS TVs

A full-screen slideshow of your **OneDrive** photos for TVs running **webOS**: LG TVs, and other brands' TVs "powered by webOS Hub" (for example Sansui). It's a companion to the Windows apps in this repository, with the same date and place captions.

- **Date and place:** the date taken at the bottom left (*July 4, 2023*) and the place at the bottom right (*Seattle, Washington*, or *Paris, Ile-de-France, France* outside the USA). The place is looked up on the TV, offline, from the photo's GPS position, using the same built-in list of about 144,000 places as the Windows apps.
- **Downloads only what's shown.** Choosing folders reads only the list of photos (names, dates, GPS). Each photo is fetched just before it's shown, already sized to the screen by OneDrive (which also turns iPhone HEIC photos into JPEG), along with the next photo so it can fade in without a wait.
- **Sign in on your phone.** The TV shows a short code; enter it at microsoft.com/devicelogin. Access is read-only: nothing in OneDrive is changed.
- **Remote control:** see [Using it](#using-it).

**It's an app, not the TV's screen saver.** webOS doesn't let apps replace the TV's own screen saver, so you start the slideshow from the Apps list. While it's running it asks the TV not to start its screen saver.

## One-time setup

### 1. Register the app with Microsoft

Microsoft only lets an app sign in to OneDrive once it's registered. The registration is free and done once. If you already made one for the Windows apps, you can reuse it, as long as you make the change in step 4.

1. Go to the [Microsoft Entra admin center](https://entra.microsoft.com) and open **Applications → App registrations → New registration**.
2. **Name:** anything, e.g. `Photo Slideshow`.
3. **Supported account types:** **Accounts in any organizational directory and personal Microsoft accounts**. Click **Register**.
4. Open **Authentication**, set **Allow public client flows** to **Yes**, and **Save**. This is required for signing in with a code on a TV.
5. Copy the **Application (client) ID** from the overview page.

You can paste the client ID into `js/config.js` before packaging, which saves typing it with the remote. Or you can type it on the TV, under **Settings → Client ID**.

### 2. Put the TV in developer mode

1. On the TV, install **Developer Mode** from the app store (LG Content Store).
2. Open it and sign in with an LG developer account. Create one for free at [webostv.developer.lge.com](https://webostv.developer.lge.com).
3. Turn **Dev Mode Status** on; the TV restarts.
4. Open Developer Mode again, turn **Key Server** on, and note the TV's **IP address** and the **passphrase** it shows.

Developer mode lasts a limited time, which the Developer Mode app shows. Open the app before it runs out and choose **Extend**. If it expires, apps installed this way may be removed, and you install it again.

### 3. Build and install from your PC

You need [Node.js](https://nodejs.org) version 20 or later: LG's **webOS CLI** (`@webos-tools/cli`, installed by `npm install` below) requires it, even though LG's install page still recommends Node 14–16.

**Remove LG's old command-line tools first** if you've used them before. LG has [deprecated](https://webostv.developer.lge.com/develop/tools/removal-of-old-webos-tv-sdk#preparation-for-installing-webos-cli) the *webOS TV CLI* that came with the old webOS TV SDK, and the *webOS OSE CLI* (`@webosose/ares-cli`). The new webOS CLI keeps the same `ares-*` command names, so an old copy left on your PATH can run instead of the new one. Run `ares -V`: if it prints `webOS TV CLI Version` or `webOS OSE CLI Version`, remove it, by deleting the SDK's `CLI` folder (e.g. `rmdir /S "C:\YOUR_PATH\webOS_TV_SDK\CLI"`) or with `npm uninstall -g @webosose/ares-cli`. The commands below run the new CLI from this folder through `npx` and `npm run`, so you don't need to install it globally.

From this folder:

```bash
npm install                 # LG's webOS command-line tools
npm run package             # -> dist/io.github.bcbeatty.photoslideshow_0.2.0_all.ipk

# Tell the tools about your TV (once). Answer: name "tv", the TV's IP address, port 9922, user "prisoner".
npx ares-setup-device
npx ares-novacom --device tv --getkey      # enter the passphrase shown in the Developer Mode app

npm run install-tv          # installs the app on the TV
npm run launch-tv           # starts it (it's also in the TV's Apps list as "Photo Slideshow")
```

The automated build on GitHub also packages the `.ipk` (the **tv-webos** workflow), so you can download it from there instead of running `npm run package`.

## Using it

The first time, the app opens **Settings**:

1. **Client ID**: if you didn't put it in `js/config.js`, enter it here. The TV's on-screen keyboard opens.
2. **Sign in to OneDrive**: the TV shows a code. On your phone, go to **microsoft.com/devicelogin**, enter the code and approve.
3. **Add a OneDrive folder...**: browse with ↑ ↓ and OK, then choose **✓ Use this folder**. Subfolders are included. Add as many folders as you like.
4. **Start the slideshow**.

Next time it starts the slideshow straight away.

| Remote button | In the slideshow | In Settings |
|---|---|---|
| ← / → | Previous / next photo | Change the value (speed, size, order, on/off) |
| ↑ / ↓ | Show the photo's folder and file name | Move between rows |
| OK, ▶︎/❚❚ | Pause or resume | Select |
| BACK | Open Settings | Exit the app |

**Settings:**
- **Change every:** 5 seconds to 10 minutes.
- **Photo size:** *Whole photo* (black bars where needed) or *Fill the screen* (crops the edges).
- **Order:** *Shuffle* (each photo once per round) or *In order*.
- **Show the date taken** and **Show the place:** each can be turned off.
- **On this day:** photos taken around today's date, in any year, are shown first, each once a day. By default photos from 3 days before to 7 days after today's month and day are 80% of what's shown until each has been shown once; after that the rest of your photos are shown, and the matches come back the next day. **From**, **To** and **Show them** change the range and the share; turn it off to show all photos evenly. Photos OneDrive has no date taken for never count, since their date is only when they were added.
- **No copies:** the same photo in two OneDrive folders (same name, ignoring " (1)" or " - Copy", and the same date taken, or the same size when there's no date) is shown once.
- **Update the photo list:** lists the folders again. The app also does this by itself every 6 hours while it runs, and remembers the list between runs.
- **About:** the app's version and when it was built (by `npm run build` or `npm run package`), at the bottom of Settings.

## Good to know

- **Place names** need the photo's GPS position, which OneDrive provides for personal accounts. Photos without it show the date only, and so do work or school accounts, where OneDrive may not provide the position.
- **The date** is OneDrive's "date taken" for the photo, or the date it was added if there's none.
- **The TV's own screen saver:** the app asks the TV not to start its screen saver during the slideshow, the same way Kodi does on webOS. This hasn't been tried on a webOS Hub TV yet. If the TV's screen saver still appears, tell us your model and webOS version.
- **Privacy:** the sign-in (a refresh token) and the photo list are kept in the app's storage on the TV. Signing out in Settings deletes them. Photo locations are looked up on the TV and never sent anywhere.

## Development

```bash
npm test          # unit tests (Node's built-in test runner): rotation, sign-in, OneDrive listing, places, captions
npm run build     # assembles build/app, adding the shared place list from src/PhotoWallpaper.Core/Geo
```

- **Files:** `js/lib/` holds the logic, with no TV or browser dependencies, so it runs under Node for the tests. `js/app.js` is the user interface. Everything is plain JavaScript loaded with `<script>` tags, because webOS loads apps from local files, where JavaScript modules can't be used.
- **Trying it in a desktop browser:** open `build/app/index.html` in Chromium started with `--allow-file-access-from-files`. The arrow keys, Enter and Escape act as the remote.
