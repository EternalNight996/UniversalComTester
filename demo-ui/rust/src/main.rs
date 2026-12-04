// Universal COM AutoTester - UI Demo (Rust / egui + eframe)
// 用途：与 Python(Tkinter) / C#(WinForms) 同规格对比。
// 无硬件可跑：内置模拟器，勾选“模拟 DCD 短路”可复现 C123 类故障。
// 运行：cargo run --release -- --autorun

use std::time::{Duration, Instant};

use eframe::egui;

const PINS: [&str; 4] = ["DCD", "DSR", "CTS", "RI"];

const C_INFO: egui::Color32 = egui::Color32::from_rgb(212, 212, 212);
const C_WARN: egui::Color32 = egui::Color32::from_rgb(255, 193, 77);
const C_ERR: egui::Color32 = egui::Color32::from_rgb(255, 107, 107);
const C_OK: egui::Color32 = egui::Color32::from_rgb(107, 212, 107);

#[derive(PartialEq, Eq, Clone, Copy)]
enum Mode {
    Rs232,
    Rs422,
    Rs485,
}

impl Mode {
    fn label(self) -> &'static str {
        match self {
            Mode::Rs232 => "RS232",
            Mode::Rs422 => "RS422",
            Mode::Rs485 => "RS485",
        }
    }
}

struct App {
    boot: Instant,
    ready_done: bool,
    port: String,
    ports: Vec<String>,
    baud: String,
    mode: Mode,
    fault: bool,
    dtr: i32,
    rts: i32,
    pins: [i32; 4],
    running: bool,
    step: usize,
    next_at: Instant,
    progress: f32,
    status: String,
    banner: String,
    banner_bg: egui::Color32,
    banner_fg: egui::Color32,
    log: Vec<(egui::Color32, String)>,
    opened: bool,
}

impl App {
    fn new(cc: &eframe::CreationContext<'_>) -> Self {
        cc.egui_ctx.set_theme(egui::Theme::Light);
        cc.egui_ctx.set_visuals(egui::Visuals::light());
        install_cjk_font(&cc.egui_ctx);

        let autorun = std::env::args().any(|a| a == "--autorun");
        let mut app = Self {
            boot: Instant::now(),
            ready_done: false,
            port: "COM3".to_string(),
            ports: vec![
                "COM1".to_string(),
                "COM3".to_string(),
                "COM6".to_string(),
                "COM14".to_string(),
                "COM18".to_string(),
            ],
            baud: "115200".to_string(),
            mode: Mode::Rs232,
            fault: false,
            dtr: 0,
            rts: 0,
            pins: [0; 4],
            running: false,
            step: 0,
            next_at: Instant::now(),
            progress: 0.0,
            status: "就绪".to_string(),
            banner: "等待测试".to_string(),
            banner_bg: egui::Color32::from_rgb(232, 232, 232),
            banner_fg: egui::Color32::from_rgb(51, 51, 51),
            log: Vec::new(),
            opened: false,
        };
        app.update_pins();
        app.log(C_INFO, format!("枚举到 {} 个串口：{}", app.ports.len(), app.ports.join(", ")));
        app.set_banner("等待测试", egui::Color32::from_rgb(232, 232, 232), egui::Color32::from_rgb(51, 51, 51));
        if autorun {
            app.start();
        }
        app
    }

    fn log(&mut self, color: egui::Color32, msg: String) {
        let now = std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap_or_default();
        let secs = now.as_secs();
        let ms = now.subsec_millis();
        let h = (secs / 3600 % 24 + 8) % 24; // 本机 UTC+8 简化处理
        let m = secs / 60 % 60;
        let s = secs % 60;
        self.log.push((color, format!("{h:02}:{m:02}:{s:02}.{ms:03} {msg}")));
        if self.log.len() > 500 {
            self.log.remove(0);
        }
    }

    fn set_banner(&mut self, text: &str, bg: egui::Color32, fg: egui::Color32) {
        self.banner = text.to_string();
        self.banner_bg = bg;
        self.banner_fg = fg;
    }

    fn update_pins(&mut self) {
        self.pins[0] = if self.fault && self.dtr == 1 { 0 } else { self.dtr }; // DCD
        self.pins[1] = self.dtr; // DSR
        self.pins[2] = self.rts; // CTS
        self.pins[3] = 0; // RI
    }

