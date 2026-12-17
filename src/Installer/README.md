# RELAY 2.24.1 安装程序

这是独立的 C# / WPF 安装向导，支持 Windows x64 当前用户安装。构建和安装过程均无需下载文件，不依赖外部打包器。主程序首次配置可选测温功能时需要单独确认管理员授权和可能出现的驱动提示。

## 构建

在允许执行项目脚本的 Windows 10 22H2 x64 或 Windows 11 x64 环境中使用 PowerShell。需要系统自带的 .NET Framework 4.8、WPF、64 位 C# 编译器以及源码根目录中的 `Relay.ico` 和 `Endfield.svg`。在源码根目录执行下列命令。请先准备好与本版本一致的程序、中文说明、GPL 第 3 版许可和含完整上游材料的源码归档，所有输入和输出路径都用绝对路径。

```powershell
$root = (Get-Location).Path
$release = Join-Path $root 'release'
$setup = Join-Path $release 'Relay-Setup-2.24.1-x64.exe'
$inputs = @{
    AppPath = Join-Path $release 'Relay.exe'
    ReadmePath = Join-Path $root 'README.md'
    LicensePath = Join-Path $root 'LICENSE.md'
    SourcePath = Join-Path $release 'Relay-Source.zip'
    OutFile = $setup
}
& .\Installer\BuildInstaller.ps1 @inputs
```

`SourcePath` 在脚本中为可选参数。发布单文件安装包时建议始终提供完整源码归档，并避免把生成的安装包再次写入源码归档。编译器把各文件原样嵌入安装器，脚本输出成品 SHA-256。文件清单用于校验内容完整性，安装器没有附加 Authenticode 发布者签名。发布前请核对输入文件版本，脚本不会改写主程序。

## 隔离测试

```powershell
& .\Installer\TestPackage.ps1 -InstallerPath $setup -SandboxPath (Join-Path $release 'checks')
```

测试只用于自己构建的可信安装包。工具会加载安装器程序集，在指定路径下建立新的 `verify-<GUID>` 目录，不调用安装入口。测试程序和主安装器共用 `InstallPath.cs`、`Deploy.cs` 和 `Links.cs`。

- 解包并逐项验证 SHA-256，生成 `SHA256.txt`。
- 模拟旧版本覆盖、文件修改冲突回滚、卸载前回滚、卸载时保留陌生文件和已修改说明。
- 用 Windows 的 WScript.Shell COM 组件在测试目录创建中文快捷方式，验证目标、回滚和移除。
- 覆盖中英文路径、空格、可用空间不足、目录冲突、迁移失败回滚、快捷方式更新与自定义路径卸载。
- 离屏渲染安装、更新、迁移和卸载界面，共七张 PNG。
- 不写用户安装注册表，不创建真实桌面或开始菜单快捷方式，不运行或退出 RELAY。此测试不代替真实系统安装、卸载入口、程序启动和运行中卸载器自身移动的端到端测试。

## 安装与卸载行为

- 默认安装到 `%LOCALAPPDATA%\Programs\RelayMonitor`。安装内容为 `Relay.exe`、`README.md`、`LICENSE.md`、可选的 `Relay-Source.zip`，以及单独的小型 `Uninstall.exe`。
- 新装和迁移可以手动输入完整的本地路径，或点「浏览」选择父文件夹。浏览时会自动补上 `RelayMonitor`。请选择可写的新文件夹或空文件夹，避开盘根、网络路径、链接目录和个人资料目录。向导会估算所需空间并检查目标盘剩余空间。
- 升级前从托盘退出 RELAY。向导默认带出安装记录中的路径，点击「更新安装」可原地升级。同名陌生文件或已修改的程序文件会阻止覆盖。
- 改选其他文件夹后点击「迁移并更新」。向导在目标盘暂存并校验新程序，更新受管理的快捷方式和匹配旧路径的登录启动项。原目录只移除清单内哈希一致的文件，修改过的文件和无关文件会保留。失败时尝试回滚两处目录、快捷方式和安装记录。异常断电时应检查两处目录中保留的 `.old` 备份。固定到任务栏的图标可能需要手动重新固定。
- 用户设置、便笺、图片、缓存和共享测温服务不随安装目录迁移。
- 始终创建当前用户的开始菜单快捷方式。可在向导中取消桌面快捷方式或安装后的启动选项。完成后打开程序会传入 `--setup`。
- Windows 已安装应用记录位于 `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Relay.Monitor`。卸载仅清理此安装记录和对应的文件、快捷方式。只在登录启动项准确指向本安装路径时才移除该项。
- 卸载保留个人资料和共享测温服务。先在测温页移除服务可以同时清理服务文件。共享驱动不会自动移除。Windows 会占用正在执行的程序文件。同盘卸载时，小型卸载程序会移入用户临时目录。跨盘时会先在用户临时目录校验并启动卸载器副本，仍需点击「确认卸载」。临时文件可随系统临时文件一起清理。

## 许可

安装程序及配套构建、测试脚本与 RELAY 程序代码一致，采用 GNU GPL 第 3 版。请参阅源码根目录的 `LICENSE.md` 以及各上游组件目录中的许可和来源说明。品牌图标、插画等素材遵循各自的授权条款，代码许可不改变相关权利归属。
