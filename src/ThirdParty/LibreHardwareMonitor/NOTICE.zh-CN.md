# LibreHardwareMonitor 0.9.6

本目录内的 [LibreHardwareMonitor.zip](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip) 为上游完整的 .NET Framework 官方发行包，程序与库均未修改。构建时从官方发行包提取 LibreHardwareMonitorLib 及其依赖，以原始二进制形式嵌入后台服务安装程序。该服务通过只读本机管道传送传感器读数。未安装 PawnIO 时，配置工具打开官方发行包内置的签名驱动安装器，SHA-256 为 `A3A46226C5E2824F4CDD42BE0EECBABFC672C86F7889710F5AB1E6AD385B47A0`。

- [官方发行说明](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6)
- [上游贡献者](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/graphs/contributors)
- [v0.9.6 源代码](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6)及[同版本源码归档](https://codeload.github.com/LibreHardwareMonitor/LibreHardwareMonitor/zip/refs/tags/v0.9.6)一并提供于 LibreHardwareMonitor-0.9.6-source.zip。
- LibreHardwareMonitor 使用 Mozilla Public License 2.0，见 LICENSE.txt。各依赖保留其原许可和版权，详见上游源码。硬件访问由上游组件按需请求安装或更新 [PawnIO](https://pawnio.eu/)，RELAY 不绕过权限提示。
- 上游发布包 SHA-256 为 `086D9F1B5A99E643EDC2CFAAAC16051685B551E4C5AC0B32A57C58C0E529C001`。
- 随附源码归档 SHA-256 为 `28100B87FCD7A9A213C58FABE1174E4F3064975B5AB11799224766993CA1FBFC`。
