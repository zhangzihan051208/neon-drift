"""
特殊房间的布景（黑市、随机事件、幽灵频道、4 号泵站），用 Tools/iso3d.py 搭模型、按游戏的等距视角渲染成像素图。
输出到 Assets/StreamingAssets/Props/<shop|event|signal|boss>/名字.png + 名字.json（pivotX：前角在图上的横向位置，pivotY 0：图的底边就是前角）。
模型的前角放在世界原点，占地往 -x、-y 方向铺。游戏里 Props.Place 会再放大 1.2 倍，亮的像素自动发光。
用法：python Tools/props_gen.py [输出目录]
"""
import json, math, os, random, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from iso3d import *

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "StreamingAssets", "Props")
K = 32 / 1.2                     # 游戏里再放大 1.2 倍，所以按 1 格 ≈ 26.7 像素画

WOOD, WOOD_D = "#4a3626", "#33251a"
METAL, METAL_D = "#3a3f3c", "#262a28"
RUST = "#6a3a22"

def save(m, folder, name):
    rgba, glow, (pvx, pvy) = m.render(pad=2)
    h = int(round(pvy)) + 2                                   # 前角下面留 2 行（描边）
    rgba = rgba[:h]
    # 去掉左右空白
    cols = np.where(rgba[..., 3].max(0) > 0)[0]
    x0, x1 = max(0, cols.min() - 1), min(rgba.shape[1], cols.max() + 2)
    rgba = rgba[:, x0:x1]
    os.makedirs(os.path.join(OUT, folder), exist_ok=True)
    Image.fromarray(to_png_array(rgba)).save(os.path.join(OUT, folder, name + ".png"))
    with open(os.path.join(OUT, folder, name + ".json"), "w") as f:
        json.dump({"pivotX": round((pvx - x0) / (x1 - x0), 4), "pivotY": 0.0}, f)
    return rgba

def posts(m, pts, z, mat, r=0.035):
    for (x, y) in pts: m.box(x - r, y - r, 0, x + r, y + r, z, mat)

def bulbs(m, a, b, drop, n, color="#ffcf7a"):
    """一串耷拉的电线，挂着几个发光的小灯泡。"""
    pts = m.sag(a, b, drop, 14)
    m.wire(pts, solid("#141414", 0.05), 0.012)
    for i in range(1, n + 1):
        t = i / (n + 1); p = np.array(a) + (np.array(b) - np.array(a)) * t - np.array([0, 0, drop * 4 * t * (1 - t) + 0.05])
        m.sphere(p, 0.045, glowing(color), 6)

def lantern(m, p, r=0.09, h=0.16, color="#ff5a2e"):
    """红纸灯笼：发光的扁圆柱 + 上下两个黑圈 + 一根吊绳。"""
    x, y, z = p
    m.cyl(x, y, z - h / 2, z + h / 2, r, glowing(color, 1.0), n=10, cap=glowing(color, 0.8))
    m.cyl(x, y, z + h / 2, z + h / 2 + 0.02, r * 0.6, solid("#1a1412"), n=8, cap=solid("#1a1412"))
    m.cyl(x, y, z - h / 2 - 0.02, z - h / 2, r * 0.6, solid("#1a1412"), n=8, cap=solid("#1a1412"))
    m.wire([(x, y, z + h / 2 + 0.02), (x, y, z + h / 2 + 0.12)], solid("#141414"), 0.008)

def crate(m, x0, y0, z0, s, mat=None, seed=1):
    """木箱：箱身 + 四条深色的边框条。"""
    mat = mat or solid(WOOD, 0.18, seed)
    m.box(x0, y0, z0, x0 + s, y0 + s, z0 + s * 0.8, mat, top=solid("#5a4430", 0.2, seed + 1))
    for (a, b) in ((0, 0.08), (0.92, 1)):
        m.box(x0 + s * a, y0 + s - 0.01, z0, x0 + s * b, y0 + s + 0.005, z0 + s * 0.8, solid(WOOD_D, 0.1))
        m.box(x0 + s - 0.005, y0 + s * a, z0, x0 + s + 0.01, y0 + s * b, z0 + s * 0.8, solid(WOOD_D, 0.1))

def tarp(m, o, u, v, c1="#7a2a2a", c2="#b8a890", period=0.22):
    m.quad(o, u, v, stripes(c1, c2, period, 0), uscale=float(np.linalg.norm(u)), vscale=float(np.linalg.norm(v)))

