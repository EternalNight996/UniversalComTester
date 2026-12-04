# UI 三栈实测对比：C# / Rust / Python（同规格 Demo）

- 日期：2026-12-03
- 机器：Windows 10.0.26200（Win11 24H2）× AMD64，显示缩放 200%，Session 1
- 工具链：.NET SDK 8.0.428 ｜ rustc 1.100.0 + cargo 1.100.0 ｜ Python 3.13.14
- 结论先行：**同一套 UI，Python 最快写完（305 行）、C# 外观最"正规"、Rust 踩坑最多（475 行）**。三者的差异不在"能不能做"，而在"部署与维护代价"。

---

## 一、三个 Demo 长什么样（同一布局、同一测试流程）

三个程序实现完全相同的功能：
端口/波特率/模式选择 → 引脚指示灯（DCD/DSR/CTS/RI）→ DTR/RTS 输出控制 → 运行全检 → 进度 → 结果横幅 → 彩色毫秒日志；`--autorun` 自动跑一遍"全通过"流程，勾选"模拟 DCD 短路"可复现 C123 类故障。

### Python 3.13 / Tkinter
![Python Tkinter](shots/python.png)

### C# / WinForms (.NET 8)
![C# WinForms](shots/csharp.png)

### Rust / egui 0.36 + eframe
![Rust egui](shots/rust.png)

---

## 二、硬指标实测

| 指标 | Python (Tkinter) | C# (WinForms) | Rust (egui) |
|---|---|---|---|
| **源码行数** | **305** | 430 | **475** |
| 有效行（非空） | 260 | 383 | 446 |
| 构建耗时 | **0 s（无需构建）** | 0.84 s 增量 / 3.2 s 首次 | **74.8 s（clean release，200+ crate）** |
| 打包耗时 | 8.9 s（PyInstaller） | 294 s（首次 publish，含 4.8 min 运行时包下载） | 含在构建内 |
| 交付物体积 | 10.71 MB（onefile） | 0.17 MB（框架依赖）/ **138.3 MB（自包含单文件）** | **13.58 MB（单 exe）** |
| 免装运行时 | ❌ 需 Python 3.13 或 PyInstaller 包 | 框架依赖需 .NET 8 Desktop Runtime；自包含不需要 | ✅ 无需任何运行时 |
| **窗口可见耗时（3 次中位数）** | 161 ms（源码）/ **70 ms（打包后）** | 295 ms（框架依赖）/ 308 ms（自包含） | **601 ms** |
| 中文显示 | ✅ 开箱即用 | ✅ 开箱即用 | ⚠️ **必须手工挂字体**（egui 无 CJK） |
| 原生控件外观 | ⚠️ ttk vista 主题，勉强算原生 | ✅ **标准 Win32 控件** | ❌ 自绘（现代但非原生） |
| 高 DPI | 系统缩放，清楚 | 需配置（本次用 DpiUnaware，200% 下略糊） | 清晰 |
| 表格/富文本/日志着色 | 需手动打 tag | RichTextBox 原生支持 | 需自绘或 egui_extras |

> 启动耗时口径：进程创建 → 主窗口可见（PrintWindow/EnumWindows 轮询，25 ms 粒度）。Rust 601 ms 主要是 GL 上下文与字体 atlas 初始化，不是逻辑慢。

---

## 三、开发过程踩坑记录（真实发生，未事后美化）

### Python / Tkinter
| 坑 | 说明 |
|---|---|
| 编码 | 用 `Get-Content`/`Set-Content` 改文件时按 GBK 解码，中文全变乱码——**跨工具协作时的经典坑**，与语言无关但与"脚本化改代码"的工具链有关 |
| 深色日志区 | Tk 的 `Text` 需要逐 tag 配前景色；否则深色底上 INFO 灰字看不见 |
| 现代控件 | 没有圆角/阴影/内置进度条动画，想好看要自绘或上 Qt（Qt=另一个依赖+许可问题） |
| 优点 | 一次性成功运行，无编译、无依赖下载、无字体配置 |

### C# / WinForms
| 坑 | 说明 |
|---|---|
| 运行时定位 | 本机 dotnet 装在 `%LOCALAPPDATA%\Microsoft\dotnet`，exe 直接跑报 "You must install .NET"，需设 `DOTNET_ROOT` |
| **单文件自包含依赖 %TEMP%** | 本机 `%TEMP%` ACL 收紧，自包含单文件启动直接崩：`UnauthorizedAccessException ... EnableVisualStyles`。**产线机若锁 TEMP，WinForms 会起不来**，且报错对操作员毫无意义 |
| **DPI 缩放** | 默认 AutoScale 在 200% 下把控件放大 2 倍但窗体没跟着放大 → 布局全溢出；本次改用 `DpiUnaware` + `AutoScaleMode.None` 才完整 |
| 优点 | 写完就能编译，控件齐全，日志 RichTextBox 着色一行代码；调试体验最好 |

### Rust / egui
| 坑 | 说明 |
|---|---|
| **API 变更** | eframe 0.36 把 `App::update(ctx, frame)` 改成 **`App::ui(&mut Ui, frame)`**，网上大量示例全部过期，第一次编译就撞 |
| **中文字体** | egui 默认字体不含 CJK，不挂 `simhei.ttf`/`msyh.ttc` 就是满屏豆腐块——**必须写一段读系统字体的代码** |
| **主题被覆盖** | `ctx.set_visuals(light)` 在 eframe 下不生效（跟随系统深色），最终靠"每帧自绘背景 + `ui.style_mut().visuals`"才变浅色 |
| 布局 | `Frame::show` 默认按内容宽度收缩，需要手动 `set_min_width(available_width)`；内容超高会被外层裁切，需精确控制高度 |
| 窗口检测 | winit 先创建一个 26×26 的隐藏窗口，`MainWindowHandle` 抓到的是它，自动化截图必须枚举窗口取最大者 |
| 优点 | 产物单 exe 零依赖、启动后可无限热重载（本 demo 未用）、性能与内存最好 |

---

## 四、结论

| 判断 | 依据 |
|---|---|
| **若只论"做 UI 多快"** | Python 胜：305 行、零构建、零配置、一次跑通 |
| **若论"产线交付"** | C# 胜：原生控件、RichTextBox、调试器、.NET 生态；代价是运行时/单文件体积与 TEMP 依赖 |
| **若论"零依赖 + 单 exe"** | Rust 胜：13.58 MB 单文件、无需运行时；代价是开发成本（行数 1.5×、构建 75 s、字体/主题/DPI 全手工） |
| **本项目（Universal COM AutoTester）建议** | **C# WinForms 做交付物，Python 做验证脚本**。理由：串口 API 三者等价；产线要的是"操作员零学习、维修可读日志、IT 可批量部署"，这三点 C# 最省心；Rust 的 45% 额外代码量与"没人能接维护"在产线是硬伤，除非有"Win7 且严禁装运行时"的硬约束 |
| **Rust 唯一翻盘条件** | 目标机是 Win7 x86 且不许装 .NET → 只有 Rust ≤1.77 + crt-static（或 Go/C++ 静态）能给出真绿色单 exe |

---

## 五、复现方式

```powershell
# Python
python demo-ui\python\demo.py --autorun

# C#（本机 dotnet 在 LOCALAPPDATA，需先设 DOTNET_ROOT）
$env:DOTNET_ROOT="$env:LOCALAPPDATA\Microsoft\dotnet"
dotnet run --project demo-ui\csharp -- --autorun

# Rust
cd demo-ui\rust; cargo run --release -- --autorun
```

自动截图/计时脚本：`demo-ui\tools\shot.ps1`（PrintWindow+CopyFromScreen+DPI 感知）、`demo-ui\tools\startup.ps1`（3 次取中位数）。
