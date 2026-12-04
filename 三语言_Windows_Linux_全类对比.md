# C# / Rust / Python —— Windows × Linux 全类对比矩阵

- 编制：2026-12-03
- 用途：Universal COM AutoTester 技术栈决策依据（也适用于任何"Windows 产线上位机 + 可选 Linux 侧"项目）
- 口径：✅ 支持 / ❌ 不支持 / ⚠️ 有条件或需核实。带日期的条目均为可查证的官方口径，末尾附出处。

---

## T0 结论速览

| 维度 | C# (.NET) | Rust | Python |
|---|---|---|---|
| 一句话定位 | 产线上位机的默认答案 | 技术上限最高、团队门槛最高 | 研发期脚本最优、交付物最差 |
| 交付形态 | 自包含单文件（大）/ NativeAOT（小但无 GUI） | 真静态单 exe | PyInstaller（大且脆） |
| Win7 x86 | ✅ 仅 .NET Framework 4.8（需装） | ✅ 仅 ≤1.77（已不维护） | ✅ 仅 3.8.10（已 EOL） |
| Win10/11 零依赖 | ✅ 最优 | ✅ 最优 | ⚠️ 近似 |
| Linux 老发行版 | ✅ | ⚠️ 需 musl | ✅ |
| 串口能力（DCD/RI 等） | ✅ | ✅ | ✅ |
| 本项目建设 | **首选** | 备选（若强制零依赖老机器） | 仅限工具脚本 |

**关键前提**：三者在"能不能读 DCD/RI、能不能控 DTR/RTS"上**没有能力差别**。选型的真实分歧只在"部署形态 + 目标 OS + 团队维护"，不要在串口 API 层面纠结。

---

## T1 运行时模型与交付产物

| 项 | C# | Rust | Python |
|---|---|---|---|
| 执行模型 | IL + JIT（或 NativeAOT 提前编译） | 原生机器码 | CPython 字节码解释 |
| 运行时依赖 | .NET Runtime / .NET Framework（AOT 可零依赖） | 无（动态 libc 或静态 CRT） | CPython 解释器 |
| 单文件体积 | 自包含 WinForms ≈ 60–90 MB；NativeAOT 控制台 2–8 MB | 控制台 0.3–1 MB；GUI 5–15 MB | PyInstaller 15–40 MB |
| 冷启动 | JIT 100–300 ms；AOT < 20 ms | < 10 ms | 200–800 ms（打包后首启更慢，需解压） |
| 内存基线 | 30–80 MB（GUI） | 5–20 MB | 30–80 MB（Tk）/ 更高（Qt） |
| 单文件能否含 GUI | ✅ WinForms/WPF 需运行时；AOT **不支持** WinForms/WPF | ✅ 任意 GUI 都可静态 | ✅ 但更脆 |

---

## T2 Windows 支持矩阵（本项目核心）

| Windows 版本 | C# .NET Framework 4.8 | C# .NET 10 (LTS) | Rust ≤ 1.77 | Rust ≥ 1.78 | Python 3.8 | Python 3.9–3.14 |
|---|---|---|---|---|---|---|
| **Win7 SP1** | ✅ 需另装 4.8 | ❌ 不支持 | ✅ crt-static 可用 | ❌ 最低 Win10 | ✅ 需 UCRT(KB2999226) | ❌ 启动即缺 `api-ms-win-core-path-l1-1-0.dll` |
| Win8.1 | ✅ | ❌ 不支持 | ✅ | ❌ | ✅ | ✅ |
| Win10 (1607+) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Win10 LTSC / 企业版 | ✅ | ✅（官方明确列出） | ✅ | ✅ | ✅ | ✅ |
| Win11 | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Server 2016+ | ✅ | ✅（以官方矩阵为准） | ✅ | ✅ | ✅ | ✅ |
| **x86(32 位) 支持** | ✅ AnyCPU/x86 | ✅ 有 x86 运行时 | ✅ i686-pc-windows-msvc | ✅ | ✅ 官方仍发 32 位安装包 | ✅ 3.14 前仍发 |