# ================================================================ 黑市
def stall(seed=1):
    """街边摊：木柜台、四根杆、往前斜的条纹遮雨棚、檐下一串灯泡、台面上的货（箱子、瓶子、一把枪）、手写价目板。"""
    rng = random.Random(seed); m = Mesh(K)
    W, D = 2.2, 1.1
    x0, y0 = -W, -D
    m.box(x0 + 0.05, y0 + 0.35, 0, -0.05, -0.05, 0.55, solid(WOOD, 0.2, seed, rust="#2a1a10"), top=solid("#5c4632", 0.15, seed + 1))  # 柜台
    m.box(x0 + 0.05, y0 + 0.35 - 0.02, 0.55, -0.05, -0.02, 0.58, solid("#2a2a28", 0.1))                                              # 台面铁皮
    posts(m, [(x0 + 0.08, y0 + 0.08), (-0.08, y0 + 0.08), (x0 + 0.08, -0.08), (-0.08, -0.08)], 1.5, solid(METAL_D, 0.1))
    # 遮雨棚：前低后高，往前伸出柜台
    tarp(m, (x0 - 0.05, y0, 1.55), (W + 0.1, 0, 0), (0, D + 0.25, -0.28), rng.choice(["#6e2626", "#5a3a20", "#2e4a3a"]), "#a89a84")
    m.quad((x0 - 0.05, 0.25, 1.27), (W + 0.1, 0, 0), (0, 0, -0.12), stripes("#6e2626", "#a89a84", 0.22, 0))                         # 垂下来的一截
    bulbs(m, (x0 + 0.1, 0.22, 1.2), (-0.1, 0.22, 1.2), 0.12, 5)
    # 台面上的货
    for i in range(5):
        x = x0 + 0.25 + i * 0.38
        kind = rng.random()
        if kind < 0.4: crate(m, x, y0 + 0.45, 0.58, 0.22 + rng.random() * 0.08, seed=seed + i)
        elif kind < 0.75:
            for j in range(3): m.cyl(x + j * 0.07, y0 + 0.6, 0.58, 0.58 + 0.16 + rng.random() * 0.06, 0.025, solid(rng.choice(["#3a5a3a", "#5a3a2a", "#2a3a4a"]), 0.1), n=8, cap=glowing("#ffd9a0", 0.5))
        else: m.box(x, y0 + 0.55, 0.58, x + 0.32, y0 + 0.62, 0.64, solid("#1c1d1c", 0.1))                                              # 枪
    # 后面的货架：两层板，堆着箱子
    m.box(x0 + 0.1, y0 + 0.02, 0, -0.1, y0 + 0.3, 1.1, solid(WOOD_D, 0.2, seed + 3))
    for i in range(4): crate(m, x0 + 0.18 + i * 0.48, y0 + 0.04, 1.1, 0.24, seed=seed + 10 + i)
    # 价目板（发暗光的手写牌子）
    m.quad((x0 + 0.2, y0 + 0.36, 0.62), (0.5, 0, 0), (0, 0, 0.32), screen("#d8c890", seed), uscale=0.5, vscale=0.32)
    return m

