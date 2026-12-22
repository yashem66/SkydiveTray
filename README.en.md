<h1 align="center">Skydive Tray</h1>

<p align="center"><a href="./README.md">简体中文</a> · <strong>English</strong></p>

<p align="center">Choose a proxy node for Skydive, check UDP replies, and switch routing on or off from the Windows tray.<br><strong>Requires Clash Verge Rev in Service Mode and a UDP-capable node.</strong></p>

<p align="center">
  <a href="https://github.com/yashem66/SkydiveTray/releases/latest"><strong>Download for Windows x64</strong></a> ·
  <a href="#runtime-requirements">Requirements</a> ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#build-from-source">Build from source</a> ·
  <a href="./LICENSE">MITNC-1.0</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="./docs/images/preview-dark.png">
    <img src="./docs/images/preview-light.png" width="844" alt="Skydive Tray panel and tray menu showing the network switch, node quality and sign-in option">
  </picture>
  <br>
  <sub>The app UI is in Simplified Chinese. The node name and test results are examples.</sub>
</p>

## Why this project exists

Skydive opened, but text tasks stayed pending and voice stalled at “Starting voice…”. In the original test, HTTPS traffic reached the proxy. Even a text-only task produced requests to UDP port 3478 with no replies. Once that traffic went through a UDP-capable proxy node, both text and voice worked.

Skydive Tray turns that setup into an unofficial Windows utility. It loads temporary rules into Clash when you turn the switch on. When you turn it off, it restores routing from the current profile so that subscription updates carry over.

## Runtime requirements

The release ships as one EXE. It uses the Clash Verge Rev Windows service to control the copy of Mihomo installed with Clash Verge Rev. A standalone Mihomo instance or a proxy port alone cannot provide that integration.

| Dependency | What to check |
| --- | --- |
| Windows x64 | Install the [.NET Framework 4.8 runtime](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) or a compatible later version. The release runs without the .NET SDK. |
| Skydive | Skydive must already be installed and able to open. Installation and sign-in are separate from this tool. |
| [Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev) | Use the default installation paths. Enable **Service Mode** so the service starts its bundled Mihomo v1.x core. |
| Clash profile | Select **Rule** mode and enable a local mixed port. Turn off **Allow LAN** and the regular **TUN** switch. If the last rule targets a `Final` group, it must resolve to `DIRECT`. |
| Proxy node | Bring a working profile with at least one UDP-capable node. The download includes no subscriptions or nodes. |
| Windows routes | This version requires exactly one default route, over IPv4. Multiple defaults, an IPv6 default or a conflicting route to a listed destination will prevent activation. |

<details>
<summary>Service and file paths the helper checks</summary>

| Component | Expected value |
| --- | --- |
| Windows service | `clash_verge_service`, running |
| Service executable | `%ProgramData%\clash-verge-service\bin\clash-verge-service.exe` |
| Core executable | `%ProgramFiles%\Clash Verge\verge-mihomo.exe` |
| Runtime profile | `%APPDATA%\io.github.clash-verge-rev.clash-verge-rev\clash-verge.yaml` |

The helper expects exactly one matching production named pipe. It verifies that the pipe belongs to a core process started by the service. See [Core.cs](./Core.cs) for the checks.

</details>

## Quick start