**硬事实（易被忽略）**
1. Rust **1.78（2024-05-02）** 起把所有 `*-pc-windows-*` 目标最低版本提到 **Windows 10**，且约束同时作用于**编译产物**——所以 1.78+ 编出的 exe 在 Win7 上直接跑不起来。
2. .NET 10 官方明确**不支持 Win7 SP1 ESU / Win8.1**；支持至 **2028-11-14**。
3. Win7 自带 .NET 3.5.1，**4.8 需另装** → C# 在 Win7 上同样不"绿色"。
4. Python 3.9+ 在 Win7 上不是"未测试"，是**启动失败**（缺 Win8+ 的 API 集）。

---

## T3 Linux 支持矩阵

| 维度 | C# | Rust | Python |
|---|---|---|---|
| 官方支持基线 | .NET 8/10：RHEL 8+、Ubuntu 20.04+、Debian 11+、Alpine 3.17+（glibc 或 musl） | 无发行版清单，取决于构建时 glibc；gnu 目标常见基线 **glibc 2.31**（Ubuntu 20.04+/Debian 11+/RHEL 9+） | 源码可编；发行版自带 |
| 老发行版（CentOS 7 / glibc 2.17） | ✅ | ⚠️ 需 musl 目标或 `cargo-zigbuild` 钉版本 | ✅（自带 3.6） |
| 真静态单文件 | ⚠️ 自包含但仍绑 glibc/musl，需要匹配 | ✅ **musl 目标 → 任意发行版直接跑** | ❌ 基本做不到 |
| 32 位 Linux | ❌ **.NET 不支持 32 位 Linux** | ✅ i686-unknown-linux-gnu/musl | ✅ |
| arm64 Linux | ✅ | ✅ | ✅ |
| 桌面 GUI | Avalonia / GTK / 控制台 | egui / Slint / GTK / iced | Qt / Tk |
| 无头服务/CI | ✅ | ✅ | ✅ |
| 串口 | ✅ System.IO.Ports / RJCP | ✅ serialport crate | ✅ pyserial |
| 部署复杂度 | 中（依赖 TFM + glibc） | 低（musl 静态） | 中（必须目标机构建） |

---

## T4 "绿色运行 / 免装运行时"判定（本项目承诺项）

| 场景 | C# | Rust | Python | 判定 |
|---|---|---|---|---|
| Win10+ x64，双击即跑 | ✅ 自包含 | ✅ | ⚠️ PyInstaller 仍可能缺 UCRT/VC | C#/Rust 达标 |
| **Win7 x86，双击即跑** | ❌ 需装 .NET 4.8 | ✅ ≤1.77 + `crt-static` | ❌ 需 UCRT | **只有 Rust 达标** |
| Win7 x86，允许装一个运行时 | ✅ 装 4.8 | ✅ | ✅ 装 3.8+UCRT | 三者皆可 |
| Linux 任意发行版，拷过去就跑 | ⚠️ 需匹配 glibc | ✅ musl | ❌ | Rust 达标 |
| 体积 < 20 MB | ⚠️ AOT 可但无 GUI | ✅ | ⚠️ | — |

> 结论：**"Win7 32 位 + 零依赖单 exe" 这个组合，本矩阵里只有 Rust ≤1.77（或 C++ 静态 CRT / Go 1.20）能满足。** C# 与 Python 都破约。

---

## T5 串口能力专项（本项目功能核心）

