<h1 align="center">Skydive Tray</h1>

<p align="center"><strong>简体中文</strong> · <a href="./README.en.md">English</a></p>

<p align="center">在 Windows 托盘里为 Skydive 选节点、测延迟、开关实时连接。<br><strong>需要 Clash Verge Rev 服务模式和支持 UDP 的节点。</strong></p>

<p align="center">
  <a href="https://github.com/yashem66/SkydiveTray/releases/latest"><strong>下载 Windows x64 版</strong></a> ·
  <a href="#requirements-zh">运行依赖</a> ·
  <a href="#quick-start-zh">快速开始</a> ·
  <a href="#build-zh">从源码构建</a> ·
  <a href="./LICENSE">MITNC-1.0</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="./docs/images/preview-dark.png">
    <img src="./docs/images/preview-light.png" width="844" alt="Skydive Tray 主面板和托盘右键菜单，显示连接开关、节点质量和开机自启">
  </picture>
  <br>
  <sub>主面板与托盘菜单 · 节点名称和测速结果均为示例</sub>
</p>

## 项目背景

Skydive 能打开，文字任务却一直转圈，语音也停在「Starting voice…」。当时 HTTPS 已经走了代理，但即使只发文字，也能看到 Skydive 向 UDP 3478 端口发送请求却收不到回包。让这部分流量经过支持 UDP 的节点后，文字和语音都恢复了。

为了省去每次手动改规则和恢复配置的步骤，我们把这套设置做成了非官方托盘工具 Skydive Tray。打开开关时，助手为 Clash 加载临时规则。关闭时，助手按最新配置恢复路由，保留期间的订阅更新。

<a name="requirements-zh"></a>

## 运行依赖

发行版只有一个 EXE。它通过 Clash Verge Rev 的本机服务控制内核，单独运行 Mihomo 或只提供一个代理端口都不够。

| 依赖 | 使用前检查 |
| --- | --- |
| Windows x64 | 需要 [.NET Framework 4.8 运行时](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) 或兼容的更高版本。直接运行发行版无需安装 .NET SDK。 |
| Skydive | 已安装且能正常打开。助手不负责安装或登录 Skydive。 |
| [Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev) | 使用默认安装路径，开启**服务模式**，由服务运行随附的 Mihomo v1.x 内核。 |
| Clash 配置 | 使用**规则模式**，启用本机混合端口，关闭**局域网共享**和**常规 TUN**。若末条规则指向 `Final` 分组，该组须指向 `DIRECT`。 |
| 代理节点 | 自备包含 UDP 节点的可用配置。助手不提供订阅或节点。 |
| Windows 路由 | 当前版本要求只有一条默认路由，且为 IPv4。多条默认路由、IPv6 默认路由或与目标地址重叠的专用路由都会阻止启用。 |

<details>
<summary>查看助手检查的服务与文件路径</summary>

| 组件 | 预期值 |
| --- | --- |
| Windows 服务 | `clash_verge_service`，状态为运行中 |
| 服务程序 | `%ProgramData%\clash-verge-service\bin\clash-verge-service.exe` |
| 内核程序 | `%ProgramFiles%\Clash Verge\verge-mihomo.exe` |
| 运行配置 | `%APPDATA%\io.github.clash-verge-rev.clash-verge-rev\clash-verge.yaml` |

助手会查找唯一匹配的本地命名管道，并验证该管道属于上述服务启动的内核进程。具体检查见 [Core.cs](./Core.cs)。

</details>

<a name="quick-start-zh"></a>

## 快速开始

