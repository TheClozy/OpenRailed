# Privacy Notice

OpenRailed does not require user accounts, collect analytics or telemetry, or store game saves on any remote server.

## Automatic Public Relay (`openrailed-relay.onrender.com`)

By default, the launcher's **Online Multiplayer → Automatic** mode fetches the public relay directory (`relay-servers.json`) from GitHub and connects to the community relay (`wss://openrailed-relay.onrender.com/session`) hosted on Render.com Free tier.

When you use the public relay:

- **IP addresses:** Your IP address is held only in server memory for connection and rate limiting (`MaxConnections` / `MaxPerAddress`) and is never written to a database or persistent storage by OpenRailed Relay.
- **Session data:** Your chosen display name, room/session codes, and in-game multiplayer state packets are relayed strictly in memory to other participants in the same room and are discarded as soon as the room or connection closes.
- **Hosting provider logs:** Render.com's underlying infrastructure may retain standard HTTP/network access logs under [Render's Privacy Policy](https://render.com/privacy).
- **Zero-trust / self-hosted option:** If you do not want to use the community relay, switch to **Custom Server** in **Settings → Online Multiplayer** to connect to your own self-hosted relay, or play **Offline / LAN** without connecting to any external server.

## Local Data

Game installations, adapted assemblies, saves, and control profiles stay locally on your device. Save export ZIP files intentionally exclude your custom relay endpoint so private server addresses are not shared inadvertently.
