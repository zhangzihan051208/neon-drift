"""六个 AI（和义体诊所）的「碎片」画风形象。画布 1080×1600（之后缩一半），脸大概在 (560, 980)。"""
import math
import numpy as np
from shard import *
import sys as _s, os as _o
_s.path.insert(0, _o.path.dirname(_o.path.abspath(__file__)))

def _curve(ctrl, n=5):
    ctrl = [np.array(p, float) for p in ctrl]; P = [ctrl[0]] + ctrl + [ctrl[-1]]; out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for j in range(n):
            t = j / n; out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(ctrl[-1]); return [tuple(p) for p in out]
class A_: curve = staticmethod(_curve)

BLACK = "#120c16"; WHITE = "#f8f4f0"

def star4(c, x, y, r, col, rot_=0.0, thin=0.28):
    pts = []
    for i in range(8):
        a = i * math.pi / 4 + rot_; rr = r if i % 2 == 0 else r * thin
        pts.append((x + rr * math.cos(a), y + rr * math.sin(a)))
    c.poly(pts, col)

def head_shape(cx, cy, w, h, chin=0.0, tilt=0.0, jaw=0.42, n=48):
    """自然一点的脸型：上半是圆润的额头，颧骨以下慢慢收窄，下巴收成一个小尖（不是圆脸，也不是八边形）。"""
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n - math.pi / 2               # 从正上方开始
        x, y = math.cos(a) * 0.5, math.sin(a) * 0.5
        if y > -0.05:                                        # 下半：往下巴收
            s_ = (y + 0.05) / 0.55
            x *= 1 - jaw * s_ ** 1.5
            y = y * (1 + 0.22 * s_ ** 2)
            x += chin * s_ ** 2
        pts.append(rot((cx + x * w, cy + y * h), (cx, cy), tilt))
    return pts


def arc_pts(cx, cy, rx, ry, a0, a1, n=24, tilt=0.0):
    """椭圆上的一段弧（角度用弧度，0 在右、往下为正）。"""
    return [rot((cx + rx * math.cos(a0 + (a1 - a0) * i / n), cy + ry * math.sin(a0 + (a1 - a0) * i / n)), (cx, cy), tilt) for i in range(n + 1)]

def crescent(cx, cy, rx, ry, a0, a1, thick, tilt=0.0, n=24):
    """月牙：外弧 + 往里缩 thick 的内弧（两头收尖）。"""
    outer = arc_pts(cx, cy, rx, ry, a0, a1, n, tilt)
    inner = []
    for i in range(n + 1):
        k = math.sin(math.pi * i / n)
        a = a0 + (a1 - a0) * i / n
        inner.append(rot((cx + (rx - thick * k) * math.cos(a), cy + (ry - thick * k) * math.sin(a)), (cx, cy), tilt))
    return outer + inner[::-1]

def rim_light(c, cx, cy, w, h, col, side=-1, tilt=0.0, thick=0.07):
    """脸边上一道轮廓光（月牙），side=-1 左边，1 右边。"""
    a0, a1 = (math.pi * 0.62, math.pi * 1.32) if side < 0 else (-math.pi * 0.32, math.pi * 0.38)
    c.poly(crescent(cx, cy, w * 0.5, h * 0.5, a0, a1, w * thick, tilt), col)

def band(cx, cy, w, h, tilt, rng, notch=True):
    """眼罩带：一条斜一点的宽带，两头切斜角，下沿中间一个尖口（像参考图里的绿色面罩）。"""
    pts = [(-0.55, -0.5), (0.52, -0.56), (0.58, 0.42), (0.1, 0.5), (0.0, 0.18), (-0.08, 0.5), (-0.5, 0.56)]
    if not notch: pts = [(-0.55, -0.5), (0.52, -0.56), (0.58, 0.42), (-0.5, 0.56)]
    return [rot((cx + x * w, cy + y * h), (cx, cy), tilt) for x, y in pts]

def ring_eye(c, x, y, r, iris, pupil=WHITE, rim=BLACK):
    """同心圆的眼睛：黑圈 → 眼色 → 黑瞳 → 白高光。"""
    c.ell(x, y, r, r, rim); c.ell(x, y, r * 0.82, r * 0.82, iris); c.ring(x, y, r * 0.62, r * 0.08, rim)
    c.ell(x, y, r * 0.38, r * 0.38, rim); c.ell(x - r * 0.08, y - r * 0.1, r * 0.17, r * 0.17, pupil)

