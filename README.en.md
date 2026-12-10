# 🔌 Universal COM AutoTester —— from "the port responds" to "every pin is right"

<p align="center"><img src="assets/readme/main.png" width="100%" alt="Universal COM AutoTester main window: templates, live topology, DB9 pins, log and stats" /></p>

<p align="center">
  <img src="https://img.shields.io/badge/version-0.2.0--alpha-orange" alt="version" />
  <img src="https://img.shields.io/badge/.NET-4.8%20%7C%208.0-512BD4" alt="dotnet" />
  <img src="https://img.shields.io/badge/platform-Win7%20SP1%2B%20x86%2Fx64-0078D4" alt="platform" />
  <img src="https://img.shields.io/badge/dependencies-zero-brightgreen" alt="deps" />
  <img src="https://img.shields.io/badge/license-MIT-blue" alt="license" />
</p>

**English (default)** · [简体中文](README.md)

## 🎯 What problem does it solve

The old line used `APPAutoComTest_V2301001.exe`. It does one thing: send `COMTEST!` and see whether it comes back.

Then came this case — **cold solder joint at C123 shorted COM14_B's DCD onto COM3**:

| What the old tool saw | What actually happened |
|---|---|
| TXD/RXD OK ✅ | The main data path really was fine |
| **PASS, shipped** ❌ | The shorted DCD corrupted COM3 modem status; the customer returned it |

**"Data flows" and "control lines are correct" are two different claims.** The old tool only verified the first.

Universal COM AutoTester verifies the second — it excites DTR/RTS/CTS/DSR/DCD/RI one by one, reads them back, and compares against a truth table.

| Capability | What you get |
|---|---|
| **Four-layer verdict** | Port opens → data flows → pins match → RS485 electricals, stop at the first failure |
| **Truth-table driven** | Expected pin states live in config; new product = new table, no code change |
| **Co-source blind-spot guard** | Detects the "DTR drives both DSR and DCD" antipattern (see below) |
| **Zero dependencies** | Raw Win32 P/Invoke (`CreateFile` / `SetCommState`), no `System.IO.Ports` |
| **One codebase, two runtimes** | `net48` for Win7 SP1 32-bit line machines, `net8.0-windows` for new boxes, ~90% shared |
| **etest-ready** | Emits `R<json>R` as the last line; exit code equals the verdict; the platform never parses logs |

## 💡 The wiring trap you must know

If the fixture wires **DTR to both DSR and DCD** (co-source excitation), then a **DCD–DSR short still passes everything green** — both pins are driven by the same source, so reading them back cannot tell them apart.

This is a trap we hit while designing the truth table:

| Wiring | DCD reading when DTR toggles | Detects DCD–DSR bridge? |
|---|---|---|
| `DTR → DSR`, `DTR → DCD` (co-source) | follows DTR | ❌ **blind** |
| `DTR → DSR`, `¬DTR → DCD` (inverted) | opposite of DTR | ✅ readings collide on a short |

```jsonc
// Correct: drive DCD from an inverted source so a short becomes visible
"dcdSource": "inv-dtr",
"dsrSource": "dtr"
```

> Both wirings are supported (`dcdSource` / `dsrSource` / `ctsSource` / `riSource` accept `dtr` / `rts` / `inv-dtr` / `inv-rts` / `high` / `low`), but **only the inverted wiring can expose the co-source blind spot**.

## ⚡ Quick start

```bat
:: 1) Verify the program itself with no hardware (7 scenarios, incl. a deliberate false-pass)
UniversalComTester.exe --selftest

:: 2) Find out what your fixture actually connects (biggest time saver)
UniversalComTester.exe --diagnose

:: 3) GUI
UniversalComTester.exe

:: 4) Hook up to the etest platform (platform owns SN; this app only returns the verdict)
UniversalComTester.exe --etest --config comtest.json
```

<p align="center"><strong>⭐ If it saved you one customer complaint, a Star is the best thanks</strong></p>

## 🔍 The four layers

Stops at the first failing layer; never lets a later lucky pass mask an earlier problem.

| Layer | What is checked | Codes | Typical cause |
|---|---|---|---|
| **L1 port** | Opens, baud rate settable | `E1100`~`E1103` | USB unplugged, port held by a terminal, driver missing |
| **L2 data link** | Send, receive within timeout, byte-compare | `E2001`~`E2003` | No loopback, baud mismatch, cable too long |
| **L3 pin truth table** | Excite DTR/RTS, read back DSR/DCD/CTS/RI | `E3001`~`E3003` | Cold joint, short, probe not seated |
| **L4 RS485 deep check** | Polarity, floating bus, DE ping-pong, long-frame BER | `E2410`~`E2413` | A/B swapped, missing termination, slow DE release |

