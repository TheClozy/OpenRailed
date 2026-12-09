<div align="center">

<img src="src/OpenRailed.Loader.Android/Resources/drawable/openrailed_icon.png" alt="OpenRailed locomotive" width="128" />

# OpenRailed

### Build tracks. Bring friends. Keep moving.

An unofficial Android compatibility launcher for your own copy of **Unrailed!**

[![Release](https://img.shields.io/github/v/release/TheClozy/OpenRailed?style=for-the-badge&label=Latest&color=147D86)](https://github.com/TheClozy/OpenRailed/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/TheClozy/OpenRailed/total?style=for-the-badge&color=E9AD45)](https://github.com/TheClozy/OpenRailed/releases)
[![Source checks](https://img.shields.io/github/actions/workflow/status/TheClozy/OpenRailed/source-checks.yml?branch=main&style=for-the-badge&label=CI)](https://github.com/TheClozy/OpenRailed/actions/workflows/source-checks.yml)

[**Download Latest**](https://github.com/TheClozy/OpenRailed/releases/latest) · [**Get started**](docs/INSTALLATION.md) · [**Join the conversation**](https://github.com/TheClozy/OpenRailed/discussions)

Android ARM64 · Touch, gamepad & keyboard · Local network & online co-op

</div>

---

Your railway, in your hands. OpenRailed adds mobile controls, adjustable graphics and multiplayer tools around a game installation **you provide**. Import your Windows game ZIP, choose how you play, and get back to keeping that train moving.

## Made for the way you play

| Play your way | Make it yours | Bring your friends |
| --- | --- | --- |
| Touch, gamepad, keyboard or Multi | Move, resize and fade touch controls (`EDIT`) | LAN lobbies in the game's own menus |
| Xbox and PlayStation layouts | Resolution, FPS limit, VSync & Auto/OpenGL/Vulkan | Automatic or self-hosted WebSocket online relay |
| Mobile skin, `EMOTE` and `PING` controls | Editable FPS display and layout profiles | Save ZIP import and export |

## No internet connection? No problemo!

**Same Wi-Fi. Same adventure.** Once your game is imported, LAN sessions run over your local network. No relay server or online account is needed for the LAN session.

1. Connect your devices to the **same local network**.
2. In the game's menu, choose **Start Game → LAN**.
3. One player selects **Create LAN game**. Other players refresh the lobby list and join.
4. Join with your chosen controls and start laying tracks together.

LAN uses the game's native lobby style, so it feels like part of the game. Players need compatible OpenRailed and imported game versions. Guest Wi-Fi or client isolation can prevent devices from discovering each other. Phone hotspot behavior varies by device.

[**LAN setup and troubleshooting →**](docs/INSTALLATION.md#lan)

Want to play farther apart? Independent online rooms use a shared relay endpoint. The launcher includes an **Automatic** mode backed by a best-effort community relay (`openrailed-relay.onrender.com`, hosted on Render Free — see [Privacy Notice](PRIVACY.md)), or you can [host your own relay](relay/README.md) and enter it under **Custom Server**. This project does not connect to official PC matchmaking. Each player must use their own legitimate copy of the game; do not share your game installation ZIP.

## Your first trip

1. **Install the APK** from the [Latest Release](https://github.com/TheClozy/OpenRailed/releases/latest).
2. **Prepare your own game ZIP** from the complete supported Windows installation.
3. **Import, name your player and press Play.** The **?** button beside Game Data walks you through preparation.

First preparation can take several minutes. Repeat imports can reuse validated compatible code when the installation inputs match. Your saves and control layouts are stored separately; use **Export Saves** before uninstalling or clearing app data.

[**Complete installation guide →**](docs/INSTALLATION.md) · [**Compatibility and performance →**](docs/COMPATIBILITY.md)

## A look on Android

<table>
  <tr>
    <th width="50%">Launcher</th>
    <th width="50%">Touch gameplay</th>
  </tr>
  <tr>
    <td width="50%" align="center">
      <a href="docs/images/launcher-game.jpg">
        <img src="docs/images/launcher-game.jpg" alt="Game launcher" width="100%" />
      </a>
    </td>
    <td width="50%" align="center">
      <a href="docs/images/gameplay.jpg">
        <img src="docs/images/gameplay.jpg" alt="Touch gameplay" width="100%" />
      </a>
    </td>
  </tr>
  <tr>
    <th width="50%">Display settings</th>
    <th width="50%">Input modes</th>
  </tr>
  <tr>
    <td width="50%" align="center">
      <a href="docs/images/launcher-settings.jpg">
        <img src="docs/images/launcher-settings.jpg" alt="Resolution settings" width="100%" />
      </a>
    </td>
    <td width="50%" align="center">
      <a href="docs/images/launcher-controls.jpg">
        <img src="docs/images/launcher-controls.jpg" alt="Input modes" width="100%" />
      </a>
    </td>
  </tr>
</table>

<details>
<summary>Control editor and more gameplay</summary>

![Touch layout editor](docs/images/touch-editor.jpg)
![Gathering resources](docs/images/gameplay-gathering.jpg)

</details>

## Help shape the next release

You do not need to write code to contribute. Share a useful device setup, test a controller, explain a confusing step or help reproduce an issue. Clear feedback makes the next player's experience better.

| Have something to share? | Start here |
| --- | --- |
| A bug with repeatable steps | [Report a bug](https://github.com/TheClozy/OpenRailed/issues/new?template=bug_report.yml) |
| An idea for mobile play | [Suggest an improvement](https://github.com/TheClozy/OpenRailed/issues/new?template=feature_request.yml) |
| A question or useful setup | [Discussions](https://github.com/TheClozy/OpenRailed/discussions) |
| A code contribution | [Contributing guide](CONTRIBUTING.md) |

Please be kind, keep feedback specific and remove private information from attachments. Do not upload original game files, proprietary SDKs, prepared game assemblies or signing keys. [Community guidelines](CODE_OF_CONDUCT.md) · [Security reporting](SECURITY.md)

## Under the hood

| Looking for… | Read… |
| --- | --- |
| Install, controls, multiplayer and saves | [Player guide](docs/INSTALLATION.md) |
| Supported builds and device caveats | [Compatibility](docs/COMPATIBILITY.md) |
| Build and source validation | [Build guide](docs/BUILDING.md) · [Verification](VERIFICATION.md) · [Security review](docs/SECURITY_REVIEW.md) |
| An independent relay & privacy | [Hosting guide](relay/README.md) · [Privacy Notice](PRIVACY.md) |
| Release history | [Changelog](CHANGELOG.md) |
| Project boundaries and dependencies | [Project status](docs/PROJECT_STATUS.md) · [Third-party notices](THIRD_PARTY.md) |

## License

OpenRailed is unofficial and is not affiliated with or endorsed by the original game's developers or publishers. The original game implementation and content are supplied by the user. Independently written project sources are licensed under [Apache-2.0](LICENSE); third-party components and the user-supplied game remain subject to their respective terms. See [project status](docs/PROJECT_STATUS.md) and [third-party notices](THIRD_PARTY.md).