def ghost_stall():
    """老鬼的摊子：铁皮搭的小棚屋、柜台、亮着的显像管、一堆旧电器，棚顶高杆上一块洋红的 ₡ 霓虹。"""
    m = Mesh(K); W, D = 2.8, 1.6
    x0, y0 = -W, -D
    wall = solid("#2e3432", 0.18, 5, rust=RUST)
    m.box(x0, y0, 0, -0.05, y0 + 0.12, 1.9, wall)                                     # 后墙
    m.box(x0, y0, 0, x0 + 0.12, -0.05, 1.9, wall)                                     # 左墙
    m.quad((x0 - 0.1, y0 - 0.05, 2.05), (W + 0.15, 0, 0), (0, 0.75, -0.18), stripes("#3e4440", "#323834", 0.12, 0), uscale=W, vscale=0.75)   # 铁皮棚顶（波纹）：只盖后半截，看得见里面
    m.quad((x0 - 0.1, y0 + 0.7, 1.87), (W + 0.15, 0, 0), (0, 0, -0.06), solid("#262a26", 0.1))
    m.box(x0 + 0.3, -0.55, 0, -0.1, -0.1, 0.62, solid("#3a2c22", 0.2, 7), top=solid("#2a2a28", 0.1))                                   # 柜台
    # 显像管：两台叠着，一台亮洋红、一台雪花
    m.box(x0 + 0.4, y0 + 0.2, 0.62, x0 + 0.9, y0 + 0.7, 1.08, solid("#2a2826", 0.1))
    m.quad((x0 + 0.47, y0 + 0.71, 0.68), (0.36, 0, 0), (0, 0, 0.32), screen("#e0409a", 3), uscale=0.36, vscale=0.32)
    m.box(x0 + 0.45, y0 + 0.25, 1.08, x0 + 0.85, y0 + 0.65, 1.42, solid("#2e2c2a", 0.1))
    m.quad((x0 + 0.5, y0 + 0.66, 1.12), (0.3, 0, 0), (0, 0, 0.25), screen("#ffffff", 4, static=True), uscale=0.3, vscale=0.25)
    for i in range(3): crate(m, x0 + 1.2 + i * 0.42, y0 + 0.2, 0, 0.36, seed=20 + i)
    crate(m, x0 + 1.4, y0 + 0.2, 0.29, 0.32, seed=24)
    m.cyl(x0 + 2.4, y0 + 0.4, 0, 0.5, 0.2, solid("#2a3a2e", 0.2, 8, rust=RUST), n=12, cap=solid("#233025"))
    posts(m, [(x0 + 0.08, -0.12), (-0.12, -0.12)], 1.75, solid(METAL_D, 0.1))
    bulbs(m, (x0 + 0.1, -0.12, 1.72), (-0.12, -0.12, 1.72), 0.14, 7, "#ffb347")
    bulbs(m, (x0 + 0.1, y0 + 0.7, 1.85), (x0 + 0.1, -0.12, 1.72), 0.1, 3, "#ffcf7a")
    lantern(m, (x0 + 0.5, -0.12, 1.45)); lantern(m, (-0.5, -0.12, 1.45))
    m.box(x0 + 0.16, y0 + 0.14, 0.9, x0 + 0.2, -0.3, 0.96, solid(WOOD_D, 0.1))                      # 左墙上挂枪的横杆
    for i in range(3): m.box(x0 + 0.13, y0 + 0.3 + i * 0.28, 0.5, x0 + 0.16, y0 + 0.36 + i * 0.28, 0.95, solid("#1e1f1e", 0.08))
    # 高杆上的 ₡ 霓虹：深色底板 + 发光的字
    px, py = -0.5, y0 + 0.2
    m.box(px - 0.04, py - 0.04, 0, px + 0.04, py + 0.04, 2.9, solid(METAL_D, 0.1))
    m.box(px - 0.32, py, 2.25, px + 0.32, py + 0.06, 2.95, solid("#161416", 0.1))
    glyph = ["..#..", ".####", "#.#..", "#.#..", "#.#..", ".####", "..#.."]
    for r, row in enumerate(glyph):
        for c, ch in enumerate(row):
            if ch == "#": m.box(px - 0.2 + c * 0.08, py + 0.065, 2.86 - r * 0.08, px - 0.13 + c * 0.08, py + 0.075, 2.92 - r * 0.08, glowing("#e0409a", 1.0))
    m.wire(m.sag((px, py, 2.4), (x0 + 0.1, y0 + 0.1, 1.9), 0.2), solid("#141414"), 0.012)
    return m

def lantern_post():
    m = Mesh(K)
    m.box(-0.06, -0.06, 0, 0, 0, 2.2, solid(WOOD_D, 0.15))
    m.box(-0.5, -0.05, 2.0, 0.4, -0.01, 2.05, solid(WOOD_D, 0.15))
    for x in (-0.42, -0.1, 0.32): lantern(m, (x, -0.03, 1.8), 0.08, 0.14)
    m.box(-0.12, -0.12, 0, 0.06, 0.06, 0.12, solid("#3a3a36", 0.2))
    return m

def weapon_rack():
    m = Mesh(K); W = 1.6
    m.box(-W, -0.3, 0, -W + 0.06, -0.24, 1.3, solid(WOOD_D, 0.2)); m.box(-0.06, -0.3, 0, 0, -0.24, 1.3, solid(WOOD_D, 0.2))
    for z in (0.35, 0.8, 1.22): m.box(-W, -0.3, z, 0, -0.24, z + 0.05, solid(WOOD, 0.2))
    rng = random.Random(4)
    for i in range(6):                                                          # 挂着的枪：枪身 + 弹匣 + 枪托
        x = -W + 0.15 + i * 0.24; z = 0.4 + (i % 2) * 0.45
        m.box(x, -0.23, z, x + 0.06, -0.2, z + 0.42, solid("#1e1f1e", 0.08))
        m.box(x - 0.04, -0.23, z + 0.12, x, -0.21, z + 0.2, solid("#2a2a28", 0.08))
        if rng.random() < 0.5: m.box(x + 0.01, -0.235, z + 0.35, x + 0.05, -0.2, z + 0.38, glowing("#ff8a3a", 0.7))   # 一点橙色的瞄具
    tarp(m, (-W - 0.05, -0.32, 1.42), (W + 0.1, 0, 0), (0, 0.35, -0.12), "#2e3a30", "#6a6458", 0.3)
    return m

