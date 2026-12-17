# RELAY 界标

**一款采用《明日方舟：终末地》美术风格的 Windows 性能监视器。** 可以只在任务栏留两行读数，也可以在桌面放置性能小窗、天气卡片和便笺，让灵动岛轮播外设电量。Windows 自带的开始菜单和 Win 键照常使用。

**[下载 RELAY 2.24.1 正式版 · Windows x64](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.24.1/Relay-Setup-2.24.1-x64.exe)**　[SHA-256 校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.24.1/Relay-Setup-2.24.1-x64.exe.sha256.txt)　[源码 ZIP](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.24.1/Relay-Source-2.24.1.zip)　[发布说明](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.24.1)

Windows 11 x64 和 Windows 10 22H2 x64 共用一个安装包。**Windows 10 仍处于[兼容测试阶段](docs/windows10.md)**，程序会自动切换到经典任务栏和兼容磨砂效果。Win10 实机显示与测温仍待验证。

[使用指南](docs/guide.md) · [权限与联网](docs/privacy.md) · [从源码构建](docs/build.md)

## 2.24.1 新增环形终端

点击任务栏上的 **RELAY 图标**，就能从地形盘打开常用应用、看系统负载或进入工具设置。左右卡片和底部两个黄色按钮沿圆盘弧线排列，移动鼠标时保持贴合。

[![环形终端示例，中央为十枚应用棋子，左右为系统功能和快捷入口，底部可打开进程管理与资源详情](docs/images/terminal-224.png)](docs/images/terminal-224.png)

- **打开应用**　点击中央的应用棋子，或直接输入名称搜索。地形图可放 5–10 枚棋子。
- **更换快捷入口**　右键右侧任意一格即可更换应用。继续向下滚动，还能打开桌面工具、任务栏、灵动岛等八个设置入口。
- **查看性能**　点顶部 CPU、GPU 或内存读数查看详情。点下方黄色按钮打开进程管理或资源详情。
- **切换布局**　在主面板按 **Ctrl + 8**，进入「开始菜单 → 终端样式」选择「环形终端」或「经典终端」。两种布局共用十个快捷入口。关闭「菜单动效」可保留环形布局并关闭视差和开合动画。

