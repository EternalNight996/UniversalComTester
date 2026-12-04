# -*- coding: utf-8 -*-
"""
生成 DB9 母头与治具接法示意图（Pillow，无需外部资源）。
输出：
  db9-female.png        DB9 母头（DTE 侧）针脚定义
  fixture-wiring.png    RS232 单口回环 / RS485 成对 / RS422 成对 对比
"""
import os
from PIL import Image, ImageDraw, ImageFont

OUT = os.path.dirname(os.path.abspath(__file__))
FONT = r"C:\Windows\Fonts\msyh.ttc"

BG = (255, 255, 255)
INK = (31, 35, 40)
MUTED = (110, 119, 129)
LINE = (208, 215, 222)
PANEL = (246, 248, 250)
OUT_COLOR = (9, 105, 218)
IN_COLOR = (26, 127, 55)
GND_COLOR = (110, 119, 129)
CTRL_COLOR = (188, 76, 0)
RED = (207, 34, 46)


def font(size):
    return ImageFont.truetype(FONT, size, index=0)


def poly(draw, pts, fill=None, outline=None, width=2):
    if fill:
        draw.polygon(pts, fill=fill)
    if outline:
        draw.line(list(pts) + [pts[0]], fill=outline, width=width, joint="curve")


def text(draw, xy, s, size=22, color=INK, anchor="la"):
    draw.text(xy, s, font=font(size), fill=color, anchor=anchor)


# ----------------------------------------------------------------------------
# 图 1：DB9 母头针脚
# ----------------------------------------------------------------------------
def draw_db9():
    W, H = 1600, 900
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)

    text(d, (60, 44), "DB9 母头（9 针 D-Sub，DTE 侧 / 电脑侧）针脚定义", 36, INK)
    text(d, (60, 98), "正视连接器（面对插孔方向）：上排 1–5，下排 6–9", 22, MUTED)

    sx0, sy0, sx1, sy1 = 90, 200, 720, 620
    inset = 70
    shell = [(sx0, sy0), (sx1, sy0), (sx1 - inset, sy1), (sx0 + inset, sy1)]
    poly(d, shell, fill=(226, 226, 228), outline=(150, 152, 156), width=4)

    inner = [(sx0 + 34, sy0 + 34), (sx1 - 34, sy0 + 34),
             (sx1 - inset + 6, sy1 - 34), (sx0 + inset - 6, sy1 - 34)]
    poly(d, inner, fill=(250, 250, 251), outline=(178, 180, 184), width=3)

    top_y = sy0 + 100
    bot_y = sy1 - 92
    top_x = [150 + i * 118 for i in range(5)]
    bot_x = [209 + i * 118 for i in range(4)]

    pins = {
        1: ("DCD", IN_COLOR), 2: ("RXD", IN_COLOR), 3: ("TXD", OUT_COLOR),
        4: ("DTR", OUT_COLOR), 5: ("GND", GND_COLOR), 6: ("DSR", IN_COLOR),
        7: ("RTS", OUT_COLOR), 8: ("CTS", IN_COLOR), 9: ("RI", IN_COLOR),
    }

    for idx, x in enumerate(top_x):
        n = idx + 1
        name, color = pins[n]
        d.ellipse([x - 26, top_y - 26, x + 26, top_y + 26], fill=(255, 255, 255), outline=color, width=5)
        d.ellipse([x - 13, top_y - 13, x + 13, top_y + 13], fill=(236, 238, 241))
        text(d, (x, top_y), str(n), 24, INK, anchor="mm")
        text(d, (x, top_y - 50), name, 23, color, anchor="mm")

    for idx, x in enumerate(bot_x):
        n = idx + 6
        name, color = pins[n]
        d.ellipse([x - 26, bot_y - 26, x + 26, bot_y + 26], fill=(255, 255, 255), outline=color, width=5)
        d.ellipse([x - 13, bot_y - 13, x + 13, bot_y + 13], fill=(236, 238, 241))
        text(d, (x, bot_y), str(n), 24, INK, anchor="mm")
        text(d, (x, bot_y + 50), name, 23, color, anchor="mm")

    text(d, (sx0, sy1 + 30), "外壳为梯形（上宽下窄），可据此判断正反，避免插反", 20, MUTED)

    # ---- 右侧图例 ----
    lx = 810
    text(d, (lx, 196), "方向（相对 DTE / 电脑侧）", 24, INK)
    legend = [
        (OUT_COLOR, "输出 — 由电脑驱动，治具 / 被测板接收"),
        (IN_COLOR, "输入 — 由治具 / 被测板驱动，电脑读取"),
        (GND_COLOR, "地 — 信号回流，必接"),
    ]
    y = 240
    for color, desc in legend:
        d.rounded_rectangle([lx, y, lx + 34, y + 14], radius=7, fill=color)
        text(d, (lx + 48, y - 4), desc, 20, INK)
        y += 42

    y += 10
    d.rounded_rectangle([lx - 16, y - 14, W - 60, y + 286], radius=14, fill=PANEL, outline=LINE, width=2)
    text(d, (lx, y), "三条必须记住的规则", 24, RED)
    rules = [
        "只有 3、4、7 是输出；其余 5 个是输入（含 9 脚 RI）",
        "RS232 回环：2-3 交叉、4-6、7-8、4-1（DCD 取 DTR）",
        "RS485 不适用回环：A-A、B-B 直连，且不能交叉",
    ]
    yy = y + 46
    for i, s in enumerate(rules, 1):
        d.ellipse([lx, yy, lx + 30, yy + 30], fill=RED)
        text(d, (lx + 15, yy + 15), str(i), 18, (255, 255, 255), anchor="mm")
        maxw = W - 96 - (lx + 44)
        line, buf = "", []
        for ch in s:
            if d.textlength(line + ch, font=font(19)) > maxw:
                buf.append(line)
                line = ch
            else:
                line += ch
        buf.append(line)
        for k, ln in enumerate(buf):
            text(d, (lx + 44, yy + 4 + k * 26), ln, 19, INK)
        yy += 26 * len(buf) + 22

    text(d, (60, H - 44),
         "注：DTR / RTS 是电脑的输出，DSR / CTS / DCD / RI 是电脑的输入；被控设备（DCE）方向相反。",
         20, MUTED)

    path = os.path.join(OUT, "db9-female.png")
    img.save(path)
    return path