def crate_tarp():
    m = Mesh(K)
    crate(m, -1.0, -1.0, 0, 0.5, seed=31); crate(m, -0.48, -1.0, 0, 0.45, seed=32); crate(m, -1.0, -0.48, 0, 0.46, seed=33)
    crate(m, -0.9, -0.9, 0.4, 0.42, seed=34)
    m.quad((-1.05, -1.05, 0.78), (0.65, 0, 0), (0, 0.6, -0.05), solid("#2e3a32", 0.15, 9), uscale=0.65, vscale=0.6)    # 盖着的油布
    m.quad((-0.4, -1.05, 0.73), (0, 0.6, 0), (0.12, 0, -0.5), solid("#2a342e", 0.15, 9), uscale=0.6, vscale=0.5)
    m.quad((-0.45, -0.05, 0.38), (0.3, 0, 0), (0, 0, 0.16), screen("#e8dcb0", 2), uscale=0.3, vscale=0.16)           # 价签
    return m

# ================================================================ 随机事件
def wreck():
    """一头栽在地上的飞车：流线型车身（暗红漆、掉漆露出铁）、碎了的气泡座舱、两个掉下来的推进器、拖出来的电缆，车顶一盏黄绿信标在闪。"""
    m = Mesh(K)
    L, Wd = 2.3, 0.9
    tip = lambda p: np.array([p[0], p[1], p[2] + 0.28 * (p[0] + L) - 0.1])     # 车头往下栽
    # 车身：一圈截面（前尖后宽）拉出来，像一枚压扁的胶囊
    sec = [(0.0, 0.25), (0.15, 0.55), (0.45, 0.85), (0.75, 1.0), (1.0, 0.92)]     # (沿车长的位置, 宽度比例)
    paint = solid("#5a2a26", 0.2, 3, rust="#2a2622")
    belly = solid("#2a2624", 0.15, 4)
    for (t0, w0), (t1, w1) in zip(sec[:-1], sec[1:]):
        xa, xb = -L * (1 - t0), -L * (1 - t1)
        ya0, ya1 = -Wd / 2 * (1 + w0), -Wd / 2 * (1 - w0)
        yb0, yb1 = -Wd / 2 * (1 + w1), -Wd / 2 * (1 - w1)
        za, zb = 0.12 + 0.42 * w0, 0.12 + 0.42 * w1
        P = lambda x, y, z: tip((x, y, z))
        m.quad(P(xa, ya0, za), P(xb, yb0, zb) - P(xa, ya0, za), P(xa, ya1, za) - P(xa, ya0, za), paint, 1, 1, 1)      # 顶
        m.tri(P(xa, ya1, za), P(xb, yb1, zb), P(xb, yb0, zb), paint, fid=1)
        m.quad(P(xa, ya1, 0.0), P(xb, yb1, 0.0) - P(xa, ya1, 0.0), P(xa, ya1, za) - P(xa, ya1, 0.0), belly, 2, 1, 1)  # 左侧
        m.tri(P(xa, ya1, za), P(xb, yb1, 0.0), P(xb, yb1, zb), belly, fid=2)
    m.quad(tip((0, -Wd / 2 * 1.92, 0.0)), tip((0, -Wd / 2 * 0.08, 0.0)) - tip((0, -Wd / 2 * 1.92, 0.0)), np.array([0, 0, 0.5]), belly, 3, 1, 1)   # 车尾
    m.quad(tip((-L * 0.9, -Wd * 0.04, 0.3)), tip((-L * 0.1, -Wd * 0.04, 0.47)) - tip((-L * 0.9, -Wd * 0.04, 0.3)), np.array([0, 0, 0.05]), glowing("#c8a030", 0.45), 2)   # 侧面一道褪色的黄漆
    for yy in (-Wd * 1.05, Wd * 0.05):                                                                       # 两片短尾翼
        m.quad(tip((-0.55, yy, 0.42)), np.array([0.45, 0, 0.05]), np.array([0, (-0.35 if yy < 0 else 0.35), -0.05]), paint, 1, 1, 1)
    m.quad(tip((-0.05, -Wd * 0.75, 0.12)), np.array([0, Wd * 0.5, 0]), np.array([0, 0, 0.12]), glowing("#ff5a2e", 0.5), 3)      # 尾灯（还剩一点电）
    # 气泡座舱：一个碎了的半球，深色玻璃
    m.sphere(tip((-L * 0.6, -Wd / 2, 0.55)), 0.3, solid("#1a2422", 0.35, 5), 10)
    m.sphere(tip((-L * 0.6, -Wd / 2, 0.55)) + np.array([0.1, 0.1, 0.14]), 0.07, solid("#5a6a66", 0.3), 5)          # 玻璃上的高光
    # 掉在旁边的推进器
    m.hcyl((-L - 0.3, -Wd - 0.35, 0.18), (-L + 0.25, -Wd - 0.35, 0.18), 0.17, solid("#3a3632", 0.2, 6, rust=RUST), 12)
    m.hcyl((-0.6, 0.25, 0.16), (-0.1, 0.35, 0.16), 0.15, solid("#3a3632", 0.2, 7, rust=RUST), 12)
    m.wire(m.sag((-L + 0.3, -Wd - 0.2, 0.25), (-L * 0.6, -Wd, 0.3), 0.1, 8), solid("#141414"), 0.015)
    bp = tip((-L * 0.25, -Wd / 2, 0.62))
    m.cyl(bp[0], bp[1], bp[2], bp[2] + 0.1, 0.06, glowing("#c8d84a", 1.0), n=8, cap=glowing("#e8f07a"))
    for i in range(12):                                                                                    # 碎片
        r = random.Random(i)
        x, y = -2.8 + r.random() * 2.9, -1.5 + r.random() * 1.6
        m.box(x, y, 0, x + 0.05 + r.random() * 0.1, y + 0.04 + r.random() * 0.08, 0.02 + r.random() * 0.03, solid(r.choice(["#5a2a26", "#4a4a44", "#3a3632"]), 0.2))
    return m