升级时先退出旧版，运行新安装包并选择「更新安装」。原有设置、快捷入口、桌面布局和便笺都会保留。[查看开始菜单设置](docs/images/terminal-settings-224.png) · [个人终端使用说明](docs/guide.md#开始菜单个人终端)

## 2.23.0 按屏幕配置记住桌面布局

**MINI、天气卡片和便笺各自记住位置。** RELAY 会根据分辨率、缩放比例和主副屏排列自动切换布局。拔掉副屏后，三个窗口会回到可用桌面内，遇到重叠会尽量就近错开。此时调整单屏布局不会影响双屏布局，接回原来的副屏后，窗口会回到双屏时的位置。

升级可沿用原有设置。直接[拖动三个窗口](docs/guide.md#分别摆放三个窗口)即可保存位置。重置单个窗口或整套桌面工具时，只会更改当前屏幕配置的布局。

![桌面工具设置中的三个位置重置按钮，分别用于 MINI、天气卡片和便笺](docs/images/desktop-223.png)

## 2.22.0 支持多屏任务栏

**「任务栏 → 同步到副屏」默认开启**，升级时保留已有选择。先在 Windows 的「设置 → 个性化 → 任务栏」中允许所有显示器显示任务栏。RELAY 会把已选的性能指标、等高线和液态玻璃设置应用到各屏现有的横向任务栏。关掉同步就只显示在主屏。

![RELAY 2.22.0 任务栏设置中的同步到副屏开关](docs/images/taskbar-222.png)

每块屏幕按自己的缩放比例和图标位置安排数据条。副屏没有足够的空位时，主屏仍可显示读数。开启「全屏时自动隐藏」后，只有前台全屏窗口覆盖的屏幕会收起数据条。黄色悬浮开始按钮仍只显示在主屏，原生图标由 Windows 管理。

实体双屏环境尚待验证。遇到副屏没有数据或材质效果的问题，请参阅[多屏任务栏设置与排查](docs/guide.md#多屏任务栏)。

## 选择安装盘

**首次安装**时，点「浏览」选择父文件夹，向导会自动补上 `RelayMonitor`。例如选择 `D:\应用` 后，程序会安装到 `D:\应用\RelayMonitor`。也可以直接输入完整路径。向导会显示安装所需空间和目标盘可用空间。

**已经安装在 C 盘**的用户可以直接迁移。右键托盘图标选择「退出 RELAY」，打开新版安装包，改好目录后点击「迁移并更新」。首次安装和迁移时，目标必须是本地磁盘上的新目录或空目录。原地升级时沿用原路径，点击「更新安装」即可，无需清空目录。

![2.21.0 安装向导中的目录选择和磁盘空间提示](docs/images/setup-221.png)

迁移只涉及程序文件。便笺、设置、插画和缓存仍在 `%LOCALAPPDATA%\RelayMonitor`，已安装的测温服务也留在原处。向导会尝试更新其管理的快捷方式和开机启动项。任务栏图标可能需要[重新固定](docs/guide.md#更换安装盘)。

## 桌面工具

![桌面天气和多条便笺的组合示例，内容为模拟数据](docs/images/cards-220.png)

- **分开放置**　MINI、天气卡片和便笺可以分别拖到不同显示器，松手后自动记住各自位置。想只找回一张卡片，在「桌面工具 → 位置与层级」单独重置。右键托盘图标选「重置桌面工具位置」可一起复位。
- **插画下方显示横向数据条**　在「桌面工具 → 窗口布局」切换横向或纵向。横向每行最多四列，指标和外设多时自动换行。点「选择指标 → 任务栏同款」快速配齐 CPU、GPU、网速和内存／磁盘。
- **天气与便笺**　时间、日期和天气共用一张卡片，三项可分别开关。便笺可新增、切换、编辑和删除，旧版文字会保留为第一条。
- **[外设电量](docs/guide.md#外设电量)**　可按设备选择在 MINI、任务栏、灵动岛中的显示位置。支持 ROG DELTA II、兼容的 ROG OMNI 鼠标和 Windows 能读取电量的蓝牙设备。

## 第一次使用

需要 **.NET Framework 4.8 或更高版本**，支持离线安装到当前用户。[Windows 10 22H2 已预装 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)。无需单独安装 TranslucentTB 或 LibreHardwareMonitor。

1. 下载上方的安装包和校验文件，放在同一目录。安装包未签名，Windows 可能提示未知发布者。请先核对来源与 SHA-256，校验不一致时请勿运行。
2. 打开安装包，确认安装目录和可用空间，点击「立即安装」。默认目录为 `%LOCALAPPDATA%\Programs\RelayMonitor`。
3. 双击桌面小窗，或单击托盘图标打开总览。点「工具设置」选择要保留的工具，再点卡片进入详情。
4. 需要温度读数时，在「设置 → 测温与显卡」开启后台测温。首次配置需要管理员授权，可能提示安装 PawnIO 驱动。没有传感器读数时显示 `NA`。

<details>
<summary>校验 2.24.1 安装包</summary>

在下载目录打开 PowerShell，运行以下命令。返回 `True` 表示文件与本次发布的校验值一致。

```powershell
$package = '.\Relay-Setup-2.24.1-x64.exe'
$expected = (Get-Content -LiteralPath "$package.sha256.txt" -TotalCount 1) -split '\s+'
(Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -eq $expected[0]
```

</details>

<details>
<summary>历史安装包与校验值</summary>

| 版本 | 适用系统 | 安装包 | 发布说明 |
| --- | --- | --- | --- |
| 2.23.0 · 正式版 | Windows 11 x64、Windows 10 22H2 x64（兼容测试） | [下载 2.23.0](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.23.0/Relay-Setup-2.23.0-x64.exe) | [正式发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.23.0) |
| 2.22.0 · 正式版 | Windows 11 x64、Windows 10 22H2 x64（兼容测试） | [下载 2.22.0](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.22.0/Relay-Setup-2.22.0-x64.exe) | [正式发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.22.0) |
| 2.21.0 · 正式版 | Windows 11 x64、Windows 10 22H2 x64（兼容测试） | [下载 2.21.0](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.21.0/Relay-Setup-2.21.0-x64.exe) | [正式发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.21.0) |
| 2.20.0 · 正式版 | Windows 11 x64、Windows 10 22H2 x64（兼容测试） | [下载 2.20.0](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.20.0/Relay-Setup-2.20.0-x64.exe) | [正式发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.20.0) |
| 2.16.0 · Win10 兼容测试版 | Windows 10 22H2 x64、Windows 11 x64 | [下载 2.16.0](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.16.0/Relay-Setup-2.16.0-x64.exe) | [预发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.16.0) |
| 2.15.2 · 正式版 | Windows 11 x64 | [下载 2.15.2](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/Relay-Setup-2.15.2-x64.exe) | [正式发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.15.2) |

2.22.0 及更早版本无法分别保存不同屏幕配置的桌面布局。2.20.0 及更早的安装包只支持默认目录。2.16.0 和 2.15.2 只能识别单条便笺。降级前请先[备份配置与图片](docs/guide.md#升级备份与卸载)。

**2.23.0 · 正式版**　[下载校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.23.0/Relay-Setup-2.23.0-x64.exe.sha256.txt)

```powershell
Get-FileHash -Algorithm SHA256 .\Relay-Setup-2.23.0-x64.exe
```

```text
EC9714F88993E3325B0A031EF92E95355357AFF9E27A3176CCA6D22BAF1B2B74
```

**2.22.0 · 正式版**　[下载校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.22.0/Relay-Setup-2.22.0-x64.exe.sha256.txt)

```powershell
Get-FileHash -Algorithm SHA256 .\Relay-Setup-2.22.0-x64.exe
```

```text
080BD7A155231FCB6A490665D9EE27CA85495E6A6B9AD21D119525688F4D5B4B
```

**2.21.0 · 正式版**　[下载校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.21.0/Relay-Setup-2.21.0-x64.exe.sha256.txt)

```powershell
Get-FileHash -Algorithm SHA256 .\Relay-Setup-2.21.0-x64.exe
```

```text
13546C7FB8A13BA8D3A82BF26BB19EF357E20E3DD3BA1A0588B0040D893C47F0
```

**2.20.0 · 正式版**　[下载校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.20.0/Relay-Setup-2.20.0-x64.exe.sha256.txt)

```powershell
Get-FileHash -Algorithm SHA256 .\Relay-Setup-2.20.0-x64.exe
```

```text
535537365B3E56DCDC798314A7785E96FE02C09330FA95A6969E3B98D9E9011B
```

**2.16.0 · Win10 兼容测试版**　[下载校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.16.0/Relay-Setup-2.16.0-x64.exe.sha256.txt)

```powershell
Get-FileHash -Algorithm SHA256 .\Relay-Setup-2.16.0-x64.exe
```

```text
A91D00A5E8B6CC1BE6B5A955DB958460C2B5DBFFDD50B8E10BFDE4E3F62B5022
```

**2.15.2 · 正式版**　[下载校验文件](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/Relay-Setup-2.15.2-x64.exe.sha256.txt)

```powershell
Get-FileHash -Algorithm SHA256 .\Relay-Setup-2.15.2-x64.exe
```

```text
F29F7255A79F10AAA1E1BF9D87F871ECC7B0F363565559A1A24CEF28E35A39E7
```

</details>

> **只有托盘图标，看不到窗口？** 右键托盘图标，选「恢复界面显示」。程序会停用实时画面折射，并重新显示主面板、桌面小窗和任务栏数据条。

## 四个工具，按需开启

总览提供 CPU、GPU、内存、网络、磁盘和系统状态六类数据。可从 52 项指标中选择，查看 1、5 或 15 分钟趋势，按 **Ctrl + E** 导出本次运行最近 15 分钟的采样。

| 工具 | 可以做什么 | 从哪里改 |
| --- | --- | --- |
| 桌面小窗 MINI | 看曲线或横向读数，分别摆放 MINI、天气卡片和便笺 | 桌面工具 → 窗口布局、附加工具、位置与层级 |
| 任务栏 | 双行排列占用率与温度，每秒显示活动时间占比最高的盘符 | 任务栏 → 选择指标、排列方式、显示顺序 |
| 灵动岛 | 在屏幕顶部轮播性能、笔记本电量和天气，支持网易云歌词与本地 LRC | 灵动岛 → 轮播内容、每项停留时间、网易云歌词 |
| 个人终端 | 在地图上放置 5 至 10 个常用应用，支持搜索、快捷入口、账户与电源操作 | 开始菜单 → 终端样式、菜单动效、地形图棋子 |

在主面板按 **Ctrl + 逗号** 打开设置中心，再按 **Ctrl + F** 搜索设置。比如只想在任务栏看温度，就在「任务栏 → 选择指标」中开启 CPU 温度，再把 CPU 占用率和温度排在一起。桌面小窗的显示项目不会改变。

| 桌面工具 | 任务栏 |
| --- | --- |
| [![2.20.0 桌面工具设置](docs/images/desktop-220.png)](docs/images/desktop-220.png) | [![任务栏的玻璃与数据条布局](docs/images/taskbar.png)](docs/images/taskbar.png) |
| **灵动岛** | **独立开始菜单** |
| [![灵动岛的轮播间隔和内容](docs/images/island.png)](docs/images/island.png) | [![切换终端样式、菜单动效与地形图棋子数量](docs/images/terminal-settings-224.png)](docs/images/terminal-settings-224.png) |

## 插画、头像与液态玻璃

- **插画图库**　总览与 MINI 共用一张图，可以分别缩放和移动。点击缩略图固定旧版本，勾选「跟随最新」恢复自动切换。也可拖入本地图片。
- **干员头像**　在「灵动岛 → 更换头像」按名字或代号搜索，或导入本地头像。可在每次启动时随机选择，也可在切换轮播指标时更换。
- **图标与底色**　单独设置应用图标、主面板底色和 Logo 的色相、饱和度与亮度。个人终端使用 Windows 账户头像，与灵动岛独立。
- **液态玻璃**　调整透明度、磨砂和等高线。实时画面折射为可选功能，远程桌面或串流遇到显示问题时可关闭。

| [版本插画与本地图片](docs/images/gallery.png) | [干员与本地头像](docs/images/portraits.png) |
| --- | --- |
| ![插画图库](docs/images/gallery.png) | ![干员头像选择页](docs/images/portraits.png) |

## 操作演示

[![RELAY 界标性能总览与灵动岛，点击下载 2 分 53 秒无声演示](docs/images/cover.png)](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/RELAY-2.15.2-Silent-1080p.mp4)

[下载 1080p 无声演示](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/RELAY-2.15.2-Silent-1080p.mp4)　·　[独立中文字幕](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/RELAY-2.15.2-Silent.zh-CN.srt)

视频使用 2.15.2 录制，时长 2 分 53 秒，画面已含字幕。小工具从 **00:09** 开始，插画与头像从 **01:16** 开始，独立开始菜单从 **02:16** 开始。新版环形终端、桌面布局和外设电量请参阅[使用指南](docs/guide.md)。

## 文档与反馈

- [安装、使用、升级和常见问题](docs/guide.md)
- [联网服务、本地数据和权限](docs/privacy.md)
- [构建主程序、打包和隔离验证](docs/build.md)
- [2.16.0 Win10 兼容测试版发布说明](docs/releases/v2.16.0.md) · [任务栏与磨砂差异](docs/windows10.md)
- [2.15.2 发布说明](docs/releases/v2.15.2.md) · [随安装包附带的完整说明](src/README.md)
- [提交问题](https://github.com/hansong1994/RELAY-Monitor/issues/new) 时，请附上 Windows 版本、RELAY 版本、操作步骤和预期结果。截图前请遮挡账户、便笺、城市等个人信息。

## 来源与许可

RELAY 是非官方个人桌面工具，与《明日方舟：终末地》官方无隶属关系。RELAY 程序代码采用 [GNU GPL 第 3 版](LICENSE.md)。游戏插画、角色头像、标志和商标归各自权利人所有，不随程序代码许可再授权。

- [终末地官网](https://endfield.hypergryph.com/) · [历史插画出处](src/Gallery/SOURCES.md) · [干员头像来源及校验值](src/Avatars/avatars.json)
- 环形终端的布局和滚动交互参考了 [ccdr4gon/endfield_menu](https://github.com/ccdr4gon/endfield_menu)，由 RELAY 使用 WPF 实现。
- [TranslucentTB](src/ThirdParty/NOTICE.zh-CN.md) 提供任务栏相关组件。玻璃效果参考 [Atrium Desktop](https://github.com/wynter-yaxley/atrium-desktop)，保留 [MIT 许可](src/ThirdParty/Atrium/LICENSE.txt)。
- [LibreHardwareMonitor](src/ThirdParty/LibreHardwareMonitor/NOTICE.zh-CN.md) 提供硬件传感器支持，驱动安装由 [PawnIO](https://pawnio.eu/) 完成。
- 天气数据来自 [Open-Meteo](https://open-meteo.com/)，地名索引基于 [GeoNames](src/ThirdParty/GeoNames/README.md) 加工。详见 [数据来源与使用范围](docs/privacy.md)。
