# Skydive Tray

An unofficial Windows tray companion for Skydive and Clash Verge Rev. The UI is in Simplified Chinese. Signing in to Windows can start the tray icon while leaving the network switch under manual control.

## Install and use

1. Download `SkydiveTray.exe` from [Releases](https://github.com/yashem66/SkydiveTray/releases/latest). Compare its SHA-256 with `SHA256SUMS.txt`. The executable is unsigned.
2. Save it in a stable folder such as `%LOCALAPPDATA%\Programs\SkydiveTray`. Open it to show the panel. For a desktop shortcut, target this file without arguments.
3. Right-click the tray icon or open the panel's **…** menu. Toggle **开机自启** to change startup for the current Windows account. The setting uses the Windows Run key with `--tray`. Enabling it does not turn on routing.
4. Start Clash Verge Rev in service mode with Rule mode, a local mixed port, LAN sharing off, standard TUN off and the final group set to DIRECT. Choose a UDP-capable proxy. The helper follows the current AI or Proxies group by default. You can also select a node in the panel.
5. Turn on the main switch when ready. Close the panel to leave the helper in the tray. Use the switch to turn routing off, or choose **退出并恢复网络** while connected to restore the runtime configuration and exit.

There is no session timer. To update, exit the running helper before replacing the executable at the same path. To uninstall, disable sign-in startup, exit the helper and remove the executable and shortcut.

## Network scope

The switch uses the installed Clash Verge Rev service and a temporary TUN configuration. It reads the current profile without editing the subscription. The embedded `voice.txt` snapshot contains 859 IPv4 entries for [OpenAI voice services](https://openai.com/chatgpt-voice.json). UDP port 3478 traffic for these destinations and recognized Skydive HTTPS connections use the selected policy. Other traffic reaching the temporary TUN is rejected to avoid routing loops. Other applications connecting to the same addresses may be affected.

Reloading a profile can interrupt connections. A companion process attempts cleanup if the UI exits unexpectedly. If cleanup fails, reload the current profile in Clash Verge Rev. Optional node tests contact Cloudflare STUN and chatgpt.com through the tested proxy.

## Build on Windows

Requires x64 Windows with .NET Framework 4.8, the .NET Framework 4.8 targeting pack and a .NET SDK with Roslyn. From PowerShell in the repository root, run

```powershell
.\build.ps1
```

The script uses the locally installed Skydive icon if available. For a clean build without that installation, supply your own icon with `.\build.ps1 -IconPath C:\path\to\icon.ico`. It fetches and checks the pinned YamlDotNet package and produces a single `SkydiveTray.exe`. The [YamlDotNet license](lib/YamlDotNet-LICENSE.txt) is also accessible from the tray menu.
