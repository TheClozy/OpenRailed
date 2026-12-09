# OpenRailed Relay deployment

This directory contains only the independently written relay and its protocol contracts. It contains no game runtime, game content, APK, audio SDK, Photon SDK, App ID, credentials or signing keys. Do not upload the parent game workspace to deploy this service.

## Recommended free setup: Render

The supplied `render.yaml` selects one Free Docker web service in Frankfurt, with `/health` as its health check and automatic redeployment disabled. Publish only this directory as a dedicated repository, connect that repository in a Render Hobby workspace, and create a Blueprint using `render.yaml`. Alternatively create a Docker Web Service manually and select the Free instance. No database or persistent disk is required.

After deployment, open the actual service's `https://SERVICE.onrender.com/health` URL. It must return JSON identifying `OpenRailed Relay`. Set the Android launcher's Online multiplayer server to `wss://SERVICE.onrender.com/session`, save, and restart the game. Every player must use the same endpoint and a compatible OpenRailed version. The service name in this example is a placeholder; Render assigns the real hostname.

Free services sleep after fifteen minutes without incoming HTTP requests or WebSocket messages. A new request wakes them, which can take about one minute. Before the first game after an idle period, open `/health` and wait for the relay JSON, then use Refresh lobbies in the game. The client now retries an initial connection up to four times and displays a server-waking message. A manual refresh may still be necessary if startup exceeds this window. Active game traffic includes application heartbeats. Do not use artificial external keepalive pings to evade provider limits.

Render includes 750 Free instance hours per workspace per calendar month. Bandwidth and build minutes are limited separately. Without a payment method, exhausted allowances can suspend services or builds. Free instances may restart during maintenance, which closes active rooms. A stable hostname is not a guarantee of continuous availability. This configuration has no automatic paid upgrade and requests no paid database, disk or custom domain.

## Other free-tier options

Koyeb offers one Free web service with 512 MB RAM and 0.1 vCPU, with idle scale-to-zero after one hour. Its current account setup requires card verification, and the default signup plan can incur a prorated charge. It is not the first recommendation for a strictly no-cost signup.

Oracle Cloud Always Free VMs can run the existing relay continuously within their resource allowance, but capacity may be unavailable and idle VMs can be reclaimed. They require managing the operating system, TLS and firewall. This is a more involved alternative to the managed Render service.

GitHub Pages cannot run this persistent .NET WebSocket service. A static site alone cannot replace the relay. Cloudflare Quick Tunnels provide temporary test URLs rather than permanent relay hosting. Cloud Run charges WebSocket sessions as active requests and imposes request duration limits, so it is not the recommended first option for this no-cost session relay.

## Build locally

```powershell
dotnet publish OpenRailed.Relay.csproj -c Release -o ./out -p:UseAppHost=false
dotnet ./out/OpenRailed.Relay.dll --urls http://127.0.0.1:27842 --VerificationLifetimeSeconds 600
```

```powershell
docker build -t openrailed-relay .
docker run --rm -p 127.0.0.1:27842:10000 openrailed-relay
```

Keep a single relay instance: rooms live in memory and there is no shared multi-instance room store or host migration. No game saves are stored on the service. Anyone who knows the endpoint can list public lobbies; a session ID is a room locator, not a password. Independent online networking does not provide official PC matchmaking or establish rights to publish the underlying game adaptation.

## Verified provider sources

- [Render Free services](https://render.com/docs/free)
- [Render WebSockets](https://render.com/docs/websocket)
- [Render Docker deployment](https://render.com/docs/docker)
- [Render Blueprint specification](https://render.com/docs/blueprint-spec)
- [Koyeb instance limits](https://www.koyeb.com/docs/reference/instances)
- [Koyeb pricing and card verification](https://www.koyeb.com/docs/faqs/pricing)
- [Oracle Always Free resources](https://docs.oracle.com/en-us/iaas/Content/FreeTier/freetier_topic-Always_Free_Resources.htm)
- [Cloud Run WebSockets](https://cloud.google.com/run/docs/triggering/websockets)

Provider conditions were checked on 2026-12-04. No provider account, hosted repository or live deployment is included with this source.

## Resource limits and reverse proxies

Defaults: 64 connections globally, 8 per observed IP address, a 16 KB pre-Hello message limit and five-second Hello deadline. Outgoing queues are limited to 8 MB per session and 32 MB globally; incoming wire buffers share a 32 MB budget. Sends time out after ten seconds. JSON is serialized once for each broadcast and shared between recipients. Limits reduce memory pressure; they do not guarantee a fixed whole-process working set or provide identity authentication.

Configure supported limits through `RelayLimits__MaxConnections`, `RelayLimits__MaxPerAddress` and the corresponding `RelayLimits` property names. Validation rejects invalid values. Behind a proxy, the observed IP may belong to that proxy, so shared users can reach its per-address cap. Forwarded client addresses are accepted only when explicit trusted proxy IPs are configured through `TrustedProxies__0`, `TrustedProxies__1`, and so on. Do not trust arbitrary `X-Forwarded-For` headers or add client-controlled addresses to this list. The default is to ignore forwarded headers.

The Docker base images are pinned to registry digests. Its HEALTHCHECK runs the relay's `--healthcheck` mode without installing curl. Digest pins were resolved from Microsoft's registry on 2026-12-05; Dependabot monitors updates. Docker itself was not available locally for this review.

## Shared proxy defaults

The Render Blueprint now sets `RelayLimits__MaxConnections=64` and `RelayLimits__MaxPerAddress=64`. This prevents a shared ingress proxy from limiting the whole deployment to eight players. Global connection, queue, receive and handshake limits remain active. Per-address limiting no longer distinguishes individual users when they share an observed proxy address; Render edge protection and the global limits do not replace authentication or a full abuse-prevention system.

Render confirms that the socket address defaults to a proxy address: [reading the client IP](https://render.com/articles/how-render-handles-ddos-attacks). No fixed ingress proxy allowlist has been verified for this project. The default configuration does not trust forwarded headers. A nine-client shared-address local test passed; deployment and two-device validation on Render are pending.

Admission is reserved before WebSocket upgrade. Capacity returns HTTP 503 with `X-OpenRailed-Rejection: capacity`; an address limit returns HTTP 429 with `X-OpenRailed-Rejection: address-limit`. These explicit responses stop the client's startup retry and show the correct limit message. A plain temporary HTTP 503 without the relay marker can still represent a provider cold start and receives bounded retries.