# ================================================================ 霓姬
def nihime(c, rng):
    MAG, MAG2, YEL = "#ff2a9a", "#c8106e", "#ffe14a"
    cx, cy = 560, 1000
    c.layer("tails", "back")
    # 双马尾：两大团往两边甩开的尖刺（先黑影、再暗洋红、再亮洋红）
    for side in (-1, 1):
        bx, by = cx + side * 250, cy - 330
        a_mid = math.pi if side < 0 else 0.0
        burst(c, bx, by, 14, 380, 760, a_mid - 1.1, a_mid + 0.9, 90, 210, BLACK, rng, 0.3)
        burst(c, bx, by, 16, 340, 700, a_mid - 1.0, a_mid + 0.8, 80, 200, MAG2, rng, 0.3)
        burst(c, bx + side * 20, by + 10, 18, 300, 640, a_mid - 0.9, a_mid + 0.7, 70, 180, MAG, rng, 0.25)
        c.ell(bx, by, 64, 64, BLACK); c.ell(bx, by, 30, 30, MAG2)                 # 发圈
    # 头顶的头发
    burst(c, cx, cy - 300, 20, 220, 460, -math.pi * 0.95, -math.pi * 0.05, 120, 230, MAG, rng, 0.2)
    c.layer("ears", "back")
    # 猫耳耳机
    for side in (-1, 1):
        ex = cx + side * 200
        c.poly([(ex - 90, cy - 380), (ex + 90, cy - 380), (ex + side * 60, cy - 640)], BLACK)
        c.poly([(ex - 45, cy - 400), (ex + 45, cy - 400), (ex + side * 40, cy - 560)], YEL)
    c.layer("body", "body")
    # 脖子、肩膀（短夹克：尖肩、高领，霓虹边）
    c.poly([(cx - 70, cy + 200), (cx + 70, cy + 200), (cx + 95, H), (cx - 95, H)], BLACK)
    for side in (-1, 1):
        sh = [(cx + side * 60, cy + 330), (cx + side * 330, cy + 360), (cx + side * 520, cy + 470), (cx + side * 560, H), (cx + side * 100, H)]
        c.poly(sh, BLACK)
        c.poly([(cx + side * 90, cy + 360), (cx + side * 320, cy + 390), (cx + side * 480, cy + 490), (cx + side * 500, H), (cx + side * 160, H), (cx + side * 120, cy + 520)], MAG2)
        c.line([(cx + side * 90, cy + 360), (cx + side * 120, cy + 520), (cx + side * 160, H)], YEL, 12)
        c.poly([(cx + side * 330, cy + 360), (cx + side * 470, cy + 300), (cx + side * 520, cy + 470)], BLACK)     # 肩甲的尖
    c.layer("head", "head")
    # 脸
    tilt = -0.12
    c.poly(head_shape(cx, cy, 400, 420, -0.04, tilt), BLACK)
    rim_light(c, cx, cy, 400, 420, MAG, 1, tilt, 0.05); rim_light(c, cx, cy, 400, 420, YEL, -1, tilt, 0.03)
    # 耳机的耳罩
    for side in (-1, 1):
        x, y = rot((cx + side * 225, cy - 40), (cx, cy), tilt)
        c.ell(x, y, 70, 92, BLACK); c.ell(x, y, 50, 70, MAG); c.ring(x, y, 34, 12, YEL)
    # 眼罩带（黄）+ 眼睛：左眼眨、右眼是星星瞳孔
    c.poly(band(cx, cy - 60, 400, 150, tilt, rng), YEL)
    c.layer("eyes", "eyes")
    lx, ly = rot((cx - 95, cy - 62), (cx, cy), tilt); rx, ry = rot((cx + 95, cy - 66), (cx, cy), tilt)
    c.poly([(lx - 60, ly - 20), (lx + 52, ly + 4), (lx - 60, ly + 32), (lx - 40, ly + 6)], BLACK)          # 眨眼：「>」
    ring_eye(c, rx, ry, 56, MAG)
    star4(c, rx, ry, 30, YEL, 0.2, 0.3)
    c.layer("bangs", "front")
    # 刘海：往下戳的尖
    for i in range(9):
        x = cx - 230 + i * 58 + rng.uniform(-10, 10)
        c.poly(spike(x, cy - 300, math.pi / 2 + rng.uniform(-0.35, 0.35), rng.uniform(110, 175), rng.uniform(60, 95), rng, 0.3, rng.uniform(-0.2, 0.2)), MAG if i % 3 else MAG2)
    for i in range(6):                                                         # 头发上的高光碎片
        x = cx - 200 + i * 80 + rng.uniform(-20, 20); y = cy - 420 + rng.uniform(-40, 40)
        c.poly(spike(x, y, math.pi / 2 + rng.uniform(-0.5, 0.5), rng.uniform(70, 120), 16, rng, 0), "#ffc0e4")
    c.layer("mouth", "mouth")
    # 大笑的嘴：黑底、上排锯齿白牙、一颗虎牙、洋红舌头
    mx, my = rot((cx + 10, cy + 150), (cx, cy), tilt)
    c.poly([(mx - 120, my - 40), (mx + 130, my - 50), (mx + 70, my + 70), (mx - 60, my + 75)], "#5a0830")
    c.poly([(mx - 70, my + 30), (mx + 50, my + 26), (mx + 20, my + 68), (mx - 40, my + 70)], MAG)
    c.poly(zigzag(mx - 112, mx + 122, my - 42, -44, 7, rng, up=False) + [(mx + 122, my - 52), (mx - 112, my - 48)], WHITE)
    c.poly([(mx + 60, my - 46), (mx + 92, my - 48), (mx + 76, my + 18)], WHITE)                            # 虎牙
    c.layer("blush", "head")
    # 脸红的斜线
    for q in range(3):
        x, y = rot((cx + 150 + q * 26, cy + 40), (cx, cy), tilt); c.line([(x, y + 22), (x + 16, y - 22)], MAG, 9)
    c.layer("stars", "fx")
    # 周围的星星和火花
    for (x, y, r) in ((180, 520, 60), (920, 1200, 46), (860, 380, 34), (240, 1260, 28)):
        star4(c, x + 8, y + 8, r, BLACK, 0.1); star4(c, x, y, r, YEL, 0.1)
    return dict(neck=(cx, cy + 200), headc=(cx, cy - 120), accent=YEL, main=MAG, face=(cx, cy))

def teeth_grin(c, mx, my, w, h, rng, inner="#3a0a10", n=8, curve=0.25, tilt=0.0):
    """咧到耳根的笑：月牙形的嘴，上下两排锯齿牙。"""
    pts_top = [(mx - w / 2 + w * i / 12, my - h * 0.5 + curve * h * (abs(i - 6) / 6) ** 2 * -1) for i in range(13)]
    pts_bot = [(mx + w / 2 - w * i / 12, my + h * 0.5 - curve * h * 2.2 * (1 - (abs(6 - i) / 6) ** 2)) for i in range(13)]
    c.poly([rot(p, (mx, my), tilt) for p in pts_top + pts_bot], inner)
    for row, sign in ((pts_top, 1), (pts_bot, -1)):
        for i in range(0, 12):
            a, b = row[i], row[i + 1]
            tip = ((a[0] + b[0]) / 2 + rng.uniform(-4, 4), (a[1] + b[1]) / 2 + sign * h * rng.uniform(0.28, 0.42))
            c.poly([rot(a, (mx, my), tilt), rot(b, (mx, my), tilt), rot(tip, (mx, my), tilt)], WHITE)