    fn start(&mut self) {
        if self.running {
            return;
        }
        self.running = true;
        self.step = 0;
        self.next_at = Instant::now();
        self.dtr = 0;
        self.rts = 0;
        self.progress = 0.0;
        self.log.clear();
        self.update_pins();
        self.set_banner("测试运行中…", egui::Color32::from_rgb(255, 244, 206), egui::Color32::from_rgb(92, 68, 0));
    }

    fn schedule(&mut self, delay: f64) {
        self.next_at = Instant::now() + Duration::from_secs_f64(delay);
    }

    fn tick(&mut self) {
        if !self.running || Instant::now() < self.next_at {
            return;
        }
        let port = self.port.clone();
        let baud = self.baud.clone();
        let dcd = self.pins[0];
        let dsr = self.pins[1];
        let cts = self.pins[2];
        let ri = self.pins[3];

        match self.step {
            0 => {
                self.status = "Level 1 端口通信".to_string();
                self.log(C_INFO, format!("[{port}] 打开端口 @ {baud} 8-N-1"));
                self.schedule(0.14);
            }
            1 => {
                self.progress = 8.0;
                self.log(C_OK, format!("[{port}] Level 1 端口通信 OK"));
                self.schedule(0.08);
            }
            2 => {
                self.progress = 18.0;
                self.log(C_INFO, format!("[{port}] 发送: COMTEST!  (hex 43 4F 4D 54 45 53 54 21)"));
                self.schedule(0.15);
            }
            3 => {
                self.progress = 30.0;
                self.log(C_INFO, format!("[{port}] 接收: COMTEST!"));
                self.schedule(0.06);
            }
            4 => {
                self.progress = 38.0;
                self.log(C_OK, format!("[{port}] Level 2 数据链路 OK  (RTT 148 ms)"));
                self.schedule(0.08);
            }
            5 => {
                self.status = "Level 3 控制信号".to_string();
                self.log(C_INFO, format!("[{port}] 控制 DTR=1，等待 10 ms"));
                self.schedule(0.0);
            }
            6 => {
                self.dtr = 1;
                self.update_pins();
                self.schedule(0.08);
            }
            7 => {
                self.progress = 50.0;
                self.log(C_WARN, format!("[{port}] 引脚状态读取: DCD={dcd}, DSR={dsr}, CTS={cts}, RI={ri}"));
                if dcd != 1 {
                    self.log(C_ERR, format!("[{port}] DCD 信号异常（预期 High，实际 Low）—— 检查是否短路"));
                    self.log(C_ERR, format!("[{port}] 判定失败: DCD 引脚短路 / 未跟随 DTR"));
                    let text = format!("FAIL   {port}：DCD 信号异常（预期 High，实际 Low）");
                    self.set_banner(&text, egui::Color32::from_rgb(253, 231, 233), egui::Color32::from_rgb(164, 38, 44));
                    self.status = "FAIL".to_string();
                    self.progress = 100.0;
                    self.running = false;
                    return;
                }
                self.log(C_OK, format!("[{port}] DCD 跟随 DTR 正常"));
                self.schedule(0.08);
            }
            8 => {
                self.progress = 66.0;
                self.log(C_INFO, format!("[{port}] 控制 RTS=1，等待 10 ms"));
                self.rts = 1;
                self.update_pins();
                self.schedule(0.02);
            }
            9 => {
                self.log(C_WARN, format!("[{port}] 引脚状态读取: DCD={dcd}, DSR={dsr}, CTS={cts}, RI={ri}"));
                if cts != 1 {
                    self.log(C_ERR, format!("[{port}] CTS 信号异常（预期 High，实际 Low）"));
                    let text = format!("FAIL   {port}：CTS 信号异常");
                    self.set_banner(&text, egui::Color32::from_rgb(253, 231, 233), egui::Color32::from_rgb(164, 38, 44));
                    self.status = "FAIL".to_string();
                    self.running = false;
                    return;
                }
                self.log(C_OK, format!("[{port}] CTS 跟随 RTS 正常"));
                self.progress = 82.0;
                self.schedule(0.04);
            }
            10 => {
                self.log(C_INFO, format!("[{port}] 返回静态：DTR=0, RTS=0"));
                self.dtr = 0;
                self.rts = 0;
                self.update_pins();
                self.progress = 94.0;
                self.schedule(0.04);
            }
            _ => {
                self.log(C_OK, format!("[{port}] Level 3 控制信号 OK（DTR/DSR、RTS/CTS、DCD 三项全通过）"));
                self.progress = 100.0;
                self.set_banner(
                    "PASS   全部 3 层通过（Level1 端口 / Level2 数据 / Level3 控制信号）",
                    egui::Color32::from_rgb(223, 246, 221),
                    egui::Color32::from_rgb(14, 107, 14),
                );
                self.status = "PASS".to_string();
                self.running = false;
                return;
            }
        }
        self.step += 1;
    }
}

