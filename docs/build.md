# 从源码构建 RELAY 2.24.1

[项目首页](../README.md) · [安装器说明](../src/Installer/README.md) · [程序使用指南](guide.md)

在 Windows 10 22H2 x64 或 Windows 11 x64 上使用 PowerShell。需要 .NET Framework 4.8 或更高版本、WPF、系统 64 位 C# 编译器和 Windows 元数据文件。仓库已包含本版本的素材、地名索引和编译依赖。下载完整源码后，常规构建无需联网。

## 构建主程序

```powershell
git clone --branch v2.24.1 --depth 1 https://github.com/hansong1994/RELAY-Monitor.git
Set-Location RELAY-Monitor
New-Item -ItemType Directory -Force -Path .\build | Out-Null
& .\src\Build.ps1 -OutFile (Join-Path $PWD 'build\Relay.exe')
```

从仓库快照 ZIP 开始时，先解压并进入包含 `src` 的目录，直接执行后两行。若下载的是发布页的 [Relay-Source-2.24.1.zip](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.24.1/Relay-Source-2.24.1.zip) 或使用安装目录中的 `Relay-Source.zip`，解压后进入 `Relay-Source`，在该目录执行 `& .\Build.ps1` 即可。

构建只生成文件，不安装驱动或测温服务。确保输出文件没有被运行中的 RELAY 占用。若改动程序集资源，请同步检查 [Build.ps1](../src/Build.ps1) 中的资源名、[头像清单](../src/Avatars/avatars.json)中的哈希和[测温组件的校验逻辑](../src/Service/BuildService.ps1)。

## 检查系统兼容性

在仓库根目录运行 `& .\src\Tests\Check.ps1`。它把测试程序、模拟配置和界面预览保存在独立临时目录。使用源码压缩包时在 `Relay-Source` 中运行 `& .\Tests\Check.ps1`。测试入口仅在指定 `-CompatibilityCheck` 的测试构建中启用。

若在 Windows 11 上核对 Windows 10 的 WinRT 接口，可将 [Microsoft.Windows.SDK.Contracts 10.0.19041.2](https://www.nuget.org/packages/Microsoft.Windows.SDK.Contracts/10.0.19041.2) 解压到本地，将其 `ref\netstandard2.0` 目录传给 `-ContractDir`。

```powershell
& .\src\Tests\Check.ps1 -ContractDir '.\artifacts\win10-sdk\contracts\ref\netstandard2.0'
```

测试覆盖系统版本边界、磨砂档位、多屏任务栏布局、外设报告解析、MINI 横向换行、便笺迁移和桌面卡片位置。测试程序模拟 Windows 10（19045）和 Windows 11（22621）两条代码路径，分别离屏渲染设置页与个人终端。

[环形终端测试](../src/Tests/CompatibilityTests.cs) 在 5 个视角和 3 个滚动位置下，用 WPF 相机的实际投影核对圆盘、卡片与底部按钮的弧线，并检查卡片点击区域。测试还覆盖 5–10 枚棋子的间距、编辑快捷入口、搜索、切换经典终端和保存动效设置。可对照测试目录里的 `*-terminal-orbit.png`、`*-terminal-tilted.png` 和 `*-terminal-classic.png` 查看效果。

Windows 10 22H2 x64 仍处于兼容测试阶段。WinRT 引用检查和离屏渲染无法验证 Explorer、DWM、显卡驱动或真实硬件传感器。

已在 Windows 11 双屏桌面验证三个窗口的跨屏摆放。插拔副屏和分辨率切换使用模拟测试。实机检查时，建议给主副屏设置不同的缩放比例，并检查以下两项。

- [桌面布局](guide.md#分别摆放三个窗口)　分别在单屏和双屏下摆放三个窗口，切换分辨率、断开再接回副屏，检查窗口边界、重叠和位置恢复。重启程序后再次切换，确认重置某种布局不影响另一种。
- [多屏任务栏](guide.md#多屏任务栏)　让 Windows 在两块屏幕上都显示横向任务栏，检查「同步到副屏」开关、每屏图标避让、前台全屏时的隐藏范围，以及退出后的任务栏外观。另见 [Windows 10 实机检查](windows10.md)。

## 生成安装包并做隔离测试

在完整的 Git 工作副本根目录运行以下命令。打包脚本要求 `src` 的改动已经提交，这样安装器内的源码和实际编译输入来自同一个提交。

```powershell
& .\scripts\Build-Release.ps1 -Test
```

脚本从 `HEAD:src` 归档并解压源码，再构建主程序、卸载器和安装器。每次输出位于独立的 `artifacts\2.24.1-提交号-时间\` 目录，包含主程序、`Relay-Source.zip`、安装包和 SHA-256 文本。省略 `-Test` 可以只构建。

`-Test` 会在隔离目录中运行系统兼容性测试、校验安装载荷，验证自定义安装目录、原位更新、迁移、失败回滚、快捷方式、卸载保护和安装界面渲染。测试不启动安装入口，不在实际桌面创建快捷方式，也不测试真实机器的驱动兼容性。只对自己信任的安装包运行测试。

下载 [2.24.1 安装包](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.24.1/Relay-Setup-2.24.1-x64.exe) 后，请与[同版本的 SHA-256 校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.24.1/Relay-Setup-2.24.1-x64.exe.sha256.txt)比对。本地重编译的安装包可能具有不同的 SHA-256，请使用构建脚本同时生成的校验文件。

## 仓库结构

| 位置 | 内容 |
| --- | --- |
| [src](../src) | 2.24.1 正式版源码。入口为 [Program.cs](../src/Program.cs)，设置导航见 [SettingsHub.cs](../src/SettingsHub.cs) |
| [个人终端](../src/Terminal.cs) | [设置与预览](../src/TerminalSettings.cs)、[经典布局](../src/TerminalView.cs)、[环形布局与底部按钮](../src/TerminalOrbit.cs) |
| [WPF 三维圆盘](../src/TerminalDisc.cs) | [共用投影](../src/TerminalProjection.cs)、[弧形卡片](../src/TerminalArcCard.cs)、[左侧入口](../src/TerminalPort.cs)、[右侧滚动区](../src/TerminalRail.cs)、[鼠标视差](../src/TerminalMotion.cs) |
| [src/Installer](../src/Installer) | 安装、更新、[目录迁移](guide.md#更换安装盘)和卸载程序及隔离测试 |
| [src/Service](../src/Service) | 可选硬件测温服务及其安装工具 |
| [src/ThirdParty](../src/ThirdParty) | 第三方组件、地名数据、来源、许可及上游源码 |
| [src/Gallery](../src/Gallery) 与 [src/Avatars](../src/Avatars) | 内置插画与头像 |
| [scripts/Build-Release.ps1](../scripts/Build-Release.ps1) | 从当前提交生成安装包和校验文件 |

项目代码与第三方组件、图像资源适用的许可范围见[项目说明](../README.md)。