# ================================================================ 熔心
def forgeheart(c, rng):
    OR, OR2, YEL, RED = "#ff5a14", "#c23a08", "#ffd23a", "#e8281e"
    cx, cy = 560, 860
    c.layer("flames", "back")
    # 背后冲起来的火：黑影、红、橙、黄，一层比一层短
    for col, r0, r1, w0, w1 in ((BLACK, 600, 1000, 110, 220), (RED, 520, 900, 100, 200), (OR, 420, 760, 90, 180), (YEL, 240, 480, 60, 120)):
        burst(c, cx, cy - 120, 22, r0, r1, -math.pi * 0.98, -math.pi * 0.02, w0, w1, col, rng, 0.35, 0.5)
    c.layer("steam", "fx")
    # 蒸汽：几团白色的锯齿云
    for (x, y, r) in ((150, 640, 120), (930, 560, 100), (860, 300, 80), (240, 300, 70)):
        pts = [(x + r * (1 + 0.35 * rng.random()) * math.cos(a), y + r * 0.7 * (1 + 0.35 * rng.random()) * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 14, endpoint=False)]
        c.poly([(px + 10, py + 10) for px, py in pts], BLACK); c.poly(pts, WHITE)
    c.layer("body", "body")
    # 肩甲：又宽又厚，黄黑警示斜纹
    for side in (-1, 1):
        sh = [(cx + side * 120, cy + 260), (cx + side * 520, cy + 200), (cx + side * 600, cy + 420), (cx + side * 560, H), (cx + side * 120, H)]
        c.poly(sh, BLACK)
        plate = [(cx + side * 180, cy + 280), (cx + side * 500, cy + 230), (cx + side * 560, cy + 420), (cx + side * 220, cy + 470)]
        c.poly(plate, YEL)
        for q in range(6):                                                      # 斜纹
            x0 = cx + side * (200 + q * 70)
            c.poly([(x0, cy + 240), (x0 + side * 34, cy + 236), (x0 + side * 34 - side * 70, cy + 470), (x0 - side * 70, cy + 470)], BLACK)
        c.line(plate + [plate[0]], BLACK, 14)
    # 胸口的炉门：一排发光的横条
    c.poly([(cx - 190, cy + 480), (cx + 190, cy + 470), (cx + 210, H), (cx - 210, H)], BLACK)
    for q in range(5):
        y = cy + 510 + q * 46; c.poly([(cx - 150, y), (cx + 150, y - 4), (cx + 150, y + 22), (cx - 150, y + 26)], YEL if q % 2 else OR)
    # 脖子（软管，一圈圈的箍）
    c.poly([(cx - 110, cy + 170), (cx + 110, cy + 170), (cx + 130, cy + 320), (cx - 130, cy + 320)], BLACK)
    for q in range(3): c.poly(crescent(cx, cy + 190 + q * 40, 118, 24, 0.1, math.pi - 0.1, 10), OR2)
    tilt = 0.05
    c.layer("head", "head")
    # 焊接面罩：上面圆、下面两块往外翻的护颊，不是方块
    c.poly(head_shape(cx, cy, 470, 470, 0.0, tilt, jaw=0.22), BLACK)
    for side in (-1, 1):                                                       # 护颊：弯的甲片 + 铆钉
        cg = crescent(cx + side * 30, cy + 60, 250, 230, (0.15 if side > 0 else math.pi - 1.1), (1.1 if side > 0 else math.pi - 0.15), 70, tilt)
        c.poly(cg, "#3a1a10")
        for q in range(3):
            a = (0.35 + q * 0.3) if side > 0 else (math.pi - 0.35 - q * 0.3)
            x, y = rot((cx + side * 30 + 215 * math.cos(a), cy + 60 + 195 * math.sin(a)), (cx, cy), tilt)
            c.ell(x, y, 11, 11, OR2); c.ell(x - 3, y - 3, 4, 4, YEL)
    rim_light(c, cx, cy, 470, 470, OR, -1, tilt, 0.06)                           # 背后火光照出来的一道轮廓
    rim_light(c, cx, cy, 470, 470, RED, 1, tilt, 0.035)
    # 面罩上一道发光的裂纹
    c.line([rot(p, (cx, cy), tilt) for p in [(cx + 120, cy - 200), (cx + 150, cy - 150), (cx + 130, cy - 120), (cx + 170, cy - 80)]], OR, 6)
    c.layer("eyes", "eyes")
    # 眼睛：一道往两边挑起来的亮缝（像皱着眉），中间往下压成 V，外面一层橙、里面一层黄、芯是白
    sx, sy = cx, cy - 60
    def slit(sc, col):
        pts = [(-235, -52), (-120, -14), (0, 24), (120, -14), (235, -52), (215, 8), (120, 46), (0, 84), (-120, 46), (-215, 8)]
        c.poly([rot((sx + x * sc, sy + y * sc + (1 - sc) * 30), (cx, cy), tilt) for x, y in pts], col)
    slit(1.0, OR); slit(0.84, YEL); slit(0.6, WHITE)
    for side in (-1, 1):                                                       # 亮缝两头冒出的热气
        x, y = rot((sx + side * 250, sy - 44), (cx, cy), tilt)
        c.poly(spike(x, y, -math.pi / 2 + side * 0.9, 90, 22, rng, 0), YEL)
    c.layer("mouth", "mouth")
    # 嘴：炉栅弯成一张咧开的笑（弯月形的口，里面一排上宽下窄的发光栅条）
    mx, my = rot((cx, cy + 130), (cx, cy), tilt)
    mouth = crescent(mx, my - 80, 235, 175, math.radians(22), math.radians(158), 105, tilt)
    c.poly(mouth, "#2a0a04")
    for q in range(11):
        a = math.radians(32 + q * 11.6)
        x0, y0 = mx + 230 * math.cos(a), my - 80 + 170 * math.sin(a)
        x1, y1 = mx + 140 * math.cos(a), my - 80 + 92 * math.sin(a)
        w0 = 9
        c.poly([rot(p, (mx, my), tilt) for p in [(x1 - w0, y1), (x1 + w0, y1), (x0 + 3, y0), (x0 - 3, y0)]], YEL if q % 2 else OR)
    c.layer("hat", "front")
    # 安全帽：圆顶 + 弯的帽檐 + 中间一道棱 + 警示条 + 头灯
    hc = (cx, cy - 260)
    dome = arc_pts(hc[0], hc[1], 300, 260, math.pi, 2 * math.pi, 30, tilt)
    brim = arc_pts(hc[0], hc[1] + 6, 370, 70, 0, math.pi, 30, tilt)
    c.poly([(x + 12, y + 12) for x, y in dome + brim], BLACK)
    c.poly(dome + brim, OR)
    c.poly(crescent(hc[0], hc[1], 300, 260, math.pi * 1.05, math.pi * 1.45, 40, tilt), "#ff8a40")   # 顶上的高光
    c.poly(arc_pts(hc[0], hc[1] + 6, 370, 70, 0, math.pi, 30, tilt) + arc_pts(hc[0], hc[1] + 6, 330, 40, math.pi, 0, 30, tilt), OR2)   # 帽檐下面的暗面
    c.poly([rot(p, hc, tilt) for p in [(hc[0] - 26, hc[1] - 258), (hc[0] + 26, hc[1] - 258), (hc[0] + 30, hc[1] - 10), (hc[0] - 30, hc[1] - 10)]], OR2)
    for q in range(7):                                                         # 帽子下沿一圈警示条
        x0 = hc[0] - 280 + q * 80
        c.poly([rot(p, hc, tilt) for p in [(x0, hc[1] - 50), (x0 + 40, hc[1] - 50), (x0 + 20, hc[1] - 4), (x0 - 20, hc[1] - 4)]], YEL if q % 2 else BLACK)
    lx, ly = rot((hc[0], hc[1] - 150), (cx, cy), tilt)
    for a in np.linspace(-2.7, -0.45, 6): c.poly(spike(lx + 62 * math.cos(a), ly + 62 * math.sin(a), a, 110, 26, rng, 0), YEL)
    c.ell(lx, ly, 58, 58, BLACK); c.ell(lx, ly, 44, 44, OR2); c.ell(lx, ly, 32, 32, YEL); c.ell(lx - 10, ly - 10, 10, 10, WHITE)
    c.layer("claw", "arm")
    # 画面右边举起来的三爪钳
    clx, cly = 930, 1250
    c.poly([(clx - 60, H), (clx + 60, H), (clx + 50, cly), (clx - 50, cly)], BLACK)
    for a in (-2.1, -1.57, -1.05):
        c.poly(spike(clx, cly, a, 300, 70, rng, 0.5, 0.25), BLACK); c.poly(spike(clx, cly, a, 260, 44, rng, 0.0, 0.25), "#c8bcb0")
    c.ell(clx, cly, 60, 60, BLACK); c.ell(clx, cly, 34, 34, YEL)
    return dict(neck=(cx, cy + 220), headc=(cx, cy - 150), accent=YEL, main=OR, face=(cx, cy), zoom=1.05)

