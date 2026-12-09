# Verification for 0.1

This document distinguishes source checks, original-engine integration and device observations. Passing one category does not establish every other category.

## Release candidate

- Package: `com.openrailed.loader`, display version `0.1`, version code `11`, ARM64.
- Android Release build completed with zero errors. Existing platform-obsolescence and native FMOD page-size warnings remain.
- The APK signature and ZIP alignment were verified. Development signing is retained for continuity with existing test installations; production signing is not finalized.
- The selected locomotive image is included as the launcher icon. Extracted Android resource pixels match the selected source image exactly.
- The recursive APK audit inspected 1,975 payloads, 559 managed images and 1,171 resources with zero original implementation/content findings.
- The release checksum file and manifest identify the exact downloadable APK. ZIP alignment verification does not establish native support for 16 KiB memory-page devices.

## Source and integration checks

| Check | Result and scope |
| --- | --- |
| Clean source loader/package/save/transport tests | 62 passed |
| Mobile host/input tests | 92 passed for the functional 0.1 changes |
| Original-engine touch/tutorial smoke | 124 checks passed; character movement and tutorial expression condition verified |
| Independent render timing | Desktop original-engine smoke requested 144 FPS and measured up to 145; not an Android performance claim |
| LAN exit regression | Three native host-lobby exit/movement cycles passed after reproducing stale network ownership |
| Tooling | Assembly inspection tools built successfully |
| Relay | Standalone .NET publish succeeded; Docker was not available locally |
| Code preparation | One desktop comparison improved from about 67 to 60 seconds with parallel compilation; runtime SHA-256 was identical |
| Matching reimport | Desktop integration reused validated code in 1.33 seconds and preserved the synthetic save and runtime hash |

The GitHub Actions source-check workflow runs neutral source tests, builds the tooling and publishes the relay. It deliberately does not package a game, retrieve proprietary SDKs or assert Android hardware coverage. Its live result is visible in [Actions](https://github.com/TheClozy/OpenRailed/actions).

## Physical devices

The user confirmed original-game movement and USE after external preparation and on-device ZIP preparation on the Redmi. Prior testing covered input modes, skin controls, save ZIP transfer, lifecycle audio and high-FPS simulation timing. Android-host/Windows-client LAN and temporary public-relay gameplay were also exercised. The relay and temporary tunnel were stopped afterward.

On the Omix, native 3D session-code entry opened the real Android keyboard. Launcher Native resolution locked to 1600 × 720, Custom unlocked dimensions, and Apply saved values. Import progress and cancellation were observed, with the installed runtime hash unchanged. Matching-code reimport completed and returned to Game data: ready. Vulkan restored menu and terrain rendering omitted by that device's OpenGL path.

No phone was connected for a new physical test of the final locomotive-icon APK. The final LAN-exit evidence is the original-engine desktop regression, not a new phone reproduction. Android-to-Android, four-player, cellular-network and long-session stability remain unverified.

## Source boundary

The selected source tree excludes original game implementation and content, recovered source folders, prepared runtimes, SDK binaries, APKs, private reports, saves, credentials and signing keys. Earlier exact SHA-256 comparisons against all 477 private reference-folder files found no matches. The candidate APK is audited separately.

Exact file and type checks do not prove independent authorship of every fragment, exhaustive secret detection, legal clearance or redistribution permission. See [project status](docs/PROJECT_STATUS.md), [compatibility](docs/COMPATIBILITY.md) and [third-party notices](THIRD_PARTY.md).