impl eframe::App for App {
    fn ui(&mut self, ui: &mut egui::Ui, _frame: &mut eframe::Frame) {
        if !self.ready_done {
            self.ready_done = true;
            println!("READY {}", self.boot.elapsed().as_millis());
        }
        self.tick();
        if self.running {
            ui.ctx().request_repaint_after(Duration::from_millis(20));
        }

        {
            // eframe 0.36 会按系统主题覆盖 visuals：这里直接把背景与控件样式改成浅色
            let full = ui.max_rect();
            ui.painter().rect_filled(full, 0.0, egui::Color32::from_rgb(243, 243, 243));
            ui.style_mut().visuals = egui::Visuals::light();
            ui.set_clip_rect(full);
            ui.add_space(6.0);
            ui.spacing_mut().item_spacing.y = 6.0;
            ui.horizontal(|ui| {
                ui.label(
                    egui::RichText::new("Universal COM AutoTester")
                        .size(24.0)
                        .strong(),
                );
                ui.add_space(6.0);
                ui.label(
                    egui::RichText::new("UI Demo · 模拟模式（无需硬件）")
                        .size(13.0)
                        .color(egui::Color32::from_rgb(102, 102, 102)),
                );
            });
            ui.add_space(4.0);

            // ---------------- 端口与模式 ----------------
            egui::Frame {
                stroke: egui::Stroke::new(1.0, egui::Color32::from_rgb(200, 200, 200)),
                inner_margin: egui::Margin::symmetric(10, 8),
                ..Default::default()
            }
            .show(ui, |ui| {
                ui.set_min_width(ui.available_width());
                ui.label(egui::RichText::new("端口与模式").size(12.0).strong());
                ui.horizontal(|ui| {
                    ui.label("串口");
                    egui::ComboBox::from_id_salt("port")
                        .selected_text(&self.port)
                        .width(96.0)
                        .show_ui(ui, |ui| {
                            for p in self.ports.clone() {
                                if ui.selectable_value(&mut self.port, p.clone(), p.clone()).clicked() {
                                    self.log(C_INFO, format!("选择端口: {p}"));
                                }
                            }
                        });
                    if ui.button("刷新").clicked() {
                        let msg = format!("枚举到 {} 个串口：{}", self.ports.len(), self.ports.join(", "));
                        self.log(C_INFO, msg);
                    }
                    if ui.button(if self.opened { "关闭端口" } else { "打开端口" }).clicked() {
                        self.opened = !self.opened;
                        let msg = format!("[{}] {}{}", self.port, if self.opened { "端口打开成功 @ " } else { "端口已关闭 " }, if self.opened { &self.baud } else { "" });
                        self.log(C_INFO, msg);
                    }
                    ui.label("波特率");
                    egui::ComboBox::from_id_salt("baud")
                        .selected_text(&self.baud)
                        .width(80.0)
                        .show_ui(ui, |ui| {
                            for b in ["9600", "19200", "38400", "57600", "115200"] {
                                ui.selectable_value(&mut self.baud, b.to_string(), b);
                            }
                        });
                    ui.label("测试模式");
                    for m in [Mode::Rs232, Mode::Rs422, Mode::Rs485] {
                        ui.radio_value(&mut self.mode, m, m.label());
                    }
                    ui.checkbox(&mut self.fault, "模拟 DCD 短路（故障注入）");
                });
            });

            ui.add_space(6.0);

            // ---------------- 引脚状态 ----------------
            egui::Frame {
                stroke: egui::Stroke::new(1.0, egui::Color32::from_rgb(200, 200, 200)),
                inner_margin: egui::Margin::symmetric(10, 8),
                ..Default::default()
            }
            .show(ui, |ui| {
                ui.set_min_width(ui.available_width());
                ui.label(egui::RichText::new("引脚状态（DTR / RTS 输出 → DSR / DCD / CTS 输入）").size(12.0).strong());
                ui.horizontal(|ui| {
                    for (i, name) in PINS.iter().enumerate() {
                        let v = self.pins[i];
                        let color = if v == 1 {
                            egui::Color32::from_rgb(16, 124, 16)
                        } else {
                            egui::Color32::from_rgb(192, 0, 0)
                        };
                        ui.label(egui::RichText::new(*name).monospace().strong());
                        ui.label(egui::RichText::new(format!("● {v}")).size(20.0).color(color));
                        ui.add_space(28.0);
                    }
                    ui.add_space(30.0);
                    ui.label("输出控制：");
                    let dtr_text = format!("DTR = {}", self.dtr);
                    if ui.button(dtr_text).clicked() {
                        self.dtr ^= 1;
                        self.update_pins();
                        self.log(C_WARN, format!("引脚状态读取: DCD={}, DSR={}, CTS={}, RI={}", self.pins[0], self.pins[1], self.pins[2], self.pins[3]));
                    }
                    let rts_text = format!("RTS = {}", self.rts);
                    if ui.button(rts_text).clicked() {
                        self.rts ^= 1;
                        self.update_pins();
                        self.log(C_WARN, format!("引脚状态读取: DCD={}, DSR={}, CTS={}, RI={}", self.pins[0], self.pins[1], self.pins[2], self.pins[3]));
                    }
                });
            });

            ui.add_space(8.0);

            // ---------------- 操作区 ----------------
            ui.horizontal(|ui| {
                if ui.button(egui::RichText::new("▶ 运行全检").size(15.0)).clicked() {
                    self.start();
                }
                if ui.button("停止").clicked() {
                    self.running = false;
                    self.status = "已停止".to_string();
                    self.set_banner("ABORTED   操作员已停止", egui::Color32::from_rgb(242, 242, 242), egui::Color32::from_rgb(85, 85, 85));
                    self.log(C_WARN, "操作员中止测试".to_string());
                }
                ui.add(egui::ProgressBar::new(self.progress / 100.0).desired_width(300.0).text(format!("{:.0}%", self.progress)));
                ui.label(egui::RichText::new(&self.status).color(egui::Color32::from_rgb(85, 85, 85)));
            });

            ui.add_space(8.0);

            // ---------------- 结果横幅 ----------------
            let banner_bg = self.banner_bg;
            let banner_fg = self.banner_fg;
            let banner_text = self.banner.clone();
            egui::Frame {
                fill: banner_bg,
                inner_margin: egui::Margin::symmetric(8, 12),
                ..Default::default()
            }
            .show(ui, |ui| {
                ui.vertical_centered(|ui| {
                    ui.label(
                        egui::RichText::new(banner_text)
                            .size(20.0)
                            .strong()
                            .color(banner_fg),
                    );
                });
            });

            ui.add_space(8.0);

            // ---------------- 日志 ----------------
            ui.label(egui::RichText::new("日志（毫秒级、分级、带方向）").size(12.0).strong());
            let log_h = 230.0f32;
            egui::Frame {
                fill: egui::Color32::from_rgb(30, 30, 30),
                inner_margin: egui::Margin::same(8),
                ..Default::default()
            }
            .show(ui, |ui| {
                egui::ScrollArea::vertical()
                    .stick_to_bottom(true)
                    .auto_shrink([false, false])
                    .max_height(log_h)
                    .show(ui, |ui| {
                        ui.set_min_height(log_h);
                        for (color, line) in &self.log {
                            ui.label(egui::RichText::new(line).monospace().size(13.0).color(*color));
                        }
                    });
            });
        }
    }
}

fn install_cjk_font(ctx: &egui::Context) {
    let candidates = [
        r"C:\Windows\Fonts\simhei.ttf",
        r"C:\Windows\Fonts\Deng.ttf",
        r"C:\Windows\Fonts\msyh.ttc",
    ];
    for path in candidates {
        if let Ok(bytes) = std::fs::read(path) {
            let mut fonts = egui::FontDefinitions::default();
            fonts.font_data.insert(
                "cjk".to_owned(),
                std::sync::Arc::new(egui::FontData::from_owned(bytes)),
            );
            for family in [egui::FontFamily::Proportional, egui::FontFamily::Monospace] {
                fonts.families.entry(family).or_default().insert(0, "cjk".to_owned());
            }
            ctx.set_fonts(fonts);
            println!("FONT {path}");
            return;
        }
    }
    println!("FONT none");
}

fn main() -> eframe::Result<()> {
    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_inner_size([980.0, 680.0])
            .with_min_inner_size([900.0, 620.0]),
        ..Default::default()
    };
    eframe::run_native(
        "Universal COM AutoTester - UI Demo  |  Rust / egui",
        options,
        Box::new(|cc| Ok(Box::new(App::new(cc)))),
    )
}
