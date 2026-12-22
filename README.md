# Bebekon VPN

Windows 10/11 x64, .NET 10, WPF, native UI. Default routing is **selected rules → VPN; everything else → Direct**.

## Android

Windows 0.1.25 / Android 0.1.12 add an Auto mode (sing-box `urltest` over the visible native servers, selected server first, up to 64), provider subscription headers (traffic, expiry, update interval, announcements, support links), automatic subscription refresh, a cross-platform backup file, `bebekon://add/…` import links that only prefill the subscription field, optional `tls_fragment` for direct connections, an opt-in Windows kill switch (WFP filters in a dynamic session, WireGuard-style), and an Android tunnel health check through a private authenticated loopback inbound that reconnects a stalled tunnel. See [release notes](docs/releases/v0.1.25.md).

Windows 0.1.24 / Android 0.1.11 fix unreliable mobile, hotspot and Wi-Fi handover behavior. Direct DNS and VPN server address lookups use the uplink's own resolver (sing-box `local`; on Android, `DnsResolver` bound to the physical network) instead of public Cloudflare DoH, which many mobile networks throttle; VPN DNS remains DoH through the tunnel. Android follows the system's default physical network (Wi-Fi before mobile data) for the core, probes, subscriptions, map and TrustTunnel, so handovers reset stale connections; Doze pauses and then wakes/resets the core. Probes skip rules and geo sets, Windows HTTPS checks budget core startup separately from the five-second network deadline, stuck native checks stop waiting, and the Windows connection check allows 10 s and a second endpoint. Servers without a country in their name obtain the VPN exit country through the server itself after a successful check (when map location is enabled). Windows also activates the running window on a second launch instead of an "already running" error, keeps tray autostart hidden and waits for the network before auto-connecting, dials servers with a 10 s timeout and IPv4 first, limits the pre-connect map lookup to 3 s, and uses the gVisor stack in compatibility mode. Android keeps a browser marked Direct in the tunnel while VPN site rules exist, so those sites still use VPN. Service presets use the complete bundled geosite sets (plus Telegram IP networks and missing CDNs), and site rules accept pasted links. See [release notes](docs/releases/v0.1.24.md).

Windows 0.1.23 / Android 0.1.10 add a third HTTPS location provider (`ipapi.is`) with support for its anonymous country-name/coordinate format. Origin and generic-name VPN exits no longer depend on only the two previous providers. HTTP 403/429 responses respect a retry backoff. Android uses the resolved country for flags on Home and server lists, retaining profile names and keeping the derived country in memory; failed destination lookups retry even while traffic is idle. Windows Home uses the resolved country for its selected-server flag.

Windows 0.1.22 / Android 0.1.9 correct latency measurement: Windows TCP probes bind to the physical uplink so an active TUN cannot produce a false 1–2 ms result; Android HTTPS results exclude native/TrustTunnel startup. HTTPS measures a cold request through the chosen VPN, including DNS/TLS and the test site's response, so it is normally higher than TCP. The test must return the expected HTTP 204. Generic server names, including manual TrustTunnel profiles, can now obtain approximate map coordinates and a country from the VPN's public exit IP. Android Back returns other pages to Home, then backgrounds the task from Home.

Windows 0.1.21 / Android 0.1.8 add an eye button on Subscriptions to hide server rows without deleting nodes or changing the active connection. Windows adds manual TrustTunnel entry (address, certificate hostname, SNI, username/password and HTTP/2/HTTP/3/Auto). HTTPS ping colors now consistently use 300/600 ms thresholds, while TCP/ICMP use 100/250 ms. Desktop origin lookup retries with a fallback through a restricted authenticated direct channel; Android zooms the map out slightly and keeps the origin clear of the unchanged power button.

