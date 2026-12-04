"""
Universal COM AutoTester - UI Demo (Python 3 / Tkinter)

用途：与 C#(WinForms) / Rust(egui) 同规格对比，验证 UI 开发成本、外观、部署形态。
特性：
  - 无硬件可跑：内置模拟器（勾选"模拟 DCD 短路"可复现 C123 类故障）
  - 同一套布局：端口/波特率/模式、引脚指示灯、DTR/RTS 控制、进度、彩色日志、结果横幅
  - 支持 --autoclose <ms> 自动退出（用于构建/启动耗时自动测量）
运行：python demo.py
"""

import sys
import time
import tkinter as tk
from tkinter import ttk

T0 = time.perf_counter()
PINS = ("DCD", "DSR", "CTS", "RI")
LEVEL_COLORS = {
    "INFO": "#d4d4d4",
    "WARN": "#ffc14d",
    "ERROR": "#ff6b6b",
    "OK": "#6bd46b",
}


class DemoApp(tk.Tk):
    def __init__(self):
        super().__init__()
        self.title("Universal COM AutoTester - UI Demo  |  Python 3.13 / Tkinter")
        self.geometry("980x680")
        self.minsize(900, 620)
        self.configure(bg="#f3f3f3")

        self.pins = {p: 0 for p in PINS}
        self.dtr = 0
        self.rts = 0
        self.running = False
        self.seq = []
        self.seq_idx = 0
        self.ready_reported = False

        self.var_port = tk.StringVar(value="COM3")
        self.var_baud = tk.StringVar(value="115200")
        self.var_mode = tk.StringVar(value="RS232")
        self.var_fault = tk.BooleanVar(value=False)
        self.var_progress = tk.DoubleVar(value=0.0)
        self.var_status = tk.StringVar(value="就绪")

        self._build_ui()
        self.refresh_ports()
        self.update_pins()

        self.after(60, self._report_ready)

    # ---------- UI ----------
    def _build_ui(self):
        try:
            ttk.Style().theme_use("vista")
        except tk.TclError:
            pass

        root = ttk.Frame(self, padding=(14, 12, 14, 12))
        root.pack(fill="both", expand=True)

        # 标题
        head = ttk.Frame(root)
        head.pack(fill="x")
        ttk.Label(head, text="Universal COM AutoTester", font=("Segoe UI", 15, "bold")).pack(side="left")
        ttk.Label(head, text="  UI Demo · 模拟模式（无需硬件）", foreground="#666").pack(side="left", pady=(6, 0))

        # 参数区
        box = ttk.LabelFrame(root, text=" 端口与模式 ", padding=(10, 8))
        box.pack(fill="x", pady=(10, 0))

        ttk.Label(box, text="串口").grid(row=0, column=0, sticky="w")
        self.cb_port = ttk.Combobox(box, textvariable=self.var_port, width=10, state="readonly")
        self.cb_port.grid(row=1, column=0, sticky="w", padx=(0, 8))

        ttk.Button(box, text="刷新", width=6, command=self.refresh_ports).grid(row=1, column=1, padx=(0, 8))
        self.btn_open = ttk.Button(box, text="打开端口", width=10, command=self.toggle_port)
        self.btn_open.grid(row=1, column=2, padx=(0, 16))

        ttk.Label(box, text="波特率").grid(row=0, column=3, sticky="w")
        ttk.Combobox(box, textvariable=self.var_baud, width=9, state="readonly",
                     values=["9600", "19200", "38400", "57600", "115200"]).grid(row=1, column=3, sticky="w", padx=(0, 16))

        ttk.Label(box, text="测试模式").grid(row=0, column=4, sticky="w")
        ttk.Combobox(box, textvariable=self.var_mode, width=8, state="readonly",
                     values=["RS232", "RS422", "RS485"]).grid(row=1, column=4, sticky="w", padx=(0, 16))

        ttk.Checkbutton(box, text="模拟 DCD 短路（故障注入）", variable=self.var_fault).grid(
            row=1, column=5, sticky="w", padx=(0, 8))

        # 引脚区
        pins = ttk.LabelFrame(root, text=" 引脚状态（DTR / RTS 输出 → DSR / DCD / CTS 输入） ", padding=(10, 8))
        pins.pack(fill="x", pady=(10, 0))

        self.pin_labels = {}
        for i, name in enumerate(PINS):
            cell = ttk.Frame(pins)
            cell.grid(row=0, column=i, padx=(0, 26), sticky="w")
            ttk.Label(cell, text=name, font=("Consolas", 10, "bold")).pack(side="left")
            lab = tk.Label(cell, text="● 0", font=("Segoe UI", 14), fg="#c00000", width=4, anchor="w")
            lab.pack(side="left")
            self.pin_labels[name] = lab

        out = ttk.Frame(pins)
        out.grid(row=0, column=4, padx=(10, 0), sticky="w")
        ttk.Label(out, text="输出控制：").pack(side="left")
        self.btn_dtr = ttk.Button(out, text="DTR = 0", width=10, command=lambda: self.toggle_out("dtr"))
        self.btn_dtr.pack(side="left", padx=(0, 6))
        self.btn_rts = ttk.Button(out, text="RTS = 0", width=10, command=lambda: self.toggle_out("rts"))
        self.btn_rts.pack(side="left")

        # 操作区
        act = ttk.Frame(root)
        act.pack(fill="x", pady=(12, 0))
        self.btn_run = ttk.Button(act, text="▶ 运行全检", width=14, command=self.run_selftest)
        self.btn_run.pack(side="left")
        ttk.Button(act, text="停止", width=8, command=self.stop).pack(side="left", padx=(8, 14))
        ttk.Progressbar(act, variable=self.var_progress, maximum=100.0, length=320).pack(side="left", padx=(0, 12))
        ttk.Label(act, textvariable=self.var_status, foreground="#555").pack(side="left")

        # 结果横幅
        self.banner = tk.Label(root, text="等待测试", font=("Segoe UI", 13, "bold"),
                               bg="#e8e8e8", fg="#333", height=2)
        self.banner.pack(fill="x", pady=(10, 0))

        # 日志区
        logf = ttk.LabelFrame(root, text=" 日志（毫秒级、分级、带方向） ", padding=(6, 6))
        logf.pack(fill="both", expand=True, pady=(10, 0))
        self.log_text = tk.Text(logf, height=12, wrap="none", font=("Consolas", 9),
                                bg="#1e1e1e", fg="#d4d4d4", insertbackground="#d4d4d4",
                                relief="flat", borderwidth=0)
        self.log_text.pack(side="left", fill="both", expand=True)
        sb = ttk.Scrollbar(logf, command=self.log_text.yview)
        sb.pack(side="right", fill="y")
        self.log_text.configure(yscrollcommand=sb.set, state="disabled")
        for lvl, color in LEVEL_COLORS.items():
            self.log_text.tag_configure(lvl, foreground=color)

    # ---------- 基础动作 ----------
    def _report_ready(self):
        if self.ready_reported:
            return
        self.ready_reported = True
        print(f"READY {int((time.perf_counter() - T0) * 1000)}")
        sys.stdout.flush()

    def refresh_ports(self):
        ports = ["COM1", "COM3", "COM6", "COM14", "COM18"]
        self.cb_port["values"] = ports
        if self.var_port.get() not in ports:
            self.var_port.set(ports[1])
        self.log("INFO", f"枚举到 {len(ports)} 个串口：{', '.join(ports)}")

    def toggle_port(self):
        if self.btn_open["text"] == "打开端口":
            self.btn_open.configure(text="关闭端口")
            self.log("INFO", f"[{self.var_port.get()}] 端口打开成功 @ {self.var_baud.get()}")
        else:
            self.btn_open.configure(text="打开端口")
            self.log("INFO", f"[{self.var_port.get()}] 端口已关闭")

    def toggle_out(self, which):
        if which == "dtr":
            self.dtr ^= 1
            self.btn_dtr.configure(text=f"DTR = {self.dtr}")
        else:
            self.rts ^= 1
            self.btn_rts.configure(text=f"RTS = {self.rts}")
        self.update_pins()
        self.log("WARN", f"引脚状态读取: DCD={self.pins['DCD']}, DSR={self.pins['DSR']}, "
                         f"CTS={self.pins['CTS']}, RI={self.pins['RI']}")

    def update_pins(self):
        fault = self.var_fault.get()
        self.pins["DSR"] = self.dtr
        self.pins["DCD"] = 0 if (fault and self.dtr) else self.dtr
        self.pins["CTS"] = self.rts
        self.pins["RI"] = 0
        for name, lab in self.pin_labels.items():
            v = self.pins[name]
            lab.configure(text=f"● {v}", fg="#107c10" if v else "#c00000")

    def banner_set(self, text, bg, fg):
        self.banner.configure(text=text, bg=bg, fg=fg)

    def log(self, level, msg):
        now = time.time()
        ts = time.strftime("%H:%M:%S", time.localtime(now)) + f".{int(now * 1000) % 1000:03d}"
        tag = level if level in LEVEL_COLORS else "INFO"
        self.log_text.configure(state="normal")
        self.log_text.insert("end", f"{ts} {level:<5} {msg}\n", tag)
        self.log_text.see("end")
        self.log_text.configure(state="disabled")

    # ---------- 测试序列 ----------
    def run_selftest(self):
        if self.running:
            return
        self.running = True
        self.dtr = self.rts = 0
        self.btn_dtr.configure(text="DTR = 0")
        self.btn_rts.configure(text="RTS = 0")
        self.var_progress.set(0)
        self.update_pins()
        self.log_text.configure(state="normal")
        self.log_text.delete("1.0", "end")
        self.log_text.configure(state="disabled")
        self.banner_set("测试运行中…", "#fff4ce", "#5c4400")
        self.seq = self._build_sequence()
        self.seq_idx = 0
        self._next_step()

    def _build_sequence(self):
        port = self.var_port.get()
        steps = []

        def step(delay, fn):
            steps.append((delay, fn))

        step(0, lambda: (self.var_status.set("Level 1 端口通信"), self.log("INFO", f"[{port}] 打开端口 @ {self.var_baud.get()} 8-N-1")))
        step(140, lambda: (self._prog(8), self.log("OK", f"[{port}] Level 1 端口通信 OK")))
        step(80, lambda: (self._prog(18), self.log("INFO", f"[{port}] 发送: COMTEST!  (hex 43 4F 4D 54 45 53 54 21)")))
        step(150, lambda: (self._prog(30), self.log("INFO", f"[{port}] 接收: COMTEST!")))
        step(60, lambda: (self._prog(38), self.log("OK", f"[{port}] Level 2 数据链路 OK  (RTT 148 ms)")))
        step(80, lambda: (self.var_status.set("Level 3 控制信号"), self.log("INFO", f"[{port}] 控制 DTR=1，等待 10 ms")))
        step(0, lambda: self._drive("dtr", 1))
        step(80, lambda: self._check_dcd(port))
        return steps

    def _drive(self, which, value):
        if which == "dtr":
            self.dtr = value
        else:
            self.rts = value
        self.update_pins()

    def _check_dcd(self, port):
        self._prog(50)
        self.log("WARN", f"[{port}] 引脚状态读取: DCD={self.pins['DCD']}, DSR={self.pins['DSR']}, "
                         f"CTS={self.pins['CTS']}, RI={self.pins['RI']}")
        if self.pins["DCD"] != 1:
            self.log("ERROR", f"[{port}] DCD 信号异常（预期 High，实际 Low）—— 检查是否短路")
            self.log("ERROR", f"[{port}] 判定失败: DCD 引脚短路 / 未跟随 DTR")
            self.banner_set(f"FAIL   {port}：DCD 信号异常（预期 High，实际 Low）", "#fde7e9", "#a4262c")
            self.var_status.set("FAIL")
            self._prog(100)
            self.running = False
            return
        self.log("OK", f"[{port}] DCD 跟随 DTR 正常")
        self.after(80, lambda: self._rest(port))

    def _rest(self, port):
        self._prog(66)
        self.log("INFO", f"[{port}] 控制 RTS=1，等待 10 ms")
        self._drive("rts", 1)
        self.update_pins()
        self.log("WARN", f"[{port}] 引脚状态读取: DCD={self.pins['DCD']}, DSR={self.pins['DSR']}, "
                         f"CTS={self.pins['CTS']}, RI={self.pins['RI']}")
        if self.pins["CTS"] != 1:
            self.log("ERROR", f"[{port}] CTS 信号异常（预期 High，实际 Low）")
            self.banner_set(f"FAIL   {port}：CTS 信号异常", "#fde7e9", "#a4262c")
            self.running = False
            return
        self.log("OK", f"[{port}] CTS 跟随 RTS 正常")
        self._prog(82)
        self.log("INFO", f"[{port}] 返回静态：DTR=0, RTS=0")
        self._drive("dtr", 0)
        self._drive("rts", 0)
        self._prog(94)
        self.log("OK", f"[{port}] Level 3 控制信号 OK（DTR/DSR、RTS/CTS、DCD 三项全通过）")
        self._prog(100)
        self.banner_set("PASS   全部 3 层通过（Level1 端口 / Level2 数据 / Level3 控制信号）", "#dff6dd", "#0e6b0e")
        self.var_status.set("PASS")
        self.running = False

    def _prog(self, v):
        self.var_progress.set(v)

    def _next_step(self):
        if not self.running or self.seq_idx >= len(self.seq):
            return
        delay, fn = self.seq[self.seq_idx]
        self.seq_idx += 1
        if delay > 0:
            self.after(delay, lambda: (fn(), self._next_step()))
        else:
            fn()
            self.after(5, self._next_step)

    def stop(self):
        self.running = False
        self.var_status.set("已停止")
        self.banner_set("ABORTED   操作员已停止", "#f2f2f2", "#555")
        self.log("WARN", "操作员中止测试")


def main():
    app = DemoApp()
    if "--autorun" in sys.argv:
        app.after(300, app.run_selftest)
    if "--autoclose" in sys.argv:
        ms = int(sys.argv[sys.argv.index("--autoclose") + 1])
        app.after(ms, app.destroy)
    app.mainloop()


if __name__ == "__main__":
    main()