L3 is not "sample once" — it is **toggle → sample → compare**: set DTR=1 and read a round, then DTR=0 and read again, checking whether each pin **follows** its control line. Only motion exposes bridges.

L4 runs in RS485 mode only:

| Sub-check | Method | Code |
|---|---|---|
| Polarity | Measure A→B and B→A separately | `E2410` |
| Floating bus | Sample during idle for spurious data | `E2411` |
| DE ping-pong | Alternate TX/RX rapidly, count success rate | `E2412` |
| Long-frame BER | Send long frames, compute BER | `E2413` |

## 🖥️ Interface

<p align="center"><img src="assets/readme/running.png" width="100%" alt="Running: red stop button, topology energy balls, live log" /></p>

| Area | Purpose |
|---|---|
| **Live topology** (center) | One card per test item; energy balls on dashed rails show data direction — traversed segments lit, remaining dim |
| **DB9 live pins** (top right) | Real-time level of all 9 pins; lit pins glow with a highlight core; arrows at the bottom show TXD/RXD flow |
| **Log** (bottom left) | Millisecond timestamps, severity colouring, port + direction labelled |
| **Live stats** (bottom right) | Total / pass / fail / first-pass yield / average duration |

While running, **"Start" turns red into "Stop"**, and every configuration button (config table, fixture self-check, lock) greys out automatically — an operator cannot change config mid-test.

### Topology: showing which wire is actually moving

<p align="center"><img src="assets/readme/topology.png" width="100%" alt="Topology close-up: two RS485 pairs on top, two RS232 single-port loopbacks below" /></p>

- **Port pair** (`COM1↔COM2`): two rails, one energy ball each, phases offset by 0.37 turn — they alternate instead of marching in lockstep
- **Single-port loopback** (`COM5`): one rail, the ball shuttles between TXD and RXD with ease-in-out at the ends
- Traversed = thick dark dashes, remaining = thin light dashes

### DB9: every pin should be unmistakable

<p align="center"><img src="assets/readme/db9.png" width="380" alt="DB9 live pins: lit pins glow with a highlight" /></p>

Metallic pin body, saturated fill + outer glow + white highlight core when lit — readable even at 300% scaling.

### Config table: operators should never guess what "blank" means

<p align="center"><img src="assets/readme/config-table.png" width="620" alt="Config table: visible single-port loopback option and a live mode column" /></p>

| Design choice | Why |
|---|---|
| Peer column's first entry is a visible **"(single-port loopback)"** instead of blank | Operators read "loopback = wire it to itself", so blank is easy to mistake |
| An extra **"Mode"** column shows loopback / port-pair live | Self-check right after editing, not after a failed run |
| Selecting **itself** as peer auto-resets with a hint | The same port would be opened twice, producing a misleading `E1101 port busy` |
| Config table **follows the selected template**; title shows the filename | Editing the stress template but writing into `comtest.json` was a real bug |
| **Save as template / Reload** live here | The main toolbar keeps a single "Config" entry instead of accumulating buttons |

## ⚙️ Configuration: a single file

