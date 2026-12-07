"""
「碎片」画风的工具：平涂、尖角、锯齿边。人物由一块块多边形拼起来：爆开的尖刺发型、黑色剪影的脸、霓虹色的眼罩带、同心圆的眼睛、锯齿牙；
最后加故障横条（横向错位 + 一层偏色）和底部的噪点。全部在 2 倍大的画布上画，最后缩小一半，边缘自然抗锯齿。
"""
import math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SS = 2                                   # 超采样倍数
W, H = 540 * SS, 800 * SS

def hexc(h): return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))
def rgba(h, a=255): return hexc(h) + (a,)

class Canvas:
    """画布。分层：c.layer(名字, 动法) 之后画的东西都进新的一层（透明底），给游戏里做 Live2D 式的分层动画。
    动法：bg 背景（只做视差）、back 头后面的东西（跟着头、自己再飘）、body 身体（呼吸）、head 头（歪头、点头）、
    eyes 眼睛（跟着头 + 眨眼）、mouth 嘴（跟着头 + 说话）、front 头前面的东西（刘海、帽子，跟着头再飘）、arm 手臂（绕底部轻摆）、fx 漂浮物（上下浮动）。"""
    def __init__(s, bg="#f6f2ee"):
        s.layers = []
        s.layer("bg", "bg", bg)
    def layer(s, name, kind, bg=None):
        im = Image.new("RGBA", (W, H), rgba(bg) if bg else (0, 0, 0, 0))
        s.layers.append((name, kind, im)); s.im = im; s.d = ImageDraw.Draw(im)
    def flat(s):
        """所有层叠成一张（出静态海报用）。"""
        out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        for _, _, im in s.layers: out.alpha_composite(im)
        return out
    def poly(s, pts, col, outline=None, width=0):
        pts = [(float(x), float(y)) for x, y in pts]
        s.d.polygon(pts, fill=rgba(col) if isinstance(col, str) else col)
        if outline: s.d.line(pts + [pts[0]], fill=rgba(outline), width=width, joint="curve")
    def ell(s, cx, cy, rx, ry, col, outline=None, width=0):
        s.d.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=rgba(col) if col else None, outline=rgba(outline) if outline else None, width=width)
    def ring(s, cx, cy, r, w, col):
        s.d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=rgba(col), width=int(w))
    def line(s, pts, col, w):
        s.d.line([(float(x), float(y)) for x, y in pts], fill=rgba(col), width=int(w), joint="curve")
    def arc(s, cx, cy, rx, ry, a0, a1, col, w):
        s.d.arc([cx - rx, cy - ry, cx + rx, cy + ry], a0, a1, fill=rgba(col), width=int(w))

def rot(p, c, a):
    x, y = p[0] - c[0], p[1] - c[1]; ca, sa = math.cos(a), math.sin(a)
    return (c[0] + x * ca - y * sa, c[1] + x * sa + y * ca)

def spike(x, y, ang, L, w, rng, notch=0.35, bend=0.0, kink=True):
    """一根尖刺：从 (x, y) 朝 ang 方向伸出 L 长，根部宽 w。边上随机一两个缺口（锯齿感），可以整体弯一点。"""
    dx, dy = math.cos(ang), math.sin(ang); nx, ny = -dy, dx
    def P(t, side):
        # t 沿长度 0..1，side ±1；宽度从根到尖线性收；弯：横向偏移 bend*L*t^2
        ww = w * (1 - t) * 0.5
        off = bend * L * t * t
        return (x + dx * L * t + nx * (side * ww + off), y + dy * L * t + ny * (side * ww + off))
    left = [P(0, -1)]
    right = [P(0, 1)]
    for t in (0.33, 0.62):
        left.append(P(t, -1)); right.append(P(t, 1))
        if kink and rng.random() < notch:                                     # 缺口：往里凹一下再出来，像碎片
            side = rng.choice([-1, 1]); tt = t + 0.06
            q = P(tt, side * 0.15)
            (left if side < 0 else right).append(q)
            (left if side < 0 else right).append(P(tt + 0.04, side))
    tip = P(1, 0)
    return left + [tip] + right[::-1]

def burst(c, cx, cy, n, r0, r1, a0, a1, w0, w1, col, rng, bend=0.25, notch=0.4):
    """一圈爆开的尖刺（头发、火、碎片）：角度在 a0..a1 之间。"""
    for i in range(n):
        ang = rng.uniform(a0, a1); L = rng.uniform(r0, r1); w = rng.uniform(w0, w1)
        c.poly(spike(cx, cy, ang, L, w, rng, notch, rng.uniform(-bend, bend)), col)

