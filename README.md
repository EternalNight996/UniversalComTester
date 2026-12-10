# 🔌 Universal COM AutoTester —— 把「串口能通」升级为「每一根针都对」

<p align="center"><img src="assets/readme/main.png" width="100%" alt="Universal COM AutoTester 主界面：模版、实时拓扑、DB9 引脚、日志与统计" /></p>

<p align="center">
  <img src="https://img.shields.io/badge/version-0.2.0--alpha-orange" alt="version" />
  <img src="https://img.shields.io/badge/.NET-4.8%20%7C%208.0-512BD4" alt="dotnet" />
  <img src="https://img.shields.io/badge/platform-Win7%20SP1%2B%20x86%2Fx64-0078D4" alt="platform" />
  <img src="https://img.shields.io/badge/dependencies-zero-brightgreen" alt="deps" />
  <img src="https://img.shields.io/badge/license-MIT-blue" alt="license" />
</p>

[English](README.en.md) · **简体中文（默认）**

## 🎯 它解决什么问题

老产线用 `APPAutoComTest_V2301001.exe` 测串口，它只做一件事：发一串 `COMTEST!` 看能不能收回来。

于是出现了这个案例 —— **板子上 C123 虚焊，COM14_B 的 DCD 被短接到 COM3**：

| 老工具看到的 | 实际发生了什么 |
|---|---|
| TXD/RXD 通 ✅ | 主信号链路确实是通的 |
| **PASS 出厂** ❌ | DCD 被短接导致 COM3 的调制解调状态异常，客户拿到就返修 |

**「数据能通」和「控制信号是对的」是两回事。** 老工具只验证前者。

Universal COM AutoTester 要验证的是后者 —— 把 DTR/RTS/CTS/DSR/DCD/RI 这些「沉默的针」也一个一个激励出来、读回来、跟真值表对。

| 能力 | 你能得到 |
|---|---|
| **四层判定** | 端口能开 → 数据能通 → 引脚对得上 → 485 电气特性合格，任一层不过就停 |
| **真值表驱动** | 引脚期望值写在配置里，不同机型换表不换代码 |
| **共源激励盲区防护** | 内置对「DTR 同时驱动 DSR+DCD」这类接法的反模式检测（见下） |
| **零第三方依赖** | 纯 Win32 P/Invoke 直连 `CreateFile`/`SetCommState`，不引 `System.IO.Ports` |
| **一份代码两种运行时** | `net48` 跑 Win7 SP1 32 位产线机，`net8.0-windows` 跑新机器，90% 代码共享 |
| **etest 平台直连** | 最后一行输出 `R<json>R`，退出码 = 判定结果，平台不需要解析日志 |

## 💡 一个必须知道的接线陷阱

如果治具把 **DTR 同时接到 DSR 和 DCD**（共源激励），那么 **DCD–DSR 之间短路时，测试依然全绿** —— 因为两根针被同一个源驱动，读回来看不出差别。

这是我们在设计真值表时踩到的坑：

| 接线方式 | DTR 翻转时 DCD 读回 | 能否发现 DCD-DSR 桥接 |
|---|---|---|
| `DTR → DSR`、`DTR → DCD`（共源） | 跟着 DTR 变 | ❌ **漏检** |
| `DTR → DSR`、`¬DTR → DCD`（反相） | 与 DTR 相反 | ✅ 短路时两针读数撞车 |

```jsonc
// 正确做法：DCD 用反相源，短路才暴露
"dcdSource": "inv-dtr",
"dsrSource": "dtr"
```

> 程序里把这两种接法都支持（`dcdSource` / `dsrSource` / `ctsSource` / `riSource` 可填 `dtr` / `rts` / `inv-dtr` / `inv-rts` / `high` / `low`），但**只有反相接法能查出共源盲区**。

## ⚡ 快速开始