1. 在 Clash Verge Rev 里加载配置，按上表检查服务模式和节点。**常规 TUN 保持关闭**，助手会按需创建临时 TUN。
2. 从 [Releases](https://github.com/yashem66/SkydiveTray/releases/latest) 下载 `SkydiveTray.exe` 和 `SHA256SUMS.txt`。程序未签名，可在下载目录用 PowerShell 执行 `Get-FileHash .\SkydiveTray.exe -Algorithm SHA256`，将结果与校验文件比对。
3. 将 EXE 放到固定目录，例如 `%LOCALAPPDATA%\Programs\SkydiveTray`。双击启动，确认面板显示 **Clash 已连接**。
4. 点击**代理节点**。默认优先跟随 `AI`，其次是 `Proxies` 等分组。也可以手动指定节点。点击**开始测速**查看 UDP 回包、延迟和抖动。
5. 打开顶部开关，看到**已开启**后，在 Skydive 发一条简短的文字任务确认连接。用完后关闭开关，或右键托盘图标选择**退出并恢复网络**。

关闭面板后，助手继续在托盘运行。面板的「…」和托盘右键菜单都可以切换**开机自启**。当前用户登录时只启动托盘，网络开关仍由你手动控制，没有定时关闭。

## 哪些流量会受影响

![助手向 Clash Verge Rev 下发临时规则，Mihomo 将匹配的连接转发到所选节点](./docs/images/routing-zh.png)

- **UDP 3478** 按目标地址和端口匹配。v1.0.3 内置的 [地址快照](./voice.txt) 有 859 个 IPv4 地址，独立于节点订阅。其他应用访问相同地址时也可能受影响。
- **TCP 443** 依赖 Mihomo 将连接识别为 `Skydive.exe`。助手还会为已进入 Clash 的该进程公网 HTTPS 连接添加规则。
- **其余进入临时 TUN 的流量**会被拒绝，以免形成路由循环。助手会核对默认出口，但无法保证按进程完全隔离。重载配置或切换节点可能短暂中断连接。

## 常见问题

<details>
<summary><strong>显示「Clash 未连接」或开关无法开启</strong></summary>

先打开**连接诊断**。助手会核对本地服务、内核进程、命名管道和当前配置。便携版、自定义安装路径或多个内核实例可能无法通过检查。配置刚更新时，等 Clash 加载完成再试。

</details>

<details>
<summary><strong>UDP 回包 10/10，为什么任务仍可能卡住？</strong></summary>

测速通过所选节点向 `stun.cloudflare.com` 发送 10 次 STUN 探测，并尝试与 `chatgpt.com` 建立 TLS 连接。10/10 只表示测试目标回复了全部探测。使用 Skydive 时再打开**连接诊断**，查看实时目标是否有双向流量。部分动态节点和链式代理无法单独测速。

</details>

<details>
<summary><strong>更新订阅、更换版本或卸载时怎么处理？</strong></summary>

助手会重新读取当前配置。手选节点消失时，会尝试回到可用分组。更新程序前先从托盘退出，再原位替换 EXE。卸载前先关闭**开机自启**，退出后删除 EXE 和快捷方式。异常退出时，辅助进程会尝试清理临时规则。若未恢复，请在 Clash Verge Rev 中重载当前配置。

</details>

<a name="build-zh"></a>

## 从源码构建

仅开发者需要以下工具。使用 Windows x64、PowerShell、[.NET Framework 4.8 Developer Pack](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) 和带 Roslyn 的 .NET SDK。已用 .NET SDK 9 构建验证。

在仓库根目录运行以下命令，输出为 `SkydiveTray.exe`。

```powershell
.\build.ps1
```

脚本优先使用仓库根目录的 `tray.ico`，否则尝试读取本机已安装的 Skydive 图标。也可通过 `.\build.ps1 -IconPath .\my-icon.ico` 提供自己的图标。首次构建需要从 NuGet 下载 YamlDotNet 16.3.0，或预先缓存对应包。脚本校验哈希后将 DLL 和[许可文本](./lib/YamlDotNet-LICENSE.txt)嵌入 EXE。

[构建脚本](./build.ps1) · [服务与路由检查](./Core.cs) · [规则生成](./Profile.cs) · [配置恢复](./Engine.cs) · [测速实现](./Probe.cs)

## 许可协议

本项目的原创代码和文档采用 [MIT + NO CLAUDE（MITNC-1.0）](./LICENSE)，自定义 SPDX 标识为 `LicenseRef-MITNC-1.0`。这是一份带有特定主体限制的源码可用许可，不符合 OSI 的开源定义。再分发时须保留许可声明并遵守第 2 条。独立第三方使用工具的条件见第 2(c) 条。

[YamlDotNet](./lib/YamlDotNet-LICENSE.txt) 保留原有 MIT 许可。项目许可不授予第三方名称、图标或地址数据的权利。分发自编译版本时，请使用获准分发的图标。自本次许可变更起，新构建的 EXE 将两份许可嵌入程序，可通过托盘菜单的**许可协议**查看。
