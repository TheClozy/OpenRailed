<div align="center">

<img src="src/OpenRailed.Loader.Android/Resources/drawable/openrailed_icon.png" alt="OpenRailed locomotive" width="120" />

# OpenRailed

**An unofficial Android compatibility launcher for your own copy of Unrailed!**

[![Release](https://img.shields.io/github/v/release/TheClozy/OpenRailed?style=for-the-badge&label=Latest&color=147D86)](https://github.com/TheClozy/OpenRailed/releases/latest)
[![Source checks](https://img.shields.io/github/actions/workflow/status/TheClozy/OpenRailed/source-checks.yml?branch=main&style=for-the-badge&label=CI)](https://github.com/TheClozy/OpenRailed/actions/workflows/source-checks.yml)
[![License](https://img.shields.io/badge/License-Apache--2.0-E9AD45?style=for-the-badge)](LICENSE)

[**Download Latest Release**](https://github.com/TheClozy/OpenRailed/releases/latest) · [**Installation Guide**](docs/INSTALLATION.md) · [**Self-Host Relay**](relay/README.md)

Android ARM64 · Touch, Gamepad & Keyboard · LAN & Online Co-op

</div>

---

OpenRailed wraps a user-supplied Windows **Unrailed!** installation with native Android touch controls, controller/keyboard support, configurable graphics, and independent LAN/online multiplayer. No original game code or assets are bundled.

## Features

| Controls | Graphics & Launcher | Multiplayer & Saves |
| --- | --- | --- |
| Touch, Gamepad, Keyboard & Multi | Custom resolution, FPS limit & VSync | Native-style LAN discovery & lobbies |
| Resizable, movable HUD (`EDIT`) | Auto / OpenGL ES / Vulkan backend | Automatic or self-hosted WebSocket relay |
| Dedicated `USE`, `DASH`, `EMOTE`, `PING` | Inline ZIP preparation with console log | Save & control profile ZIP export/import |

## Quick Start

1. **Install the APK** from the [Latest Release](https://github.com/TheClozy/OpenRailed/releases/latest).
2. **Prepare your game ZIP** from your own compatible Windows Unrailed! folder (`UnrailedGame.exe`, its DLLs, and `Content/`).
3. **Import & Play** — tap **Import Game Installation ZIP**, wait for on-device preparation, set your name, and press **PLAY**.

## Multiplayer

* **LAN:** Connect devices to the same Wi-Fi and choose **Start Game → LAN** inside the game.
* **Online:** Use **Automatic (Recommended)** in **Settings → Online Multiplayer** (backed by the community relay `openrailed-relay.onrender.com`, see [Privacy Notice](PRIVACY.md)), or enter your own [self-hosted relay](relay/README.md) under **Custom Server**.
* Each player must use their own legitimate copy of the game; do not share your game installation ZIP.

## Documentation

| Topic | Guide |
| --- | --- |
| Installation, controls, saves & updates | [Player Guide](docs/INSTALLATION.md) |
| Supported builds & device notes | [Compatibility](docs/COMPATIBILITY.md) |
| Building from source & verification | [Build Guide](docs/BUILDING.md) · [Verification](VERIFICATION.md) |
| Hosting your own online relay | [Relay Guide](relay/README.md) |
| Privacy, boundaries & third-party licenses | [Privacy](PRIVACY.md) · [Project Status](docs/PROJECT_STATUS.md) · [Third-Party Notices](THIRD_PARTY.md) |

---

OpenRailed is unofficial and is not affiliated with or endorsed by the original game's developers or publishers. Independently written source code is licensed under [Apache-2.0](LICENSE).