# ================================================================ 门客
def doorman(c, rng):
    GOLD, WINE, CREAM = "#ffc21a", "#8a1238", "#f4ead8"
    cx, cy = 560, 1020
    c.layer("shards", "back")
    # 背后的酒红碎片和几把金钥匙的剪影
    burst(c, cx, cy - 100, 16, 520, 900, -math.pi, 0, 80, 180, WINE, rng, 0.25, 0.4)
    burst(c, cx, cy - 100, 10, 420, 700, -math.pi, 0, 50, 110, BLACK, rng, 0.25, 0.4)
    def key(x, y, s, ang, col):
        pts_ring = [(x + s * 0.0, y)]
        c.ring(x, y, s * 0.5, s * 0.16, col)
        dx, dy = math.cos(ang), math.sin(ang)
        c.line([(x + dx * s * 0.5, y + dy * s * 0.5), (x + dx * s * 1.8, y + dy * s * 1.8)], col, s * 0.18)
        for t in (1.45, 1.75):
            px, py = x + dx * s * t, y + dy * s * t
            c.line([(px, py), (px - dy * s * 0.35, py + dx * s * 0.35)], col, s * 0.16)
    key(170, 430, 90, 0.9, GOLD); key(930, 640, 70, 2.2, GOLD); key(860, 260, 50, 1.6, CREAM)
    c.layer("body", "body")
    # 燕尾服：高高的翼领（白）、尖翻领（酒红 + 金边）、金领结
    for side in (-1, 1):
        c.poly([(cx + side * 80, cy + 250), (cx + side * 470, cy + 330), (cx + side * 560, H), (cx + side * 60, H)], BLACK)
        lap = [(cx + side * 90, cy + 280), (cx + side * 330, cy + 360), (cx + side * 200, cy + 520), (cx + side * 300, H), (cx + side * 70, H)]
        c.poly(lap, WINE); c.line(lap[:4], GOLD, 12)
        c.poly([(cx + side * 30, cy + 200), (cx + side * 170, cy + 300), (cx + side * 40, cy + 330)], CREAM)          # 翼领
    c.poly([(cx - 40, cy + 300), (cx + 40, cy + 300), (cx + 50, H), (cx - 50, H)], CREAM)
    c.poly([(cx - 110, cy + 270), (cx, cy + 305), (cx + 110, cy + 270), (cx + 110, cy + 350), (cx, cy + 318), (cx - 110, cy + 350)], GOLD)   # 领结
    for q in range(3): c.ell(cx, cy + 420 + q * 80, 12, 12, GOLD)
    c.layer("head", "head")
    # 头：瘦长、微微歪的脸，一侧金色轮廓光
    tilt = 0.12
    fc = (cx, cy + 10)
    c.poly(head_shape(fc[0], fc[1], 440, 560, -0.03, tilt, jaw=0.5), BLACK)
    rim_light(c, fc[0], fc[1], 440, 560, GOLD, 1, tilt, 0.05)
    rim_light(c, fc[0], fc[1], 440, 560, WINE, -1, tilt, 0.035)
    # 锁孔：一块雕花的黄铜锁片（菱形 + 四个卷边），中间锁孔里漏出金光
    kx, ky = rot((cx - 10, cy - 40), (cx, cy), tilt)
    plate = [(0, -150), (70, -70), (60, 60), (0, 160), (-60, 60), (-70, -70)]
    c.poly([rot((kx + x + 8, ky + y + 8), (kx, ky), tilt) for x, y in plate], "#2a0a12")
    c.poly([rot((kx + x, ky + y), (kx, ky), tilt) for x, y in plate], GOLD)
    c.poly([rot((kx + x * 0.82, ky + y * 0.82), (kx, ky), tilt) for x, y in plate], "#b07a10")
    for sx_, sy_ in ((1, -1), (1, 1), (-1, 1), (-1, -1)):                    # 卷边
        x, y = rot((kx + sx_ * 78, ky + sy_ * 70), (kx, ky), tilt)
        c.ell(x, y, 20, 20, GOLD); c.ell(x + sx_ * 4, y, 9, 9, "#2a0a12")
    for sy_ in (-118, 128): x, y = rot((kx, ky + sy_), (kx, ky), tilt); c.ell(x, y, 9, 9, "#2a0a12"); c.ell(x - 2, y - 2, 3, 3, WHITE)   # 螺丝
    hole = [(0, -60)] + [(26 * math.cos(t), -36 + 26 * math.sin(t)) for t in np.linspace(-math.pi * 0.5, math.pi * 0.3, 8)] + [(16, -16), (30, 70), (-30, 70), (-16, -16)] + [(26 * math.cos(t), -36 + 26 * math.sin(t)) for t in np.linspace(math.pi * 0.7, math.pi * 1.5, 8)]
    c.poly([rot((kx + x, ky + y), (kx, ky), tilt) for x, y in hole], "#1a0408")
    c.poly([rot((kx + x * 0.55, ky + y * 0.6 + 10), (kx, ky), tilt) for x, y in hole], "#ffe27a")      # 锁孔里漏出来的光
    c.layer("eyes", "eyes")
    # 左边（画面）：一片单片眼镜，金框 + 链子，镜片里一个发光的小瞳孔；右边：一道眯起来的金色细缝
    mx_, my_ = rot((cx - 150, cy - 60), (cx, cy), tilt)
    c.ell(mx_, my_, 62, 62, GOLD); c.ell(mx_, my_, 50, 50, "#3a1020"); c.ell(mx_, my_, 50, 50, None, "#7a3050", 4)
    c.poly(crescent(mx_, my_, 46, 46, math.pi * 1.1, math.pi * 1.5, 10), "#c86080")          # 镜片反光
    c.ell(mx_ + 8, my_ + 6, 13, 13, "#ffe27a"); c.ell(mx_ + 4, my_ + 2, 4, 4, WHITE)
    ch = [(mx_ - 40 + q * 2, my_ + 50 + q * 34 + 8 * math.sin(q * 1.2)) for q in range(9)]
    for i, (x, y) in enumerate(ch): c.ell(x, y, 9, 12, GOLD); c.ell(x, y, 4, 6, BLACK)
    ex, ey = rot((cx + 145, cy - 70), (cx, cy), tilt)
    c.poly(crescent(ex, ey + 30, 70, 40, math.radians(200), math.radians(340), 16, tilt), GOLD)
    c.layer("mouth", "mouth")
    # 笑：一道细长、往上翘到耳根的月牙，里面一排细牙
    gx, gy = rot((cx + 10, cy + 160), (cx, cy), tilt)
    outer = arc_pts(gx, gy - 150, 230, 200, math.radians(18), math.radians(162), 28, tilt)
    inner = arc_pts(gx, gy - 160, 205, 150, math.radians(162), math.radians(18), 28, tilt)
    c.poly(outer + inner, "#3a0a18")
    for i in range(16):                                                        # 上牙（沿内弧往下）、下牙（沿外弧往上）
        t0, t1 = math.radians(22 + i * 8.4), math.radians(22 + (i + 1) * 8.4)
        a_ = rot((gx + 205 * math.cos(t0), gy - 160 + 150 * math.sin(t0)), (gx, gy), tilt); b_ = rot((gx + 205 * math.cos(t1), gy - 160 + 150 * math.sin(t1)), (gx, gy), tilt)
        tm = (t0 + t1) / 2; tip = rot((gx + 214 * math.cos(tm), gy - 160 + 178 * math.sin(tm)), (gx, gy), tilt)
        c.poly([a_, b_, tip], WHITE)
        a2 = rot((gx + 230 * math.cos(t0), gy - 150 + 200 * math.sin(t0)), (gx, gy), tilt); b2 = rot((gx + 230 * math.cos(t1), gy - 150 + 200 * math.sin(t1)), (gx, gy), tilt)
        tip2 = rot((gx + 222 * math.cos(tm), gy - 150 + 182 * math.sin(tm)), (gx, gy), tilt)
        c.poly([a2, b2, tip2], "#e8dcc8")
    c.layer("hat", "arm")
    # 高礼帽：被白手套摘起来，歪着；帽筒中间收一点、顶上外翻，帽檐是弯的
    hat_c = (cx - 110, cy - 560); ht = -0.3
    def H_(pts): return [rot((hat_c[0] + x, hat_c[1] + y), hat_c, ht) for x, y in pts]
    brim = [(-310, 150), (-240, 120), (0, 112), (240, 120), (310, 150), (250, 178), (0, 186), (-250, 178)]
    crown = [(-180, 130), (180, 126), (160, -60), (196, -300), (-196, -296), (-160, -56)]
    c.poly([(x + 14, y + 14) for x, y in H_(crown)], WINE); c.poly([(x + 14, y + 14) for x, y in H_(brim)], WINE)
    c.poly(H_(crown), BLACK); c.poly(H_(brim), BLACK)
    c.poly(H_([(-196, -296), (196, -300), (186, -276), (-186, -272)]), "#3a1020")             # 帽顶的边
    c.poly(H_([(-170, 70), (172, 66), (168, 14), (-166, 18)]), GOLD)                           # 金帽带
    c.poly(H_([(-40, 76), (40, 72), (38, 8), (-38, 12)]), "#b07a10"); c.poly(H_([(-22, 60), (22, 58), (20, 24), (-20, 26)]), "#2a0a12")   # 帽扣
    c.poly(H_([(-150, -270), (-120, -270), (-118, 0), (-140, 0)]), "#4a1a2a")                   # 帽筒上的反光
    gx2, gy2 = rot((hat_c[0] - 250, hat_c[1] + 170), hat_c, ht)                                # 白手套：手指是收尖的
    c.poly([(gx2 - 90, gy2 + 170), (gx2 + 80, gy2 + 146), (gx2 + 120, H), (gx2 - 40, H)], BLACK)
    c.line([(gx2 - 90, gy2 + 176), (gx2 + 80, gy2 + 152)], GOLD, 12)
    c.poly([(gx2 - 82, gy2 + 70), (gx2 + 64, gy2 + 50), (gx2 + 76, gy2 + 150), (gx2 - 74, gy2 + 168)], CREAM)
    for q in range(4):
        fx = gx2 - 68 + q * 38; top = gy2 - 50 + abs(q - 1.5) * 22
        c.poly([(fx, gy2 + 60), (fx + 30, gy2 + 56), (fx + 30 + q * 3, top + 18), (fx + 15 + q * 3, top), (fx + 2, top + 16)], CREAM)
        c.line([(fx + 4, gy2 + 40), (fx + 24, gy2 + 38)], "#c8b8a0", 4)
    for q in range(3): c.line([(gx2 - 50 + q * 40, gy2 + 100), (gx2 - 40 + q * 40, gy2 + 140)], "#c8b8a0", 4)   # 手套背的三道缝线
    return dict(neck=(cx, cy + 260), headc=(cx, cy - 80), accent=GOLD, main=GOLD, face=(cx, cy - 120), zoom=1.06)