# ----------------------------------------------------------------------------
# 图 2：三种治具接法
# ----------------------------------------------------------------------------
def draw_fixture():
    W, H = 1600, 1240
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)

    text(d, (60, 40), "三种治具接法对比（不能混用）", 36, INK)
    text(d, (60, 94), "RS232 回环是「交叉」的；RS485 / RS422 是「差分对」的 —— 接错必然不通", 22, MUTED)

    def panel(y0, h, title, subtitle, color):
        d.rounded_rectangle([56, y0, W - 56, y0 + h], radius=16, fill=PANEL, outline=LINE, width=2)
        d.rounded_rectangle([56, y0 + 10, 66, y0 + h - 10], radius=5, fill=color)
        text(d, (88, y0 + 14), title, 26, color)
        text(d, (88, y0 + 52), subtitle, 19, MUTED)

    def connector(cx, cy, label, w=250, h=130, color=INK):
        pts = [(cx - w // 2, cy - h // 2), (cx + w // 2, cy - h // 2),
               (cx + w // 2 - 26, cy + h // 2), (cx - w // 2 + 26, cy + h // 2)]
        poly(d, pts, fill=(255, 255, 255), outline=color, width=3)
        text(d, (cx, cy), label, 20, color, anchor="mm")

    # ---------------- A：RS232 单口回环 ----------------
    y0, h = 146, 336
    panel(y0, h, "A. RS232 · 单口回环（一个口自测）",
          "治具把同一口的输出接回输入：2-3 交叉、4-6、7-8、4-1", OUT_COLOR)
    connector(340, y0 + 196, "COMx（DB9 母）")
    loops = [("3 → 2", "TXD → RXD"), ("4 → 6", "DTR → DSR"),
             ("4 → 1", "DTR → DCD"), ("7 → 8", "RTS → CTS")]
    for i, (pin, desc) in enumerate(loops):
        yy = y0 + 122 + i * 46
        d.line([(472, yy), (690, yy), (690, yy + 36), (472, yy + 36)],
               fill=OUT_COLOR, width=3, joint="curve")
        text(d, (581, yy + 18), pin + "   " + desc, 18, INK, anchor="mm")

    text(d, (740, y0 + 120), "特点：一个口就能测，不需要配对", 19, INK)
    text(d, (740, y0 + 156), "风险：只能证明本口环路通，", 19, MUTED)
    text(d, (740, y0 + 186), "无法发现「跨口」与「方向」问题", 19, MUTED)

    # ---------------- B：RS485 成对 ----------------
    y0 = 500
    panel(y0, h, "B. RS485 · 成对互连（2 线半双工）",
          "治具把两个口的差分对直连：A-A、B-B、GND 共地 —— 不能交叉", IN_COLOR)
    connector(300, y0 + 200, "COM1", w=230)
    connector(760, y0 + 200, "COM2", w=230)
    for i, (name, color) in enumerate([("A（+）", IN_COLOR), ("B（−）", IN_COLOR), ("GND", GND_COLOR)]):
        yy = y0 + 160 + i * 44
        d.line([(415, yy), (645, yy)], fill=color, width=4)
        text(d, (530, yy - 20), name, 18, color, anchor="mm")

    text(d, (900, y0 + 128), "特点：半双工，同一时刻只能一端发", 19, INK)
    text(d, (900, y0 + 162), "必须双向分开测（A→B、B→A）", 19, RED)
    text(d, (900, y0 + 196), "治具需终端电阻与偏置（按线长定）", 19, MUTED)

    # ---------------- C：RS422 成对 ----------------
    y0 = 854
    panel(y0, h, "C. RS422 · 成对互连（4 线全双工）",
          "两个差分对交叉：T+ → R+、T- → R-", CTRL_COLOR)
    connector(300, y0 + 200, "COM1", w=230)
    connector(760, y0 + 200, "COM2", w=230)
    for i, (name, color) in enumerate([("T+ → R+", CTRL_COLOR), ("T− → R−", CTRL_COLOR), ("GND", GND_COLOR)]):
        yy = y0 + 160 + i * 44
        d.line([(415, yy), (645, yy)], fill=color, width=4)
        text(d, (530, yy - 20), name, 18, color, anchor="mm")

    text(d, (900, y0 + 128), "特点：全双工，可同时双向传输", 19, INK)
    text(d, (900, y0 + 162), "电气波形与 RS485 一致，但有两组差分对", 19, MUTED)
    text(d, (900, y0 + 196), "治具接法与 RS485 不同：必须交叉", 19, RED)

    path = os.path.join(OUT, "fixture-wiring.png")
    img.save(path)
    return path


if __name__ == "__main__":
    print("OK", draw_db9())
    print("OK", draw_fixture())
