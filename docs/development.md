# 开发说明

从仓库根目录执行以下命令。

## 环境

- Windows 10 1809+ / Windows 11 x64。
- Rust stable（文件锁使用 1.89 起的标准库 API），MSVC 工具链。
- .NET 8 SDK。
- Visual Studio 2022 Build Tools：C++ 桌面开发与 Windows SDK。
- 打包另外需要 [Inno Setup 6.5+](https://jrsoftware.org/isdl.php) 和 Visual C++ x64 可再发行文件。

## 构建与运行

```powershell
.\scripts\build.ps1
.\app\AirPodsDesktop\bin\x64\Release\net8.0-windows10.0.19041.0\AirPodsDesktop.exe
```

构建脚本依次编译 Rust 核心、执行测试、编译 WinUI 前端并复制 `apd_core.dll`。普通构建输出需要 .NET 8 x64；运行或移动程序时保留整个输出目录。

只运行 Rust 测试：

```powershell
cargo test -p apd-core --locked
```

单元测试和集成回归，覆盖协议解析、状态合并、重复广播保活、低电量提醒、断开重连、地址过滤、日志尾读、AAP 控制会话及 FFI 布局。GitHub Actions 在 Windows 上执行同一构建脚本，并运行 C# / Rust 互操作检查。

日志按天或约 2 MiB 分卷，保留最近 31 个文件。日志页在后台调用 Rust 核心，只读取文件末尾最多 256 KiB，通常显示最后 200 行，超过字节上限时会提示截断。查看时默认遮盖常见路径和标识符，原文件不变。请优先使用“仅分享环境与统计”。遮盖预览不能识别任意自由文本，分享前仍需复查。

设备页按字段更新，仅 RSSI 显示合并到最多每秒 4 次，入耳、电量和盒盖事件保持即时处理。

原生耳机控制的驱动条件、协议来源、音量联动与验证范围见 [AirPods 控制说明](airpods-control.md)。

## 打包

```powershell
.\scripts\build-installer.ps1
# 工具不在默认位置时，可指定 -IsccPath 和 -VcRedistDir。
```

脚本完成构建与测试、自包含发布、运行组件打包，输出到 `dist/`：

- `AirPodsDesktop-WinUI3-1.0.0-Setup-x64.exe`
- `SHA256SUMS.txt`

安装包包含 .NET、Windows App SDK 和 Visual C++ 运行组件。`ThirdPartyNotices` 收录 .NET 与 Windows App SDK 的许可和声明。其下的 `dependencies.zip` 包含构建所用 Rust 标准库、Windows 目标依赖与 Serilog 的许可说明。卸载保留个人设置和日志，并清理指向此安装目录的自启动项。

打包时检查项目、Windows 清单与发布程序集版本。GitHub 托管的临时 Windows 环境还会运行两轮页面检查，核对原生核心版本，再用正式程序集测试窗口启动和退出。安装测试仅在这些临时环境运行。它会在含中文和空格的路径执行全新安装及卸载，下载并校验固定 SHA-256 的 v0.1.1 安装包，模拟旧版用户升级。两种路径都会比对已安装文件和发布目录中的对应文件，再直接启动安装后的程序。升级测试同时检查模拟设置及自建文件是否保留。

旧版清单 `scripts/installer/obsolete-v0.1.1.sha256` 来自已校验的 v0.1.1 官方安装包。覆盖安装先检查旧版注册信息和目录，成功后才移除新版已不再分发且 SHA-256 与旧版一致的文件。新包仍含有的文件在编译安装器时就会从清理列表排除。测试会比对清单、确认没有遗留运行库，再单独修改一个同名文件复测保留规则。

默认脚本读取自包含发布目录中的程序集引用，跳过未被引用且列在可选清单内的 .NET 8 库。WinUI、WinRT、原生库和所有保留的托管程序集保持原始内容。开发新组件时，如果使用反射动态加载库，请从 `scripts/RuntimePack/Program.cs` 的可选清单排除该系列。改用 `-FullRuntime` 可保留整个运行库。两种模式均可离线运行，不要求预装 .NET。

## 目录

| 目录 | 内容 |
| --- | --- |
| `app/AirPodsDesktop` | C# / WinUI 3 界面、托盘和 P/Invoke |
| `crates/apd-core` | Rust 协议、蓝牙、状态机、媒体控制和 FFI |
| `scripts` | 构建脚本及安装包模板 |
| `docs` | 开发说明 |

生成的 `target/`、`bin/`、`obj/` 和 `dist/` 不提交到仓库。协议字段直接参考 [airpods.rs](https://github.com/CupidQ/AirPodsDesktop-WinUI3/blob/b61d6e742d09c1a9475314119f306e58102bdc27/crates/apd-core/src/protocol/airpods.rs)，避免维护重复说明。

应用图标位于 `app/AirPodsDesktop/Assets/AppIcon.ico`，同时用于 EXE、窗口和安装程序。修改图标绘制后，运行 `scripts/generate-icons.ps1` 重新生成多尺寸 ICO 和清单 Logo，再构建应用。

## 约定与排错

- Rust FFI 结构体使用 `#[repr(C)]`，C# 使用 `LayoutKind.Sequential`，两端布局必须同步。
- 回调来自后台线程，更新界面需使用 `DispatcherQueue.TryEnqueue`。
- 托盘使用 `TrayIconService.cs` 的 Win32 实现；H.NotifyIcon 的 XAML `TaskbarIcon` 曾导致编译失败。
- NuGet 报 `path1` 空引用时检查 `PROGRAMFILES(X86)`；构建脚本会补全此变量。
- XAML 编译静默失败时，可将仓库放在更短的路径下构建。
- 用户设置位于 `%APPDATA%\AirPodsDesktop\settings.json`，日志位于 `%LOCALAPPDATA%\AirPodsDesktop\logs`。

真实耳机及蓝牙兼容性仍需实机验证。

## 广播性能回放

运行 `cargo run -p apd-core --release --locked --example advertisement_replay`，分别向状态管理器发送 50 万条重复广播与仅信号变化的广播，挂接一个监听器。统计范围从已解析的广播到监听器，不包含 WinRT、蓝牙硬件或界面。v0.2 起 `DeviceState.display_name` 使用静态型号名引用，Rust 调用方需要拥有字符串时可调用 `.to_owned()`，C ABI 不变。

## 设置恢复

设备规则使用 settings.json，桌面偏好使用 desktop.json。两者均在用户的应用数据目录 AirPodsDesktop 下。前者不可读时暂缓启动扫描，避免绕过已有地址锁定。在“电量与偏好”中打开“检查设备设置”预览后确认。修复保留 settings.*.invalid 原件，可能包含设备标识，请勿公开上传。若文件超过大小限制或来自更高版本，程序只报告问题。文件锁 settings.lock 占用由系统在关闭句柄时释放，空锁文件可以保留。

## 第 80 轮基线

开发检查点从 0.2.0 到 0.81.0。[迭代记录](https://github.com/CupidQ/AirPodsDesktop-WinUI3/blob/b61d6e742d09c1a9475314119f306e58102bdc27/docs/iterations.md) 按功能列出每组提交，版本号用于标识构建内容。正式安装包以 GitHub Releases 为准。

在相同硬件、操作系统、电源模式、工具链和用户设置下分别编译前后版本。记录首次样本并单独汇总后续样本。不同云主机上的单次结果不能作为加速倍数。

~~~powershell
cargo run --locked --release -p apd-core --example advertisement_replay
dotnet run --project tests/ApdInterop -c Release -- --measure
.\scripts\build-installer.ps1
# 在没有真实蓝牙设备、没有登录媒体会话的干净 Windows 测试账户中测量默认行为
.\scripts\check-window.ps1 -PublishDir .\dist\publish -Repeat 5 -IdleSeconds 5
~~~

托管基准使用模拟读数、实际筛选函数和内存内示例日志。以线程分配字节和每次操作时间比较热路径，输出检查值用于排查工作负载变化。它不统计原生堆、显卡、整个进程或硬件延迟。

窗口时间从创建进程的请求开始，直到找到能响应的主窗口，轮询间隔 20 毫秒。三秒后读取工作集、私有提交与进程累计 CPU 时间。再等待指定空闲时长，记录 CPU 时间差、内存、线程与句柄。空闲采样结束后才查询 UI 自动化树。体积比较分别记录下载字节和发布目录文件总字节，不计运行后缓存。关闭测试窗口时会请求退出，干净测试配置下五秒内未退出将结束该测试进程并报错。