def rubble():
    """塌下来的水泥块、露出来的钢筋，靠着一块断了的黄绿问号招牌。"""
    m = Mesh(K); rng = random.Random(8)
    for i in range(7):
        x, y = -1.8 + rng.random() * 1.4, -1.4 + rng.random() * 1.0; s = 0.25 + rng.random() * 0.35; h = 0.15 + rng.random() * 0.4
        tilt = rng.uniform(-0.25, 0.25)
        P = lambda p: np.array([p[0], p[1], p[2] + tilt * (p[0] - x)])
        a, b = (x, y, 0), (x + s, y + s * 0.8, h)
        c = solid("#5a5a54", 0.22, 10 + i)
        m.quad(P((a[0], a[1], b[2])), P((b[0], a[1], b[2])) - P((a[0], a[1], b[2])), P((a[0], b[1], b[2])) - P((a[0], a[1], b[2])), c, 1, s, s)
        m.quad(P((a[0], b[1], 0)), P((b[0], b[1], 0)) - P((a[0], b[1], 0)), P((a[0], b[1], b[2])) - P((a[0], b[1], 0)), c, 2, s, h)
        m.quad(P((b[0], b[1], 0)), P((b[0], a[1], 0)) - P((b[0], b[1], 0)), P((b[0], b[1], b[2])) - P((b[0], b[1], 0)), c, 3, s, h)
        for j in range(3):                                                    # 钢筋
            p0 = (x + rng.random() * s, y + rng.random() * s * 0.8, h * 0.8)
            m.wire([p0, (p0[0] + rng.uniform(-0.2, 0.2), p0[1] + rng.uniform(-0.1, 0.2), p0[2] + rng.uniform(0.2, 0.5))], solid("#6a3a22", 0.1), 0.012)
    # 断掉的问号招牌：一块歪着的深色板，上面一个发黄绿光的问号
    o = np.array([-0.55, -0.3, 0.0]); u = np.array([0.0, -0.9, 0.0]); v = np.array([0.25, 0.0, 1.1])
    m.quad(o, u, v, solid("#1c1e1a", 0.1), uscale=0.9, vscale=1.1)
    q = ["###", "..#", ".##", ".#.", "...", ".#."]
    for r, row in enumerate(q):
        for c, ch in enumerate(row):
            if ch == "#":
                p = o + 0.02 * np.array([1, 0, 0]) + u * (0.3 + c * 0.13) + v * (0.85 - r * 0.12)
                m.quad(p, u * 0.11, v * 0.1, glowing("#c8d84a", 1.0))
    return m