```bat
:: ① 免硬件验证程序本身（7 个场景，含故意漏检的反例）
UniversalComTester.exe --selftest

:: ② 先看看你的治具到底接了哪些口（最省时间的一步）
UniversalComTester.exe --diagnose

:: ③ 图形界面
UniversalComTester.exe

:: ④ 接着 etest 平台（平台传 SN，程序只回结果）
UniversalComTester.exe --etest --config comtest.json
```

<p align="center"><strong>⭐ 如果它帮你少了一次客诉，点个 Star 就是最大的支持</strong></p>

## 🔍 四层判定

任一层失败即停，不会用「后面碰巧通了」掩盖前面的问题。

| 层级 | 检查内容 | 失败码 | 典型原因 |
|---|---|---|---|
| **L1 端口** | 能否打开、波特率能否设置 | `E1100`~`E1103` | USB 没插、被串口助手占着、驱动没装 |
| **L2 数据链路** | 发一串、限时收回来、逐字节比对 | `E2001`~`E2003` | 回环没接、波特率不一致、线太长 |
| **L3 引脚真值表** | 逐个激励 DTR/RTS，读回 DSR/DCD/CTS/RI | `E3001`~`E3003` | 虚焊、短路、治具探针没压到 |
| **L4 RS485 深检** | 极性、总线浮空、DE 乒乓、长帧误码 | `E2410`~`E2413` | A/B 接反、缺终端电阻、DE 释放慢 |

L3 不是「读一次状态」，而是**翻转 → 采样 → 比对**：先 DTR=1 读一轮，再 DTR=0 读一轮，看每根针是否**跟随**对应的控制线。只有「动起来」才能发现桥接。

L4 只在 485 模式下跑，逐项对应：

| 子检查 | 做法 | 失败码 |
|---|---|---|
| 极性 | 分别测 A→B 与 B→A | `E2410` |
| 总线浮空 | 静默期采样，看是否有噪声数据 | `E2411` |
| DE 乒乓 | 高速交替收发，统计成功率 | `E2412` |
| 长帧误码 | 发长帧算 BER | `E2413` |

## 🖥️ 界面

<p align="center"><img src="assets/readme/running.png" width="100%" alt="测试运行中：红色停止按钮、拓扑能量球、实时日志" /></p>

四块区域各司其职：

| 区域 | 作用 |
|---|---|
| **实时拓扑**（中间） | 每个测试项一张卡片，虚线轨道上的能量球表示数据流向；走过的段点亮、没走过的暗着 |
| **DB9 实时引脚**（右上） | 9 根针的实时电平，点亮的针有发光与高光核；底部动态箭头显示 TXD/RXD 流向 |
| **日志**（左下） | 毫秒级时间戳、分级着色、标出端口方向 |
| **实时统计**（右下） | 总数 / 通过 / 失败 / 首检合格率 / 平均耗时 |

运行中 **「开始测试」变红变「停止测试」**，配置类按钮（配置表、治具自检、锁定界面）全部自动置灰 —— 作业员不可能在测试中途改配置。

### 拓扑：把「哪根线在动」画出来

<p align="center"><img src="assets/readme/topology.png" width="100%" alt="拓扑特写：上排两组 RS485 串口对，下排两个 RS232 单口回环" /></p>

- **串口对**（`COM1↔COM2`）：上下两条轨道，各跑一个能量球，相位错开 0.37 圈 —— 一前一后，像真的双向总线
- **单口回环**（`COM5`）：一条轨道，能量球在 TXD 与 RXD 之间来回，端点用 ease-in-out 减速
- 已走过 = 深色粗虚线，未走过 = 浅色细虚线

### DB9：每一根针都要亮得清楚

<p align="center"><img src="assets/readme/db9.png" width="380" alt="DB9 实时引脚：点亮的针有发光与高光" /></p>

金属插针的质感、点亮时的饱和填充 + 外发光 + 白色高光核，300% 缩放下也能一眼分辨哪根针在变化。

### 配置表：作业员不用理解「留空是什么意思」

<p align="center"><img src="assets/readme/config-table.png" width="620" alt="配置表：对端口有可见的单口回环选项，测法列实时显示" /></p>