The Android 10+ client is in [`android/`](android/README.md): native Compose interface, dark/light map design, subscriptions, application/domain rules, live traffic and a Quick Settings tile to toggle VPN from the notification shade. Android and Windows downloads share the [main GitHub release](https://github.com/Bebekon12/BebekonClient/releases/latest). Android has its own version and APK signing key. See the Android README for supported protocols, build steps and validation.

Download [Bebekon-Android.apk](https://github.com/Bebekon12/BebekonClient/releases/latest/download/Bebekon-Android.apk): one universal APK for all supported devices (arm64-v8a, armeabi-v7a and x86_64), with no architecture selection needed. In the app, Settings → «Кнопка в шторке» adds the VPN toggle to Quick Settings.

Android 0.1.1 restores Ultima/Xray profile names and country flags from `remarks`, refreshes older placeholder-named imports without changing server identity, and makes the local world map visible in both themes. The home sheet has separate server, routing, traffic and session/IP cards matching the chosen design. Rules → Applications opens a searchable multi-selection list with app icons. HTTPS colors use 300/600 ms boundaries; TCP uses 100/250 ms. The previous measurement keeps its color during a refresh, duplicate queued tests are ignored, and changing the test method clears results from the old method.

Android 0.1.2 adds in-app update prompts and verified APK download, followed by Android's installation confirmation. Install 0.1.2 manually once to enable future in-app updates. The application picker preselects saved VPN/direct rules. App-only routing uses Android's allowed-app tunnel list so other apps retain their ordinary network/DNS; selected-app DNS uses VPN even when Android cannot identify the resolver's original UID. Explicit Direct apps bypass the tunnel in mixed site/app mode. Settings now expose appearance, routing, DNS, MTU, retries, notifications, diagnostics and updates. Home vertically centers card contents and shows received/sent GB per session plus two-minute traffic charts, including activity while Home was closed. The map arc starts at an approximate ordinary-IP location (no GPS or stored coordinates) and travels to the selected country; the location and animation switches are respected.

## Version 0.1.18 · App isolation and live server checks

Android 0.1.3 calculates the OS application filter before transforming recognized WebAPK launcher rules into runtime site rules. Unselected applications retain ordinary networking instead of accidentally joining a shared tunnel. Adding site presets to selected apps no longer widens that filter automatically. Settings provides an explicit shared-site mode; an app assigned Direct is excluded entirely, so VPN site rules cannot override that exclusion. Web applications share their browser's OS network identity.

Windows enlarges the home map and moves the connection dot next to its status caption. Successful ping results rise while the scan is still running without changing the selected server. HTTPS checks measure one cold request, with six bounded probes on Windows and four on Android. Windows process startup/cleanup is off the UI dispatcher, and job-owned process trees are terminated once rather than redundantly enumerating every OS process.

## Version 0.1.17 · Map dashboard

Windows Home now uses the same bundled world map as Android behind the connection status and existing snowman in a navy hat. The luminous arc links an approximate ordinary-IP location to the selected country. Settings → Appearance can disable the IP location lookup; coordinates remain in memory, and lookup is suppressed during an active Bebekon connection. Without a location response the map shows the country without inventing an origin. Traffic history now retains 120 unique samples per direction. This common release also includes Android 0.1.2.

## Version 0.1.16 · TrustTunnel

TrustTunnel servers can now be added on **Subscriptions** using official `tt://?` links, HTTPS subscription URLs, exported TOML or endpoint JSON. **Add subscription → Open file** imports a configuration from disk. The gear on a TrustTunnel server selects HTTP/2, HTTP/3 or automatic mode, retaining that choice when subscriptions refresh. Existing TUN, routing profiles, per-rule servers, pings and traffic reporting use the same interface. The official Windows TrustTunnel client 1.1.7 is bundled and verified during build; it starts only for selected/referenced TrustTunnel nodes. It does not convert VLESS or other subscriptions into TrustTunnel: the provider must supply a compatible server.

See [TrustTunnel formats and limits](docs/SUBSCRIPTIONS.md#trusttunnel) and [validation](docs/VALIDATION.md). `scripts/test-trusttunnel.ps1` runs verified TCP/UDP fixtures against the official Linux endpoint in WSL Ubuntu without installing a service or changing Windows routes/proxy.

## Build and install

Open Bebekon.sln in Rider. Install .NET SDK 10.0.401+ (global.json pins the patched SDK; releases include runtime 10.0.12). Run:

    .\build.ps1

The script verifies the pinned core archive, restores packages, runs tests, publishes both executables self-contained, compiles Inno Setup and produces:

- dist/BebekonVPN-Setup-x64.exe
- dist/BebekonVPN-Portable-x64.zip

No .NET runtime is needed on the destination PC. Build needs internet for NuGet and official downloads. Inno Setup 6.7.3 is bootstrapped per user into .tools when no compiler is installed. Override with -InnoCompiler PATH. -SkipInstaller produces only portable output.

Version 0.1.13 adds Clash/Mihomo YAML/JSON VLESS subscriptions and stable device headers (HWID) for providers that require device binding. It imports servers, retaining your routing/DNS. See [subscription formats and HWID](docs/SUBSCRIPTIONS.md).

Version 0.1.3 imports Ultima's JSON Xray subscriptions directly from the provider URL, in addition to plain/Base64 VLESS links. It reads VLESS connection parameters from each configuration and keeps the application's own routing/DNS rules. Version 0.1.2 fixed repeated tray menu openings and improved window buttons; 0.1.1 unified the dark palette, controls and dialogs. To publish while another build folder is in use, run `./build.ps1 -PublishFolder artifacts/release-ultima`; normal builds still use artifacts/release.

Setup installs into Program Files, registers a demand-start LocalSystem helper, assigns its pipe and service-start rights to the chosen Windows account, and creates shortcuts. If UAC uses a different administrator account, enter the ordinary user's Windows account on the owner page. Only helper installation/update and uninstallation need elevation; connecting from the UI does not. Upgrades preserve %LOCALAPPDATA% data.

The launch executable is **artifacts/release/Bebekon.App.exe** after building, or **Bebekon.App.exe** in the extracted portable ZIP. Keep its adjacent runtime, scripts and core folders together.

TUN is selected automatically at each launch. Proxy can still be selected manually for the current session. If the service is missing, the first connection automatically opens Windows' UAC prompt and installs the helper; confirm that prompt once. The UI waits for installation, then continues connecting. An older helper is upgraded once before connecting so it understands the new rule schema. Cancelling UAC produces a clear error and does not show Connected. With Setup, the helper is already installed, so connections need no elevation.

The portable helper/runtime is copied to a protected Program Files directory before service registration; its owner and ACL permit writes only to Administrators/SYSTEM. The original UI user's SID is passed before elevation, including when UAC uses a different administrator account. Manual fallback: run scripts/install-service.ps1 **once as administrator**, with -OwnerAccount 'COMPUTER\username' when elevating with another account. scripts/uninstall-service.ps1 removes the service and its protected copy. Portable means no app installer, not an unprivileged TUN driver.

## Development

    dotnet build Bebekon.sln -c Release
    dotnet run --project src/Bebekon.App -c Release
    dotnet test tests/Bebekon.Tests -c Release

For a dev connection, install the published service first. `Bebekon.Service.exe --console` is a local helper harness for tests; TUN still requires administrator rights. It uses a separate pipe `BebekonVPN.v1.test.<PID>` and runtime directory to isolate it from the installed service. The normal UI trusts only the Running own-process service registered with Windows SCM, matching its PID to the pipe server before sending any request. `Bebekon.App.exe --smoke` uses its own instance mutex and creates isolated synthetic UI fixtures and screenshots in artifacts/ui-smoke, never in the user's state.

Version 0.1.6 fixes a false service-identity rejection when the ordinary UI cannot inspect a LocalSystem process. No elevation is needed for the new SCM status check. `dotnet run --file tools/verify-service.cs -c Release` explicitly tests five authenticated status requests against an installed helper assigned to the current ordinary user. Add `-- --probe` to validate the saved profile and test HTTPS/IP through a temporary proxy core; it stops the core afterward and does not change Windows routes, proxy or saved state.

## Releases and updates

Download the installer or portable archive from [GitHub Releases](https://github.com/Bebekon12/BebekonClient/releases/latest). Version 0.1.9 and later use the signed [GitHub update feed](https://github.com/Bebekon12/BebekonClient/releases/latest/download/update.json) by default. Settings → Updates checks at startup and every six hours; apply an offered update to keep subscriptions, rules and settings. A Windows UAC prompt is still required for the protected helper. Version 0.1.8 can obtain 0.1.9 through the local feed on the build PC, or switch its source to the GitHub feed manually.

## Version 0.1.11 · Night Track

The selected third design is now the application interface: a deep navy palette, the running snowman on a luminous alpine road, a large connection action and a unified server/routing/TUN control dock. Settings, rules, subscriptions, dialogs and update screens use the same palette. Traffic charts show up to 48 measured samples in each direction and clear after disconnection. The server table includes subscriptions, protocols, favorites and full-color ping results; card layout remains available. Existing settings adopt blue once, and subsequent custom accent choices persist. See [design and asset provenance](docs/DESIGN.md).

## Version 0.1.10 · Updates

Version 0.1.10 shows an in-app update popup with **Update / Not now**, release notes and animated download/verification progress. Not now defers that version until the next launch; Settings → Updates can reopen it. After Windows approval, Setup upgrades in place and restarts the app as administrator under the same account. Other-admin credentials fall back to the original user's session to retain access to their encrypted settings. Subscriptions, rules, settings and the helper owner are preserved. See [publishing updates](docs/UPDATES.md). Version 0.1.9 can install 0.1.10 through its existing Updates page; subsequent releases use the new popup.

Ping results retain their green/orange/red colors while busy, and previous measurements remain until replaced. The primary connection action retains hover/press feedback, keyboard focus and explicit connection/cancellation labels.

## Version 0.1.7

Home now shows live download/upload rates and totals, and the server and mode cards are clickable. Scroll down for all subscription servers, search by server/subscription, sort, favorites, individual/batch ping and refresh. The list is virtualized, and the wheel returns to the dashboard at its edges. The white-and-blue running snowman is used in the sidebar, EXE, tray and installer; its source and generation prompt are in resources/icons.

Refreshing subscriptions preserves the selected logical server, favorites and valid ping results across renaming/reordered parameters. A removed selection stays in the list instead of switching automatically. Real credential/endpoint changes apply once to the same logical selection. Recovery observes physical uplink changes and resume, ignores self-generated tunnel events, and requires two failed checks before restarting.

## Using it

1. Add Ultima's subscription URL (HTTPS recommended), direct VLESS link, or a URL returning plain/Base64 VLESS links or JSON Xray / Clash-Mihomo YAML or JSON configurations. You can also paste the subscription text. The provider URL does not need to be converted to a different format.
2. Choose a supported server. The client explicitly marks unsupported transports.
3. Open Rules, leave **By rules**, add OpenAI / ChatGPT, Claude / Anthropic and Telegram.exe.
4. Connect. A real HTTPS probe through the selected server must succeed before the UI shows Connected.

Choose **Rules → Add preset → Правила админа** to add the 42 rules from the supplied screenshots: 36 VPN and 6 Direct entries. Direct exceptions are inserted first; applying the preset again does not duplicate it. `store.supercell.com` is represented as a domain suffix because it is a website, not an executable. The two case variants of Telegram.exe from the reference list are preserved.

The rule editor supports Application, GeoSite, Domain suffix, Domain keyword, GeoIP and IP-CIDR; a name is optional. Its List button selects running/installed applications or available embedded geo sets. **Auto — selected server** follows the main selection; a specific server routes both matching traffic and DNS through that node. Missing server references require editing the rule, with no silent fallback. Direct rules do not retain a VPN server selection. Per-rule server IDs are included in profile exports, so imported profiles may need their server selections updated. 13 service GeoSite sets and 15 country GeoIP sets plus Telegram IP ranges are bundled; sources/hashes and licenses are in resources/geo.

Measured pings use green (≤100 ms), orange (101–200 ms) and red (>200 ms); unmeasured values remain muted. Logo and connection halos respect the glow setting. Modal dialogs blur their owner and restore it on close; the connection animation pauses behind a modal. Text, icon and rule-choice buttons have independent minimum sizes.

The **Россия · основные сервисы** preset adds 18 rules for important restricted services and desktop applications; [scope and sources](docs/RUSSIA-RULES.md). It is opt-in and preserves existing exceptions. Rules display **newest first**; switch to **By priority** to drag rows and change execution order. Legacy rules without timestamps keep their existing relative order. An off rule means **Direct**, not disabled. Higher execution-priority rules win. Exact process paths are used when known; an executable name is the fallback when only a name is entered. Each profile owns its ordered list and default route. Import/export is this application's JSON, without subscription secrets.

Changes to server, profile, rule, routing mode, or saved DNS settings regenerate the core configuration and reconnect. Rapid edits are coalesced into a serialized stop/start operation; edits during startup are applied afterward. Manual disconnect cancels pending reconfiguration, and stale recovery/IP/status results cannot overwrite a newer session. Applying changes closes existing connections; it does not migrate sockets. Proxy mode configures Windows' per-user system proxy on 127.0.0.1:17890 and restores the prior settings on disconnect/next startup. Per-process routing requires TUN.

Appearance settings apply immediately: four coordinated accent palettes, smooth interaction/page/sidebar animations, connection glow and an OLED black background. Motion respects the Windows animation preference and can be disabled. State-bound looping animations stop when their view is hidden, minimized or unloaded. Country flags are bundled locally from [Flagpedia / FlagCDN](https://flagpedia.net/download/api), recognizing ISO codes, emoji and Russian/English provider labels; a flag reflects the provider label, not verified geolocation. Subscriptions can be pasted directly into the inline field or added through the named-subscription dialog.
## Core and DNS

Pinned **sing-box 1.14.2** source, Windows amd64. Documentation snapshots in docs/ come from that tag. Releases rebuild sing-box and Xray with Go 1.26.8 or newer and the dependency security versions in `core/security-pins.json`, retaining the supported client features. `build.ps1` verifies upstream archives and then replaces their executables with these builds. Install Go 1.26.8+ before building; the existing local Android toolchain is also recognized. Review tagged docs, dependency advisories and configuration/traffic tests before changing pins.

- TUN captures IPv4 and IPv6; auto_detect_interface binds outbound traffic to the real uplink.
- DNS hijack and 300ms HTTP/TLS/QUIC sniffing precede the ordered user routes.
- Direct and VPN DNS are separate typed HTTPS servers. Domain DNS rules follow the user order; selective final DNS is Direct, entire-PC final DNS is VPN.
- Native Windows DNS protection uses strict_route; Docker/VM compatibility relaxes strict_route.
- GeoSite and GeoIP use trusted embedded inline rule sets, without legacy geoip/geosite fields or deprecated inbound sniff configuration. No MITM, certificate bypass, telemetry or geolocation service.
- Four methods: **HTTPS GET (recommended/default)** and HTTPS HEAD measure a small HTTPS request through an authenticated local SOCKS5 probe into an isolated real VLESS outbound. GET checks the normal HTTP request path; HEAD asks for headers. TCP measures port connection time, ICMP measures host echo response; neither proves VPN availability, and another active VPN may affect them. Results use the median of three samples. Caches are distinct by method and connection parameters, 3-minute TTL, concurrency 2 for HTTPS and 6 for TCP/ICMP. Every active measurement has one five-second deadline, including startup and all three requests; queued probes are labelled separately. Failures/timeouts are red. Click a ping on Home or a server card to recalculate it. Checks can be cancelled. Nodes never show invented latency.
- Home has one shared virtualized scroll surface for the dashboard and servers from every subscription. VPN public IP comes from api.ipify.org through a forced VPN probe inbound, irrespective of user rules. The local/private IP comes from an active physical Ethernet/Wi-Fi uplink; known virtual VPN/TUN adapters are excluded, and no second external IP service is queried. Its tooltip includes the adapter and available IPv4/IPv6 addresses. This shares only the egress IP with the IP-check endpoint. No subscription/UUID is sent to it. IP lookup runs outside the connection gate. Live speed and session totals come from actual core byte counters, including VPN and Direct routes. Samples refresh once per second; missing/stale counters show “—”, and disconnect resets them.

## Storage and security

%LOCALAPPDATA%/BebekonVPN/state.dpapi contains the whole user state protected with DPAPI CurrentUser. Connection-model mirror: runtime/connection.dpapi. Logs: logs/app.log, logs/core.log, logs/service.log. Rotation: 1MB, 3 archives. Raw core messages are not persisted, because they can contain private destinations; diagnostics intentionally disclose less detail.

Service runtime and service/core logs are in %PROGRAMDATA%/BebekonVPN, protected to SYSTEM/Administrators. The service writes its own fixed sing-box.json and optional xray.json and removes them on disconnect/core exit. It never accepts raw JSON, executable paths, arbitrary config paths or command-line arguments from the UI. Local pipe ACL allows only the installation owner and SYSTEM, denies network logons, and additionally checks the impersonated SID. The UI verifies the pipe server's PID against the registered Running own-process service using SCM query-status access. Core children belong to kill-on-close jobs. Traffic sampling uses a service-private loopback Clash API port and a new 256-bit bearer secret per session. The secret stays in service memory/protected runtime config, never IPC, user state or logs. Only aggregate counters cross IPC; no web dashboard is configured.

## Validation and current limits

Measured on Windows 11 x64: version 0.1.11 Release self-contained UI in a separate disconnected fixture before render captures, without explicit GC or Working Set trimming. The helper figure is the earlier isolated helper benchmark; actual connected TUN memory is still pending:

| State/process | Working Set | Private memory | CPU |
|---|---:|---:|---:|
| UI, disconnected idle | 172.5 MB | 130.8 MB | 0.078% visible / 0.026% hidden over 5s each |
| Helper harness, no core | 35.3 MB | 8.3 MB | 0.00% over 5s |
| Connected UI + service + core | pending | pending | pending |

The desired ≤90MB UI target is **not met**. No process is hidden or trimmed. CPU is normalized to the whole machine. Screenshot rendering allocates extra surfaces and is excluded from idle measurements. Real provider/TUN combined memory is unmeasured.

208 automated tests cover plain/Base64/Xray JSON/Clash YAML and JSON subscription parsing, stable HWID headers and device-limit errors, models, DPAPI, priority, generated config checks, actual loopback VLESS traffic, HTTP Host sniffing, helper/core crash detection, job cleanup, elevation command boundaries and service identity rejection cases. A supplied Ultima subscription was also imported live: nine supported nodes, nine configurations accepted by the official core, and a successful forced-VPN HTTPS probe through gRPC/Reality. Version 0.1.6 also verified authenticated commands and a live saved-profile HTTPS/IP probe through the installed LocalSystem helper from an ordinary UI identity. Full TUN/browser acceptance remains in docs/VALIDATION.md.

Known limits:

- XHTTP, mKCP and unfamiliar VLESS extensions are shown as unsupported; current official stable transport support is followed.
- Plain/Base64 VLESS (including XHTTP), VMess, Shadowsocks / Shadowsocks 2022, Trojan, Hysteria 1/2 links and server data in Xray/sing-box JSON and Clash/Mihomo YAML/JSON are supported. Imports retain application routes/DNS and ignore provider listeners and proxy groups. Unsupported connection options are marked on the affected node. External proxy-providers and protocols outside the supported list are not supported. Subscription downloads accept up to five redirects within the original scheme, host and port. Cross-origin redirects are blocked. HWID is app-specific, stable across updates/reinstalls on the same Windows installation, and sent only to HTTPS subscription endpoints (or loopback test endpoints).
- TLS ECH hides SNI; encrypted names cannot be sniffed. Browser DoH plus ECH can prevent domain selection. No promise to infer names from arbitrary encrypted traffic.
- The basic Telegram preset covers websites; the admin preset also includes Telegram.exe and the official Telegram IP ranges. Process DNS from the Windows DNS Client service cannot always be attributed to the original program; use TUN and domain rules alongside process rules where needed.
- Domain-only routing does not cover hard-coded IPs without an observable hostname. Add IP/subnet or application rules.
- Windows resumes normal routing after a core crash unless a WFP policy is active. See the [Windows routing and WFP validation notes](docs/WINDOWS-ROUTING-ANALYSIS.md).
- RAM targets are goals; any missed target is reported, without trimming Working Sets or hiding processes.
- Sleep/wake and availability changes trigger status/probe verification and a controlled reconnect when needed. Physical adapters, DoH/ECH behavior, UAC installation, upgrade and clean-machine testing need the manual matrix.
- Unsigned personal build: no Authenticode signing key was provided.
- UI Russian/English navigation is supported; some validation/detail strings currently remain Russian.

The optional XHTTP companion uses Xray 26.3.27 source with the dependency security pins above; its MPL-2.0 license is included in core/LICENSE-Xray. Xray is started only for XHTTP. sing-box is GPLv3; its license is distributed in core/LICENSE. Release source archives include the modified module manifests and Android bridge. If redistributing the application/core, provide corresponding sources and comply with dependency licenses. This repository is provided under GPL-3.0-or-later (LICENSE).

See [the security audit](docs/SECURITY-AUDIT.md) for findings, attack scenarios, verification and unresolved limits. Unsafe TLS certificate bypass and subscription-supplied certificate-file plugin options are rejected at connection time, including old saved configurations. Non-loopback subscription downloads require HTTPS. These controls do not make an untrusted VPN provider trustworthy.