# ================================================================ 蛇母
def serpent(c, rng):
    ACID, OLIVE, BONE, YEL = "#a8f03a", "#4a6a18", "#e8e2cc", "#f4ff6a"
    cx, cy = 540, 1000
    # 蛇身：一条粗大的 S 形，从左下绕到右上，上面一排三角鳞
    def snake(pts, w0, w1, col, dark):
        P = np.array(pts, float); L = len(P)
        left, right = [], []
        for i in range(L):
            d = P[min(i + 1, L - 1)] - P[max(i - 1, 0)]; d = d / (np.linalg.norm(d) + 1e-9); n = np.array([-d[1], d[0]])
            w = w0 + (w1 - w0) * i / (L - 1)
            left.append(tuple(P[i] + n * w)); right.append(tuple(P[i] - n * w))
        c.poly(left + right[::-1], dark)
        inner = [tuple(np.array(a) * 0.88 + np.array(b) * 0.12) for a, b in zip(left, right)]
        c.poly(inner + right[::-1], col)
        for i in range(1, L - 1, 2):                                            # 鳞：三角
            a, b = np.array(left[i]), np.array(right[i]); m = a * 0.6 + b * 0.4
            d = P[i + 1] - P[i]
            c.poly([tuple(m - d * 0.4 + (a - b) * 0.15), tuple(m - d * 0.4 - (a - b) * 0.25), tuple(m + d * 0.3)], dark)
        return left, right
    c.layer("hood", "back")
    # 兜帽：骨白色，尖顶，黑色的褶
    hood = [(cx - 360, cy + 300), (cx - 400, cy - 60), (cx - 260, cy - 420), (cx + 40, cy - 620), (cx + 280, cy - 400), (cx + 400, cy - 40), (cx + 360, cy + 300)]
    c.poly([(x + 14, y + 14) for x, y in hood], BLACK); c.poly(hood, BONE)
    for (a, b) in (((cx - 200, cy - 380), (cx - 330, cy + 60)), ((cx + 230, cy - 360), (cx + 330, cy + 40)), ((cx + 20, cy - 580), (cx - 60, cy - 330))):
        c.poly([a, (b[0] + 30, b[1]), (b[0] - 30, b[1])], "#9a9478")
    c.layer("body", "body")
    # 肩、衣襟
    for side in (-1, 1):
        c.poly([(cx + side * 120, cy + 280), (cx + side * 500, cy + 380), (cx + side * 540, H), (cx + side * 80, H)], BONE)
        c.poly([(cx + side * 60, cy + 300), (cx + side * 170, cy + 320), (cx + side * 90, H), (cx + side * 20, H)], OLIVE)
    c.poly([(cx - 40, cy + 300), (cx + 40, cy + 300), (cx + 60, H), (cx - 60, H)], BLACK)
    for q in range(6): c.line([(cx - 30 + q * 3, cy + 330 + q * 70), (cx + 30, cy + 370 + q * 70)], ACID, 6)
    c.layer("snake", "arm")
    # 蛇：从左下在肩膀前面绕过来，沿着画面右边往上爬，蛇头在右上角张嘴
    pts = A_.curve([(40, 1640), (360, 1420), (760, 1380), (980, 1150), (930, 820), (990, 560), (900, 420)], 5)
    snake(pts, 115, 62, ACID, OLIVE)
    hx, hy = pts[-1]
    c.poly([(hx - 140, hy - 40), (hx + 20, hy - 170), (hx + 120, hy - 140), (hx + 60, hy + 20), (hx - 60, hy + 60)], OLIVE)
    c.poly([(hx - 120, hy - 40), (hx + 20, hy - 150), (hx + 100, hy - 130), (hx + 40, hy + 10), (hx - 50, hy + 40)], ACID)
    c.poly([(hx - 140, hy - 30), (hx - 60, hy + 70), (hx - 250, hy + 140), (hx - 270, hy + 40)], "#2a3a08")      # 张开的嘴
    for fx, fy in ((hx - 150, hy + 2), (hx - 90, hy + 40)): c.poly([(fx, fy), (fx + 26, fy + 6), (fx - 40, fy + 90)], WHITE)
    c.poly([(hx - 10, hy - 110), (hx + 40, hy - 126), (hx + 30, hy - 90)], BLACK); c.poly([(hx + 8, hy - 114), (hx + 26, hy - 118), (hx + 20, hy - 98)], YEL)
    c.layer("head", "head")
    # 脸：黑色剪影 + 绿色眼罩带 + 竖瞳
    tilt = -0.08
    c.poly(head_shape(cx, cy, 380, 420, 0.02, tilt), BLACK)
    rim_light(c, cx, cy, 380, 420, ACID, -1, tilt, 0.05); rim_light(c, cx, cy, 380, 420, "#6a7a40", 1, tilt, 0.03)
    c.poly(band(cx, cy - 50, 420, 150, tilt, rng), ACID)
    c.layer("eyes", "eyes")
    for side in (-1, 1):
        x, y = rot((cx + side * 92, cy - 56), (cx, cy), tilt)
        c.ell(x, y, 58, 50, BLACK); c.ell(x, y, 46, 38, YEL)
        c.poly([(x - 9, y - 40), (x + 9, y - 40), (x + 4, y + 40), (x - 4, y + 40)], BLACK)       # 竖瞳
        c.poly([rot(p, (x, y), tilt) for p in [(x - 64, y - 46), (x + 62, y - 56), (x + 50, y - 26), (x - 58, y - 18)]], BLACK)   # 压下来的上眼睑：眯眼
    c.layer("mask", "head")
    # 防毒面具：口鼻罩 + 两个滤罐（绿环发光）
    mx, my = rot((cx, cy + 140), (cx, cy), tilt)
    c.poly([(mx - 110, my - 70), (mx + 110, my - 76), (mx + 80, my + 90), (mx - 80, my + 96)], "#2a2a22")
    for side in (-1, 1):
        fx, fy = mx + side * 170, my + 40
        c.ell(fx, fy, 86, 86, BLACK); c.ell(fx, fy, 64, 64, "#3a3a2e"); c.ring(fx, fy, 50, 14, ACID)
        for q in range(4): c.line([(fx - 40, fy - 30 + q * 20), (fx + 40, fy - 30 + q * 20)], BLACK, 6)
    c.ell(mx, my + 20, 30, 30, ACID); c.ell(mx, my + 20, 14, 14, BLACK)
    c.layer("bubbles", "fx")
    # 上升的气泡
    for (x, y, r) in ((180, 700, 26), (220, 560, 16), (150, 470, 34), (900, 1000, 20), (960, 880, 12), (260, 360, 12)):
        c.ell(x, y, r + 6, r + 6, BLACK); c.ell(x, y, r, r, ACID); c.ell(x - r * 0.3, y - r * 0.3, r * 0.25, r * 0.25, WHITE)
    return dict(neck=(cx, cy + 240), headc=(cx, cy - 150), accent=ACID, main=ACID, face=(cx, cy - 40), zoom=1.12)

