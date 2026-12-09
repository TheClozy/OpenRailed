# Security and release readiness

Reviewed on 2026-12-05. This document records technical controls and open engineering or operational items. It is not legal clearance, a guarantee against every hostile input, or evidence that a hosted relay has been deployed.

## Implemented controls

| Area | Protection |
| --- | --- |
| LAN | Small pre-handshake frame limit, bounded pending handshakes, length validation before allocation and timeouts. |
| Names | Shared networking policy rejects control and Unicode formatting characters, including bidirectional overrides, and preserves valid Unicode boundaries. The launcher applies the same filtering rules. |
| Online admission | Connection slots are reserved atomically before WebSocket upgrade. Full servers return HTTP 503; address limits return HTTP 429. Explicit relay rejections carry a bounded rejection identifier and are displayed without a misleading startup retry. Failed upgrades release their reservations. |
| Cold starts | Unmarked temporary connection failures still receive bounded retries and a server-starting message. |
| Memory budgets | Bounded channels, per-session/global outgoing budgets, a shared receive budget, handshake deadlines and send timeouts. These do not guarantee a fixed whole-process memory footprint. |
| Delivery order | Broadcast JSON is serialized once and shared between recipients. Serialization remains inside a global dispatch gate to preserve operation order. Room-level parallelism is future work for a larger capacity target. |
| Saves | Server addresses are excluded from exports and not restored from legacy archives. Imports validate paths, inventory and hashes, stage changes and retain two managed backups. |
| Installation import | A mandatory platform-specific storage callback checks the destination filesystem. The launcher uses Android StatFs. The preflight reserves installation size plus 1 GB of working space; filesystem usage can still change during import. ZIP size, paths, extraction and rollback remain bounded. |
| Repository | A tracked general .gitignore protects normal clones. CI rejects build-output directories, debug symbols, game binaries/content and private artifact directories. Machine-specific exclusions remain local. |
| License notices | Apache-2.0 covers independent project sources. Third-party terms remain separate. The app displays official FMOD startup attribution and a credit line, plus component license texts under About. |
| Release tooling | Signing keys and credentials stay outside Git. The signing script creates a new candidate and verifies signature and ZIP alignment. Existing published release files are not silently replaced. |
| Automation | Loader/archive, real WebSocket relay/client, source-boundary and protocol-copy checks run in CI. Android private-input builds and CodeQL require explicit configuration. |

## Render and proxies

The generic relay defaults to 64 connections globally and eight per observed address. Render's Blueprint explicitly sets both limits to 64 because multiple clients may share a proxy address. Global connection/memory/time limits remain active; this configuration does not provide per-player IP limiting behind a shared proxy.

Forwarded client addresses are ignored unless explicit trusted proxies are configured. Do not trust arbitrary X-Forwarded-For headers or assume Render publishes fixed ingress proxy addresses. The shared-proxy configuration was exercised locally with nine simultaneous clients. An actual Render deployment and two physical-device test are still pending.

## Verification scope

Automated suites cover archive rollback/privacy, disk preflight, Unicode names, queue/connection admission, host departure, player slots, invalid messages, duplicate Hello, cold startup and explicit capacity rejection. Source CI compares shared protocol copies and checks formatting. Gitleaks and recursive APK inspection are also run against release candidates.

Game code and content are supplied by the user's installation. The APK audit compares installation fingerprints and implementation identities while explicitly recording independently written shared compatibility types. An audit is scoped evidence, not a general proof of originality or licensing rights.

The original game uses custom save formats. A managed reference scan found no direct BinaryFormatter, NetDataContractSerializer or TypeNameHandling calls, but the complete custom parser behavior has not been audited. Import only save archives from trusted sources.

No Android phones were connected for this review, and no Render account/service was supplied. Local tests do not replace deployed two-device testing. Docker was unavailable; a native relay health probe was tested, but a container build/run is not claimed.

## Open items and future work

1. Obtain or establish applicable game-adaptation and FMOD redistribution rights. Adding attribution does not grant these rights.
2. Replace or rebuild the FMOD native libraries with licensed, API-compatible versions supporting 16 KB pages. APK ZIP alignment does not repair ELF segment alignment.
3. Upgrade the unsupported net9.0-android target and repeat compatibility/device tests. This is engineering work separate from licensing permissions.
4. Complete the native transitive dependency/codec notice inventory. The license screen is not a claim of exhaustive native notice coverage.
5. Plan the release signing transition. The existing development-key preview cannot be updated directly by a differently signed release-key APK. Export saves before uninstalling and restoring on the new build.
6. Provision and test the actual relay on two devices. Review CodeQL configuration before enabling it, and use a trusted isolated runner for private Android build inputs.

Operational notes and signing keys are maintained outside this repository.
