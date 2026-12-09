# Installation

## What you need

- An Android ARM64 device running Android 7.0 or newer. The minimum OS target does not guarantee acceptable performance on every device.
- Your own supported Windows installation of Unrailed!.
- Enough free storage for the ZIP, extracted game files and temporary preparation files. Initial preparation can also use substantial memory.
- The Android ARM64 APK from [v0.1 Releases](https://github.com/TheClozy/OpenRailed/releases/tag/v0.1). For local builds, see [the build guide](BUILDING.md).

## Install the APK

Download `OpenRailed-v0.1-android-arm64.apk` from the release assets and open it on your phone. Allow installation from your chosen browser or file manager if Android asks. The release also provides `SHA256SUMS.txt` and `release-manifest.json` for verification. Do not install APKs from unrelated mirrors.

Updating with the same package and signing identity should preserve app data. Before uninstalling or clearing data, export a save ZIP; those actions can remove your local progress.

## Prepare the game ZIP

1. Open the complete installed Windows game folder on your computer.
2. Confirm that the folder contains `UnrailedGame.exe`, its supporting libraries and the `Content` directory.
3. Compress the complete installation into a ZIP without removing or renaming its files.
4. Transfer the ZIP to your Android device, for example into Downloads.

A content-only archive or a ZIP containing only the executable is insufficient. The importer accepts only its explicitly supported executable fingerprint. If your build is unsupported, the importer reports that rather than modifying the existing installation.

## Import and launch

1. Open OpenRailed and select **Game**.
2. Select **?** beside **Game data** if you need the in-app instructions.
3. Select **Import game installation ZIP** and choose the ZIP.
4. Wait until preparation completes. Keep the app in the foreground during the first import; this can take several minutes.
5. Enter your player name and select **Play**.

The game implementation is prepared locally from your supplied files. It is not downloaded from this repository. Failed imports preserve the previous installation. Existing prepared installations remain available after an app update.

## Controls and graphics

Choose **Touch**, **Gamepad**, **Keyboard**, or **Multi** in Controls. Multi can enable multiple input sources together. Gamepads can use Xbox or PlayStation button layouts.

In touch mode, use **EDIT** during the game to adjust the control layout. Your control profiles, appearance choices and launcher settings are saved separately from the imported game installation.

Settings lets you choose a custom resolution, use the phone's screen resolution, set the FPS limit, toggle VSync and show the FPS display. Higher resolution and frame limits can increase device load. Start with lower settings on weaker hardware.

## Multiplayer

### LAN

Choose **LAN** in the game's native mode selector. Players need the same local network and compatible OpenRailed game versions. Create a lobby on one device, refresh the LAN list on the other and join it. Internet access and a relay server are not required after importing the game. If discovery fails, check that both devices use the same network and that guest Wi-Fi/client isolation is disabled. Hotspot behavior depends on the phone. These steps do not add official PC matchmaking cross-play.

### Online

In **Settings → Online Multiplayer**, choose **Automatic (Recommended)** to use the community relay listed in `relay-servers.json` (the launcher wakes it automatically before play), or choose **Custom Server** to connect to a [self-hosted relay](../relay/README.md). Choose **Online** in the native game menu to create a room, or choose **Join by session ID** and enter its code in the native field. Touch players can activate the field with USE to open the phone keyboard.

The community relay runs on Render Free tier, which can sleep after idle periods, take a moment to wake, and disconnect rooms during restarts. See [Privacy Notice](../PRIVACY.md) for how relay traffic is handled. Official PC-service cross-play is not implemented. Each player must use their own legitimate copy of the game; do not share your game installation ZIP.

## Replay controls in current source

The Replay screen has its own touch HUD instead of gameplay controls. Pause or resume, change playback speed, restore 1× speed or restart the recording. Cycle between automatic, free, train-follow and player-follow cameras. Drag the scene to pan and pinch to zoom; these gestures switch to free camera. Hide the HUD for an unobstructed view and use Show HUD to bring it back. Gamepad and keyboard modes retain native replay input.

## Check for updates in current source

Open **Updates** in the launcher to check GitHub Releases, optionally include previews or enable a check at launcher startup. Release notes and ARM64 APK downloads open in your browser. No GitHub token is bundled. If an anonymous check cannot reach GitHub Releases, use **Open GitHub Releases** to open the releases page in your browser. Published version 0.1 does not gain these source changes until a new APK is distributed.

## Back up and restore saves

Quit the running game before transferring saves. In Game, use **Export saves ZIP** to create a backup or **Import saves ZIP** to restore one. These archives contain player saves, preferences and control profiles; they do not include the imported runtime or game content.

Reimporting the game ZIP does not replace your separately stored saves. Keep independent backups before uninstalling the app or clearing its data.

## If something goes wrong

Check [project status](PROJECT_STATUS.md) for the tested scope. Report reproducible issues using [GitHub Issues](https://github.com/TheClozy/OpenRailed/issues), including your phone model, Android version, OpenRailed version, input mode and the steps that caused the problem. Do not attach game installation files, prepared game assemblies, private saves or account credentials to public issues.