# ================================================================ 镜
def mirror(c, rng):
    RED, SIL, GOLD = "#e0283c", "#d8d2dc", "#e8b85a"
    cx, cy = 560, 1000
    c.layer("shards", "back")
    # 背后：从脸上裂开的一圈镜子碎片（白 / 银，黑边，个别是红的）
    for i in range(26):
        a = rng.uniform(-math.pi, math.pi); r0 = rng.uniform(320, 460); r1 = r0 + rng.uniform(160, 420)
        w = rng.uniform(0.12, 0.3)
        p = [(cx + r0 * math.cos(a - w * 0.4), cy - 80 + r0 * math.sin(a - w * 0.4)), (cx + r1 * math.cos(a), cy - 80 + r1 * math.sin(a)), (cx + r0 * 1.1 * math.cos(a + w), cy - 80 + r0 * 1.1 * math.sin(a + w))]
        c.poly([(x + 10, y + 10) for x, y in p], BLACK); c.poly(p, RED if i % 5 == 0 else (WHITE if i % 2 else SIL))
    c.layer("body", "body")
    # 高领披风：深红，金边，一边高一边低
    for side in (-1, 1):
        col = [(cx + side * 90, cy + 220), (cx + side * (300 if side < 0 else 240), cy - 40), (cx + side * 420, cy + 280), (cx + side * 560, H), (cx + side * 80, H)]
        c.poly(col, RED); c.line(col[:4], GOLD, 12)
        c.poly([(cx + side * 120, cy + 260), (cx + side * 330, cy + 120), (cx + side * 360, cy + 330), (cx + side * 200, H), (cx + side * 100, H)], "#8a1020")
    c.poly([(cx - 70, cy + 200), (cx + 70, cy + 200), (cx + 90, H), (cx - 90, H)], SIL)
    for q in range(3): c.line([(cx - 70, cy + 300 + q * 120), (cx + 70, cy + 300 + q * 120)], BLACK, 8)   # 人台身体的接缝
    c.layer("head", "head")
    # 脸：一面裂开的镜子（金框），每块碎片里映着别的 AI 的一只眼睛 —— 它在模仿谁
    tilt = 0.1
    oval = [rot((cx + 250 * math.cos(a), cy - 40 + 320 * math.sin(a)), (cx, cy), tilt) for a in np.linspace(0, 2 * math.pi, 48, endpoint=False)]
    c.poly([(x + 14, y + 14) for x, y in oval], BLACK); c.poly(oval, GOLD)
    inner = [rot((cx + 222 * math.cos(a), cy - 40 + 290 * math.sin(a)), (cx, cy), tilt) for a in np.linspace(0, 2 * math.pi, 48, endpoint=False)]
    c.poly(inner, "#efe8f0")
    ox, oy = rot((cx + 30, cy - 70), (cx, cy), tilt)                            # 裂纹中心
    angs = sorted(rng.uniform(0, 2 * math.pi, 7))
    for i, a in enumerate(angs):                                               # 每块碎片稍微偏色
        b = angs[(i + 1) % 7] + (2 * math.pi if i == 6 else 0)
        tint = ["#f4e4ec", "#e8e0f0", "#f0e8dc", "#e4dce8", "#f8eef0", "#ece4ea", "#f2e2e6"][i]
        c.poly([(ox, oy), (ox + 400 * math.cos(a), oy + 400 * math.sin(a)), (ox + 400 * math.cos((a + b) / 2), oy + 400 * math.sin((a + b) / 2)), (ox + 400 * math.cos(b), oy + 400 * math.sin(b))], tint)
    # 把镜框外面多画的碎片盖回去：再画一圈镜框（镂空）
    outer = [rot((cx + 400 * math.cos(a), cy - 40 + 460 * math.sin(a)), (cx, cy), tilt) for a in np.linspace(0, 2 * math.pi, 48, endpoint=False)]
    ring_mask = Image.new("L", c.im.size, 0); md = ImageDraw.Draw(ring_mask); md.polygon(outer, 255); md.polygon(inner, 0)
    snap = c.im.copy()
    # 映出来的三只「别人的眼睛」：霓姬的星星眼、熔心的亮缝、门客的锁孔
    lx, ly = rot((cx - 100, cy - 90), (cx, cy), tilt); ring_eye(c, lx, ly, 52, "#ff2a9a"); star4(c, lx, ly, 26, "#ffe14a", 0.2)
    rx, ry = rot((cx + 110, cy - 110), (cx, cy), tilt); c.poly([(rx - 70, ry - 10), (rx + 70, ry - 18), (rx + 72, ry + 6), (rx - 68, ry + 14)], "#ff5a14")
    kx, ky = rot((cx + 40, cy + 110), (cx, cy), tilt); c.ell(kx, ky - 16, 30, 30, "#ffc21a"); c.poly([(kx - 18, ky + 4), (kx + 18, ky + 4), (kx + 30, ky + 80), (kx - 30, ky + 80)], "#ffc21a")
    # 裂纹：从中心放射的黑线
    for a in angs: c.line([(ox, oy), (ox + 300 * math.cos(a), oy + 300 * math.sin(a))], BLACK, 9)
    for a in angs[::2]:
        mx_, my_ = ox + 140 * math.cos(a), oy + 140 * math.sin(a); c.line([(mx_, my_), (mx_ + 70 * math.cos(a + 0.8), my_ + 70 * math.sin(a + 0.8))], BLACK, 6)
    c.im.paste(snap, (0, 0), ring_mask); c.d = ImageDraw.Draw(c.im)
    c.poly(oval, None) if False else None
    ov = Image.new("L", c.im.size, 0); od = ImageDraw.Draw(ov); od.polygon(oval, 255); od.polygon(inner, 0)
    gold = Image.new("RGBA", c.im.size, rgba(GOLD)); c.im.paste(gold, (0, 0), ov); c.d = ImageDraw.Draw(c.im)
    c.line(oval + [oval[0]], BLACK, 10)
    c.layer("hand", "arm")
    # 一只白手从画面右边伸上来，捂住镜子的右上角，手指张开
    hx, hy = rot((cx + 200, cy - 160), (cx, cy), tilt)
    c.poly([(hx - 20, hy + 40), (hx + 150, hy + 30), (hx + 300, H), (hx + 120, H)], BLACK)
    c.poly([(hx - 40, hy - 40), (hx + 120, hy - 60), (hx + 150, hy + 70), (hx - 20, hy + 90)], SIL)
    for q, (dx, ln) in enumerate(((-40, 170), (0, 200), (45, 190), (90, 160))):
        a = -math.pi / 2 - 0.5 + q * 0.28
        bx, by = hx - 20 + q * 44, hy - 40 - q * 6
        c.poly([(bx - 16, by), (bx + 16, by), (bx + 12 + ln * math.cos(a), by + ln * math.sin(a)), (bx - 10 + ln * math.cos(a), by + ln * math.sin(a))], SIL)
    c.poly([(hx + 140, hy + 20), (hx + 170, hy - 10), (hx + 250, hy + 40), (hx + 160, hy + 60)], SIL)
    c.layer("masks", "fx")
    # 几张漂着的面具
    for (x, y, r, col, lip) in ((170, 480, 90, WHITE, RED), (920, 1300, 70, RED, BLACK), (200, 1350, 60, GOLD, BLACK)):
        pts = [(x + r * math.cos(a), y + r * 1.25 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 24, endpoint=False)]
        c.poly([(px + 10, py + 10) for px, py in pts], BLACK); c.poly(pts, col)
        for s_ in (-1, 1): c.poly([(x + s_ * r * 0.2, y - r * 0.2), (x + s_ * r * 0.65, y - r * 0.35), (x + s_ * r * 0.6, y - r * 0.05)], BLACK)
        c.poly([(x - r * 0.3, y + r * 0.55), (x + r * 0.3, y + r * 0.5), (x, y + r * 0.72)], lip)
    return dict(neck=(cx, cy + 230), headc=(cx, cy - 40), accent=RED, main=RED, face=(cx, cy - 60), zoom=1.12)