def barricade():
    m = Mesh(K)
    for x in (-1.5, -0.2):
        m.box(x, -0.35, 0, x + 0.08, -0.05, 0.75, solid("#2a2a28", 0.1))
    m.box(-1.6, -0.25, 0.45, 0.0, -0.17, 0.72, stripes("#c8a030", "#1a1a18", 0.18, 0), right=solid("#c8a030"))
    m.box(-1.6, -0.25, 0.15, 0.0, -0.17, 0.32, stripes("#c8a030", "#1a1a18", 0.18, 0), right=solid("#c8a030"))
    m.cyl(-0.16, -0.21, 0.75, 0.86, 0.05, glowing("#c8d84a", 1.0), n=8, cap=glowing("#e8f07a"))
    return m

def shrine():
    """路边的小供台：几个箱子搭的台子、一排蜡烛（暖光）、一张褪色的照片、塑料花。"""
    m = Mesh(K); rng = random.Random(3)
    crate(m, -1.0, -0.6, 0, 0.5, seed=41); crate(m, -0.5, -0.6, 0, 0.48, seed=42)
    m.box(-1.05, -0.62, 0.4, -0.02, -0.08, 0.44, solid("#4a2a24", 0.2, 3))                           # 一块红布
    for i in range(7):
        x, y = -0.95 + rng.random() * 0.85, -0.55 + rng.random() * 0.4; h = 0.06 + rng.random() * 0.1
        m.cyl(x, y, 0.44, 0.44 + h, 0.02, solid("#d8ccb0", 0.1), n=6, cap=solid("#d8ccb0"))
        m.sphere((x, y, 0.46 + h), 0.018, glowing("#ffb347", 1.0), 4)
    m.quad((-0.7, -0.58, 0.44), (0.22, 0, 0), (0, 0.02, 0.28), solid("#8a8070", 0.3, 5), uscale=0.22, vscale=0.28)   # 照片
    for i in range(3): m.sphere((-0.3 + i * 0.08, -0.5, 0.5), 0.035, solid(rng.choice(["#a03050", "#c8a030", "#a04020"])), 5)
    return m

# ================================================================ 幽灵频道
def crt_pile():
    """一堆报废的显像管电视：各种大小码在一起，有的亮着洋红的画面、有的是雪花、大多是黑的，电线拖了一地。"""
    m = Mesh(K); rng = random.Random(11)
    def tv(x, y, z, s, state):
        m.box(x, y, z, x + s, y + s * 0.85, z + s * 0.8, solid(rng.choice(["#2c2a28", "#3a3632", "#24282a"]), 0.15, rng.randrange(99)))
        if state == "off": sc = solid("#101414", 0.1)
        elif state == "static": sc = screen("#ffffff", rng.randrange(99), static=True)
        else: sc = screen("#e0409a", rng.randrange(99))
        m.quad((x + s * 0.1, y + s * 0.851, z + s * 0.12), (s * 0.62, 0, 0), (0, 0, s * 0.55), sc, uscale=s, vscale=s)
        m.box(x + s * 0.78, y + s * 0.851, z + s * 0.2, x + s * 0.9, y + s * 0.86, z + s * 0.6, solid("#1a1a1a"))       # 旋钮面板
    states = ["off", "off", "magenta", "static", "off", "magenta", "off", "static"]
    i = 0
    for row, (z, n, s) in enumerate(((0, 4, 0.5), (0.4, 3, 0.45), (0.76, 2, 0.42), (1.1, 1, 0.38))):
        for j in range(n):
            x = -2.1 + row * 0.22 + j * (s + 0.04); tv(x, -0.6 - row * 0.05, z, s, states[i % len(states)]); i += 1
    for k in range(4):
        x = -2.0 + k * 0.5
        m.wire(m.sag((x, -0.2, 0.3), (x + 0.4, 0.1, 0.0), 0.05, 8), solid("#121212"), 0.014)
    return m

