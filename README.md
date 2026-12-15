# RELAY 界标

**一款采用《明日方舟：终末地》美术风格的 Windows 性能监视器。** 可以只在任务栏留两行读数，也可以把性能小窗、天气、便笺和灵动岛放在桌面上。各工具独立开关，Windows 自带的开始菜单和 Win 键照常使用。

## 选择下载版本

| 版本 | 适用系统 | 安装包 | 说明与校验 |
| --- | --- | --- | --- |
| **2.16.0 · Win10 兼容测试版** | Windows 10 22H2 x64、Windows 11 x64 | [下载测试版 EXE](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.16.0/Relay-Setup-2.16.0-x64.exe) | [预发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.16.0) · [兼容说明](docs/windows10.md) |
| **2.15.2 · 正式版** | Windows 11 x64 | [下载正式版 EXE](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/Relay-Setup-2.15.2-x64.exe) | [正式发布页](https://github.com/hansong1994/RELAY-Monitor/releases/tag/v2.15.2) · [正式版指南](https://github.com/hansong1994/RELAY-Monitor/blob/v2.15.2/docs/guide.md) |

Windows 10 用户请选 **2.16.0**。软件会自动启用经典任务栏和兼容磨砂效果。此版本已通过接口编译及模拟测试，Windows 10 实机显示与测温仍待验证。Windows 11 用户如希望使用正式版，请选 **2.15.2**。

[使用指南](docs/guide.md) · [权限与联网](docs/privacy.md) · [从源码构建](docs/build.md)

[![RELAY 界标性能总览与灵动岛，点击下载 2 分 53 秒无声演示](docs/images/cover.png)](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/RELAY-2.15.2-Silent-1080p.mp4)

[下载 1080p 无声演示](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/RELAY-2.15.2-Silent-1080p.mp4)　·　[独立中文字幕](https://github.com/hansong1994/RELAY-Monitor/releases/download/v2.15.2/RELAY-2.15.2-Silent.zh-CN.srt)

视频使用 2.15.2 录制，时长 2 分 53 秒，画面已含字幕。小工具从 **00:09** 开始，插画与头像从 **01:16** 开始，独立开始菜单从 **02:16** 开始。截图与视频中的读数均为演示数据。

## 第一次使用

两个版本都需 **.NET Framework 4.8 或更高版本**，支持离线安装到当前用户。[Windows 10 22H2 已预装 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)。无需单独安装 TranslucentTB 或 LibreHardwareMonitor。

1. 使用与所选版本对应的 x64 安装包。安装包未签名，Windows 可能提示未知发布者。请先在下载目录打开 PowerShell，核对 SHA-256。校验不一致时请勿运行。
2. 打开安装包，点击「立即安装」。升级前先右键托盘图标，选择「退出 RELAY」。
3. 双击桌面小窗，或单击托盘图标打开总览。点「工具设置」选择要保留的工具，再点卡片进入详情。
4. 需要温度读数时，在「设置 → 测温与显卡」开启后台测温。首次配置需要管理员授权，可能提示安装 PawnIO 驱动。没有传感器读数时显示 `NA`。

<details>
<summary>查看安装包 SHA-256 校验值和命令</summary>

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
| 桌面小窗 MINI | 拖动整组小窗，按需加上日期、时间、天气和便笺 | 桌面工具 → 选择指标、附加工具 |
| 任务栏 | 双行排列占用率与温度，每秒显示活动时间占比最高的盘符 | 任务栏 → 选择指标、排列方式、显示顺序 |
| 灵动岛 | 在屏幕顶部轮播性能、笔记本电量和天气，支持网易云歌词与本地 LRC | 灵动岛 → 轮播内容、每项停留时间、网易云歌词 |
| 个人终端 | 在地图上放置 5 至 10 个常用应用，支持搜索、快捷入口、账户与电源操作 | 开始菜单 → 按钮位置、菜单外观、地形图棋子 |

在主面板按 **Ctrl + 逗号** 打开设置中心，再按 **Ctrl + F** 搜索设置。比如只想在任务栏看温度，就在「任务栏 → 选择指标」中开启 CPU 温度，再把 CPU 占用率和温度排在一起。桌面小窗的显示项目不会改变。

| 桌面工具 | 任务栏 |
| --- | --- |
| [![桌面小窗与附加工具](docs/images/desktop.png)](docs/images/desktop.png) | [![任务栏的玻璃与数据条布局](docs/images/taskbar.png)](docs/images/taskbar.png) |
| **灵动岛** | **独立开始菜单** |
| [![灵动岛的轮播间隔和内容](docs/images/island.png)](docs/images/island.png) | [![个人终端的地形图与快捷访问](docs/images/menus.png)](docs/images/menus.png) |

## 插画、头像与液态玻璃

- **插画图库**　总览与 MINI 共用一张图，可以分别缩放和移动。点击缩略图固定旧版本，勾选「跟随最新」恢复自动切换。也可拖入本地图片。
- **干员头像**　在「灵动岛 → 更换头像」按名字或代号搜索，或导入本地头像。可在每次启动时随机选择，也可在切换轮播指标时更换。
- **图标与底色**　单独设置应用图标、主面板底色和 Logo 的色相、饱和度与亮度。个人终端使用 Windows 账户头像，与灵动岛独立。
- **液态玻璃**　调整透明度、磨砂和等高线。实时画面折射为可选功能，远程桌面或串流遇到显示问题时可关闭。

| [版本插画与本地图片](docs/images/gallery.png) | [干员与本地头像](docs/images/portraits.png) |
| --- | --- |
| ![插画图库](docs/images/gallery.png) | ![干员头像选择页](docs/images/portraits.png) |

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
- [TranslucentTB](src/ThirdParty/NOTICE.zh-CN.md) 提供任务栏相关组件。玻璃效果参考 [Atrium Desktop](https://github.com/wynter-yaxley/atrium-desktop)，保留 [MIT 许可](src/ThirdParty/Atrium/LICENSE.txt)。
- [LibreHardwareMonitor](src/ThirdParty/LibreHardwareMonitor/NOTICE.zh-CN.md) 提供硬件传感器支持，驱动安装由 [PawnIO](https://pawnio.eu/) 完成。
- 天气数据来自 [Open-Meteo](https://open-meteo.com/)，地名索引基于 [GeoNames](src/ThirdParty/GeoNames/README.md) 加工。详见 [数据来源与使用范围](docs/privacy.md)。