# ================================================================ 时隙
def timeslit(c, rng):
    PUR, PUR2, GOLD, LAV = "#9b3cff", "#4a1a8a", "#e8b85a", "#e8d4ff"
    cx, cy = 560, 980
    c.layer("ring_back", "back")
    # 两道刻度环（金）斜着扫过画面，前后各一道
    def dial_ring(x, y, rx, ry, ang, w, ticks, front):
        a0, a1 = (0, 180) if front else (180, 360)
        L = Image.new("RGBA", c.im.size, (0, 0, 0, 0)); d = ImageDraw.Draw(L)
        d.arc([x - rx, y - ry, x + rx, y + ry], a0, a1, fill=rgba(BLACK), width=int(w + 14))
        d.arc([x - rx, y - ry, x + rx, y + ry], a0, a1, fill=rgba(GOLD), width=int(w))
        for i in range(ticks):
            t_ = math.radians(a0 + (a1 - a0) * (i + 0.5) / ticks)
            px, py = x + rx * math.cos(t_), y + ry * math.sin(t_)
            d.ellipse([px - w * 0.7, py - w * 0.7, px + w * 0.7, py + w * 0.7], fill=rgba(LAV if i % 3 == 0 else BLACK))
        L = L.rotate(math.degrees(ang), center=(x, y))
        c.im.alpha_composite(L); c.d = ImageDraw.Draw(c.im)
    dial_ring(cx, cy - 20, 560, 170, -0.25, 34, 16, False)
    c.layer("ticker", "bg")
    # 行情跑马条：紫色的带子，白色的数据块，斜着穿过背景
    for (y0, ang) in ((420, -0.18), (1380, 0.12)):
        L = Image.new("RGBA", c.im.size, (0, 0, 0, 0)); d = ImageDraw.Draw(L)
        d.rectangle([-200, y0 - 40, W + 200, y0 + 40], fill=rgba(PUR2))
        x = -150
        while x < W + 200:
            w_ = rng.integers(20, 90); d.rectangle([x, y0 - 16, x + w_, y0 + 16], fill=rgba(LAV if rng.random() < 0.7 else GOLD)); x += w_ + rng.integers(14, 50)
        L = L.rotate(math.degrees(ang), center=(W / 2, y0)); c.im.alpha_composite(L); c.d = ImageDraw.Draw(c.im)
    c.layer("hood", "back")
    # 兜帽：深紫、尖顶，黑色碎片褶；肩上两个齿轮
    hood = [(cx - 420, cy + 330), (cx - 430, cy - 40), (cx - 250, cy - 460), (cx + 20, cy - 700), (cx + 300, cy - 440), (cx + 440, cy - 30), (cx + 420, cy + 330)]
    c.poly([(x + 14, y + 14) for x, y in hood], BLACK); c.poly(hood, PUR2)
    burst(c, cx, cy - 360, 9, 160, 360, -math.pi * 0.9, -math.pi * 0.1, 50, 100, PUR, rng, 0.2, 0.5)
    c.layer("body", "body")
    for side in (-1, 1):
        gx, gy = cx + side * 400, cy + 380
        pts = []
        for i in range(24):
            a = 2 * math.pi * i / 24; r = 150 if i % 2 == 0 else 120
            pts.append((gx + r * math.cos(a), gy + r * math.sin(a)))
        c.poly([(x + 10, y + 10) for x, y in pts], BLACK); c.poly(pts, GOLD); c.ell(gx, gy, 60, 60, PUR2); c.ell(gx, gy, 24, 24, LAV)
    c.poly([(cx - 250, cy + 300), (cx + 250, cy + 300), (cx + 300, H), (cx - 300, H)], PUR2)
    for side in (-1, 1): c.line([(cx + side * 60, cy + 320), (cx + side * 90, H)], LAV, 14)
    c.layer("head", "head")
    # 兜帽里：黑影 + 一面表盘（白底、紫圈、金框），后面错开一个淡一点的「慢半拍」残影
    c.poly(head_shape(cx, cy, 440, 470, 0.0, 0.0), BLACK)
    rim_light(c, cx, cy, 440, 470, PUR, 1, 0.0, 0.05); rim_light(c, cx, cy, 440, 470, GOLD, -1, 0.0, 0.025)
    def dial(x, y, r, alpha=255):
        L = Image.new("RGBA", c.im.size, (0, 0, 0, 0)); d = ImageDraw.Draw(L)
        d.ellipse([x - r - 18, y - r - 18, x + r + 18, y + r + 18], fill=rgba(GOLD, alpha))
        d.ellipse([x - r, y - r, x + r, y + r], fill=rgba(LAV, alpha)); d.ellipse([x - r, y - r, x + r, y + r], outline=rgba(PUR, alpha), width=16)
        for i in range(12):
            a = 2 * math.pi * i / 12; r0 = r * (0.7 if i % 3 == 0 else 0.8)
            d.line([(x + r0 * math.cos(a), y + r0 * math.sin(a)), (x + r * 0.9 * math.cos(a), y + r * 0.9 * math.sin(a))], fill=rgba(PUR2, alpha), width=14 if i % 3 == 0 else 8)
        d.polygon([(x - 12, y), (x + 12, y), (x + 4, y - r * 0.75), (x - 4, y - r * 0.75)], fill=rgba(BLACK, alpha))
        d.polygon([(x, y - 12), (x, y + 12), (x + r * 0.55, y + 30), (x + r * 0.55, y + 18)], fill=rgba(BLACK, alpha))
        d.ellipse([x - 22, y - 22, x + 22, y + 22], fill=rgba(GOLD, alpha))
        c.im.alpha_composite(L); c.d = ImageDraw.Draw(c.im)
    dial(cx + 34, cy - 40 + 22, 190, 90)
    dial(cx, cy - 40, 190)
    c.layer("ring_front", "fx")
    # 前面那道环
    dial_ring(cx, cy - 20, 560, 170, -0.25, 34, 16, True)
    c.layer("watch", "arm")
    # 左下：链子垂着的怀表
    wx, wy = 230, 1290
    for q in range(8): c.ell(220 + q * 4, 900 + q * 46, 12, 18, GOLD); c.ell(220 + q * 4, 900 + q * 46, 5, 9, BLACK)
    c.ell(wx, wy, 110, 110, BLACK); c.ell(wx, wy, 96, 96, GOLD); c.ell(wx, wy, 78, 78, LAV)
    c.line([(wx, wy), (wx + 6, wy - 60)], BLACK, 10); c.line([(wx, wy), (wx + 44, wy + 10)], BLACK, 10)
    return dict(neck=(cx, cy + 280), headc=(cx, cy - 100), accent=LAV, main=PUR, face=(cx, cy - 40), zoom=1.1)