| 能力 | C# | Rust | Python |
|---|---|---|---|
| 常用库 | System.IO.Ports（内置）；RJCP.SerialPortStream（推荐） | `serialport` crate | `pyserial` |
| DTR / RTS 输出控制 | ✅ | ✅ | ✅ |
| CTS / DSR / DCD / RI 读取 | ✅ `CtsHolding/DsrHolding/CDHolding/RIHolding` | ✅ `ClearToSend/CarrierDetect/DataSetReady/RingIndicator` | ✅ `cts/dsr/cd/ri` |
| 异步/事件模型 | ✅ async/await + BaseStream | ✅ async（tokio）+ 线程 | ⚠️ 线程为主，GIL 限制 |
| 底层机制 | Win32 `GetCommModemStatus` / Linux ioctl | Win32 / termios `TIOCMGET` | 同左（ctypes/ioctl） |
| Windows 已知坑 | `DataReceived` 在 ThreadPool 上可能丢字节、`Close()` 死锁 → 改用 RJCP 或 `ReadAsync` | 需自行管理超时与重连 | 高并发下 GIL + 单线程读，需每口一线程 |
| Linux 已知坑 | .NET 的 System.IO.Ports 在 Linux 上能力弱于 Windows | 好 | 好 |
| **能力层面差异** | **无** | **无** | **无** |
| 真实差异 | 生态与文档最全 | 需自己写的胶水最少 | 调试体验最好 |

> 一句结论：**串口本身不构成选型理由。** 决定选型的是 T2/T3/T4（OS + 部署），不是 T5。

---

## T6 GUI 框架矩阵

| 语言 | 框架 | Win7 | Win10/11 | Linux | 32 位 | 备注 |
|---|---|---|---|---|---|---|
| C# | WinForms | ✅ | ✅ | ❌ | ✅ | 产线最稳，开发最快 |
| C# | WPF | ✅（.NET FW 4.8） | ✅ | ❌ | ✅ | 好看，AOT 不支持 |
| C# | Avalonia | ⚠️ 11 起最低 Win8.1/10，Win7 需旧版（需核实） | ✅ | ✅ | ✅ | 唯一成熟跨平台 C# GUI |
| C# | .NET MAUI | ❌ | ✅ | ❌ | — | 不适用 |
| Rust | egui | ⚠️ 取决于渲染后端（DX11 可） | ✅ | ✅ | ✅ | 即时模式，代码量小 |
| Rust | Slint | ✅（自带软件渲染） | ✅ | ✅ | ✅ | 老机器最友好 |
| Rust | Tauri | ❌ **WebView2 1.0.1519+ 不支持 Win7** | ✅ | ✅ | — | Win7 上死路 |
| Rust | GTK4 | ⚠️ | ✅ | ✅ | ⚠️ | Linux 强、Windows 丑 |
| Python | Tkinter | ✅ | ✅ | ✅ | ✅ | stdlib，老机器最稳，样式原始 |
| Python | PyQt5 (Qt5) | ✅ | ✅ | ✅ | ✅ | **GPL/商业双许可**（见 T11） |
| Python | PySide6/PyQt6 (Qt6) | ❌ | ✅ | ✅ | ❌ **无 32 位** | 只能用在新机器 |

---

## T7 构建与交叉编译

| 项 | C# | Rust | Python |
|---|---|---|---|
| 一套环境出多平台 | ✅ `-r win-x86/win-x64/linux-x64/linux-arm64` | ✅ 最强，单工具链多目标 | ❌ **不能交叉编译** |
| 出 x86 + x64 两份 | ✅ 同机 | ✅ 同机 | ❌ 需装两套 32/64 位 Python 环境 |
| 出 Linux musl 静态 | ⚠️ | ✅ | ❌ |
| 构建机要求 | .NET SDK（AOT 另需 C++ 工具链/clang） | rustup（+ 链接器） | 目标 OS 上的 Python + PyInstaller |
| 产线现场重建 | 易 | 易 | 难（环境漂移敏感） |
| CI 可复现性 | 高（global.json 钉 SDK） | 高（rust-toolchain.toml） | 中（requirements 锁版本仍易漂） |

---

## T8 性能（客观，但本项目不敏感）

| 指标 | C# | Rust | Python |
|---|---|---|---|
| 冷启动 | 中（AOT 优） | 最优 | 差 |
| CPU 密集 | 原生的 70–90% | 最优（100%） | 慢 30–100× |
| 内存占用 | 中 | 最优 | 差 |
| 并发模型 | async/await + Thread + Channel | Send/Sync + tokio | GIL（3.13 起可选 free-threaded） |
| **本项目实际瓶颈** | 串口 I/O 延时、USB 集线器带宽、10 ms 采样等待 —— **与语言无关** | 同左 | 同左 |