| 设计 | 为什么这么做 |
|---|---|
| 对端口首项是**「（单口回环）」**而不是空白 | 作业员理解「回环 = 自己接自己」，留空反而容易猜错 |
| 多一列**「测法」**实时显示「单口回环 / 串口对」 | 配完自己就能核对，不用等测试失败才发现 |
| 对端口选到**自己**会自动重置并提示 | 同一口会被打开两次，报出误导性的 `E1101 串口被占用` |
| 配置表**跟着当前模版走**，标题显示文件名 | 改了压力测试却写进 `comtest.json` 是真实踩过的坑 |
| **存为模版 / 重载**都在这里 | 主界面只留一个「配置表」入口，工具栏不堆按钮 |

## ⚙️ 配置：只有一个文件

程序读 **`exe 同目录\config\`**，启动时会把完整路径打进日志第一屏。改完不用重启 —— 配置表里点「⟳ 重载」即可。

```jsonc
{
  "model": "6 口板 · 2 组 485 + 2 个 232",
  "baud": 115200,
  "retry": 1,                    // 重试次数；环境类错误（端口不在/被占）会跳过重试
  "readTimeoutMs": 500,
  "payload": "COMTEST!",
  "adminPassword": "admin",      // 改配置、解锁界面用
  "dsrSource": "dtr",            // 各引脚激励源，见上方接线陷阱
  "dcdSource": "inv-dtr",
  "rs485DeepCheck": true,
  "rtsDirectionControl": false,  // 用 RTS 控 DE 时置 true
  "groups": [
    { "type": "RS485", "a": "COM1", "b": "COM2" },   // 成对
    { "type": "RS232", "a": "COM5" }                 // 单口回环（b 省略）
  ]
}
```

> `"a": "COM5", "b": "COM5"` 这种同值写法会被**自动当作单口回环**处理 —— 这是作业员最自然的误填方式，不该让它报错。

## 📦 内置模版

| 模版 | 用途 |
|---|---|
| `comtest.json` | 默认 6 口板（2 组 485 + 2 个 232） |
| `rs232-single.json` | RS232 · 4 口单口回环 |
| `rs485-pair.json` | RS485 · 2 组串口对 |
| `rs422-pair.json` | RS422 · 2 组四线全双工 |
| `troubleshoot.json` | 异常排查 · 单口逐针诊断 |
| `stress-5s.json` | 压力测试 · 5 秒（连续 3 轮全失败会提前结束） |
| `fixture-rs232.json` / `fixture-pair.json` | 治具金样自检 |

## 🤖 接入 etest 测试平台

**SN 与 MES 由平台负责**，本程序只做测试执行器并回传结果。

```bat
UniversalComTester.exe --etest --config comtest.json
```

最后一行的约定：

```
R<{"content":"PASS","status":true,"opts":{"api":"None","task":"","init":false,"full":false,"filter":[],"args":[],"command":[]}}>R
```

| 项 | 约定 |
|---|---|
| 结果行 | 日志最后一行，`R<` 开头、`>R` 结尾 |
| `status` | `true` = PASS，`false` = FAIL |
| `content` | PASS 时为 `PASS`；FAIL 时为 `FAIL: <端口> <错误码> <详情>` |
| **退出码** | **必须等于 status**（0 = PASS，1 = FAIL），平台靠它判定 |
| 关闭倒计时 | `--close 3` 默认 3 秒后自动关闭 |

## 🩺 一键诊断（最省时间的入口）

现场不知道治具怎么接、配置该写哪些口时，先跑这个：

```bat
UniversalComTester.exe --diagnose
```

```text
=== 串口诊断向导 ===
[1] 发现 4 个串口：COM1 COM3 COM5 COM7
[3] 逐口回环自测（发一串看能否原样收回）
    口      存在  占用  打开  发送  接收  结论
    ------  ----  ----  ----  ----  ----  --------------------------------
    COM1    是    否    OK       5     5  回环正常
    COM3    是    否    OK       5     0  能打开，收不到（无回环）
    COM5    否    否    --       0     0  串口不存在
    COM7    是    是    --       0     0  被其他程序占用