The program reads **`<exe dir>\config\`** and prints the full path on the first screen of the log. No restart needed — hit "⟳ Reload" in the config table.

```jsonc
{
  "model": "6-port board · 2× RS485 + 2× RS232",
  "baud": 115200,
  "retry": 1,                    // env errors (port missing/busy) skip retry entirely
  "readTimeoutMs": 500,
  "payload": "COMTEST!",
  "adminPassword": "admin",      // for editing config and unlocking the UI
  "dcdSource": "inv-dtr",        // pin excitation sources, see the wiring trap above
  "dsrSource": "dtr",
  "rs485DeepCheck": true,
  "rtsDirectionControl": false,  // set true when RTS drives DE
  "groups": [
    { "type": "RS485", "a": "COM1", "b": "COM2" },   // a pair
    { "type": "RS232", "a": "COM5" }                 // single-port loopback (b omitted)
  ]
}
```

> `"a": "COM5", "b": "COM5"` is **automatically treated as a single-port loopback** — that is the most natural way an operator mis-fills it, and it should not be an error.

## 📦 Built-in templates

| Template | Purpose |
|---|---|
| `comtest.json` | Default 6-port board (2× RS485 + 2× RS232) |
| `rs232-single.json` | RS232 · 4-port single loopback |
| `rs485-pair.json` | RS485 · 2 port pairs |
| `rs422-pair.json` | RS422 · 2 four-wire full-duplex pairs |
| `troubleshoot.json` | Per-pin diagnosis on a single port |
| `stress-5s.json` | 5-second stress (stops early after 3 consecutive all-fail rounds) |
| `fixture-rs232.json` / `fixture-pair.json` | Golden-sample fixture self-check |

## 🤖 etest platform integration

**SN and MES belong to the platform.** This program is a test executor that returns a verdict.

```bat
UniversalComTester.exe --etest --config comtest.json
```

Last line contract:

```
R<{"content":"PASS","status":true,"opts":{"api":"None","task":"","init":false,"full":false,"filter":[],"args":[],"command":[]}}>R
```

| Item | Contract |
|---|---|
| Result line | Last line of the log, wrapped in `R<` … `>R` |
| `status` | `true` = PASS, `false` = FAIL |
| `content` | `PASS`, or `FAIL: <port> <code> <detail>` |
| **Exit code** | **Must equal `status`** (0 = PASS, 1 = FAIL); the platform keys off it |
| Close countdown | `--close 3` (default) auto-closes after 3 seconds |

## 🩺 One-shot diagnosis (the biggest time saver)

When you do not know how the fixture is wired or which ports to put in config:

```bat
UniversalComTester.exe --diagnose
```

```text
=== Serial port diagnosis ===
[1] Found 4 ports: COM1 COM3 COM5 COM7
[3] Per-port loopback self-test
    Port    Exists Busy Open  TX    RX    Verdict
    ------  ------ ---- ----  ----  ----  ------------------------------
    COM1    yes    no   OK       5     5  loopback OK
    COM3    yes    no   OK       5     0  opens, receives nothing
    COM5    no     no   --       0     0  port missing
    COM7    yes    yes  --       0     0  held by another process

[4] Conclusion
    x missing: COM5 -- check USB / driver / numbering
    x busy: COM7 -- close the terminal that holds it
    ! opens but receives nothing: COM3 -- no loopback, fixture does not bridge TXD-RXD
    + loopback OK: COM1 -- usable as-is
```

**"Opens but receives nothing" = the fixture does not bridge TXD–RXD**, which resolves most on-site confusion immediately.

## 🧯 Error codes and hints

Twenty codes, each carrying plain-language "where to measure next" guidance. The CLI prints a `[排查]` line on failure; the GUI writes a `HINT` log line:

| Code | Meaning | First thing to check |
|---|---|---|
| `E1100` | Port does not exist | Device Manager, swap USB port, `--list-ports` |
| `E1101` | Port busy | Close the terminal; ensure the port is not listed twice |
| `E1102` | Open failed | Baud rate match; swap cable |
| `E1103` | Port vanished mid-test | Loose USB, insufficient power |
| `E2001` | RX timeout | Fixture must bridge TXD–RXD (2–3 on RS232) |
| `E2002` | Data mismatch | Baud / parity / stop bits |
| `E2003` | TX failed | Cable unplugged, port stolen |
| `E2401` | Forward A→B dead | RS485 straight A-A / B-B; A/B swapped |
| `E2402` | Reverse B→A dead | One-way fault → check the transmitter / DE control |
| `E2410` | RS485 polarity reversed | Swap A and B |
| `E2411` | Bus floating / noisy | Add 120Ω termination + bias resistors |
| `E2412` | Direction switching abnormal | DE releases too slowly or is always enabled |
| `E2413` | Long-frame bit errors | Termination, cable length, common ground |
| `E3001` | Pin differs from truth table | Probe positions, excitation config, compare against a known-good board |
| `E3002` | Pin does not change with excitation | Suspected short/open, probe not seated |
| `E3003` | Pin does not follow its control line | Fixture wiring; inverted wiring needs `inv-*` |
| `E9000` | Internal error | Send `logs\crash-*.txt` to the developer |
| `E9001` | Operator aborted | Not a fault |

## 🧰 Command line

| Command | Purpose | Needs hardware |
|---|---|---|
| `--selftest` | 7-scenario engine self-test (includes a deliberate false-pass) | ❌ |
| `--fixture` | Golden-sample fixture self-check | fixture |
| `--diagnose` | Enumerate ports, verify loopback per port, conclude | ports |
| `--probe COM3` | Single-port capability probe (DCD/DSR/CTS/RI readable) | yes |
| `--pair COM1,COM2` | Bidirectional pair verification | yes |
| `--judge COM1,COM2 --passive` | Decide whether it is the port or the fixture | yes |
| `--etest` | Platform mode (`R<...>R` + exit code) | optional `--sim` |
| `--list-ports` | List local serial ports | ❌ |
| `--perftest` | Topology paint frame-time benchmark | ❌ |
| `--cfgtest [file]` | Config table build smoke test | ❌ |

Common flags: `--config <file>`, `--sim` (simulated ports), `--sn <value>`, `--close <seconds>`, `--demo` (slow motion).

## 🏗️ Architecture

```text
src/
├── Core/                       UI-free, unit-testable
│   ├── Win32SerialPort.cs      Raw CreateFile/SetCommState/GetCommModemStatus
│   ├── SimulatedPort.cs        Simulated ports (--sim / --selftest)
│   ├── TestEngine.cs           Single port: L1 → L2 → L3
│   ├── PairTestEngine.cs       Port pair: L1 → L2 both ways → L3 → L4
│   ├── BoardRunner.cs          Multi-port scheduling + board verdict
│   ├── FixtureGate.cs          Fixture self-check validity (8 hours)
│   └── ErrorCodes.cs           Codes + Describe + Hint
└── App/                        WinForms
    ├── MainForm.cs             Main window, log queue, locked mode
    ├── VisualTestPanel.cs      Live topology (cached static layer + dynamic balls)
    ├── Db9Panel.cs             DB9 pin rendering
    ├── ConfigTableForm.cs      Config table (3 tabs)
    ├── GfxCache.cs             Font and glow bitmap cache
    └── Cli*.cs                 CLI mode implementations
