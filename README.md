# AirPods Desktop · WinUI 3

在 Windows 上查看左右耳和充电盒电量、控制正在播放的内容，或把常用操作放进一个迷你窗口。使用 WinUI 3 和 Rust 构建，支持 Windows 10 1809 及以上版本和 Windows 11 的 x64 电脑。

**[使用指南](docs/start.md)** · [变更与验证记录](https://github.com/CupidQ/AirPodsDesktop-WinUI3/pull/3) · [已发布的安装包](https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screens/night.png">
  <img src="docs/screens/device.png" width="860" alt="我的设备页，左耳、右耳、充电盒电量与底部播放栏">
</picture>

本页介绍 **v1.0.0** 的功能。截图来自 Windows 实际运行的 WinUI 窗口，耳机、媒体和控制状态均为示例数据。当前公开版本以 [GitHub Releases](https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases/latest) 为准。

## 日常使用

| 想做什么 | 从哪里开始 |
| --- | --- |
| 查看电量和佩戴状态 | “我的设备”显示三路电量。点击任一电量卡查看详情、提醒条件和趋势。 |
| 找不到耳机 | 展开连接向导，检查配对、广播与声音输出。附近有多副耳机时可按开合盒盖变化确认来源。 |
| 一边工作一边听 | 按 Ctrl+M 进入迷你窗口，按 Ctrl+Shift+M 切换电量、专注、媒体和播放栏视图。 |
| 控制播放器 | 选择 Windows 媒体会话，预览进度、添加临时书签，或设定睡眠定时。播放器需支持 Windows 系统媒体传输控件。 |
| 调整聆听模式 | 兼容的耳机和 MagicAAP 驱动可提供降噪、通透等操作。请先看[支持范围](docs/airpods-control.md)。 |
| 查看历史 | “本次使用”按时间浏览电量、佩戴、信号和充电记录。“工具库”可对同一时间段做多项检查。 |
| 只留常用功能 | 在“组件”里关闭不需要的功能，在“个性化”里调整主题、布局、动画与播放栏。 |

| 播放器 | 耳机控制 |
| --- | --- |
| ![播放器、进度和章节笔记](docs/screens/player.png) | ![听音模式与场景](docs/screens/control.png) |
| **专注聆听** | **迷你窗口** |
| ![专注中的倒计时和多轮计划](docs/screens/focus.png) | <img src="docs/screens/mini.png" width="390" alt="迷你窗口电量视图"> |

## 安装与验证

从 v0.1.1 升级时，请先在托盘退出旧版，再按[安装与升级步骤](docs/start.md#安装与升级)覆盖安装。

如需试用候选版，可从 [PR 的构建检查](https://github.com/CupidQ/AirPodsDesktop-WinUI3/pull/3/checks) 进入成功的 Windows 运行，在 Artifacts 下下载 AirPodsDesktop-WinUI3-Setup-x64。GitHub 可能需要登录，构建产物有保存期限。解压后按[使用指南](docs/start.md)核对 SHA-256。安装包未签名，Windows 可能提示未知发布者。

安装包自带 .NET、Windows App SDK 和 Visual C++ 运行组件。查看电量不需要 MagicAAP。不同型号、固件、蓝牙适配器和驱动组合的兼容性仍需真机验证。Windows 蓝牙配对与默认音频输出由系统管理。当前不支持切换低延迟音频配置。

## 本地构建

~~~powershell
.\scripts\build.ps1
.\scripts\build-installer.ps1
~~~

[开发说明](docs/development.md) · [性能测量](docs/performance.md) · [80 轮迭代记录](docs/iterations.md)

## 许可

基于 [AirPodsDesktop](https://github.com/SpriteOvO/AirPodsDesktop) 重写，协议与功能参考 [OpenPods](https://github.com/adolfintel/OpenPods) 和 [MagicPods](https://magicpods.app/)。以 [GPL-3.0](LICENSE) 发布。
