# 🧪 Universal COM AutoTester —— 产线串口全信号测试上位机

<p align="center"><img src="docs/img/main.png" width="100%" alt="Universal COM AutoTester 主界面：端口连接拓扑 + DB9 实时引脚 + 结果统计" /></p>

<p align="center">
  <img src="https://img.shields.io/badge/license-MIT-blue" alt="license" />
  <img src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4" alt="net48" />
  <img src="https://img.shields.io/badge/.NET-8.0-512BD4" alt="net8" />
  <img src="https://img.shields.io/badge/platform-Windows%207%2B-0078D4" alt="platform" />
  <img src="https://img.shields.io/badge/status-alpha-orange" alt="status" />
</p>

**一句话**：把「串口能不能用」测成「哪一根线坏了」—— 产线串口测试上位机，覆盖 RS232 / RS422 / RS485，全信号引脚级判定，可直接作为 etest 测试平台插件运行。

> 换掉只发 `COMTEST!` 收回来就算过的老工具。老工具只看 TX/RX，DCD/DSR/CTS/RI 一个都不看，DCD 与 DSR 之间连锡也照判 PASS。

---

## ✨ 为什么需要它

| 老做法（只看收发） | 本项目 |
|---|---|
| 发一串字符，收到就当过 | **四层判定**：端口 / 数据 / 引脚真值表 / RS485 深检 |
| 控制信号从不检查 | DTR→DSR、DTR→DCD、RTS→CTS 逐针验 |
| 单向故障测不出来 | 串口对**双向分开测**，A→B、B→A 各自判定 |
| 失败只说「测试失败」 | 错误码定位到引脚：`E3001 激励 DTR=1 RTS=0: DCD 预期1 实际0` |
| 治具劣化算到产品头上 | **治具自检（金样回环）**，班前门禁 |

---

## 🚀 30 秒跑起来

不需要任何串口硬件，内置仿真器直接跑：

```bat
:: ① 一键验证（引擎自检 + 治具自检 + 平台协议，三段）
2-Check-NoHardware.bat

:: ② 打开图形界面
1-Start-GUI.bat
```

预期输出：

```
[1/3] Engine self-test (7 scenarios)   → 7 项符合预期，0 项不符合
[2/3] Fixture check (golden loopback)  → 治具自检通过
[3/3] etest integration                → R<{"content":"PASS","status":true,...}>R
Platform return code = 0
```

---

## 🖥️ 界面

主界面一屏分四块：

```
┌────────────────────────────────────────────┬──────────────┐
│ 模版与参数 / 操作                           │ DB9 实时引脚  │
├────────────────────────────────────────────┤              │
│                                            ├──────────────┤
│   实时测试视图 · 端口连接拓扑                │  结果输出     │
│   （程序一打开就画出来，运行时动态变化）      │              │
│                                            ├──────────────┤
├────────────────────────────────────────────┤  实时统计     │
│ 日志（毫秒级 / 分级 / 带端口方向）            │              │
└────────────────────────────────────────────┴──────────────┘
```

### 端口连接拓扑：虚线轨道 + 圆形能量球

![拓扑](docs/img/topology.png)

| 模版 | 画法 |
|---|---|
| **RS232 单口回环** | 一个端口 + 一条虚线轨道（TXD → RXD），能量球来回跑 |
| **RS485 / RS422 串口对** | 两个端口贴左右边，上轨正向、下轨反向，各一个能量球 |
| 单口细节 | ![单口](docs/img/single.png) |
| RS422 四线 | ![422](docs/img/rs422.png) |

- 能量球沿轨道滚动，**走过的短划被点亮**
- 失败方向：红色点线 + **✕**，不显示球（表示这条线断了）
- 通过：绿色虚线 + **✓**
- 测试中但没数据：球**慢速巡航**，表示"活着、在等数据"

### DB9 实时引脚

金属外壳 + 四角螺丝 + 银质插针，点亮时径向发光并随数据呼吸；鼠标悬停任一引脚弹出白话说明（DCD 是什么、RTS 在 485 里干什么）。

### 配置表（三个页签）

![配置表](docs/img/config-table.png)

界面里直接配，不用写 JSON。端口/模式/对端口全部下拉，**占用中的口标红**。

---

## 🎛️ 配置：只有一个文件

```jsonc
// config/comtest.json
{
  "model": "6 口板 · 2 组 485 + 2 个 232",
  "station": "STATION-01",
  "baud": 115200,
  "retry": 1,
  "adminPassword": "admin",

  "groups": [
    { "type": "RS485", "a": "COM1", "b": "COM2" },   // 成对：双向测
    { "type": "RS485", "a": "COM3", "b": "COM4" },
    { "type": "RS232", "a": "COM5" },                 // 单口：回环测
    { "type": "RS232", "a": "COM6" }
  ]
}
```