def zigzag(x0, x1, y, h, n, rng, up=True):
    """一排锯齿（牙齿）：从 x0 到 x1，n 个尖。"""
    pts = []
    for i in range(n + 1):
        x = x0 + (x1 - x0) * i / n
        pts.append((x, y))
        if i < n: pts.append((x + (x1 - x0) / n * rng.uniform(0.35, 0.65), y + (-h if up else h) * rng.uniform(0.6, 1.1)))
    return pts

def glitch(im, rng, n=9, maxshift=60, accent="#2bff88", strength=1.0, avoid=None):
    """故障横条：几条横带往左右错开，个别带子叠一层偏色的残影。"""
    a = np.array(im).copy()
    for _ in range(int(n * strength)):
        h = int(rng.integers(4, 40)) * SS // 2 * 2; y = int(rng.integers(0, H - h))
        if avoid and y + h > avoid[0] and y < avoid[1]: continue              # 脸上（眼睛到嘴）不错位，免得把五官切碎
        sh = int(rng.integers(-maxshift, maxshift)) * SS
        a[y:y + h] = np.roll(a[y:y + h], sh, axis=1)
        if rng.random() < 0.3:                                                # 偏色残影
            acc = np.array(hexc(accent))
            band = a[y:y + h, :, :3].astype(np.float32)
            lum = band.mean(-1, keepdims=True) / 255
            mask = (lum < 0.55) & (rng.random((h, W, 1)) < 0.9)
            ln = int(rng.integers(60, 260)) * SS; x0 = int(rng.integers(0, W - ln))
            m2 = np.zeros((h, W, 1), bool); m2[:, x0:x0 + ln] = True
            a[y:y + h, :, :3] = np.where(mask & m2, acc, band).astype(np.uint8)
    # 细细的扫描横线
    for _ in range(int(14 * strength)):
        y = int(rng.integers(0, H)); x0 = int(rng.integers(0, W // 2)); ln = int(rng.integers(80, 500)) * SS
        a[y:y + SS, x0:x0 + ln, :3] = (np.array(hexc(accent)) * 0.6 + a[y:y + SS, x0:x0 + ln, :3] * 0.4).astype(np.uint8)
    return Image.fromarray(a)

def grain(im, rng, y0=0.72, col="#100c14", dens=0.55):
    """画面下半部分的黑色噪点，越往下越密。"""
    a = np.array(im).copy()
    ys = np.arange(H)[:, None] / H
    p = np.clip((ys - y0) / (1 - y0), 0, 1) ** 1.3 * dens
    m = rng.random((H, W)) < p
    a[m, :3] = hexc(col)
    return Image.fromarray(a)

def finish(c):
    """缩回 540×800（抗锯齿）。"""
    return c.im.resize((W // SS, H // SS), Image.LANCZOS)


def backdrop(c, main, dark, light, rng, cx=540, cy=760):
    """铺满整张的背景（不留白）：深色底 → 两层放射状的大碎片（主色、亮色）→ 斜着的黑块和网点 → 几道细的亮色斜线。"""
    c.poly([(0, 0), (W, 0), (W, H), (0, H)], dark)
    for col, n, r0, r1, w0, w1 in ((main, 26, 900, 1700, 260, 520), (light, 18, 700, 1400, 120, 260)):
        for i in range(n):
            a = 2 * math.pi * i / n + rng.uniform(-0.08, 0.08)
            c.poly(spike(cx, cy, a, rng.uniform(r0, r1), rng.uniform(w0, w1), rng, 0.5, rng.uniform(-0.15, 0.15)), col)
    # 网点：左上角一片、右下角一片
    for (px, py, R) in ((120, 200, 420), (W - 120, H - 300, 520)):
        for gy in range(int(py - R), int(py + R), 26):
            for gx in range(int(px - R), int(px + R), 26):
                d = math.hypot(gx - px, gy - py)
                if d < R:
                    r = (1 - d / R) * 10 + 1
                    c.ell(gx, gy, r, r, dark)
    # 斜着切进来的黑块（下半部），边上锯齿
    pts = [(0, H * 0.7), (W * 0.35, H * 0.62), (W * 0.6, H * 0.66), (W, H * 0.55), (W, H), (0, H)]
    c.poly(pts, "#120c16")
    for i in range(14):
        x = W * i / 13; y = H * 0.7 - (H * 0.15) * i / 13
        c.poly(spike(x, y + 30, -math.pi / 2 + rng.uniform(-0.4, 0.4), rng.uniform(60, 160), rng.uniform(40, 80), rng, 0), "#120c16")
    for i in range(5):                                                       # 细的亮色斜线
        y = rng.uniform(0, H * 0.6); c.line([(0, y), (W, y - W * 0.4)], light, rng.integers(4, 10))