> 别用"性能"当选型理由：本项目是 I/O 密集 + 毫秒级延时，三种语言都远超需求。

---

## T9 生态 / 开发效率 / 团队

| 维度 | C# | Rust | Python |
|---|---|---|---|
| 开发效率 | 高（设计器、调试器、热重载） | 低（所有权、生命周期、手写 UI） | 最高 |
| 学习曲线 | 低–中 | 高 | 最低 |
| 串口/工业协议库 | 很丰富（Modbus、PLC 生态） | 中（serialport/modbus 够用） | 最丰富（pymodbus/minimalmodbus） |
| Windows 原生集成（WMI/SetupAPI/注册表/设备实例路径） | **极好**（本项目 P1-1 端口映射需要） | 好（`windows` crate） | 好（pywin32/wmi） |
| 调试体验 | 极好（VS 断点/内存/并发窗口） | 中（LLDB/cargo） | 好（pdb/IDE） |
| 产线人员可维护性 | ✅ | ❌（几乎无人能接） | ✅ |
| 招聘/交接 | 多 | 少 | 多 |

---

## T10 产线运维

| 项 | C# | Rust | Python |
|---|---|---|---|
| 杀软误报率 | 低 | 低–中 | **高**（PyInstaller 单文件是重灾区，产线高频投诉源） |
| 数字签名 | ✅ | ✅ | ✅（需对打包产物签） |
| 体积 | 大（60–90 MB） | 小（1–15 MB） | 中（15–40 MB） |
| 部署方式 | 解压即用 / 目录替换 | 单文件替换 | 解压即用 |
| 静默/批量部署 | ✅ | ✅ | ✅ |
| 日志库 | Serilog / NLog | tracing | logging（需自建） |
| 崩溃可诊断性 | 高（dump/事件日志） | 中 | 低–中 |

---

## T11 长期维护与 EOL 时间表

| 项 | C# | Rust | Python |
|---|---|---|---|
| 发布节奏 | 每年 11 月一个大版本，偶数 = LTS（3 年） | 6 周一个版本，无 LTS 概念 | 每年 10 月一版，每版 5 年 |
| 当前推荐 | **.NET 10 LTS（支持至 2028-11-14）** | 最新 stable | 3.13（至 2029-10）/ 3.14（至 2030-10） |
| 刚过期 | .NET 8（2026-11-10 EOL）、.NET 6（2024-11-12） | — | 3.8（2024-10）、3.9（2025-10） |
| Win7 上可用版本 | .NET Framework 4.8（OS 本身已 EOL） | ≤1.77（已停止维护） | 3.8.10（最后一个安装包 2021-05） |
| 破坏性变更频率 | 低（TFM 隔离） | 低 | 中（依赖漂移） |
| 供应链风险 | NuGet（有签名体系） | crates.io | **PyPI（最高）** |

---

## T12 许可证与合规（易踩雷）

| 技术 | 许可 | 商业闭源可否 |
|---|---|---|
| C# / .NET Runtime | MIT | ✅ |
| Rust 编译器 + std | MIT / Apache-2.0 双许可 | ✅ |
| Python 解释器 | PSF License | ✅ |
| **PyQt5 / PyQt6** | **GPL v3 或 Riverbank 商业许可** | ⚠️ **闭源商用必须买商业许可，否则违反 GPL** |
| PySide6 | LGPL v3 | ✅（动态链接 + 可替换） |
| Tkinter | PSF | ✅ |
| Serilog / tracing / pyserial | MIT/Apache | ✅ |

> Python 路线的隐形炸弹：顺手 `pip install PyQt5` 后闭源卖，等于 GPL 违约。

---

## T13 本项目加权评分（权重按需求文档取向）

权重：Win7 32 位必须支持 25% ｜ 绿色运行 15% ｜ 串口能力 20% ｜ 开发效率 15% ｜ 产线可维护 15% ｜ 长期支持 10%