def antenna():
    """一根钢格构天线杆：卫星锅、几根横杆天线，顶上一盏洋红航标灯；底下一个设备箱。"""
    m = Mesh(K); H = 3.2
    for (x, y) in ((-0.3, -0.3), (-0.05, -0.3), (-0.3, -0.05), (-0.05, -0.05)):
        m.box(x - 0.02, y - 0.02, 0, x + 0.02, y + 0.02, H, solid("#3a3a38", 0.1))
    for z in np.arange(0.2, H, 0.35):                                              # 横档和斜撑
        m.wire([(-0.3, -0.05, z), (-0.05, -0.05, z), (-0.05, -0.3, z)], solid("#3a3a38", 0.1), 0.012)
        m.wire([(-0.3, -0.05, z), (-0.05, -0.05, z + 0.35)], solid("#2e2e2c", 0.1), 0.008)
    # 卫星锅：一片斜着的圆盘（扁椭圆柱）
    m.cyl(-0.05, 0.1, 2.2, 2.24, 0.3, solid("#8a8a84", 0.1), n=16, cap=solid("#9a9a92", 0.12), ry=0.18)
    m.wire([(-0.15, -0.1, 2.2), (-0.05, 0.1, 2.22)], solid("#2a2a28"), 0.015)
    for z in (2.7, 2.95):
        m.wire([(-0.6, -0.18, z), (0.25, -0.18, z)], solid("#4a4a46"), 0.01)
    m.sphere((-0.18, -0.18, H + 0.05), 0.05, glowing("#e0409a", 1.0), 6)
    m.box(-0.7, -0.55, 0, -0.32, -0.2, 0.55, solid("#2e3230", 0.15, 3, rust=RUST))
    for i in range(3): m.box(-0.62 + i * 0.08, -0.199, 0.4, -0.58 + i * 0.08, -0.195, 0.44, glowing(["#e0409a", "#ffb347", "#8ad04a"][i]))
    return m

def server_rack():
    m = Mesh(K); rng = random.Random(6)
    for i in range(3):
        x = -1.5 + i * 0.5
        m.box(x, -0.5, 0, x + 0.46, -0.05, 1.6, solid("#1e2020", 0.12, 20 + i))
        for z in np.arange(0.1, 1.5, 0.12):
            m.box(x + 0.04, -0.049, z, x + 0.42, -0.045, z + 0.08, solid("#141616", 0.1))
            for k in range(3):
                if rng.random() < 0.45: m.box(x + 0.06 + k * 0.05, -0.044, z + 0.03, x + 0.08 + k * 0.05, -0.04, z + 0.05, glowing(rng.choice(["#e0409a", "#ffb347", "#8ad04a", "#ff3b2a"])))
    m.wire(m.sag((-1.5, -0.05, 1.6), (-0.2, 0.4, 0.0), 0.3, 10), solid("#121212"), 0.02)
    return m

def cable_spool():
    """电缆盘：两片木头大圆盘，中间缠着黑电缆，拖出一截到地上。"""
    m = Mesh(K)
    for y in (-0.62, -0.18):
        m.hcyl((-0.6, y - 0.04, 0.5), (-0.6, y + 0.04, 0.5), 0.5, solid("#5a4430", 0.2, 3), 18)
    m.hcyl((-0.6, -0.58, 0.5), (-0.6, -0.22, 0.5), 0.36, solid("#161616", 0.12, 4), 16)
    m.wire(m.sag((-0.6, -0.4, 0.15), (0.2, 0.2, 0.0), 0.08, 10), solid("#121212"), 0.03)
    return m

# ================================================================ 4 号泵站
def pump():
    """大泵机：横放的泵壳（圆柱）、电机箱、进出水管、手轮阀门、黄黑警示条、顶上一盏橙色警示灯。"""
    m = Mesh(K)
    m.box(-2.4, -1.3, 0, 0, 0, 0.25, solid("#4a4a44", 0.2, 1))                                    # 水泥底座
    m.hcyl((-2.1, -0.65, 0.85), (-0.9, -0.65, 0.85), 0.55, solid("#5a5a3c", 0.18, 2, rust=RUST), 18)   # 泵壳（褪色的军绿漆）
    m.box(-0.9, -1.0, 0.25, -0.15, -0.3, 1.2, solid("#4a4a38", 0.18, 3, rust=RUST), top=solid("#56563e", 0.2))   # 电机
    for z in np.arange(0.35, 1.15, 0.08): m.box(-0.9, -0.299, z, -0.15, -0.295, z + 0.03, solid("#2a2a22"))   # 散热片
    m.box(-0.75, -0.295, 0.9, -0.45, -0.29, 1.1, stripes("#c8a030", "#1a1a18", 0.07, 0))
    m.hcyl((-1.5, -0.65, 1.3), (-1.5, -0.65, 2.0), 0.2, solid(RUST, 0.2, 4), 12)                   # 出水管：往上
    m.hcyl((-1.5, -0.65, 2.0), (-1.5, 0.2, 2.0), 0.2, solid(RUST, 0.2, 5), 12)
    m.hcyl((-2.6, -0.65, 0.55), (-2.1, -0.65, 0.55), 0.22, solid(RUST, 0.2, 6), 12)               # 进水管
    m.cyl(-1.5, -0.3, 1.55, 1.6, 0.22, solid("#8a3020", 0.1), n=14, cap=solid("#a03a24"))          # 手轮
    m.box(-2.4, -0.02, 0.0, 0, 0.0, 0.25, stripes("#c8a030", "#1a1a18", 0.15, 0))
    m.cyl(-0.4, -0.6, 1.2, 1.32, 0.07, glowing("#ff8a1e", 1.0), n=8, cap=glowing("#ffb347"))      # 警示灯
    m.quad((-1.9, -0.09, 0.6), (0.6, 0, 0), (0, 0, 0.25), solid("#c8c0a0", 0.3, 9), uscale=0.6, vscale=0.25)   # 刷着字的铭牌
    return m