1. Load a profile in Clash Verge Rev and check the requirements above. **Leave the regular TUN switch off.** The helper creates its own temporary TUN when needed.
2. Download `SkydiveTray.exe` and `SHA256SUMS.txt` from [Releases](https://github.com/yashem66/SkydiveTray/releases/latest). The EXE is unsigned. Run `Get-FileHash .\SkydiveTray.exe -Algorithm SHA256` in PowerShell from the download folder and compare the hash with the checksum file.
3. Keep the EXE in a stable folder such as `%LOCALAPPDATA%\Programs\SkydiveTray`. Launch it and look for **Clash 已连接** (Clash connected).
4. Click **代理节点** (Proxy node). By default the helper looks for `AI` first, then `Proxies` and other supported groups. You can also pin a node. Choose **开始测速** (Run test) to see UDP replies, latency and jitter.
5. Turn on the top switch. When it reads **已开启** (On), send a short text task in Skydive to confirm it works. Turn the switch off when done, or right-click the tray icon and select **退出并恢复网络** (Exit and restore).

Closing the panel leaves the helper in the tray. Toggle **开机自启** (Start at sign-in) from the **…** menu or the tray menu. It starts only the tray icon for the current Windows user. Routing stays manual and has no session timer.

## What traffic is affected

![Skydive Tray supplies temporary rules to Clash Verge Rev. Mihomo forwards matching traffic to the selected node.](./docs/images/routing-en.png)

- **UDP 3478** matches by destination address and port. The [address snapshot](./voice.txt) bundled with v1.0.3 contains 859 IPv4 addresses. Updating a node subscription does not change this list. Other applications using those destinations may also be affected.
- **TCP 443** depends on Mihomo identifying the process as `Skydive.exe`. A separate rule covers public HTTPS connections from that process that already reach Clash.
- **Other traffic entering the temporary TUN** is rejected to prevent routing loops. The helper checks the default route, but cannot guarantee per-app isolation. Reloading a profile or switching nodes can interrupt active connections.

## Troubleshooting

<details>
<summary><strong>Clash shows as disconnected or the switch will not turn on</strong></summary>

Open **连接诊断** (Connection diagnostics). The helper verifies the local service, core process, named pipe and active configuration. Portable builds, custom installation paths and multiple running cores may fail these checks. After a profile update, let Clash finish loading before retrying.

</details>

<details>
<summary><strong>Why can a task still stall after a 10/10 UDP test?</strong></summary>

The optional test sends ten STUN probes to `stun.cloudflare.com` through the selected node and attempts a TLS handshake with `chatgpt.com`. A 10/10 result means the test endpoint answered every probe. Open **连接诊断** while Skydive is in use to check for two-way traffic to the actual real-time destinations. Some dynamic nodes and chained proxies cannot be tested individually.

</details>

<details>
<summary><strong>What happens when I update a profile, replace the EXE or uninstall?</strong></summary>

The helper rereads the active profile. If a pinned node disappears, it tries to follow an available group. To update, exit from the tray and replace the EXE at the same path. To uninstall, turn off **开机自启**, exit and remove the EXE and shortcut. A companion process attempts cleanup after an unexpected exit. If the temporary rules remain, reload the active profile in Clash Verge Rev.

</details>

## Build from source

Only developers need these tools. Use x64 Windows, PowerShell, the [.NET Framework 4.8 Developer Pack](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) and a .NET SDK with Roslyn. The build has been verified with .NET SDK 9.

Run this command from the repository root to produce `SkydiveTray.exe`.

```powershell
.\build.ps1
```

The script first looks for `tray.ico` in the repository root, then tries the local Skydive installation. You can supply an icon with `.\build.ps1 -IconPath .\my-icon.ico`. The first build downloads YamlDotNet 16.3.0 from NuGet unless the package is cached. The script verifies the hashes and embeds the DLL and its [license](./lib/YamlDotNet-LICENSE.txt) in the EXE.

[Build script](./build.ps1) · [Service and route checks](./Core.cs) · [Rule generation](./Profile.cs) · [Profile restoration](./Engine.cs) · [Node test](./Probe.cs)

## License

The original code and documentation use the [MIT + NO CLAUDE License (MITNC-1.0)](./LICENSE), identified by `LicenseRef-MITNC-1.0`. This source-available license excludes specific parties and falls outside the OSI Open Source Definition. Redistributors must preserve the notices and comply with Section 2. Section 2(c) addresses independent users' choice of tools.

[YamlDotNet](./lib/YamlDotNet-LICENSE.txt) retains its MIT license. The project license grants no rights to third-party names, icons or address data. Use an icon you have permission to redistribute when sharing a build. EXEs built from this revision onward embed both license texts under **许可协议** (Licenses) in the tray menu.
