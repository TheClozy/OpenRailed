# Project status

## Experimental release

Version `0.1` is the first experimental release. The APK, SHA-256 checksums and a verification manifest are available from [v0.1 Releases](https://github.com/TheClozy/OpenRailed/releases/tag/v0.1). APKs are distributed as release assets and are not committed to the source tree.

Android ARM64 is the only packaged architecture. The game importer currently accepts one explicitly supported executable fingerprint. Other game builds may require compatibility work.

The tested Omix X400 selects Vulkan to avoid a Mali-G52 OpenGL rendering defect; other models retain OpenGL. Hardware, driver, memory and performance behavior varies. The minimum Android target is not a guarantee that every supported-OS device can prepare or run the game.

Independent LAN and online relay networking are implemented. Official PC matchmaking cross-play is not implemented. A best-effort community relay (`openrailed-relay.onrender.com`) is provided for convenience (see [Privacy Notice](../PRIVACY.md)); users can also self-host their own relay.

## Source and data boundary

Included: independently written launcher and adaptation tooling, mobile host, touch input, compatibility shims, independent relay, package tests, user-supplied application artwork and icon attribution.

Excluded: the original installation, recovered game source, original content, recovered runtime projects, native SDK binaries, APKs, prepared game assemblies, private crash reports, game saves, credentials and signing keys. Adapted game code is generated locally from the user's installation rather than bundled in the APK.

Compatibility code necessarily uses original API names and references. Excluding the original implementation does not establish that the adaptation is unrelated to the game, or resolve distribution rights.

## Distribution and licensing

The independently written project sources are licensed under [Apache-2.0](../LICENSE); third-party components retain their own terms. This repository does not include or license the original game or proprietary native SDKs. A source-boundary audit is not legal clearance.

Users must supply their own compatible Windows game installation. Do not redistribute prepared runtimes, adapted game assemblies, proprietary native SDKs, or original installation archives without the applicable rights and required notices.

See [verification](../VERIFICATION.md) for the exact checks and their limits, [compatibility](COMPATIBILITY.md) for device caveats, and [third-party notices](../THIRD_PARTY.md) for dependencies.
