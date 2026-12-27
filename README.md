<p align="center">
  <img src="app/AirPodsDesktop/Assets/Square150x150Logo.png" width="72" height="72" alt="">
</p>

<h1 align="center">AirPods Desktop · WinUI 3</h1>

<p align="center">
  在 Windows 上查看左右耳和充电盒的电量，控制音乐，或把播放栏和专注计时器收进迷你窗口。
</p>

<p align="center">
  <a href="https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases/download/v1.0.0/AirPodsDesktop-WinUI3-1.0.0-Setup-x64.exe"><strong>下载安装程序 · EXE（36.1 MiB）</strong></a>
  &nbsp; · &nbsp;
  <a href="https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases/download/v1.0.0/AirPodsDesktop-WinUI3-1.0.0-x64.zip"><strong>下载压缩包 · ZIP（35.6 MiB）</strong></a>
</p>

<p align="center">
  <a href="https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases/tag/v1.0.0">v1.0.0 正式版</a> ·
  Windows 10 1809 及以上版本 / Windows 11（x64） ·
  <a href="docs/start.md">使用指南</a> ·
  <a href="docs/start.md#核对安装包">校验安装包</a>
</p>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screens/night.png">
  <img src="docs/screens/device.png" width="860" alt="我的设备页显示左耳、右耳和充电盒的电量，底部是播放栏">
</picture>

## 安装与升级

1. **任选一种下载方式。** 直接下载 EXE 时，请同时下载 [SHA256SUMS.txt](https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases/download/v1.0.0/SHA256SUMS.txt)。如果下载 ZIP，解压后就能找到同一个 EXE 和校验文件。
2. **核对安装程序。** 安装程序未签名，Windows 可能提示“未知发布者”。运行前请按[校验步骤](docs/start.md#核对安装包)核对 EXE 的 SHA-256。整个 ZIP 的校验值见[发布说明](https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases/tag/v1.0.0)。
3. **运行 EXE。** 从 v0.1.1 升级时，先右键系统托盘图标，选择“退出”，再安装到原目录。安装后可在播放栏的“更多操作”→“关于与支持”确认应用和核心均为 1.0.0。

安装仅对当前用户生效，已包含 .NET、Windows App SDK 和 Visual C++ 运行组件。

## 首次连接

在 Windows 蓝牙设置中配对耳机。打开“我的设备”，如果扫描已暂停，按 `Ctrl+B` 开始扫描。把充电盒靠近电脑，开盖或戴上耳机。

- **电量显示为“—”**，说明应用还没收到读数。展开“首次使用与连接检查”，查看配对和广播状态，或按[排查步骤](docs/start.md#找不到耳机时)检查信号和设备选择。
- **能看到电量但听不到声音**，请在 Windows 声音设置中将输出设备切换到耳机。
- **查看电量无需额外驱动。** 降噪、通透、自适应和对话感知属于[耳机控制预览](docs/airpods-control.md)，需另装兼容的 MagicAAP 驱动。可用选项取决于型号、固件和耳机回传的状态。

## 日常使用

| 想做什么 | 从哪里开始 |
| --- | --- |
| 查看电量和提醒 | 在“我的设备”中点击电量卡片，查看提醒条件、佩戴状态和趋势。 |
| 边工作边听 | 按 `Ctrl+M` 打开迷你窗口，按 `Ctrl+Shift+M` 切换电量、媒体、专注和播放栏视图。 |
| 控制播放 | 在“播放器”中切换播放源、预览进度或添加临时书签。播放器需支持 Windows 系统媒体传输控件。 |
| 安排专注和休息 | 在“专注聆听”中设置每轮时长、轮数和休息间隔。按 `Ctrl+Shift+T` 可另设睡眠定时。 |
| 回看使用记录 | 在“本次使用”中对照电量、佩戴、信号和充电记录。退出应用后，本次历史结束。 |
| 精简界面 | 在“组件”中关闭不需要的功能，在“个性化”中调整主题、布局、动画和播放栏。 |
| 查找功能 | 按 `Ctrl+K` 搜索功能，按 `F1` 查看[快捷键](docs/start.md#常用键盘操作)。 |

| 播放器 | 耳机控制（预览） |
| --- | --- |
| ![播放进度、临时书签和曲目信息开关](docs/screens/player.png) | ![听音模式和对话感知设置](docs/screens/control.png) |
| **专注聆听** | **迷你窗口** |
| ![专注倒计时和多轮计划](docs/screens/focus.png) | <img src="docs/screens/mini.png" width="390" alt="迷你窗口中的电量和播放控件"> |

截图来自实际运行的 WinUI 3 窗口，耳机和媒体数据为模拟数据。不同蓝牙适配器、耳机和驱动组合的兼容性仍需实机验证。当前不支持切换低延迟音频配置。

## 本地构建

应用使用 C# 和 WinUI 3，蓝牙、协议解析与状态管理由 Rust 核心处理。按[开发说明](docs/development.md#环境)准备 Windows 构建环境后，在仓库根目录按需运行以下命令。

~~~powershell
# 构建应用并运行测试
.\scripts\build.ps1

# 构建、测试并生成安装程序和 SHA256SUMS.txt
.\scripts\build-installer.ps1
~~~

[性能测量](docs/performance.md) · [80 轮迭代记录](docs/iterations.md) · [历史版本](https://github.com/CupidQ/AirPodsDesktop-WinUI3/releases)

## 许可

基于 [AirPodsDesktop](https://github.com/SpriteOvO/AirPodsDesktop) 重写，协议与功能参考 [OpenPods](https://github.com/adolfintel/OpenPods) 和 [MagicPods](https://magicpods.app/)。以 [GPL-3.0](LICENSE) 发布。