def pipe_valve():
    m = Mesh(K)
    m.hcyl((-2.4, -0.4, 0.7), (0.0, -0.4, 0.7), 0.3, solid(RUST, 0.22, 3, rust="#3a2010"), 16)
    for x in (-2.1, -1.2, -0.3):
        m.box(x - 0.1, -0.6, 0, x + 0.1, -0.2, 0.45, solid("#4a4a44", 0.2))
        m.hcyl((x - 0.02, -0.4, 0.7), (x + 0.02, -0.4, 0.7), 0.34, solid("#3a2a1c", 0.1), 16)       # 法兰
    m.cyl(-1.2, -0.4, 1.0, 1.25, 0.06, solid("#4a4a44"), n=8)
    m.cyl(-1.2, -0.4, 1.25, 1.3, 0.2, solid("#8a3020", 0.1), n=14, cap=solid("#a03a24"))
    return m

def hazard_barrier():
    m = Mesh(K)
    m.box(-1.8, -0.4, 0, 0, 0, 0.55, stripes("#c8a030", "#1c1c1a", 0.2, 0), top=solid("#5a5a54", 0.2), right=stripes("#c8a030", "#1c1c1a", 0.2, 0))
    m.box(-1.8, -0.4, 0.55, 0, -0.32, 0.6, solid("#4a4a44"))
    return m

def control_box():
    m = Mesh(K); rng = random.Random(2)
    m.box(-0.8, -0.5, 0, 0, 0, 1.3, solid("#3a3e34", 0.18, 4, rust=RUST), top=solid("#4a4e44"))
    for i in range(4):
        for j in range(3):
            m.box(-0.7 + i * 0.17, 0.001, 0.75 + j * 0.15, -0.62 + i * 0.17, 0.006, 0.82 + j * 0.15, glowing(rng.choice(["#ff8a1e", "#8ad04a", "#ff3b2a", "#ffb347"])) if rng.random() < 0.5 else solid("#1a1a18"))
    m.quad((-0.7, 0.002, 0.3), (0.6, 0, 0), (0, 0, 0.3), stripes("#c8a030", "#1a1a18", 0.1, 0), uscale=0.6, vscale=0.3)
    m.cyl(-0.4, -0.25, 1.3, 1.42, 0.07, glowing("#ff8a1e", 1.0), n=8, cap=glowing("#ffb347"))
    return m

ALL = {
    "shop": {"stall_a": lambda: stall(1), "stall_b": lambda: stall(7), "ghost_stall": ghost_stall, "lantern_post": lantern_post, "weapon_rack": weapon_rack, "crate_tarp": crate_tarp},
    "event": {"wreck": wreck, "rubble": rubble, "barricade": barricade, "shrine": shrine},
    "signal": {"crt_pile": crt_pile, "antenna": antenna, "server_rack": server_rack, "cable_spool": cable_spool},
    "boss": {"pump": pump, "pipe_valve": pipe_valve, "hazard_barrier": hazard_barrier, "control_box": control_box},
}

def main():
    sheets = {}
    for folder, items in ALL.items():
        for name, fn in items.items():
            rgba = save(fn(), folder, name)
            sheets.setdefault(folder, []).append(rgba)
            print(folder, name, rgba.shape)
    return sheets

if __name__ == "__main__":
    main()
