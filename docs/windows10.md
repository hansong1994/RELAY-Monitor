# RELAY 界标 2.21.0 · Windows 10 兼容测试说明

[下载安装包](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.21.0/Relay-Setup-2.21.0-x64.exe) · [SHA-256 校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.21.0/Relay-Setup-2.21.0-x64.exe.sha256.txt) · [2.21.0 发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.21.0) · [完整使用指南](https://github.com/hansong1994/RELAY-Monitor/blob/v2.21.0/docs/guide.md)

**2.21.0 为正式版，Windows 10 22H2 x64 仍处于兼容测试阶段。** 它和 Windows 11 x64 共用 `Relay-Setup-2.21.0-x64.exe`。安装向导显示检测到的 Windows 版本，程序自动选择界面效果。Windows 10 实机上的任务栏、玻璃合成与传感器仍待验证。暂未提供 32 位或 ARM64 原生版本。

## 安装与确认

1. 按 **Win + R**，输入 `winver`。本版主要针对 Windows 10 22H2（内部版本 19045）。在「设置 → 系统 → 关于」确认系统类型为 x64。旧版 Windows 10 和 LTSC 的行为可能不同。
2. 如已安装旧版，先右键托盘图标选择「退出 RELAY」。在安装包目录运行 `Get-FileHash .\Relay-Setup-2.21.0-x64.exe -Algorithm SHA256`，与同版本的 `.sha256.txt` 比对。安装包尚未签名。
3. 打开安装包。点「浏览」选择父文件夹，向导会自动补上 `RelayMonitor`。也可以输入完整路径，如 `D:\应用\RelayMonitor`。首次安装和迁移请选择本地磁盘上的新目录或空目录。核对所需空间和可用空间后，首次安装点「立即安装」，[更换安装盘](guide.md#更换安装盘)点「迁移并更新」。原地升级保留原目录，点「更新安装」即可。个人资料和测温服务仍保留在原位置。
4. 启动 RELAY，打开「设置 → 常规与提醒」，在左侧查看「Windows 10 兼容模式」与内部版本号。首次若只查看性能读数，可以跳过测温。需要温度时，到「设置 → 测温与显卡」启用后台测温，按提示确认管理员授权和可选的 PawnIO 驱动安装。硬件没有提供读数时显示 `NA`。

Windows 10 22H2 [自带 .NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)。无需单独下载 TranslucentTB 或 LibreHardwareMonitor。基础监控可以离线使用。

## 两套系统的外观设置

| 功能 | Windows 10 22H2 | Windows 11 |
| --- | --- | --- |
| 整条任务栏 | 使用经典任务栏的原生窗口效果，「系统模糊」控制开关，透明度和色调独立可调 | 原生 XAML 任务栏使用内置 ExplorerTAP，可调 0–60 px 模糊半径 |
| 主面板 | 实色、普通模糊或亚克力。移动时可暂时切换为普通模糊 | 依据系统版本使用已有系统背景或兼容效果 |
| MINI、天气卡片、便笺和开始菜单 | 系统背景磨砂分档。0% 关闭，1–50% 普通模糊，51–100% 优先亚克力。透明度可连续调节 | 保留原有合成层与强度调节 |
| 灵动岛 | 保留等高线、角色头像、歌词和液态玻璃，使用独立的窗口绘制 | 同左 |

「任务栏 → 整条任务栏 → 系统原样」可撤销任务栏美化，保留性能数据条。Win10 的模糊开关与 Win11 的模糊半径分别保存。两者的预览都用插画示意，桌面实际效果取决于系统和显卡。

[查看任务栏设置预览](images/taskbar-win10.png)。该界面来自 [2.16.0 兼容测试版](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.16.0) 在 Windows 11 上模拟的 Win10 分支，供查找设置时参考。

## 实机检查与故障处理

- **任务栏**。先用主屏底部的横向任务栏。打开或关闭应用，检查数据条能否避开搜索框、应用组与通知区。没有足够空间，或无法确认图标位置时，数据条和悬浮入口可能隐藏。尝试减少指标、收起搜索框或切换「开始菜单 → 按钮位置 → 系统图标」。系统图标可在应用间拖动，固定和排序由 Windows 管理。
- **桌面工具与缩放**　分别拖动 MINI、天气卡片顶边和便笺标题，在不同缩放的显示器间移动。重启 RELAY 后检查位置。拔掉副屏后如需找回某张卡片，可在「桌面工具 → 位置与层级」单独重置。托盘菜单中的「重置桌面工具位置」会重置三个窗口。
- **玻璃和读数**　在「桌面工具」选择「横向数据条」，开启[外设电量](guide.md#外设电量)，检查超出四列的读数是否自动换行。将磨砂依次设为 0%、30%、75%，独立调整透明度。高对比度或显卡不支持时，程序优先保证文字可读。
- **远程桌面**。实时画面折射默认关闭。远程会话或采样不可用时可能回退到兼容材质。若只看到托盘图标，右键选择「恢复界面显示」，也可从安装目录执行 `.\Relay.exe --restore-display`。
- **退出与更新**。切换到「系统原样」或退出 RELAY 后，确认任务栏恢复。再次启动，确认各工具开关、插画、头像和磨砂设置仍在。

若遇到问题，可在 [GitHub Issues](https://github.com/hansong1994/RELAY-Monitor/issues/new) 反馈 Windows 版本、显示缩放、任务栏位置、是否使用小按钮或第三方任务栏工具，以及出现问题的步骤即可。截图前请遮挡便笺和账户信息。