| 方案 | Win7(25) | 绿色(15) | 串口(20) | 效率(15) | 维护(15) | 长期(10) | 总分 |
|---|---|---|---|---|---|---|---|
| **C# .NET 10 自包含**（要求 Win10+） | 0 | 15 | 20 | 14 | 14 | 9 | **72** |
| **C# .NET Framework 4.8 + WinForms**（Win7 可装 4.8） | 20 | 6 | 20 | 14 | 13 | 6 | **79** |
| **Rust ≤1.77 + crt-static**（真绿色 Win7） | 25 | 15 | 18 | 8 | 6 | 3 | **75** |
| Rust 最新 + musl（Win10+/Linux） | 0 | 15 | 18 | 8 | 6 | 9 | 56 |
| **Python 3.8 + Tkinter**（Win7） | 18 | 8 | 18 | 15 | 6 | 2 | **67** |
| Python 3.13 + PySide6（Win10+） | 0 | 8 | 18 | 15 | 8 | 8 | 57 |

**读法**：如果 Win7 不是硬约束，C# .NET 10 是绝对最优（72 分且未来最好）；如果 Win7 是硬约束，**C# .NET Framework 4.8 得分最高（79）**，Rust 次之（75，胜在零依赖、败在团队）；Python 在两种场景下都不是最优。

---

## T14 三档场景的最终推荐

| 场景 | 推荐 | 理由 |
|---|---|---|
| **A. 产线全 Win10/11 x64** | C# + .NET 10 LTS 自包含单文件 | 零依赖、体积可控、开发最快、支持到 2028 |
| **B. 产线有 Win7 x86，可预装 .NET 4.8** | C# + .NET Framework 4.8 + WinForms（x86 编译） | 得分最高；核心逻辑可与 A 共享代码 |
| **C. 产线有 Win7 x86，且严禁装任何运行时** | Rust ≤1.77 + Slint/egui + `crt-static`（或 Go 1.20 + walk） | 唯一真绿色；代价是团队与效率 |
| **D. 研发期验证/CI 假 DUT** | Python | 写脚本最快，配合虚拟串口造故障，不进交付物 |

---

## 附：本文可查证条目出处

| 结论 | 出处 |
|---|---|
| Python 3.9–3.13 支持 Win8.1+，Win7 请用 3.8 | [Python 3.9 / 3.13 "Using Python on Windows"](https://docs.python.org/zh-cn/3.13/using/windows.html) |
| Python 官方仍发布 32 位安装包 | 同上（"32 位和 64 位版本各两个"） |
| Qt6 / PySide6 不支持 i386 | [Qt for Python Wiki 兼容性矩阵](https://wiki.qt.io/Qt_for_Python) |
| PyInstaller 仅官方支持 Win8+ | [PyInstaller 5.x 文档](https://pypi.org/project/pyinstaller/5.13.0/) |
| Rust 1.78（2024-05-02）起 Windows 最低版本 = Win10，且约束产物 | [Rust Blog: Updated baseline standards for Windows targets](https://blog.rust-lang.org/2024/02/26/Windows-7/) |
| Rust gnu 目标常见 glibc 基线 2.31 | 社区实践（cargo-zigbuild 钉版本），无官方清单 |
| .NET 10 LTS 支持至 2028-11-14，不支持 Win7/8.1 | [.NET 10 概览](https://hiredeveloper.dev/insights/what-is-net-10-key-features-benefits-system-requirements-whats-new/) |
| NativeAOT 不支持 WinForms / WPF | [heise: .NET 10.0](https://www.heise.de/en/news/NET-10-0-is-Ready-11075047.html?seite=3) |
| WebView2 ≥1.0.1519.0 不支持 Win7/8.1（影响 Tauri） | [Microsoft Edge dev blog](https://blogs.windows.com/msedgedev/2022/12/09/microsoft-edge-and-webview2-ending-support-for-windows-7-and-windows-8-8-1/) |
