# Changelog

## 0.2

- Fix a 2v2 Versus host crash during map generation that returned the host to the launcher and disconnected clients in LAN/Online Versus matches.
- Open the Android soft keyboard when pressing **USE** on the lobby seed field and restore game controls cleanly when the keyboard closes or **BACK** is pressed.
- Bump the adapted runtime version to `mobile-runtime-v12` (re-import your Windows **Unrailed!** installation ZIP once after updating; saves and control profiles are preserved).

## Unreleased

- Match touch-wheel expressions to the native game's current page and bot-command context.
- Add a dedicated Replay HUD with pause/resume, speed, restart, camera follow, drag/pinch navigation and HUD hiding.
- Add a GitHub Releases update screen with optional startup checks and preview-release filtering. Private repositories show an access notice rather than a false up-to-date result.
- Keep update preferences in save ZIP transfers. Updates open in the browser and are never installed automatically.

## 0.1 — First tracks

The first experimental release of OpenRailed brings the existing game to Android through a user-supplied installation, with a mobile launcher and independent multiplayer tools.

### Play

- Import a supported Windows installation ZIP and prepare its game code locally.
- Use touch, gamepad, keyboard or combined input modes, with native Xbox/PlayStation layouts.
- Edit touch control position, size and opacity, including the FPS display.
- Use mobile expression and skin controls, player names and save ZIP transfers.
- Configure resolution, FPS and VSync while maintaining a 60 Hz simulation.

### Play together

- Discover and host LAN sessions from native game menus.
- Create independent online rooms and join using the native session-code field.
- Configure a shared relay endpoint; the standalone relay source and hosting guide are included.

### Refine

- Pause audio and gameplay when the app backgrounds or the phone locks.
- Restore local character ownership after leaving a LAN lobby.
- Show import progress and safe cancellation; reuse validated code for matching reimports.
- Mark high graphics settings as not recommended and derive shadows from quality.
- Add the selected locomotive icon, installation help and a single Game data status.

This is a preview, not a compatibility guarantee. See [known limitations](docs/COMPATIBILITY.md#preview-limitations) and [verification](VERIFICATION.md).