# ================================================================ 义体诊所
def clinic(c, rng):
    AMB, AMB2, POR, GR = "#ffb347", "#c8701a", "#f4ece2", "#2e2a34"
    cx, cy = 560, 900
    c.layer("cross", "back")
    # 背后一个大十字（白、黑边）
    cr = [(cx - 110, cy - 520), (cx + 110, cy - 520), (cx + 110, cy - 210), (cx + 420, cy - 210), (cx + 420, cy + 10), (cx + 110, cy + 10), (cx + 110, cy + 320), (cx - 110, cy + 320), (cx - 110, cy + 10), (cx - 420, cy + 10), (cx - 420, cy - 210), (cx - 110, cy - 210)]
    c.poly([(x + 18, y + 18) for x, y in cr], BLACK); c.poly(cr, WHITE)
    burst(c, cx, cy - 100, 18, 520, 900, -math.pi, math.pi, 60, 130, AMB, rng, 0.2, 0.4)
    c.poly([(x + 18, y + 18) for x, y in cr], BLACK); c.poly(cr, WHITE)
    c.layer("arm", "arm")
    # 一只举起来的义体手：石墨骨架、瓷白甲片、琥珀色指示灯，手指张开
    ax, ay = cx + 40, H + 40
    wx, wy = cx - 20, cy + 120
    c.poly([(ax - 130, ay), (ax + 130, ay), (wx + 100, wy + 60), (wx - 100, wy + 60)], BLACK)
    c.poly([(ax - 100, ay), (ax + 100, ay), (wx + 80, wy + 70), (wx - 80, wy + 70)], GR)
    for q in range(5):                                                         # 甲片
        y = wy + 120 + q * 120; t = (y - wy) / (ay - wy)
        hw = 80 + 20 * t
        c.poly([(cx - 20 - hw + 40 * t, y), (cx - 20 + hw + 40 * t, y - 10), (cx - 20 + hw * 0.9 + 40 * t, y + 80), (cx - 20 - hw * 0.9 + 40 * t, y + 88)], POR)
        c.ell(cx - 20 + 40 * t + hw * 0.6, y + 40, 12, 12, AMB)
    palm = [(wx - 130, wy + 80), (wx + 130, wy + 60), (wx + 150, wy - 120), (wx - 150, wy - 100)]
    c.poly([(x + 12, y + 12) for x, y in palm], BLACK); c.poly(palm, POR)
    c.line([(wx - 90, wy - 20), (wx + 90, wy - 36)], GR, 16)
    for q, (dx, ln, a) in enumerate(((-120, 230, -1.95), (-45, 290, -1.7), (40, 300, -1.5), (120, 250, -1.25))):
        bx, by = wx + dx, wy - 110
        seg1 = (bx + ln * 0.55 * math.cos(a), by + ln * 0.55 * math.sin(a)); tip = (bx + ln * math.cos(a), by + ln * math.sin(a))
        for p0, p1, w_ in ((((bx, by)), seg1, 64), (seg1, tip, 54)):
            dx_, dy_ = p1[0] - p0[0], p1[1] - p0[1]; L_ = math.hypot(dx_, dy_); nx, ny = -dy_ / L_ * w_ / 2, dx_ / L_ * w_ / 2
            c.poly([(p0[0] + nx, p0[1] + ny), (p1[0] + nx * 0.8, p1[1] + ny * 0.8), (p1[0] - nx * 0.8, p1[1] - ny * 0.8), (p0[0] - nx, p0[1] - ny)], BLACK)
            c.poly([(p0[0] + nx * 0.7, p0[1] + ny * 0.7), (p1[0] + nx * 0.55, p1[1] + ny * 0.55), (p1[0] - nx * 0.55, p1[1] - ny * 0.55), (p0[0] - nx * 0.7, p0[1] - ny * 0.7)], POR)
        c.ell(seg1[0], seg1[1], 22, 22, GR); c.ell(seg1[0], seg1[1], 9, 9, AMB)
    tb = (wx + 150, wy - 20); c.poly([(tb[0], tb[1] - 30), (tb[0] + 160, tb[1] - 120), (tb[0] + 180, tb[1] - 80), (tb[0] + 20, tb[1] + 30)], POR)   # 拇指
    c.ell(wx, wy - 20, 34, 34, GR); c.ell(wx, wy - 20, 18, 18, AMB)
    for (x, y, r) in ((180, 400, 40), (900, 1100, 30)):
        star4(c, x + 8, y + 8, r, BLACK); star4(c, x, y, r, AMB)
    return dict(neck=(cx, H), headc=(cx - 20, cy + 120), accent=AMB, main=AMB, face=(cx, cy), zoom=1.0)