```

### Performance work

30 fps on the topology is not a guess:

| Problem | Fix |
|---|---|
| `new Font` / `PathGradientBrush` every frame | Cache fonts by size; pre-render glow bitmaps |
| Per-segment `DrawLine` for dashes (1000+ per frame) | `DashPattern` draws two segments (traversed / remaining) |
| Static-layer bitmap copy is slower than direct paint at 200% DPI | Bitmap cache enabled only at ≤150% scaling |
| One `BeginInvoke` per log line floods the UI queue | Lock-free queue, drained in batches each frame |
| Log file flushed per line | Flush every 20 lines |
| `RichTextBox` slows down as it grows | Trim to the latest 6000 lines |

Measured at 200% DPI:

```text
--perftest   before 25.8 ms/frame → after 2.4 ~ 7.4 ms/frame (varies with load)
runtime PERF log line: 1.75 ~ 2.34 ms/frame, ~6% of the 30fps budget
```

## 🔨 Build

```bat
:: Requires .NET SDK 8 + .NET Framework 4.8 reference assemblies
cd src
dotnet build App\App.csproj -c Release -f net48            :: line delivery (Win7 SP1 / x64)
dotnet build App\App.csproj -c Release -f net8.0-windows   :: newer machines

:: Publish
dotnet publish App\App.csproj -c Release -f net48 -o ..\dist\net48-AnyCPU
dotnet publish App\App.csproj -c Release -f net8.0-windows -r win-x64 --self-contained true -o ..\dist\net8
```

`net48` is built as **AnyCPU + Prefer32Bit** — one exe runs on both Win7 SP1 32-bit and Win11 x64 line machines.

## ⚠️ Known limitations

Stated honestly to prevent misuse:

| Limitation | Detail |
|---|---|
| **Real-hardware validation is incomplete** | The build machine has no serial ports; `Win32SerialPort` is exercised mainly through `SimulatedPort` and self-tests. Run `--diagnose` and `--fixture` before first line deployment |
| **Win7 SP1 32-bit not physically tested** | `net48-AnyCPU` targets it, but no real-machine sign-off record yet |
| **No SN / MES** | By design these belong to the etest platform; `--sn` is accepted but unused in logic |
| **L4 needs fixture support** | Polarity / floating / DE checks assume 120Ω termination and bias resistors exist; otherwise results are indicative only |
| **RS422 is data-layer only** | Electrical quality of the TX+/TX− differential pair is not measured |
| **No remote telemetry** | Fully local; nothing is sent anywhere except the agreed etest result line |

## 📚 Docs and links

- [Requirements review](需求评审报告.md) · [Language comparison](三语言_Windows_Linux_全类对比.md) · [Open-source survey](开源项目调研.md)
- Historical UI prototypes: `demo-ui/` (C# / Rust / Python side by side)
- [Report an issue](https://github.com/EternalNight996/UniversalComTester/issues)

## 📄 License

MIT — use it, change it, ship it to your line.