[4] 结论
    ✗ 不存在：COM5 —— 检查 USB / 驱动 / 编号
    ✗ 被占用：COM7 —— 关掉串口助手等程序
    △ 能打开但收不到：COM3 —— 该口没有回环，治具没短接 TXD-RXD
    ✓ 回环正常：COM1 —— 这些口可以直接用来测
```

**「能打开但收不到」= 治具没短接**，这条结论能省掉大半现场排查。

## 🧯 错误码与排查指引

20 个错误码，每个都带「下一步该量哪里」的人话建议。CLI 失败时打一行 `[排查]`，界面失败时写 `HINT` 日志：

| 错误码 | 含义 | 首要排查方向 |
|---|---|---|
| `E1100` | 串口不存在 | 设备管理器确认 / 换 USB 口 / `--list-ports` |
| `E1101` | 串口被占用 | 关掉串口助手；检查是否同一口配了两次 |
| `E1102` | 串口打开失败 | 波特率是否匹配；换线 |
| `E1103` | 测试中串口消失 | USB 接触不良、供电不足 |
| `E2001` | 接收超时 | 治具是否把 TXD 短接到 RXD（232 的 2-3） |
| `E2002` | 数据不符 | 波特率/校验位/停止位 |
| `E2003` | 发送失败 | 串口被拔、被抢写 |
| `E2401` | 正向 A→B 不通 | 485 是否 A-A/B-B 直连；A/B 是否接反 |
| `E2402` | 反向 B→A 不通 | 单向故障 → 查发送端收发器 / DE 控制 |
| `E2410` | 485 极性反接 | 对调 A、B 两根线 |
| `E2411` | 总线浮空/噪声 | 加 120Ω 终端 + 偏置电阻 |
| `E2412` | 方向切换异常 | DE 释放太慢或常使能 |
| `E2413` | 长帧误码 | 终端电阻、线长、共地 |
| `E3001` | 引脚与真值表不符 | 治具针位、激励源配置、换良品板对照 |
| `E3002` | 引脚不随激励变化 | 疑似短路/断线、探针没压到 |
| `E3003` | 引脚未跟随控制线 | 治具接法；反相接法要配 `inv-*` |
| `E9000` | 内部异常 | 把 `logs\crash-*.txt` 发给开发者 |
| `E9001` | 操作员中止 | 不是故障 |

## 🧰 命令行

| 命令 | 用途 | 需要硬件 |
|---|---|---|
| `--selftest` | 7 个场景的引擎自检（含故意假 PASS 的反例） | ❌ 不需要 |
| `--fixture` | 治具金样自检 | 需要治具 |
| `--diagnose` | 一键诊断：枚举串口、逐口验证回环、给结论 | 需要有串口 |
| `--probe COM3` | 单口能力探测（DCD/DSR/CTS/RI 能否读） | 需要 |
| `--pair COM1,COM2` | 串口对双向验证 | 需要 |
| `--judge COM1,COM2 --passive` | 判定是「端口问题」还是「治具问题」 | 需要 |
| `--etest` | 平台接入模式（`R<...>R` + 退出码） | 可选 `--sim` |
| `--list-ports` | 列出本机串口 | ❌ |
| `--perftest` | 拓扑绘制帧耗时基准 | ❌ |
| `--cfgtest [file]` | 配置表构建冒烟 | ❌ |

通用参数：`--config <file>`、`--sim`（仿真，不打开真实口）、`--sn <值>`、`--close <秒>`、`--demo`（放慢节奏看动画）。

## 🏗️ 架构

```text
src/
├── Core/                       无 UI 依赖，可单测
│   ├── Win32SerialPort.cs      CreateFile/SetCommState/GetCommModemStatus 直连
│   ├── SimulatedPort.cs        仿真端口（--sim / --selftest 用）
│   ├── TestEngine.cs           单口：L1 → L2 → L3
│   ├── PairTestEngine.cs       串口对：L1 → L2 双向 → L3 → L4 深检
│   ├── BoardRunner.cs          多口并发调度 + 整板判定
│   ├── FixtureGate.cs          治具自检有效期（8 小时）
│   └── ErrorCodes.cs           错误码 + Describe + Hint
└── App/                        WinForms
    ├── MainForm.cs             主窗体、日志队列、锁定态
    ├── VisualTestPanel.cs      实时拓扑（静态层位图缓存 + 动态能量球）
    ├── Db9Panel.cs             DB9 引脚实时绘制
    ├── ConfigTableForm.cs      配置表（三页签）
    ├── GfxCache.cs             字体与发光贴图缓存
    └── Cli*.cs                 各命令行模式的实现