| 字段 | 说明 |
|---|---|
| `a` + `b` | 两个口互连 → 双向测试（485/422） |
| 只有 `a` | 单口回环 → 232 |
| `type` | `RS232` / `RS422` / `RS485`，**可混装** |
| `stressMs` | >0 时反复跑到时间到（压力测试） |
| `adminPassword` | 改配置要输的密码（出厂 `admin`，上线前改掉） |

---

## 📦 内置模版

| 模版 | 用途 |
|---|---|
| `comtest.json` | 主线配置（按实际板子改） |
| `rs232-single.json` | RS232 单口回环 |
| `rs485-pair.json` | RS485 双向（含极性/浮空/轮转/长帧深检） |
| `rs422-pair.json` | RS422 四线全双工 |
| `troubleshoot.json` | **异常排查**：retry=0、采样 5 次、读超时放宽，暴露真问题 |
| `stress-5s.json` | **压力测试**：连跑 5 秒，逐轮记录 |

---

## 🔌 接入 etest 测试平台

只负责测试与出结果，SN / MES 全部交给平台。

```bat
:: 无界面（产线自动工步，最快）
UniversalComTester.exe --etest --station TEST --config comtest.json --close 3

:: CLI 拉起图形界面（首件确认、异常排查）
UniversalComTester.exe --gui --sim --config comtest.json --close 10
```

输出协议：

```
R<{"content":"PASS","status":true,"opts":{"api":"None",...}}>R
```

| 结果 | 退出码 |
|---|---|
| PASS → `status:true` | **0** |
| FAIL → `status:false` | **1** |

**退出码与 status 严格一致**（平台铁律）。失败时 `content` 带错误码，例如：
`FAIL: COM3↔COM4 E2402 300 ms 内未收到任何数据`。

---

## 🧭 错误码

| 段 | 含义 | 例子 |
|---|---|---|
| `E1xxx` | 端口/环境 | `E1100 串口不存在` |
| `E2xxx` | 数据链路 | `E2001 收不到数据` |
| `E24xx` | 串口对 | `E2402 反向不通` / `E2410 极性反` |
| `E3xxx` | 控制信号 | `E3001 引脚电平不符` |

---

## 🩺 命令行工具

```bat
UniversalComTester.exe --selftest          :: 引擎自检（7 个场景）
UniversalComTester.exe --fixture           :: 治具自检（金样回环）
UniversalComTester.exe --diagnose          :: ★ 一键诊断：自动发现串口、逐口验证回环，给结论
UniversalComTester.exe --probe COM3        :: 端口能力探测（DCD/DSR/CTS/RI 能否读）
UniversalComTester.exe --list-ports        :: 列出 USB 串口 VID/PID/SN，用于自动匹配
UniversalComTester.exe --pair COM3,COM4    :: 串口对双向测试
UniversalComTester.exe --judge COM3,COM4 --passive   :: 端口 / 治具归属判定
UniversalComTester.exe --cfgtest           :: 配置表对话框冒烟测试
```

---

## 🏗️ 构建

需要 .NET SDK 8+（net48 目标用 ReferenceAssemblies 包，无需装 VS）。

```bat
cd src
dotnet build App\App.csproj -c Release -f net48              :: Win7+ 通用
dotnet build App\App.csproj -c Release -f net8.0-windows    :: Win10+
```

| 目标 | 产物 | 运行要求 |
|---|---|---|
| `net48` | AnyCPU + Prefer32Bit（PE=I386） | .NET Framework 4.8；Win7 需 KB4490628 + KB4474419 |
| `net8.0-windows` | 自包含 x64 | 无（自带运行时），Win10 1607+ |

---

## 📁 目录结构

```
src/
├─ Core/                 引擎（无 UI 依赖，net8 + net48 双目标）
│  ├─ Win32SerialPort    CreateFile/GetCommModemStatus 等 P/Invoke
│  ├─ TestEngine         单口四层判定
│  ├─ PairTestEngine     串口对双向 + RS485 深检
│  ├─ Configuration      配置模型与加载
│  └─ Logging            环境自检 / 文件日志
└─ App/                  WinForms 界面 + CLI
   ├─ MainForm           主窗口
   ├─ VisualTestPanel    拓扑视图（能量球轨道）
   ├─ Db9Panel           DB9 实时引脚
   ├─ ConfigTableForm    配置表
   └─ Cli*.cs            --selftest / --fixture / --etest / --probe ...

config/                  模版（comtest.json 等）
docs/img/                README 截图
```

---

## ⚠️ 已知限制

| 项 | 说明 |
|---|---|
| **真机未验证** | 串口层按 Win32 API 实现，目前主要在仿真器上验证 |
| 电气参数 | 软件只看逻辑 0/1，看不到 ±12V 幅度，需示波器 |
| RS422 深检 | 只有双向通断，没有 422 专项深检 |
| 桥接检测 | 依赖治具把 DCD 做成反相驱动；共源接法存在结构性盲区 |
| 未签名 | 首次运行可能弹 SmartScreen |
| 配置锁 | 防界面误改，防不了直接编辑 JSON 文件 |

---

## 📄 License

MIT
