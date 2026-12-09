# Compatibility and performance

## What 0.1 targets

| Area | Current scope |
| --- | --- |
| Android | ARM64 APK; minimum OS target Android 7.0 / API 24 |
| Game installation | One supported Windows executable fingerprint; other builds are rejected with an error |
| Input | Touch, keyboard, gamepad and Multi; Xbox and PlayStation layouts |
| LAN | Independent local discovery and native game lobby integration |
| Online | Independent relay endpoint shared by the players; no official PC matchmaking cross-play |
| Save data | Separate from replaceable game files; launcher ZIP export/import available |

The minimum OS target is a packaging requirement, not a claim that every eligible phone can prepare or run the game well. You must supply your own complete compatible installation; no original game is bundled or downloaded.

## Device evidence

| Device | What was exercised | Limits |
| --- | --- | --- |
| Redmi Note 15 Pro+ 5G, Android 16 | User-confirmed gameplay, touch, save transfer, mixed input, lifecycle audio and configurable frame timing | FPS varies with scene and settings; higher graphics quality caused substantial FPS loss in reported tests |
| Omix X400, Android 11 | Launcher, original title, native menu/keyboard, low-setting rendering, import progress/cancellation and validated-code reimport | Uses Vulkan for a Mali-G52 OpenGL rendering defect; no sustained gameplay benchmark or final physical LAN-exit regression |

The LAN-exit fix passed three complete host-lobby exit and character-movement cycles in the original desktop engine. Android-host/Windows-client LAN and temporary Internet-relay gameplay were tested earlier. Android-to-Android, four-player and long-session stability need broader testing.

## Start with Medium or lower

High, Ultra and Ultra (2×) can severely reduce FPS on phones. Ultra (2×) renders twice the width and height, producing four times as many pixels. It is available for deliberate testing and is not recommended for routine mobile play.

Start with Medium or lower and 540p or 720p on weaker hardware. Native resolution can be expensive on high-resolution screens. Shadows follow the selected quality. The render FPS limit is configurable while gameplay simulation stays at 60 steps per second. A high FPS setting is a cap, not a performance guarantee.

## First preparation and reimports

The initial import extracts the installation and adapts and compiles its game code. It can take several minutes and substantial temporary memory. Keep the app open and use the progress window's cancel action if necessary.

Devices reporting at least four processors, 6 GiB total memory and 4 GiB available memory can use parallel compilation. Other devices retain the lower-memory serial path. A single desktop comparison improved preparation from about 67 to 60 seconds; this is not a phone benchmark.

Repeat imports reuse validated compatible code only when the installation inputs match. Changed files or an incompatible adapter invalidate reuse. Saves and layouts remain separate, but uninstalling or clearing app data can remove them; export a backup first.

## Preview limitations

- The current native FMOD libraries produce Android page-size compatibility warnings. Devices using 16 KiB memory pages are not verified.
- Development signing is retained to preserve compatibility with existing test installations; production signing is not finalized.
- Docker packaging has not been executed locally. Relay rooms are in memory and close when the host or relay goes away.
- The default community relay runs on Render Free (best-effort uptime with idle sleep); no host migration, official-service cross-play or universal controller certification is provided.

For a useful report, include your exact device, Android version, resolution, quality and reproduction steps. [Report a bug](https://github.com/TheClozy/OpenRailed/issues/new?template=bug_report.yml).