```

### 性能上做过的事

拓扑 30fps 不卡不是凭感觉：

| 问题 | 做法 |
|---|---|
| 每帧 `new Font` / `PathGradientBrush` | 字体按字号缓存、发光改成预渲染贴图 |
| 虚线逐段 `DrawLine`（1000+ 次/帧） | 改 `DashPattern` 一次画两段（已走过 / 未走过） |
| 200% DPI 下静态层位图拷贝比直绘还慢 | 只在 ≤150% 缩放启用位图缓存 |
| 日志每条一次 `BeginInvoke` 灌满 UI 队列 | 改无锁队列，UI 定时器每帧批量排空 |
| 日志文件每行同步刷盘 | 每 20 行落盘一次 |
| `RichTextBox` 无限增长越来越慢 | 超 6000 行裁掉前半 |

实测（200% DPI）：

```text
--perftest   优化前 25.8 ms/帧 → 优化后 2.4 ~ 7.4 ms/帧（随机器负载浮动）
运行日志 PERF 行：1.75 ~ 2.34 ms/帧，30fps 周期只占 6%
```

## 🔨 构建

```bat
:: 需要 .NET SDK 8 + .NET Framework 4.8 参考程序集
cd src
dotnet build App\App.csproj -c Release -f net48            :: 产线交付（Win7 SP1 / x64 都能跑）
dotnet build App\App.csproj -c Release -f net8.0-windows   :: 新机器

:: 发布
dotnet publish App\App.csproj -c Release -f net48 -o ..\dist\net48-AnyCPU
dotnet publish App\App.csproj -c Release -f net8.0-windows -r win-x64 --self-contained true -o ..\dist\net8
```

`net48` 配置是 **AnyCPU + Prefer32Bit** —— 一个 exe 同时跑 Win7 SP1 32 位和 Win11 x64 产线机。

## ⚠️ 已知限制

诚实说明，避免误用：

| 限制 | 说明 |
|---|---|
| **真实硬件验证不完整** | 开发机无串口，`Win32SerialPort` 主要通过 `SimulatedPort` 与自检覆盖；产线首次部署请先跑 `--diagnose` 与 `--fixture` |
| **Win7 SP1 32 位未实测** | `net48-AnyCPU` 已按该目标构建，但未有真机签核记录 |
| **不做 SN / MES** | 按设计交给 etest 平台，程序只接受 `--sn` 参数但不参与逻辑 |
| **L4 需要治具配合** | 极性/浮空/DE 检测依赖治具的 120Ω 终端与偏置电阻；没有这些硬件时结果仅供参考 |
| **RS422 仅数据层** | 四线全双工的 TX+/TX− 差分信号质量不做电气测量 |
| **无远程运维** | 纯本地程序，不联网、不上报（除 etest 约定的结果行） |

## 📚 文档与链接

- [需求评审报告](需求评审报告.md) · [三语言对比](三语言_Windows_Linux_全类对比.md) · [开源项目调研](开源项目调研.md)
- 历史界面原型：`demo-ui/`（C# / Rust / Python 三栈对照）
- [反馈问题](https://github.com/EternalNight996/UniversalComTester/issues)

## 📄 License

MIT —— 随便用、随便改、随便装到你的产线上。
