<p align="center">
  <img src="assets/proxy-browser.svg" width="88" height="88" alt="Proxy Browser">
</p>

<h1 align="center">Proxy Browser</h1>

<p align="center">Windows 浏览器环境管理、隐私诊断与本地开发工具</p>
<p align="center">Windows x64 · C# / .NET Framework · React / Fluent UI · <a href="LICENSE">Apache-2.0</a></p>

Proxy Browser 让你在同一台电脑上为不同项目创建独立的浏览器环境。每个环境有自己的用户数据目录，可以分别设置代理、语言、时区和网站权限。程序无需注册账号，工作区保存在本机。

![Proxy Browser 0.21 新建环境界面，使用临时示例数据](docs/环境创建021.png)

## 下载 Windows 版

在 [GitHub Releases](https://github.com/IKUNHEIHIE/proxy-browser/releases/latest) 下载同一版本的 `Proxy-Browser-版本号-win-x64.exe` 和 `SHA256SUMS.txt`。在下载目录打开 PowerShell，将下方文件名换成实际下载的版本。输出的 SHA-256 应与校验文件中该 EXE 对应的一行一致。如果不一致，请勿运行。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath '.\Proxy-Browser-0.21.0-win-x64.exe'
```

目前 EXE 未进行 Windows 代码签名。升级前请关闭所有环境并从系统托盘退出旧版。

## 首次启动

首次运行需要已安装的 Chrome 或 Edge 来打开工作台。新工作区会显示初始化向导，列出可用浏览器和可选组件。已使用过的工作区可从「版本与数据 → 打开初始化向导」进入。

- 缺少 Chromix 和 Xray-core 时会默认勾选这两项。Chrome for Testing 可按需勾选。已有组件会跳过，不会自动升级。
- 点击「一键安装并开始」后才会通过本机网络从 GitHub 或 Google 下载所选组件。安装失败可重试，也可以先进入工作台。
- 选择「稍后安装」可直接使用系统浏览器。完成或跳过后，下次启动不会再次弹出向导。

## 从源码运行

准备一台 Windows x64 电脑，安装 Chrome 或 Edge。构建脚本使用 Windows 的 .NET Framework 4.x 64 位 C# 编译器。仓库包含预构建的前端资源，首次编译无需安装 Node.js。

```powershell
git clone https://github.com/IKUNHEIHIE/proxy-browser.git
Set-Location proxy-browser
.\build.cmd release
if ($LASTEXITCODE -eq 0) { & '.\dist\Proxy Browser.exe' }
```

也可以从 GitHub 页面下载源码 ZIP，解压后在项目根目录执行最后两行。使用不带参数的 `build.cmd` 会把程序放在项目根目录。

1. 在「环境管理 → 新建环境」选择已安装的 Chrome 或 Edge，即可创建第一个环境。
2. 如果需要独立代理，在「代理管理 → 安装 Xray」检查官方版本，安装并校验后导入节点，再将节点绑定到对应环境。无需安装 v2rayN。
3. 点击「打开」启动浏览器。点击代理栏下方的链接可查看网络详情。关闭工作台后，程序会留在 Windows 系统托盘。单击蓝色 P 图标可唤回工作台，右键菜单可退出程序。

### 恢复上次的标签页

默认按环境恢复普通网页标签。直接关闭浏览器窗口或从工作台关闭环境后，下次正常打开时优先恢复上次仍打开的 HTTP 和 HTTPS 网页。已手动关闭的标签不会恢复。首次打开或没有可恢复页面时使用配置的启动页。要始终打开固定网址，请取消「编辑环境 → 启动与高级 → 下次打开时恢复上次未关闭的网页标签」。

恢复时读取当前环境自己的 Chromium 会话记录，不把浏览记录另存到工作区配置，也不随配置导出。环境资料快照仍会包含浏览器自身的会话文件。恢复会重新访问网址，使用本次启动的代理和权限设置，不恢复未提交的表单、页面内存、窗口分组或隐私窗口。浏览器内部页面、扩展页、本地文件和带账号密码的网址会跳过。强制结束进程、清理浏览数据或内核更改会话格式可能导致无法恢复。打开内核实测页或扩展页会直接进入指定页面。

## 功能指南

| 功能 | 使用说明 |
| --- | --- |
| 环境与恢复 | [分组、批量启动、独立用户目录、加密快照和配置恢复](docs/0.13本地维护.md) |
| 设备参数与权限 | [预览参数变化、查看历史、对照页面及 Worker 读数](docs/0.14参数预览与诊断.md) |
| 代理管理 | [独立安装与更新 Xray-core、批量导入、手动订阅和节点检测](docs/0.15独立代理内核.md) |
| 网络诊断 | [IPv4 和 IPv6 出口、地址变化与重复提示、DNS 和 WebRTC 检测](docs/0.16网络检测.md) |
| 图形与字体 | [0.18 自动渲染、系统字体、重启对照与存储检查](docs/0.18图形与环境诊断.md) |
| 隐私与通话 | [0.19 Canvas 保护、WebRTC 网络策略和指定 TURN 服务的 UDP 代理](docs/0.19隐私与通话.md) |
| 环境控制 | [0.20 本地端口保护、WebGPU、硬件读数与启动参数](docs/0.20环境控制.md) |
| 环境创建 | [0.21 新建流程、模板、节点预检和批量分配](docs/0.21环境创建.md) |

Chrome、Edge 和 Chrome for Testing 可用于常规测试。部分设备参数依赖可选的第三方 Chromix 内核，安装前请评估上游来源与维护风险。设备名称和 MAC 地址只在本地用于记录与调试，不修改系统或网卡。

## 隐私与使用边界

- **首次打开环境前请检查网络设置。** 出口 IP、DNS 和 WebRTC 检测默认开启，会访问 ipify、dnsleak.dev 和 Google STUN。可在「环境管理 → 网络检测」中关闭。节点定时检查默认关闭。
- 日常浏览模板默认通过 ipwho.is 按出口 IP 查询语言、受支持的时区和近似位置。选择代理后，启动预检默认通过节点访问 Cloudflare，失败时再尝试 Google。可在「网络与位置」调整这些设置。详见 [0.21 环境创建](docs/0.21环境创建.md)。
- 环境代理只配置相应浏览器，不修改系统代理或路由。系统 VPN、浏览器回环例外等仍可能影响实际路径。启动时的检测与网页加载并行，检测结果不能保证匿名或覆盖所有流量。
- 旧版「屿境」的工作区仍在 `%LOCALAPPDATA%\IsletBrowser`。节点凭据、订阅地址和快照使用 Windows 当前用户的 DPAPI 保护。环境名称、备注、启动网址等可能以明文保存。独立用户目录不能防御同一系统账号下的恶意软件。
- 仅用于合法的隐私管理、开发和经授权的测试。反馈问题时请使用临时环境复现，隐去 IP、凭据、订阅链接、Cookie 和个人资料。请勿上传工作区文件或快照。

## 开发和测试

修改前端需要 Node.js 和 npm。在 PowerShell 中运行以下命令。

```powershell
npm.cmd ci
npm.cmd test
.\build.cmd release
.\tests\maintenance.cmd
```

- `frontend/` 是 React 源码。已安装本地构建依赖时，`build.cmd` 会打包前端。提交界面变更时请同步更新 `src/app.js` 和 `src/inspect.html`。
- `src/` 包含 C# 后端、工作台资源和托盘代码。应用图标的 SVG、PNG 和 ICO 位于 `assets/`。
- `tests\tray.cmd` 使用临时工作区测试桌面窗口与托盘。完整网络和界面测试还需要独立 Xray-core、对应浏览器及其他依赖。部分测试会联网，运行前请查看相关指南和脚本。

## 自动构建与发布

[Windows 构建工作流](https://github.com/IKUNHEIHIE/proxy-browser/actions/workflows/windows.yml) 会在向 `main` 推送、提交面向 `main` 的拉取请求或手动运行时执行测试、重新编译并打包。可在运行详情的 Artifacts 下载构建包，保留 14 天。这些操作不会创建 Release。

只有推送新的 `v主版本.次版本.补丁版本` 标签才会自动发布正式版。维护者先同步 `package.json`、`package-lock.json`、`src/App.cs` 的程序集与文件版本（末尾追加 `.0`），更新界面版本并提交重新构建的前端资源。确认 `main` 构建通过后，在对应提交上执行以下命令。

```powershell
$tag = 'v' + (Get-Content -Raw package.json | ConvertFrom-Json).version
git tag -a $tag -m "Proxy Browser $tag"
if ($LASTEXITCODE -eq 0) { git push origin "refs/tags/$tag" }
```

标签构建通过版本检查后，工作流会重新核验 EXE 和 `LICENSES.txt` 的 SHA-256，再连同 `SHA256SUMS.txt` 一起发布。已有 Release 不会被覆盖。要在本地预览附件，可在完成 `.\build.cmd release` 后用 PowerShell 7 运行 `.\scripts\package-release.ps1`，文件位于 `dist/release/`。

## 许可

本项目原创代码与标志采用 [Apache License 2.0](LICENSE)。第三方组件保留各自许可，详见 [NOTICE](NOTICE) 和 [第三方组件说明](THIRD_PARTY.md)。
