"""
平台外面的背景（远景、巨柱）生成脚本。输出到 Assets/StreamingAssets/Backdrop/：
  <主题>/far.png    天空、雾带、楼群、水上中景、水面（含倒影），水平线在 meta.json 的 horizon 行
  <主题>/meta.json  水平线、会闪的灯、全息投影、蒸汽出口的位置（像素坐标，y 往下）
  <主题>/holo.png   （幽灵频道）全息投影，游戏里单独闪
  pillar_a.png / pillar_b.png / pillars.json   两种巨柱（所有主题共用），柱脚在 base 行，下面是倒影
主题：combat 小怪房（积水区）、shop 黑市、event 随机事件、signal 幽灵频道、boss 4 号泵站。
配色按 images/关卡01/概念图_积水区_基准.png：暗部墨绿近黑，雾灰白，暖光橙红/暖黄；不用蓝青色光。
用法：python Tools/backdrop_gen.py [输出目录]
"""
import json, math, os, random, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import iso3d as I3

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "Assets", "StreamingAssets", "Backdrop")
FW, FH, HZ = 1400, 820, 430          # 远景尺寸、水平线所在行

def hexc(h): return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], np.float32) / 255
def lerp(a, b, t): return a + (b - a) * t

# ---------------------------------------------------------------- 噪声、抖动
def noise2(w, h, scale, seed, octaves=1):
    """平滑值噪声（numpy），scale = 一个格子多少像素。octaves > 1 叠成 fbm。"""
    out = np.zeros((h, w), np.float32); amp = 1.0; tot = 0.0
    for o in range(octaves):
        s = max(1.0, scale / (2 ** o))
        gw, gh = int(w / s) + 3, int(h / s) + 3
        g = np.random.RandomState(seed * 7 + o).rand(gh, gw).astype(np.float32)
        xs = np.arange(w) / s; ys = np.arange(h) / s
        x0 = xs.astype(int); y0 = ys.astype(int)
        fx = xs - x0; fy = ys - y0
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
        a = g[np.ix_(y0, x0)]; b = g[np.ix_(y0, x0 + 1)]; c = g[np.ix_(y0 + 1, x0)]; d = g[np.ix_(y0 + 1, x0 + 1)]
        fx = fx[None, :]; fy = fy[:, None]
        out += amp * ((a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy)
        tot += amp; amp *= 0.5
    return out / tot

BAYER = (np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]], np.float32) + 0.5) / 16
def bayer(w, h, x0=0, y0=0):
    return np.tile(BAYER, (h // 4 + 2, w // 4 + 2))[y0 % 4:y0 % 4 + h, x0 % 4:x0 % 4 + w]
def quant(v, steps, x0=0, y0=0):
    """按色阶量化 + 有序抖动：像素画的硬边渐变。v 是二维数组。"""
    q = v * steps; i = np.floor(q)
    return (i + ((q - i) > bayer(v.shape[1], v.shape[0], x0, y0))) / steps

def box_blur(a, r):
    """简单的方框模糊（两次一维），给发光层做光晕。"""
    for axis in (0, 1):
        c = np.cumsum(np.pad(a, [(r + 1, r) if i == axis else (0, 0) for i in range(a.ndim)], mode="edge"), axis=axis)
        n = a.shape[axis]
        a = (np.take(c, range(2 * r + 1, 2 * r + 1 + n), axis=axis) - np.take(c, range(0, n), axis=axis)) / (2 * r + 1)
    return a

# ---------------------------------------------------------------- 画布：RGB + 发光层
class Canvas:
    def __init__(s, w, h):
        s.w, s.h = w, h
        s.rgb = np.zeros((h, w, 3), np.float32)
        s.glow = np.zeros((h, w, 3), np.float32)       # 亮的像素另外记一份，最后模糊叠上去，雾里有光晕
        s.lights = []                                  # 游戏里会闪的灯
    def px(s, x, y, c, a=1.0):
        x, y = int(x), int(y)
        if 0 <= x < s.w and 0 <= y < s.h:
            s.rgb[y, x] = s.rgb[y, x] * (1 - a) + c * a
    def rect(s, x0, y0, x1, y1, c, a=1.0):
        x0, y0, x1, y1 = max(0, int(x0)), max(0, int(y0)), min(s.w, int(x1)), min(s.h, int(y1))
        if x1 > x0 and y1 > y0: s.rgb[y0:y1, x0:x1] = s.rgb[y0:y1, x0:x1] * (1 - a) + c * a
    def lamp(s, x, y, c, k=1.0, r=1):
        """一个发光点：本身亮，再往发光层里记一笔。"""
        for dy in range(-r + 1, r):
            for dx in range(-r + 1, r):
                s.px(x + dx, y + dy, np.minimum(1, c * 1.1 + 0.15))
        x, y = int(x), int(y)
        if 0 <= x < s.w and 0 <= y < s.h: s.glow[y, x] += c * k

# ---------------------------------------------------------------- 主题
THEMES = {
    "combat": dict(fog="#6b7470", sky0="#030606", sky1="#0b1312", water="#040c0b", wall="#151c1d", wall2="#0d1314",
                   win=["#e0703a", "#ffb347", "#ffd9a0", "#c9503a"], sign=["#e0409a", "#ff5a2e", "#ffb347"], lit=0.16, seed=7),
    "shop":   dict(fog="#6e6f68", sky0="#050505", sky1="#110f0d", water="#060a09", wall="#1a1a1a", wall2="#101111",
                   win=["#ffb347", "#ff8a3a", "#ffd9a0", "#e0603a"], sign=["#e0409a", "#ff2a6d", "#ffb347"], lit=0.24, seed=11),
    "event":  dict(fog="#6c6f5e", sky0="#040503", sky1="#10120c", water="#060906", wall="#171a14", wall2="#0e110c",
                   win=["#d8c86a", "#ffb347", "#c96a3a"], sign=["#c8d84a", "#ffb347"], lit=0.07, seed=23),
    "signal": dict(fog="#5f5862", sky0="#050307", sky1="#100c13", water="#070509", wall="#17131a", wall2="#0e0b10",
                   win=["#e0409a", "#ff7ab8", "#ffb347"], sign=["#e0409a", "#ff2a6d", "#b026ff"], lit=0.10, seed=31),
    "boss":   dict(fog="#776a5c", sky0="#060403", sky1="#140e0a", water="#0a0705", wall="#1c1815", wall2="#120f0d",
                   win=["#ff8a3a", "#ffb347", "#ff5a2e"], sign=["#ff8a1e", "#ffb347"], lit=0.12, seed=43),
}

# ---------------------------------------------------------------- 天空、雾
def sky_and_fog(cv, T, rng):
    w, h = cv.w, HZ
    y = np.arange(h, dtype=np.float32)[:, None]
    d = HZ - y
    sky = lerp(hexc(T["sky0"]), hexc(T["sky1"]), np.minimum(1, y / HZ)[..., None])
    clouds = noise2(w, h, 160, T["seed"] + 1, 4)                         # 云团：越往上越浓、越黑
    cl = np.clip((clouds - 0.45) * 2.2, 0, 1) * np.clip(1 - y / (HZ * 0.75), 0, 1)
    sky = lerp(sky, sky * 0.55, quant(cl, 6)[..., None])
    under = np.clip((clouds - 0.5) * 3, 0, 1) * np.exp(-((d - 190) / 70) ** 2)   # 云底被城市的光照亮一点
    fogc = hexc(T["fog"])
    fog = np.exp(-((d - 95) / 70) ** 2) + np.exp(-d / 40) * 0.55 + np.exp(-d / 260) * 0.2
    fog = fog * (0.78 + 0.35 * noise2(w, h, 120, T["seed"] + 2, 3)) + under * 0.25
    fog = np.clip(fog, 0, 1)
    cv.rgb[:HZ] = lerp(sky, fogc, quant(fog, 12)[..., None])
    cv.bg = cv.rgb.copy()                                                  # 没有楼的天空和雾：楼被雾吃掉时混的就是它
    # 雨幕：天上一条条竖着的淡亮带，从顶往下渐隐
    for k in range(10):
        cx = rng.randrange(w); hw = rng.randint(3, 14); L = int(HZ * rng.uniform(0.4, 0.95)); a = rng.uniform(0.04, 0.1)
        x0, x1 = max(0, cx - hw), min(w, cx + hw)
        e = 1 - np.abs(np.arange(x0, x1) - cx) / hw
        fall = 1 - np.arange(min(L, HZ)) / L
        m = (fall[:, None] * e[None, :]) * a * 1.6
        streak = noise2(x1 - x0, min(L, HZ), 3, rng.randrange(1000)) > 0.35
        m = m * streak
        cv.rgb[:min(L, HZ), x0:x1] = lerp(cv.rgb[:min(L, HZ), x0:x1], fogc, m[..., None])
    cv.bg = cv.rgb.copy()
    return fogc

def fog_at(cv, x, y, fogc):
    return cv.bg[min(cv.h - 1, max(0, int(y))), min(cv.w - 1, max(0, int(x)))]

# ---------------------------------------------------------------- 一栋楼
def building(cv, T, rng, x0, base, w, h, fogk, near, style="city", litk=1.0):
    """
    一栋楼：正面 + 右侧面（2:1 往上斜，和游戏的等距视角一致），墙面脏污、楼层线、窗格（少数亮着）、空调外机、
    竖招牌、阳台；楼顶有水箱、天线、小屋、广告牌架子、卫星锅。fogk：这一排被雾吃掉多少；near：近排细节更多。
    style：city 普通楼、ruin 烂尾 / 塌了一半、industrial 厂房、tower 高塔。
    """
    fogc = hexc(T["fog"]); wall = hexc(T["wall"]); wall2 = hexc(T["wall2"])
    sd = max(3, int(w * rng.uniform(0.25, 0.45)))                       # 侧面宽度
    top = base - h
    floor = rng.choice((5, 6, 7)) if near else rng.choice((4, 5))
    lit = T["lit"] * rng.uniform(0.3, 1.8) * litk
    tone = rng.uniform(0.75, 1.25)
    broken = style == "ruin"
    tex = noise2(w + sd + 2, h + sd + 2, 6, rng.randrange(10000), 2)
    grime = noise2(w + sd + 2, h + sd + 2, 3, rng.randrange(10000), 1)
    # 塌了一半的楼：顶部轮廓是锯齿
    cut = None
    if broken:
        cut = []; seg_h = 0; left = 0
        for i in range(w + sd + 1):
            if left <= 0: seg_h = int(h * rng.uniform(0.0, 0.55)); left = rng.randint(4, 14)
            cut.append(max(0, seg_h + rng.randint(-1, 1) + (2 if rng.random() < 0.15 else 0))); left -= 1
    def fogmix(c, yy):
        hf = (base - yy) / max(1, h + 60)
        fz = fogk * (1 - min(1, hf * 1.25)) ** 1.4 + fogk * 0.25
        return lerp(c, fog_at(cv, x0, yy, fogc) * 0.92, min(1, fz)), fz
    win_c = [hexc(c) for c in T["win"]]
    # ---- 正面
    for yy in range(max(0, top), base + 1):
        ly = yy - top
        for xx in range(x0, x0 + w):
            if not (0 <= xx < cv.w): continue
            lx = xx - x0
            if cut and ly < cut[lx]: continue
            c = wall * tone * (0.85 + 0.3 * tex[ly, lx])
            if grime[ly, lx] > 0.72: c = c * 0.78                          # 一块块的潮斑
            if (lx * 7 + 3) % 11 == 0 and grime[ly // 3, lx] > 0.55: c = c * 0.85   # 竖着往下的脏印子
            if ly % floor == 0: c = c * 1.25 + 0.01                         # 楼层线（楼板外沿）
            if lx == 0: c = c * 1.15                                        # 迎光的棱
            # 窗：每层一排，最下面两层是店面
            wy = ly % floor; col = (lx - 2) % 4
            if ly > 2 and wy in (2, 3) and col in (0, 1) and lx >= 2 and lx < w - 2:
                key = (xx // 4) * 131 + (yy // floor) * 17
                r = random.Random(key * 13 + x0)
                if r.random() < lit:
                    wc = win_c[r.randrange(len(win_c))] * r.uniform(0.55, 1.0)
                    if r.random() < 0.3 and wy == 3: wc = wc * 0.6                # 窗帘拉了一半
                    c = wc
                    if near and r.random() < 0.5: cv.glow[yy, xx] += wc * 0.35
                else:
                    c = wall * 0.45 + fogc * 0.05 * r.random()                      # 黑窗，偶尔反一点天光
            if broken and ly > 2 and grime[ly, lx] > 0.8: c = np.zeros(3) + 0.02  # 烂掉的洞
            c, fz = fogmix(c, yy)
            cv.rgb[yy, xx] = c
    # ---- 右侧面（往上斜：每往右 2 像素高 1 像素）
    for i in range(sd):
        xx = x0 + w + i
        if not (0 <= xx < cv.w): continue
        rise = i // 2
        for yy in range(max(0, top - rise), base - rise + 1 + (rise if i < 0 else 0)):
            ly = yy - (top - rise)
            if cut and ly < cut[min(len(cut) - 1, w + i)]: continue
            c = wall2 * tone * (0.8 + 0.3 * tex[min(h + sd, ly), w + i])
            if ly % floor == 0: c = c * 1.2
            if near and ly > 2 and ly % floor in (2, 3) and (i % 4) == 1 and i < sd - 1:
                r = random.Random((xx // 4) * 977 + (yy // floor) * 31)
                c = win_c[r.randrange(len(win_c))] * 0.45 if r.random() < lit * 0.6 else wall2 * 0.5
            c, fz = fogmix(c, yy)
            cv.rgb[yy, xx] = c
        # 侧面底下被下一栋楼挡住的部分留着；顶上的斜边
    # ---- 防火梯（侧面上的之字形，近排才有）
    if near and sd > 6 and not broken and rng.random() < 0.5:
        for k in range(top + 6, base - 4, floor * 2):
            for i in range(sd - 1):
                xx = x0 + w + i; yy = k - i // 2
                c, _ = fogmix(wall2 * 2.2, yy)
                cv.px(xx, yy, c)
                if i % 3 == 0: cv.px(xx, yy - 1, c)
    # ---- 空调外机、阳台、竖招牌
    if near and not broken:
        for k in range(rng.randint(2, 6)):
            ax = x0 + rng.randrange(2, max(3, w - 3)); ay = top + rng.randrange(4, max(5, h - 6))
            c, _ = fogmix(wall * 2.4, ay)
            cv.rect(ax, ay, ax + 3, ay + 2, c)
            cv.px(ax + 1, ay + 2, wall * 0.5)
        if rng.random() < 0.45 and h > 40:                                  # 竖招牌：一块深底板 + 断断续续的霓虹字
            sx = x0 + (1 if rng.random() < 0.5 else w - 5); sy = top + rng.randrange(6, max(7, h // 3)); sl = rng.randint(12, 26)
            sc = hexc(rng.choice(T["sign"]))
            cv.rect(sx, sy, sx + 4, sy + sl, wall * 0.4)
            for j in range(1, sl - 1):
                if (j % 4) != 3 and rng.random() < 0.75 and rng.random() > 0.15:
                    xx = sx + 1 + rng.randrange(2)
                    cv.px(xx, sy + j, sc * rng.uniform(0.6, 1.0)); cv.glow[min(cv.h - 1, sy + j), min(cv.w - 1, xx)] += sc * 0.5
        if rng.random() < 0.35:                                             # 阳台：一层伸出来的横条 + 栏杆点
            by = top + floor * rng.randint(2, max(3, h // floor - 2))
            for xx in range(x0 - 1, x0 + w + 1):
                c, _ = fogmix(wall * 1.8, by); cv.px(xx, by, c)
                if xx % 2 == 0: cv.px(xx, by - 1, c * 0.8)
    # ---- 楼顶
    rt = top - (sd // 2)
    roof = lambda c, yy: fogmix(c, yy)[0]
    if not broken:
        for xx in range(x0, x0 + w + sd):                                   # 女儿墙：一道亮一点的压顶
            yy = top - max(0, (xx - x0 - w) // 2) if xx >= x0 + w else top
            cv.px(xx, yy, roof(wall * 1.7, yy))
        r = rng.random()
        if r < 0.3 and w > 14:                                              # 水箱：圆筒 + 锥顶 + 两条腿
            tx = x0 + rng.randrange(2, w - 10); tw = rng.randint(6, 9); th = rng.randint(6, 9)
            for yy in range(top - 3 - th, top - 3):
                for xx in range(tx, tx + tw):
                    shade = 1.4 - 0.7 * (xx - tx) / tw
                    if (yy - (top - 3 - th)) in (2, th - 2): shade *= 0.7       # 箍
                    cv.px(xx, yy, roof(wall * 1.6 * shade, yy))
            for k in range(tw // 2 + 1): cv.px(tx + k + 0, top - 3 - th - 1 - (k if k < tw // 4 else tw // 2 - k), roof(wall * 1.3, top - th))
            for yy in range(top - 3, top): cv.px(tx + 1, yy, roof(wall, yy)); cv.px(tx + tw - 2, yy, roof(wall, yy))
        elif r < 0.5:                                                       # 天线：细杆 + 横杆，顶上一盏红灯
            tx = x0 + rng.randrange(2, max(3, w - 2)); L = rng.randint(10, 34)
            for yy in range(top - L, top): cv.px(tx, yy, roof(wall * 1.4, yy))
            for k in range(rng.randint(1, 3)):
                yy = top - L + 3 + k * 5
                for xx in range(tx - 3 + k, tx + 4 - k): cv.px(xx, yy, roof(wall * 1.3, yy))
            if near: cv.lights.append(dict(x=tx, y=top - L - 1, color="#ff3b2a", size=1, mode="blink", period=round(rng.uniform(1.2, 2.4), 2), phase=round(rng.random() * 2, 2)))
            else: cv.lamp(tx, top - L - 1, hexc("#ff3b2a") * 0.5, 0.6)
        elif r < 0.65 and w > 16:                                           # 楼顶小屋 / 电梯机房
            tx = x0 + rng.randrange(1, w - 9); tw = rng.randint(8, min(16, w - 2)); th = rng.randint(5, 9)
            for yy in range(top - th, top):
                for xx in range(tx, tx + tw): cv.px(xx, yy, roof(wall * (1.3 if xx < tx + tw - 2 else 0.9), yy))
            if rng.random() < 0.5: cv.lamp(tx + 2, top - th + 2, hexc(rng.choice(T["win"])) * 0.7, 0.4)
        elif r < 0.8 and w > 18 and near:                                   # 广告牌架子：钢架 + 一块半坏的屏
            tx = x0 + rng.randrange(0, max(1, w - 18)); tw = rng.randint(14, 22); th = rng.randint(8, 12); ty = top - 6 - th
            sc = hexc(rng.choice(T["sign"]))
            for yy in range(ty, ty + th):
                for xx in range(tx, tx + tw):
                    edge = yy in (ty, ty + th - 1) or xx in (tx, tx + tw - 1)
                    if edge: cv.px(xx, yy, roof(wall * 1.5, yy))
                    elif (xx - tx) < tw * rng.uniform(0.4, 1.0) and (yy * 3 + xx) % 7 != 0:
                        c = sc * (0.25 + 0.2 * ((yy - ty) % 3 == 0)); cv.px(xx, yy, roof(c, yy) * 0.6 + c * 0.4)
                        cv.glow[min(cv.h - 1, yy), min(cv.w - 1, max(0, xx))] += sc * 0.06
            for k in (tx + 2, tx + tw - 3):
                for yy in range(ty + th, top): cv.px(k, yy, roof(wall * 1.2, yy))
        elif r < 0.9:                                                       # 卫星锅
            tx = x0 + rng.randrange(2, max(3, w - 6))
            for k in range(5):
                cv.px(tx + k, top - 4 + abs(k - 2) // 2, roof(wall * 1.8, top - 4))
            cv.px(tx + 2, top - 2, roof(wall * 1.2, top - 2)); cv.px(tx + 2, top - 1, roof(wall * 1.2, top - 1))
    return sd

# ---------------------------------------------------------------- 等距建模的楼（和游戏同一个视角，看得到屋顶）
def model_building(T, rng, k, hmax, style, litk):
    """
    一栋楼的模型（单位：格）：主楼 + 有时一圈裙楼、上面退一截的塔楼；立面按真实尺寸铺窗、楼层线、空调、竖招牌，最底层是店面卷帘门；
    屋顶有水箱、空调外机、楼顶小屋、天线（拉线）、广告屏架子、卫星锅。style：city / ruin（顶上塌了、窗是黑洞）/ industrial（厂房、烟囱、储罐）。
    """
    m = I3.Mesh(k)
    walls = [T["wall"], T["wall2"], "#1e2426", "#262222", "#20201c", "#1a2220"]
    wall = rng.choice(walls)
    win = T["win"]; lit = T["lit"] * litk * rng.uniform(0.4, 1.7)
    w = rng.uniform(1.4, 3.6); d = rng.uniform(1.0, 2.6)
    h = rng.uniform(0.25, 1.0) ** 1.3 * hmax + 1.2
    sign = (rng.uniform(0.2, w - 0.2), rng.uniform(0.4, 1.2), rng.uniform(1.6, 3.2), rng.choice(T["sign"])) if rng.random() < 0.35 else None
    fac = I3.facade(wall, win, lit, floor=0.33, bay=0.27, seed=rng.randrange(9999), shop_floor=rng.random() < 0.6, ac=0.18, sign=sign)
    roof = I3.solid("#1c1f1e", 0.15, rng.randrange(999))
    x0, y0 = -w, -d
    if style == "industrial":
        h = rng.uniform(1.4, 3.0)
        m.box(x0, y0, 0, 0, 0, h, I3.stripes(wall, "#2a2a26", 0.08, 0, rng.randrange(99)), top=I3.solid("#2c2a26", 0.2))
        m.box(x0, y0 + d * 0.5, h, 0, 0, h + 0.15, I3.solid("#3a3632", 0.2), top=I3.solid("#3a3632"))     # 天窗
        for i in range(rng.randint(1, 3)):                                                     # 烟囱
            cx, cy = x0 + rng.uniform(0.3, w - 0.3), y0 + rng.uniform(0.2, d * 0.5); ch = rng.uniform(2, 5)
            m.cyl(cx, cy, h, h + ch, rng.uniform(0.12, 0.22), I3.solid("#3a3430", 0.15, rust="#6a3a22"), n=10, cap=I3.solid("#141414"))
            m.cyl(cx, cy, h + ch - 0.3, h + ch - 0.2, 0.24, I3.solid("#4a4440"), n=10)
        if rng.random() < 0.6:                                                                 # 储罐
            m.cyl(0.6, y0 + d * 0.5, 0, 1.6, 0.55, I3.solid("#4a4a40", 0.15, rust="#6a3a22"), n=16, cap=I3.solid("#55554a"))
        return m, h
    if rng.random() < 0.35 and h > 4:                                                          # 裙楼
        m.box(x0 - 0.3, y0 - 0.2, 0, 0.25, 0.25, 1.1, I3.facade(wall, win, lit * 1.3, 0.33, 0.27, rng.randrange(999), True, 0.1), top=roof)
    top = h
    if style == "ruin":
        # 塌了的楼：几段高低不一的残墙，窗全是黑洞
        fac = I3.facade(wall, win, 0.0, 0.33, 0.27, rng.randrange(999), False, 0.0)
        n = rng.randint(2, 4)
        for i in range(n):
            a, b = x0 + w * i / n, x0 + w * (i + 1) / n
            hh = h * rng.uniform(0.35, 1.0)
            m.box(a, y0, 0, b, 0, hh, fac, top=I3.solid("#2a2a26", 0.3))
            for j in range(3):                                                                 # 钢筋
                px = rng.uniform(a, b)
                m.wire([(px, -0.05, hh), (px + rng.uniform(-0.2, 0.2), -0.05, hh + rng.uniform(0.2, 0.6))], I3.solid("#6a3a22"), 0.02)
        return m, h
    m.box(x0, y0, 0, 0, 0, h, fac, top=roof)
    if rng.random() < 0.4 and w > 2:                                                           # 退一截的塔楼
        w2, d2 = w * rng.uniform(0.45, 0.7), d * rng.uniform(0.5, 0.8); h2 = rng.uniform(1.5, 5)
        ox, oy = x0 + rng.uniform(0, w - w2), y0 + rng.uniform(0, d - d2)
        m.box(ox, oy, h, ox + w2, oy + d2, h + h2, I3.facade(wall, win, lit, 0.33, 0.27, rng.randrange(999), False, 0.15), top=roof)
        top = h + h2
    # 屋顶的小东西
    for i in range(rng.randint(1, 4)):
        r = rng.random(); px, py = x0 + rng.uniform(0.25, w - 0.5), y0 + rng.uniform(0.2, d - 0.4)
        if r < 0.3:                                                                            # 水箱
            m.cyl(px, py, h + 0.3, h + 0.9, 0.22, I3.solid("#3a3026", 0.2, rust="#2a1a10"), n=12, cap=I3.solid("#2a221c"))
            for (dx, dy) in ((-0.15, -0.15), (0.15, 0.15)): m.box(px + dx - 0.02, py + dy - 0.02, h, px + dx + 0.02, py + dy + 0.02, h + 0.3, I3.solid("#1a1a1a"))
        elif r < 0.55:                                                                         # 空调外机
            m.box(px, py, h, px + 0.3, py + 0.25, h + 0.2, I3.solid("#4a4c48", 0.15), top=I3.solid("#3a3c38"))
        elif r < 0.7:                                                                          # 楼顶小屋
            m.box(px - 0.1, py - 0.1, h, px + 0.5, py + 0.4, h + 0.5, I3.solid(wall, 0.2, rust="#3a2a1a"), top=I3.solid("#2a2e2c"))
        elif r < 0.85:                                                                         # 天线 + 拉线
            L = rng.uniform(1.0, 2.6)
            m.box(px - 0.02, py - 0.02, top if top > h and px > x0 + w * 0.3 else h, px + 0.02, py + 0.02, h + L, I3.solid("#3a3a38"))
            m.wire([(px, py, h + L * 0.9), (px - 0.4, py + 0.3, h)], I3.solid("#202020"), 0.008)
            m.sphere((px, py, h + L + 0.03), 0.04, I3.glowing("#ff3b2a"), 4)
        else:                                                                                  # 广告屏架子
            bw = rng.uniform(0.8, min(1.8, w))
            for dx in (0.05, bw - 0.05): m.box(px + dx - 0.03, py, h, px + dx + 0.03, py + 0.04, h + 0.5, I3.solid("#2a2a28"))
            m.quad((px, py + 0.05, h + 0.5), (bw, 0, 0), (0, 0, 0.55), I3.screen(rng.choice(T["sign"]), rng.randrange(99), static=rng.random() < 0.25), uscale=bw, vscale=0.55)
    return m, top

def paste_model(cv, m, x, base, fogk, fogc, glowk=0.12):
    """把模型渲染出来贴进远景：前角对准 (x, base)；越靠近水平线雾越浓（楼脚被低雾吃掉）；亮的窗和招牌记进发光层。"""
    rgba, gl, (pvx, pvy) = m.render(pad=1)
    h, w = rgba.shape[:2]
    ox, oy = int(round(x - pvx)), int(round(base - pvy))
    y0, y1 = max(0, oy), min(cv.h, oy + h); x0, x1 = max(0, ox), min(cv.w, ox + w)
    if y1 <= y0 or x1 <= x0: return
    sub = rgba[y0 - oy:y1 - oy, x0 - ox:x1 - ox]; g = gl[y0 - oy:y1 - oy, x0 - ox:x1 - ox]
    a = sub[..., 3:4]
    ys = np.arange(y0, y1, dtype=np.float32)[:, None, None]
    hf = np.clip((HZ - ys) / 180.0, 0, 1)
    fz = np.clip(fogk * np.clip(1 - hf * 1.1, 0, 1) ** 1.5 + fogk * 0.25, 0, 1)
    bg = cv.bg[y0:y1, x0:x1]
    col = sub[..., :3] * (1 - fz) + bg * 0.92 * fz
    col = np.where(g[..., None] > 0, sub[..., :3] * (1 - fz * 0.6) + bg * fz * 0.6, col)     # 亮的东西不太被雾吃
    cv.rgb[y0:y1, x0:x1] = cv.rgb[y0:y1, x0:x1] * (1 - a) + col * a
    cv.glow[y0:y1, x0:x1] += (g[..., None] > 0) * sub[..., :3] * glowk * (1 - fz * 0.7)

def model_row(cv, T, rng, k, hmax, fogk, base, style_fn=None, litk=1.0, gap=(-6, 6)):
    """一排模型楼：从左往右排（后面的先画），返回每栋的 (x, 宽, 顶)。"""
    tops = []; fogc = hexc(T["fog"])
    x = -rng.randint(20, 80)
    while x < cv.w + 40:
        st = style_fn(rng) if style_fn else "city"
        m, top = model_building(T, rng, k, hmax, st, litk)
        rgba, _, (pvx, pvy) = m.render(pad=1)
        w = rgba.shape[1]
        paste_model(cv, m, x + pvx, base, fogk, fogc)
        tops.append((x, w, base - int(top * k)))
        x += int(w * rng.uniform(0.55, 0.95)) + rng.randint(*gap)
    return tops

def city_row(cv, T, rng, hmin, hmax, wmin, wmax, fogk, near, style_fn=None, start=None, litk=1.0):
    x = -rng.randint(0, 60) if start is None else start
    tops = []
    while x < cv.w:
        w = rng.randint(wmin, wmax); h = int(hmin + (rng.random() ** 1.5) * (hmax - hmin))
        style = style_fn(rng) if style_fn else "city"
        sd = building(cv, T, rng, x, HZ, w, h, fogk, near, style, litk)
        tops.append((x, w + sd, HZ - h))
        x += w + rng.randint(-sd, 4)
    return tops

def distant_pillar(cv, T, rng, cx, w, fogk):
    """远处的巨柱：从水里直插进云里（顶部抖动渐隐），圆柱明暗、环缝、两圈检修平台，平台两头的红灯会闪。"""
    fogc = hexc(T["fog"]); lit, sh = hexc("#6a6e67"), hexc("#121512")
    tex = noise2(w + 2, HZ + 2, 5, rng.randrange(1000), 2)
    top = 0
    for yy in range(0, HZ + 1):
        vis = min(1, yy / (HZ * 0.45))
        for xx in range(cx - w // 2, cx + w // 2 + 1):
            if not (0 <= xx < cv.w): continue
            if vis < BAYER[yy % 4][xx % 4]: continue
            dx = (xx - cx + 0.5) / (w / 2)
            if abs(dx) > 1: continue
            n = math.sqrt(max(0, 1 - dx * dx))
            lum = 0.05 + 0.95 * max(0, -0.6 * dx + 0.8 * n) ** 1.9
            c = lerp(sh, lit, quant(np.array([[lum * (0.8 + 0.35 * tex[yy, xx - (cx - w // 2)])]]), 6, xx, yy)[0, 0])
            if yy % 40 == 0: c = c * 0.7
            if (xx * 13 + 7) % 23 == 0 or tex[yy // 4, xx - (cx - w // 2)] > 0.75: c = c * 0.8   # 水痕、脏斑
            c = lerp(c, cv.bg[yy, xx], min(1, fogk * (0.75 + 0.45 * (1 - yy / HZ))))
            cv.rgb[yy, xx] = c
    for f in (0.55, 0.78):                                                   # 检修平台
        py = int(HZ * f)
        for xx in range(cx - w // 2 - 4, cx + w // 2 + 5):
            for d in range(2):
                if 0 <= xx < cv.w: cv.rgb[py + d, xx] = lerp(hexc("#1a1c1a"), cv.bg[py + d, xx], fogk * 0.8)
        for x in (cx - w // 2 - 4, cx + w // 2 + 4):
            cv.lights.append(dict(x=x, y=py - 2, color="#ff3b2a", size=1, mode="blink", period=round(rng.uniform(1.4, 2.4), 2), phase=round(rng.random() * 2, 2)))

def cables(cv, T, tops, rng, n=14):
    """楼和楼之间耷拉的电线（只在近排）。"""
    wall = hexc(T["wall"])
    for _ in range(n):
        i = rng.randrange(len(tops) - 1)
        (xa, wa, ta), (xb, wb, tb) = tops[i], tops[i + 1]
        x0, y0 = xa + wa - 2, ta + rng.randint(2, 12); x1, y1 = xb + 2, tb + rng.randint(2, 12)
        sag = rng.randint(3, 10)
        for xx in range(min(x0, x1), max(x0, x1) + 1):
            t = (xx - x0) / max(1, (x1 - x0))
            yy = y0 + (y1 - y0) * t + sag * 4 * t * (1 - t)
            cv.px(xx, yy, wall * 0.6)
            if rng.random() < 0.04: cv.lamp(xx, yy + 1, hexc(rng.choice(T["win"])) * 0.8, 0.5)   # 偶尔挂一盏小灯

def mega_tower(cv, T, rng, cx, w, h, fogk):
    """远处的巨型塔楼：比雾暗的剪影，收分，几道发光的横带和零星的窗，顶伸进云里（抖动渐隐），顶上一盏航标灯。"""
    fogc = hexc(T["fog"]); wall = hexc(T["wall"])
    top = HZ - h
    tex = noise2(w, h, 8, rng.randrange(1000), 2)
    win_c = [hexc(c) for c in T["win"]]
    for yy in range(max(0, top), HZ):
        ly = yy - top
        vis = min(1, ly / (h * 0.3))
        inset = int((1 - ly / h) ** 2 * w * 0.22)
        for xx in range(cx - w // 2, cx + w // 2):
            if not (0 <= xx < cv.w): continue
            lx = xx - (cx - w // 2)
            if lx < inset or lx >= w - inset: continue
            if vis < BAYER[yy % 4][xx % 4]: continue
            c = wall * (0.85 + 0.3 * tex[ly, lx]) * (1.2 if lx < w * 0.45 else 0.8)
            if ly % 30 in (0,): c = c * 1.35
            if ly % 6 == 3 and lx % 3 == 1 and random.Random(xx * 31 + yy).random() < 0.05: c = win_c[0] * 0.5
            cv.rgb[yy, xx] = lerp(c, cv.bg[yy, xx], fogk * (0.55 + 0.45 * (1 - ly / h)))
    for k in range(3):                                                     # 发光的横带
        yy = top + int(h * (0.42 + 0.16 * k))
        sc = hexc(rng.choice(T["sign"])) * 0.3
        for xx in range(cx - w // 2 + int(w * 0.2), cx + w // 2 - int(w * 0.2)):
            if 0 <= xx < cv.w and xx % 3: cv.rgb[yy, xx] = lerp(cv.rgb[yy, xx], sc + fogc * 0.15, 0.55); cv.glow[yy, xx] += sc * 0.12
    cv.lights.append(dict(x=cx, y=top + int(h * 0.32), color="#ff3b2a", size=1, mode="blink", period=2.6, phase=round(rng.random() * 2, 2)))

# ---------------------------------------------------------------- 水上的东西（各自带倒影）
class Sprite:
    def __init__(s, w, h): s.rgb = np.zeros((h, w, 3), np.float32); s.a = np.zeros((h, w), np.float32); s.w, s.h = w, h
    def px(s, x, y, c, a=1.0):
        x, y = int(x), int(y)
        if 0 <= x < s.w and 0 <= y < s.h: s.rgb[y, x] = c; s.a[y, x] = max(s.a[y, x], a)
    def rect(s, x0, y0, x1, y1, c):
        for y in range(int(y0), int(y1)):
            for x in range(int(x0), int(x1)): s.px(x, y, c)

def place(cv, spr, x, base, fogc, fogk, reflect=True, lights=()):
    """把一个水上的东西贴上去：底边对齐 base 行，按 fogk 压进雾里，下面画晃动的倒影。"""
    h, w = spr.h, spr.w
    y0 = base - h
    for yy in range(h):
        for xx in range(w):
            a = spr.a[yy, xx]
            if a <= 0: continue
            X, Y = x + xx, y0 + yy
            if 0 <= X < cv.w and 0 <= Y < cv.h:
                c = lerp(spr.rgb[yy, xx], fogc * 0.85, fogk)
                cv.rgb[Y, X] = cv.rgb[Y, X] * (1 - a) + c * a
    if reflect:
        for k in range(min(h, cv.h - base)):
            sy = h - 1 - k
            off = int(round(math.sin(k * 0.9 + x * 0.1) * (0.6 + k * 0.05)))
            fade = 0.42 * (1 - k / h) ** 1.2
            if k % 3 == 2 and (k * 7 + x) % 5 < 3: continue
            for xx in range(w):
                a = spr.a[sy, xx]
                if a <= 0: continue
                X, Y = x + xx + off, base + k
                if 0 <= X < cv.w and Y < cv.h:
                    c = lerp(spr.rgb[sy, xx], fogc * 0.85, fogk) * 0.6
                    cv.rgb[Y, X] = lerp(cv.rgb[Y, X], c, fade * a)
    for (lx, ly, col, k) in lights:
        cv.lamp(x + lx, y0 + ly, hexc(col), k)

def sunken_roof(T, rng):
    """
    被淹的旧楼露出水面的顶几层：正面 + 斜的侧面，楼层线、破窗（偶尔一扇还亮着）、空调外机、
    楼顶的栏杆和旧招牌架子，水线一圈青苔和泥。
    """
    w = rng.randint(36, 84); h = rng.randint(16, 42); sd = max(8, w // 3)
    sp = Sprite(w + sd + 4, h + sd // 2 + 18)
    wall = hexc(T["wall"]) * 1.05; wall2 = hexc(T["wall2"])
    base = sp.h - 1; top = base - h
    tex = noise2(sp.w, sp.h, 5, rng.randrange(1000), 2); grime = noise2(sp.w, sp.h, 2.5, rng.randrange(1000))
    win_c = [hexc(c) for c in T["win"]]
    for y in range(top, base + 1):
        ly = y - top
        for x in range(w):
            c = wall * (0.8 + 0.4 * tex[y, x])
            if grime[y, x] > 0.7: c = c * 0.75
            if ly % 7 == 0: c = c * 1.35 + 0.01
            if x == 0: c = c * 1.2
            if ly % 7 in (2, 3, 4) and x % 5 in (1, 2) and 1 < x < w - 2:
                r = random.Random(x // 5 * 77 + ly // 7 * 13 + w)
                c = win_c[r.randrange(len(win_c))] * 0.7 if r.random() < 0.04 else wall * 0.3
                if r.random() < 0.15: c = wall * 0.15                       # 没了玻璃的黑洞
            if y > base - 4: c = lerp(c, hexc("#26301f"), 0.6)               # 水线：青苔和泥
            sp.px(x, y, c)
        for i in range(sd):
            yy = y - i // 2
            c = wall2 * (0.8 + 0.3 * tex[y, min(sp.w - 1, w + i)])
            if ly % 7 == 0: c = c * 1.25
            if ly % 7 in (2, 3, 4) and i % 5 == 2: c = wall2 * 0.4
            if y > base - 4: c = lerp(c, hexc("#1d2618"), 0.6)
            sp.px(w + i, yy, c)
    for x in range(w + sd):                                                  # 压顶
        yy = top - (max(0, x - w) // 2 if x >= w else 0)
        sp.px(x, yy, wall * 1.8)
        if x % 3 == 0: sp.px(x, yy - 1, wall * 1.3); sp.px(x, yy - 2, wall * 1.3)   # 栏杆
    for x in range(w + sd): sp.px(x, top - 3 - (max(0, x - w) // 2 if x >= w else 0), wall * 1.2)
    for k in range(rng.randint(1, 4)):                                       # 空调外机
        ax = rng.randint(2, max(3, w - 5)); ay = top + rng.randint(4, max(5, h - 6))
        for yy in range(ay, ay + 3):
            for xx in range(ax, ax + 4): sp.px(xx, yy, wall * (1.9 if yy == ay else 1.4))
    if rng.random() < 0.55:                                                  # 楼顶的旧招牌架子
        tx = rng.randint(2, max(3, w - 22)); tw = rng.randint(14, 22)
        for y in range(top - 14, top - 3):
            sp.px(tx, y, wall * 1.5); sp.px(tx + tw, y, wall * 1.5)
        for x in range(tx, tx + tw + 1):
            sp.px(x, top - 14, wall * 1.6); sp.px(x, top - 9, wall * 1.2)
            if (x - tx) % 4 == 0:
                for y in range(top - 14, top - 9): sp.px(x, y, wall * 1.1)
    return sp

def sunken_model(T, rng, k):
    """被淹的旧楼（模型）：只露出顶上几层，水线以下截掉；返回 Sprite（底边就是水线）。"""
    m, top = model_building(T, rng, k, 6, "city", 0.08)
    rgba, gl, (pvx, pvy) = m.render(pad=1)
    sub = int(rng.uniform(0.8, 2.2) * k)                                       # 淹掉的高度（像素）
    cut = int(round(pvy)) - sub
    cut = max(8, cut)
    sp = Sprite(rgba.shape[1], cut)
    sp.rgb = rgba[:cut, :, :3].copy(); sp.a = rgba[:cut, :, 3].copy()
    sp.rgb[-3:] = sp.rgb[-3:] * 0.5 + hexc("#26301f") * 0.5                     # 水线一圈青苔和泥
    return sp

def model_sprite(m, cut_below=0):
    """模型渲染成 Sprite，底边 = 原点（前角）往下 cut_below 像素的那一行（水下的部分截掉）。"""
    rgba, gl, (pvx, pvy) = m.render(pad=1)
    cut = max(4, int(round(pvy)) - cut_below + 1)
    sp = Sprite(rgba.shape[1], cut)
    sp.rgb = rgba[:cut, :, :3].copy(); sp.a = rgba[:cut, :, 3].copy()
    sp.glow = gl[:cut]
    return sp

def place_glow(cv, sp, x, base, k=0.15):
    """模型里发光的像素（窗、灯笼、灯）记进发光层。"""
    g = getattr(sp, "glow", None)
    if g is None: return
    y0 = base - sp.h
    for (yy, xx) in np.argwhere(g > 0):
        X, Y = x + xx, y0 + yy
        if 0 <= X < cv.w and 0 <= Y < cv.h: cv.glow[Y, X] += sp.rgb[yy, xx] * k

def lamp_post(T, rng):
    sp = Sprite(9, 34); c = hexc(T["wall"]) * 1.6
    for y in range(6, 34): sp.px(4, y, c)
    for x in range(4, 9): sp.px(x, 6, c)
    sp.px(8, 7, c * 1.3)
    return sp, (8, 8)

def boat(T, rng, w=None):
    """系着的小船：船身、船舱、一盏小灯。"""
    w = w or rng.randint(18, 30); sp = Sprite(w, 12)
    hull = hexc("#2a2420") * rng.uniform(0.8, 1.2)
    for y in range(7, 12):
        inset = (y - 7) // 2
        for x in range(inset, w - inset - (y - 7)): sp.px(x, y, hull * (1.3 if y == 7 else 1))
    cab = rng.randint(6, 10); cx = rng.randint(3, w - cab - 3)
    for y in range(2, 7):
        for x in range(cx, cx + cab): sp.px(x, y, hexc(T["wall"]) * 1.6)
    sp.px(cx + 2, 4, hexc("#ffb347") * 0.8)
    return sp, (cx + 2, 4)

# ---------------------------------------------------------------- 各主题的中景
def mid_combat(cv, T, rng, fogc):
    for k in range(9):                                                       # 被淹的旧城：露出水面的楼顶、路灯、路牌
        d = rng.random()
        sp = sunken_model(T, rng, int(9 + d * 6))
        place(cv, sp, rng.randrange(-20, cv.w - 20), HZ + 6 + int(d * 80), fogc, 0.18 - 0.14 * d)
    for k in range(8):
        sp, (lx, ly) = lamp_post(T, rng)
        base = HZ + rng.randint(10, 120)
        lit = rng.random() < 0.4
        place(cv, sp, rng.randrange(0, cv.w), base, fogc, 0.3, lights=[(lx, ly, "#ffb347", 0.5)] if lit else [])
    for k in range(4):
        sp, (lx, ly) = boat(T, rng)
        place(cv, sp, rng.randrange(0, cv.w), HZ + rng.randint(40, 200), fogc, 0.15, lights=[(lx, ly, "#ffb347", 0.4)])

def mid_shop(cv, T, rng, fogc):
    """黑市：一片拴在一起的船屋和高脚棚子，串灯、红灯笼、一块洋红的 ₡ 霓虹。"""
    wall = hexc(T["wall"])
    cx = cv.w // 2
    for side in (-1, 1):
        x = cx + side * rng.randint(170, 260)
        for k in range(rng.randint(5, 7)):
            # 船屋（模型）：浮筒驳船上搭铁皮棚屋，斜屋顶，窗里有光，门口挂红灯笼
            kk = rng.randint(10, 14); m = I3.Mesh(kk)
            w, d = rng.uniform(1.6, 2.8), rng.uniform(1.0, 1.6); h = rng.uniform(0.8, 1.5)
            m.box(-w - 0.15, -d - 0.15, -0.3, 0.15, 0.15, 0.12, I3.solid("#2a221c", 0.2, rng.randrange(99), rust="#4a2a18"), top=I3.solid("#30281f", 0.2))
            m.box(-w, -d, 0.12, 0, 0, 0.12 + h, I3.facade(rng.choice(["#3a3430", "#2e3430", "#3a2e2a"]), T["win"], 0.55, 0.45, 0.35, rng.randrange(99), False, 0.0),
                  top=I3.solid("#3a2f28", 0.2))
            m.quad((-w - 0.1, -d - 0.1, 0.12 + h + 0.05), (w + 0.2, 0, 0), (0, d + 0.25, -0.25), I3.stripes("#4a3a2c", "#3a2e24", 0.12, 0, rng.randrange(99)), uscale=w, vscale=d)
            for j in range(rng.randint(1, 3)):
                m.cyl(-rng.uniform(0.2, w - 0.2), 0.08, 0.12 + h - 0.35, 0.12 + h - 0.18, 0.08, I3.glowing("#ff5a2e"), n=8, cap=I3.glowing("#ff7a4e"))
            if rng.random() < 0.5:
                for i in range(4): m.sphere((-w + 0.2 + i * w / 4, 0.12, 0.12 + h - 0.05), 0.04, I3.glowing("#ffcf7a"), 4)
            sp = model_sprite(m, int(0.3 * kk))
            base = HZ + rng.randint(14, 40)
            place(cv, sp, x, base, fogc, 0.18); place_glow(cv, sp, x, base, 0.25)
            x += side * (sp.w + rng.randint(-14, 2))
    # 串灯：棚子之间一串一串的暖色小灯
    for k in range(10):
        x0 = cx + rng.choice((-1, 1)) * rng.randint(120, 380); x1 = x0 + rng.randint(40, 110) * rng.choice((-1, 1))
        y0 = HZ + rng.randint(-10, 20); y1 = y0 + rng.randint(-6, 6); sag = rng.randint(4, 12)
        for xx in range(min(x0, x1), max(x0, x1)):
            t = (xx - x0) / (x1 - x0); yy = y0 + (y1 - y0) * t + sag * 4 * t * (1 - t)
            cv.px(xx, yy, wall * 0.5)
            if xx % 5 == 0:
                c = hexc(rng.choice(["#ffb347", "#ffd9a0", "#ff8a3a"]))
                cv.lamp(xx, yy + 1, c * 0.9, 0.6)
                if xx % 35 == 0: cv.lights.append(dict(x=xx, y=int(yy + 1), color="#ffb347", size=0, mode="flicker", period=0.6, phase=round(rng.random(), 2)))
    # 高杆上的洋红 ₡ 招牌（老鬼的黑市）
    px_ = cx + rng.choice((-1, 1)) * rng.randint(260, 330); top = HZ - 120
    for yy in range(top, HZ + 20): cv.px(px_, yy, wall * 1.4); cv.px(px_ + 1, yy, wall * 0.8)
    glyph = ["..#..", ".###.", "#.#..", "#.#..", "#.#..", ".###.", "..#.."]       # ₡ 的简化
    sc = hexc("#e0409a")
    for r, row in enumerate(glyph):
        for c, ch in enumerate(row):
            if ch == "#":
                for dy in range(2):
                    for dx in range(2): cv.lamp(px_ - 4 + c * 2 + dx, top - 18 + r * 2 + dy, sc, 0.9)
    cv.lights.append(dict(x=px_ + 1, y=top - 11, color="#e0409a", size=0, mode="neon", period=3.0, phase=0.3, w=12, h=16))
    for k in range(6):
        sp, (lx, ly) = boat(T, rng)
        place(cv, sp, rng.randrange(0, cv.w), HZ + rng.randint(30, 160), fogc, 0.12, lights=[(lx, ly, "#ffb347", 0.6)])

def mid_event(cv, T, rng, fogc):
    """随机事件：塌了一半的摩天楼骨架、一辆一头栽进水里的飞车（黄绿信标在闪）、倒下的大广告牌。"""
    wall = hexc(T["wall"])
    # 骨架楼（模型）：只剩一层层楼板和柱子，有的楼板塌了一半，钢筋从断口伸出来
    k = 9; m = I3.Mesh(k); w, d = 5.0, 3.0; slab = I3.solid("#33332e", 0.25, 3); col_ = I3.solid("#2a2a26", 0.2, 4)
    for f in range(18):
        z = f * 0.9; broken = rng.random() < 0.35
        x0 = -w * (rng.uniform(0.3, 0.6) if broken else 1.0)
        m.box(x0, -d, z, 0, 0, z + 0.12, slab, top=I3.solid("#3e3e38", 0.3, 5))
        for (cx, cy) in ((-w, -d), (-w, 0), (0, -d), (0, 0), (-w / 2, 0), (-w / 2, -d)):
            if cx >= x0 - 0.01 and rng.random() < 0.9: m.box(cx - 0.08, cy - 0.08, z + 0.12, cx + 0.08, cy + 0.08, z + 0.9, col_)
        if broken:
            for j in range(4):
                p = (x0 + rng.uniform(-0.05, 0.05), -rng.uniform(0, d), z + 0.06)
                m.wire([p, (p[0] - rng.uniform(0.2, 0.6), p[1], p[2] - rng.uniform(0, 0.4))], I3.solid("#6a3a22"), 0.03)
    cx = cv.w // 2 + rng.choice((-1, 1)) * rng.randint(250, 360)
    sp = model_sprite(m, 0)
    place(cv, sp, cx - sp.w // 2, HZ + 12, fogc, 0.35)
    # 栽进水里的飞车
    sp = Sprite(40, 30)
    body = hexc("#2b2a28")
    for y in range(30):
        for x in range(40):
            # 斜着的车身：一个歪的圆角矩形
            u = (x - 20) * 0.8 + (y - 15) * 0.6; v = -(x - 20) * 0.6 + (y - 15) * 0.8
            if abs(u) < 16 and abs(v) < 5 - (abs(u) > 13) * 2:
                c = body * (1.4 if v < -2 else 1.0)
                if -1 < v < 2 and -6 < u < 6: c = hexc("#141614")                  # 车窗
                sp.px(x, y, c)
    place(cv, sp, cx - 170, HZ + 70, fogc, 0.15)
    cv.lights.append(dict(x=cx - 170 + 30, y=HZ + 70 - 24, color="#c8d84a", size=1, mode="blink", period=1.1, phase=0.0))
    # 倒下的大广告牌：一个歪着的框，半截泡在水里
    bx = cv.w // 2 - rng.choice((-1, 1)) * rng.randint(240, 330); by = HZ + 30
    for t in range(0, 90):
        for k in (0, 40):
            x = bx + t; y = by - k - int(t * 0.25)
            cv.px(x, y, lerp(wall * 1.5, fogc, 0.3))
        if t % 15 == 0:
            for k in range(41): cv.px(bx + t, by - k - int(t * 0.25), lerp(wall * 1.3, fogc, 0.3))
    mid_combat_light(cv, T, rng, fogc, 5)

def mid_combat_light(cv, T, rng, fogc, n):
    for k in range(n):
        d = rng.random()
        sp = sunken_model(T, rng, int(9 + d * 5))
        place(cv, sp, rng.randrange(-20, cv.w - 20), HZ + 6 + int(d * 60), fogc, 0.18 - 0.14 * d)

def mid_signal(cv, T, rng, fogc):
    """幽灵频道：一座钢格构的广播塔（洋红航标灯），楼顶一排排卫星锅；全息投影单独出一张图。"""
    wall = hexc(T["wall"])
    k = 10; m = I3.Mesh(k); H_ = 30.0; lat = I3.solid("#4a4646", 0.1, 3)
    for f in np.arange(0, H_, 1.2):                                              # 钢格构：四根立柱往上收，每层一圈横杆加交叉斜撑
        r0 = 1.6 * (1 - f / H_) + 0.25; r1 = 1.6 * (1 - (f + 1.2) / H_) + 0.25
        c0 = [(-r0, -r0), (r0, -r0), (r0, r0), (-r0, r0)]; c1 = [(-r1, -r1), (r1, -r1), (r1, r1), (-r1, r1)]
        for i in range(4):
            m.wire([(c0[i][0], c0[i][1], f), (c1[i][0], c1[i][1], f + 1.2)], lat, 0.05)
            j = (i + 1) % 4
            m.wire([(c1[i][0], c1[i][1], f + 1.2), (c1[j][0], c1[j][1], f + 1.2)], lat, 0.03)
            m.wire([(c0[i][0], c0[i][1], f), (c1[j][0], c1[j][1], f + 1.2)], lat, 0.02)
    for z in (H_ * 0.55, H_ * 0.8):                                              # 挂在塔上的卫星锅
        m.cyl(0.6, 0.6, z, z + 0.08, 0.7, I3.solid("#7a7672", 0.1), n=14, cap=I3.solid("#8a8682", 0.12), ry=0.45)
    m.cyl(0, 0, H_, H_ + 0.15, 0.9, I3.solid("#4a4646"), n=16, cap=None)       # 顶上的环形天线
    cx = cv.w // 2 + rng.choice((-1, 1)) * rng.randint(240, 330); base = HZ + 10
    sp = model_sprite(m, 0)
    place(cv, sp, cx - sp.w // 2, base, fogc, 0.3)
    for j, f in enumerate((0.35, 0.6, 0.85, 1.0)):
        cv.lights.append(dict(x=cx, y=base - int(H_ * k * f) - 2, color="#e0409a", size=2 if f == 1.0 else 1, mode="blink", period=1.6, phase=round(j * 0.4, 2)))
    mid_combat_light(cv, T, rng, fogc, 6)

def mid_boss(cv, T, rng, fogc):
    """4 号泵站：泵房、粗管道插进水里、烟囱冒蒸汽、龙门吊、闸门，橙色警示灯。"""
    wall = hexc(T["wall"])
    for side in (-1, 1):
        x = cv.w // 2 + side * rng.randint(200, 260)
        for k in range(3):
            # 泵房（模型）：波纹铁皮墙、高窗透光、墙脚黄黑警示条、烟囱、粗锈管插进水里
            kk = 11; m = I3.Mesh(kk)
            w, d, h = rng.uniform(3, 5), rng.uniform(2, 3), rng.uniform(2, 3.4)
            wallm = I3.stripes(T["wall"], "#2a2622", 0.1, 0, rng.randrange(99))
            def pumpwall(uv, P, n, fid, wallm=wallm, h=h):
                col, al, em = wallm(uv, P, n, fid)
                hi = (P[:, 2] > h - 0.6) & (P[:, 2] < h - 0.35) & ((uv[:, 0] * 3 % 1) < 0.6) & (n[2] < 0.5)
                col = np.where(hi[:, None], I3.hexc("#ffb347") * 0.55, col); em = np.where(hi, 1.0, em)
                st = (P[:, 2] < 0.35) & (P[:, 2] > 0.1) & (n[2] < 0.5) & (((uv[:, 0] + P[:, 2]) * 4 % 1) < 0.5)
                col = np.where(st[:, None], I3.hexc("#a07020") * I3.shade(n), col)
                return col, al, em
            m.box(-w, -d, -0.4, 0, 0, h, pumpwall, top=I3.solid("#2e2a26", 0.2))
            for i in range(rng.randint(1, 2)):
                px_, py_ = -rng.uniform(0.5, w - 0.5), -rng.uniform(0.4, d - 0.4)
                m.cyl(px_, py_, h, h + rng.uniform(2.5, 4.5), 0.25, I3.solid("#3a3430", 0.15, rust="#6a3a22"), n=10, cap=I3.solid("#121212"))
                cv.lights.append(dict(x=0, y=0, color="#ffffff", size=0, mode="steam", period=0.25, phase=0, _px=px_, _py=py_, _pz=h + 4.0))
            for j in range(rng.randint(1, 2)):                                   # 粗锈管：从墙上伸出来拐弯插进水里
                y_ = -rng.uniform(0.3, d - 0.3); z_ = rng.uniform(0.8, h - 0.5)
                m.hcyl((0, y_, z_), (0.9, y_, z_), 0.28, I3.solid("#6a3820", 0.2, rust="#3a2010"), 12)
                m.hcyl((0.9, y_, z_ + 0.28), (0.9, y_, -0.4), 0.28, I3.solid("#6a3820", 0.2, rust="#3a2010"), 12)
            m.cyl(-w * 0.3, -0.2, h, h + 0.2, 0.12, I3.glowing("#ff8a1e"), n=8, cap=I3.glowing("#ffb347"))
            sp = model_sprite(m, int(0.4 * kk))
            base = HZ + rng.randint(15, 35)
            place(cv, sp, x, base, fogc, 0.16); place_glow(cv, sp, x, base, 0.2)
            # 蒸汽出口：烟囱顶的像素位置
            for l in cv.lights:
                if l.get("mode") == "steam" and "_px" in l:
                    p = m.proj(np.array([l["_px"], l["_py"], l["_pz"]]))
                    o = m.proj(np.zeros(3))
                    rgba, _, (pvx, pvy) = m.render(pad=1)
                    l["x"] = int(x + pvx + (p[0] - o[0])); l["y"] = int(base - sp.h + pvy + (p[1] - o[1]))
                    for kk2 in ("_px", "_py", "_pz"): l.pop(kk2)
            x += side * (sp.w + rng.randint(-10, 10))
    # 龙门吊（模型）：两条腿跨在水上、一根横梁、吊钩
    k = 10; m = I3.Mesh(k); W_ = 14.0; H_ = 10.0; st = I3.solid("#5a4a2e", 0.2, 9, rust="#6a3a22")
    for xx in (0.0, -W_):
        m.box(xx - 0.25, -0.25, -0.5, xx + 0.25, 0.25, H_, st)
    m.box(-W_ - 0.8, -0.35, H_, 0.8, 0.35, H_ + 0.6, st, top=I3.stripes("#a07020", "#2a2a22", 0.5, 0))
    m.wire([(-W_ * 0.4, 0, H_), (-W_ * 0.4, 0, H_ * 0.45)], I3.solid("#202020"), 0.03)
    m.box(-W_ * 0.4 - 0.2, -0.2, H_ * 0.4, -W_ * 0.4 + 0.2, 0.2, H_ * 0.45, I3.solid("#c8a030", 0.2))
    gx = cv.w // 2 + rng.choice((-1, 1)) * 120
    sp = model_sprite(m, int(0.5 * k)); gw = sp.w; gh = int(H_ * k)
    place(cv, sp, gx, HZ + 20, fogc, 0.3)
    cv.lights.append(dict(x=gx + gw // 2, y=HZ + 20 - sp.h + 4, color="#ff8a1e", size=1, mode="blink", period=0.9, phase=0))

# ---------------------------------------------------------------- 水面
def water(cv, T, rng, fogc):
    w = cv.w; h = cv.h - HZ
    y = np.arange(h, dtype=np.float32)[:, None]
    base = lerp(hexc(T["water"]), hexc(T["water"]) * 2.2 + fogc * 0.08, quant(np.exp(-y / 30) * np.ones((h, w)) * 0.95, 8, 0, HZ)[..., None])
    above = cv.rgb[:HZ].copy()
    # 倒影：天空和楼群上下翻转，越远（越靠水平线）越压扁；每行左右晃，越往近处晃得越厉害
    refl = np.zeros((h, w, 3), np.float32)
    wob = noise2(1, h, 2, T["seed"] + 60)[:, 0]
    for k in range(h):
        src = HZ - 1 - int(k * 1.15)
        if src < 0: break
        off = int((wob[k] - 0.5) * (2 + k * 0.12)) + int(math.sin(k * 0.7) * (k * 0.02))
        row = np.roll(above[src], off, axis=0)
        refl[k] = row
    fade = (0.55 * np.exp(-y / 140))[..., None]
    gn = np.repeat(noise2(w // 10 + 2, h, 1.6, T["seed"] + 61), 10, axis=1)[:, :w]          # 横着拉长的噪声：波纹把倒影切成一条条
    gap = (gn > 0.6)[..., None] * (y < 300)[..., None]
    region = cv.rgb[HZ:]
    region[:] = lerp(base, refl * 0.55, fade * (1 - gap * 0.7))
    # 细波纹：越靠近水平线越密越短
    for k in range(4200):
        yy = int((rng.random() ** 2.2) * (h - 4)) + 2
        L = 2 + int(yy * 0.16 * rng.random()) + 2; xx = rng.randrange(w)
        br = 0.10 + 0.25 * math.exp(-yy / 90)
        region[yy, xx:xx + L] = lerp(region[yy, xx:xx + L], fogc, br)
    # 近处的涌浪：横着拉长的噪声取等高线，亮的一条是浪脊、下面压一条暗的；越近越粗越长
    sw = np.repeat(noise2(w // 12 + 2, h, 2.2, T["seed"] + 62, 2), 12, axis=1)[:, :w]
    sw = (sw + np.linspace(0, 0.8, h)[:, None] * 0.0)
    band = (sw * 9) % 1.0
    depth = np.clip((y - 40) / (h - 40), 0, 1)
    crest = (band < 0.06 + 0.05 * depth) & (y > 40)
    trough = (band > 0.06 + 0.05 * depth) & (band < 0.12 + 0.1 * depth) & (y > 40)
    region[:] = np.where(crest[..., None], lerp(region, fogc, 0.10 + 0.06 * depth[..., None]), region)
    region[:] = np.where(trough[..., None], region * 0.75, region)
    # 远处亮光的倒影：发光层里的亮点在水里拉出竖直的虚线
    g = cv.glow[:HZ]
    pts = np.argwhere(g.sum(axis=2) > 0.6)
    for (py, pxx) in pts[::9]:
        c = np.minimum(1, g[py, pxx] * 2)
        L = int(12 + (HZ - py) * 0.25)
        for k in range(0, L):
            yy = (HZ - py) + k
            if yy >= h: break
            if (k // 2) % 2 == 0 or rng.random() < 0.2:
                xx = pxx + int((rng.random() - 0.5) * 3)
                if 0 <= xx < w: region[yy, xx] = lerp(region[yy, xx], c, 0.35 * (1 - k / L))

def ship_model(T, rng, kind, k):
    """
    船的模型（局部坐标：船头朝 +x，转 -45° 以后在画面上横着，船头朝右）。
    船壳：尖船头、直船身、方船尾，水线一道深红的防污漆，船舷有锈痕和一圈栏杆；上面按种类搭：
    fishing 渔船（驾驶室、桅杆、吊杆和吊着的网、救生圈）、barge 驳船（码两层集装箱）、tug 拖船（驾驶楼、粗烟囱、轮胎护舷）、skiff 小快艇（遮雨棚）。
    返回 Mesh 和灯的位置（世界坐标）。
    """
    m = I3.Mesh(k); ca, sa = math.cos(-math.pi / 4), math.sin(-math.pi / 4)
    R = lambda p: np.array([p[0] * ca - p[1] * sa, p[0] * sa + p[1] * ca, p[2]])
    def oquad(o, u, v, mat, fid=0, us=1, vs=1): m.quad(R(o), R(u), R(v), mat, fid, us, vs)
    def obox(x0, y0, z0, x1, y1, z1, mat, top=None):
        for (o, u, v, f) in (((x0, y0, z1), (x1 - x0, 0, 0), (0, y1 - y0, 0), 1), ((x0, y1, z0), (x1 - x0, 0, 0), (0, 0, z1 - z0), 2),
                             ((x1, y1, z0), (0, y0 - y1, 0), (0, 0, z1 - z0), 3), ((x0, y0, z0), (0, y1 - y0, 0), (0, 0, z1 - z0), 4),
                             ((x0, y0, z0), (x1 - x0, 0, 0), (0, 0, z1 - z0), 5)):
            oquad(o, u, v, top if (f == 1 and top) else mat, f, abs(u[0] + u[1]) or 1, abs(v[2] + v[1]) or 1)
    lights = []
    L, B, F = {"barge": (5.0, 1.3, 0.45), "tug": (2.6, 0.8, 0.62), "fishing": (3.4, 0.8, 0.58), "skiff": (1.6, 0.5, 0.3)}[kind]
    hull_c = {"barge": "#2e2a24", "tug": "#4a2418", "fishing": rng.choice(["#2a3632", "#2e2e3a", "#3a2e24"]), "skiff": "#3a3028"}[kind]
    # 船壳轮廓：船尾方，船身直，船头收尖
    out = [(0, -B), (L * 0.68, -B), (L * 0.9, -B * 0.55), (L, 0), (L * 0.9, B * 0.55), (L * 0.68, B), (0, B)]
    hull = I3.solid(hull_c, 0.16, rng.randrange(999), rust="#5a3020")
    def hullmat(uv, P, n, fid):
        col, al, em = hull(uv, P, n, fid)
        low = P[:, 2] < F * 0.28
        col = np.where(low[:, None], col * 0.4 + I3.hexc("#5a1c16") * I3.shade(n) * 0.6, col)        # 水线一道防污漆
        return col, al, em
    for (p, q) in zip(out, out[1:] + out[:1]):
        bot_in = 0.85
        oquad((p[0], p[1] * bot_in, 0), (q[0] - p[0], (q[1] - p[1]) * bot_in, 0), (0, p[1] * (1 - bot_in), F), hullmat, 2, 1, F)
        m.tri(R((q[0], q[1] * bot_in, 0)), R((q[0], q[1], F)), R((p[0], p[1], F)), hullmat, ((1, 0), (1, 1), (0, 1)), 2)
    deck = I3.solid("#2a2620" if kind != "barge" else "#22221e", 0.2, rng.randrange(999))
    cx = L * 0.4
    for (p, q) in zip(out, out[1:] + out[:1]):                                                 # 甲板：从中心扇形铺
        m.tri(R((cx, 0, F)), R((p[0], p[1], F)), R((q[0], q[1], F)), deck, ((0.5, 0.5), (0, 0), (1, 1)), 1)
    rail = I3.solid("#5a5a54", 0.1)
    # 船舷：一道护舷条、一排舷窗（朝镜头那一侧）、锚链孔
    side = [(x, B * 1.0, F * 0.82) for x in np.linspace(0.05, L * 0.68, 2)]
    m.wire([R(p) for p in side], I3.solid("#1a1816", 0.1), 0.03)
    if kind in ("tug", "fishing"):
        for x in np.arange(0.4, L * 0.6, 0.32): m.sphere(R((x, B * 1.0, F * 0.55)), 0.045, I3.solid("#0e1010"), 4)
    m.sphere(R((L * 0.86, B * 0.6, F * 0.7)), 0.05, I3.solid("#0e0e0e"), 4)
    # 甲板上的杂物：舱口盖、系缆桩、一卷缆绳、几个箱子
    if kind != "barge":
        obox(L * 0.55, -0.3, F, L * 0.7, 0.3, F + 0.06, I3.solid("#22221e", 0.15), top=I3.stripes("#2a2a24", "#1e1e1a", 0.06, 0))
        for x in (0.15, L * 0.78):
            for y in (-B * 0.7, B * 0.7): m.cyl(*R((x, y, 0))[:2], F, F + 0.1, 0.04, I3.solid("#1a1a18"), n=6, cap=I3.solid("#2a2a26"))
        m.cyl(*R((L * 0.45, B * 0.5, 0))[:2], F, F + 0.06, 0.12, I3.solid("#6a5a40", 0.3), n=10, cap=I3.solid("#7a6a48", 0.4))
        if kind == "fishing":
            for i in range(3): obox(L * 0.55 + i * 0.2, B * 0.2, F + 0.06, L * 0.55 + i * 0.2 + 0.17, B * 0.6, F + 0.22, I3.solid("#3a5a6a" if i % 2 else "#6a5a3a", 0.2))
    if kind != "barge":
        pts = [(p[0], p[1] * 0.96, F + 0.12) for p in out[1:6]]
        m.wire([R(p) for p in pts], rail, 0.012)
        for p in pts[::1]: m.wire([R((p[0], p[1], F)), R(p)], rail, 0.01)
    if kind == "barge":
        x = 0.3
        while x < L * 0.66:
            cw = rng.uniform(0.9, 1.3)
            for lvl in range(rng.randint(1, 2)):
                for side in (-1, 1):
                    cc = rng.choice(["#6a3a22", "#3e4a3c", "#5a2a24", "#4a4038", "#2e3a4a"])
                    obox(x, -0.62 if side < 0 else 0.02, F + lvl * 0.55, x + cw, -0.02 if side < 0 else 0.62, F + 0.52 + lvl * 0.55, I3.stripes(cc, cc, 1, 0), top=I3.solid(cc, 0.2))
            x += cw + 0.05
        obox(0.05, -0.5, F, 0.35, 0.5, F + 0.9, I3.facade("#3a3e3a", T["win"], 0.5, 0.3, 0.2, 3))
        lights += [R((0.2, 0, F + 1.0)), R((L - 0.2, 0, F + 0.2))]
    elif kind == "tug":
        obox(0.5, -0.55, F, 1.6, 0.55, F + 0.7, I3.facade("#3a3a36", T["win"], 0.6, 0.3, 0.2, 5))
        obox(0.7, -0.45, F + 0.7, 1.4, 0.45, F + 1.2, I3.facade("#4a4a44", T["win"], 0.8, 0.45, 0.18, 6))       # 驾驶楼
        obox(0.65, -0.5, F + 1.2, 1.45, 0.5, F + 1.25, I3.solid("#2a2a28"))
        m.wire([R((1.05, 0, F + 1.25)), R((1.05, 0, F + 1.7))], I3.solid("#3a3a38"), 0.015)                  # 雷达杆
        m.cyl(*R((0.45, 0, 0))[:2], F, F + 1.3, 0.16, I3.solid("#2a2624", 0.15, rust="#4a2a1a"), n=10, cap=I3.solid("#0e0e0e"))
        for i in range(5): m.hcyl(R((0.3 + i * 0.45, B * 1.02, F * 0.4)), R((0.5 + i * 0.45, B * 1.02, F * 0.4)), 0.08, I3.solid("#121212"), 8)
        lights += [R((1.05, 0, F + 1.72))]
    elif kind == "fishing":
        obox(0.25, -0.5, F, 1.15, 0.5, F + 0.85, I3.facade("#4a4e48", T["win"], 0.7, 0.42, 0.2, 7))
        obox(0.2, -0.55, F + 0.85, 1.2, 0.55, F + 0.91, I3.solid("#2a2e2a", 0.1))
        mp = R((1.7, 0, 0))
        m.cyl(mp[0], mp[1], F, F + 2.2, 0.035, I3.solid("#3a3a38"), n=6)
        m.wire([R((1.7, 0, F + 2.0)), R((3.0, 0.3, F + 0.6))], I3.solid("#3a3a38"), 0.02)                    # 吊杆
        m.wire([R((3.0, 0.3, F + 0.6)), R((3.0, 0.3, F + 0.1))], I3.solid("#202020"), 0.01)
        m.sphere(R((3.0, 0.3, F + 0.05)), 0.12, I3.solid("#3a4a3a", 0.3), 6)                                  # 吊着的网
        m.cyl(*R((1.0, 0.56, 0))[:2], F + 0.2, F + 0.24, 0.12, I3.solid("#c84a2a"), n=10, cap=I3.solid("#c84a2a"))    # 救生圈
        lights += [R((1.7, 0, F + 2.25)), R((0.7, 0, F + 0.97))]
    else:
        obox(0.3, -0.4, F + 0.42, 0.9, 0.4, F + 0.46, I3.solid("#3a3e3a", 0.1))                              # 遮雨棚
        obox(0.4, -0.3, F, 0.75, 0.3, F + 0.18, I3.solid("#2a2a28", 0.15))                                    # 座位
        m.cyl(*R((0.1, 0, 0))[:2], F, F + 0.25, 0.08, I3.solid("#1a1a1a"), n=8, cap=I3.solid("#2a2a2a"))      # 舷外机
        for (x, y) in ((0.32, -0.38), (0.88, -0.38), (0.32, 0.38), (0.88, 0.38)): m.wire([R((x, y, F)), R((x, y, F + 0.42))], I3.solid("#2a2a28"), 0.012)
        lights += [R((0.95, 0, F + 0.5))]
    for p in lights: m.sphere(p, 0.05, I3.glowing("#ffb347" if p is not lights[0] or kind == "skiff" else "#ff3b2a"), 5)
    return m, lights

def ship(T, rng, kind, k=12):
    """渲染成 Sprite（底边是水线的位置）+ 灯的像素位置。"""
    m, lights = ship_model(T, rng, kind, k)
    rgba, gl, (pvx, pvy) = m.render(pad=2)
    wl = m.proj(np.zeros(3))                                                    # 船身中心的水线
    # 水线：船壳最低点（船头 / 船尾两端）——取所有 z=0 点投影的最大 y
    sp = Sprite(rgba.shape[1], int(round(pvy)) + 1)
    sp.rgb = rgba[:sp.h, :, :3].copy(); sp.a = rgba[:sp.h, :, 3].copy()
    mn_off = np.array([pvx, pvy]) - m.proj(np.zeros(3))
    lp = [(int(round(m.proj(p)[0] + mn_off[0])), int(round(m.proj(p)[1] + mn_off[1])), "#ff3b2a" if i == 0 and kind != "skiff" else "#ffb347") for i, p in enumerate(lights)]
    return sp, lp

def ship_png(T, rng, kind, refl_rows=18):
    """会动的船单独出图：上面是船，下面 refl_rows 行是晃动、变暗、断开的倒影；船底在第 sp.h 行。"""
    sp, lights = ship(T, rng, kind, 16)
    h = sp.h + refl_rows; img = np.zeros((h, sp.w, 4), np.float32)
    img[:sp.h, :, :3] = sp.rgb; img[:sp.h, :, 3] = sp.a
    for k in range(refl_rows):
        sy = sp.h - 1 - int(k * 1.2)
        if sy < 0 or (k % 3 == 2): continue
        off = int(round(math.sin(k * 1.1) * (0.5 + k * 0.08)))
        img[sp.h + k, :, :3] = np.roll(sp.rgb[sy], off, axis=0) * 0.45
        img[sp.h + k, :, 3] = np.roll(sp.a[sy], off) * 0.45 * (1 - k / refl_rows)
    for (lx, ly, c) in lights:                                               # 灯在水里拖一条亮线
        for k in range(2, refl_rows, 2):
            if 0 <= lx < sp.w: img[sp.h + k, lx, :3] = hexc(c) * 0.7; img[sp.h + k, lx, 3] = 0.5 * (1 - k / refl_rows)
    return img, [dict(x=int(lx), y=int(ly), color=c) for (lx, ly, c) in lights], sp.h

def near_ships(cv, T, rng, fogc, n):
    """近处水面上停着的大船（画进远景）：越近越大，灯会照到旁边的水。"""
    for k in range(n):
        d = rng.random(); kind = rng.choice(["fishing", "barge", "tug", "skiff"])
        sp, lights = ship(T, rng, kind, int(10 + d * 14))                      # 越近画得越大、越细
        base = HZ + 40 + int(d * 230)
        x = rng.randrange(0, cv.w - sp.w)
        place(cv, sp, x, base, fogc, 0.12 - 0.1 * d, lights=[(lx, ly, c, 0.6) for (lx, ly, c) in lights])

def upscale(sp, k):
    out = Sprite(sp.w * k, sp.h * k)
    out.rgb = np.repeat(np.repeat(sp.rgb, k, axis=0), k, axis=1); out.a = np.repeat(np.repeat(sp.a, k, axis=0), k, axis=1)
    return out

def debris(cv, T, rng, fogc, n=26):
    """近处水面上漂着的东西：油桶、木板、垃圾袋、泡沫块、一圈油膜，各自带一点倒影。"""
    for k in range(n):
        kind = rng.random(); d = rng.random() ** 0.7
        base = HZ + 60 + int(d * (cv.h - HZ - 80))
        x = rng.randrange(0, cv.w)
        if kind < 0.25:                                                          # 半沉的油桶：圆柱横着露出一截
            sp = Sprite(9, 7); c = hexc(rng.choice(["#5e2c1c", "#2c3a2c", "#3a3328"]))
            for y in range(2, 7):
                for xx in range(9): sp.px(xx, y, c * (1.4 if y == 2 else 1.0) * (0.8 if xx in (2, 6) else 1))
        elif kind < 0.5:                                                         # 木板
            L = rng.randint(10, 22); sp = Sprite(L, 3); c = hexc("#3a2e22")
            for xx in range(L): sp.px(xx, 1, c * 1.3); sp.px(xx, 2, c * 0.8)
        elif kind < 0.72:                                                        # 垃圾袋
            sp = Sprite(7, 5); c = hexc("#141615")
            for y in range(1, 5):
                for xx in range(7):
                    if (xx - 3) ** 2 / 9 + (y - 3) ** 2 / 4 < 1: sp.px(xx, y, c * (1.8 if y == 1 else 1))
        elif kind < 0.85:                                                        # 泡沫块
            sp = Sprite(6, 3)
            for xx in range(6): sp.px(xx, 1, hexc("#7a7f78")); sp.px(xx, 2, hexc("#4e534d"))
        else:                                                                    # 油膜：水面上一小片发暗的彩色
            w = rng.randint(14, 30); hh = max(2, w // 6)
            for y in range(hh):
                for xx in range(w):
                    if ((xx - w / 2) / (w / 2)) ** 2 + ((y - hh / 2) / (hh / 2)) ** 2 < 1 and (xx + y) % 2 == 0:
                        c = hexc(rng.choice(["#5a3a5a", "#3a5a4a", "#5a4a2a"])) * 0.6
                        cv.px(x + xx, base + y, lerp(cv.rgb[min(cv.h - 1, base + y), min(cv.w - 1, x + xx)], c, 0.5))
            continue
        if d > 0.55: sp = upscale(sp, 2)                                         # 近处的东西大一倍
        place(cv, sp, x, base, fogc, 0.05)
        for xx in range(-2, sp.w + 2):                                           # 一圈细细的水纹
            if rng.random() < 0.6: cv.px(x + xx, base, lerp(cv.rgb[min(cv.h - 1, base), min(cv.w - 1, max(0, x + xx))], fogc, 0.35))

def finish(cv, glow_r=3, glow_k=1.0):
    """发光层模糊后叠上去，最后加一点点颗粒，和现有的建筑图一样不是死平的颜色。"""
    gl = box_blur(cv.glow, glow_r) * 2.2 + box_blur(cv.glow, 1) * 1.0
    cv.rgb = np.clip(cv.rgb + gl * glow_k, 0, 1)
    grain = (np.random.RandomState(5).rand(cv.h, cv.w, 1).astype(np.float32) - 0.5) * 0.02
    cv.rgb = np.clip(cv.rgb + grain, 0, 1)

def far_layer(name):
    T = THEMES[name]; rng = random.Random(T["seed"])
    cv = Canvas(FW, FH)
    fogc = sky_and_fog(cv, T, rng)
    # 远处的巨型塔楼
    for k in range(3 if name != "boss" else 2):
        mega_tower(cv, T, rng, rng.randrange(100, FW - 100), rng.randint(40, 70), rng.randint(300, 420), 0.65)
    style = (lambda r: "ruin" if r.random() < 0.45 else "city") if name == "event" else None
    if name == "boss": style = lambda r: "industrial" if r.random() < 0.45 else "city"
    model_row(cv, T, rng, 6, 26, 0.74, HZ - 4, style, litk=0.18)            # 远排：几乎化在雾里
    for k, f in enumerate((0.16, 0.38, 0.62, 0.86)):                         # 远处的巨柱，和近处那两根是同一批
        distant_pillar(cv, T, rng, int(FW * f + rng.randint(-60, 60)), rng.randint(26, 44), 0.55 + 0.1 * (k % 2))
    model_row(cv, T, rng, 8, 17, 0.5, HZ - 2, style, litk=0.32)             # 中排
    tops = model_row(cv, T, rng, 11, 10, 0.22, HZ + 1, style, litk=0.55)   # 近排
    cables(cv, T, tops, rng)
    # 贴着水平线的低雾：把楼脚吃掉
    m = np.exp(-(HZ - np.arange(HZ - 60, HZ + 1, dtype=np.float32)[:, None]) / 16) * 0.65 * (0.55 + 0.6 * noise2(FW, 61, 70, T["seed"] + 40))
    cv.rgb[HZ - 60:HZ + 1] = lerp(cv.rgb[HZ - 60:HZ + 1], fogc, quant(np.clip(m, 0, 1), 6, 0, HZ - 60)[..., None])
    water(cv, T, rng, fogc)
    {"combat": mid_combat, "shop": mid_shop, "event": mid_event, "signal": mid_signal, "boss": mid_boss}[name](cv, T, rng, fogc)
    near_ships(cv, T, rng, fogc, {"combat": 5, "shop": 7, "event": 3, "signal": 3, "boss": 4}[name])
    debris(cv, T, rng, fogc, 34 if name in ("combat", "event") else 22)
    finish(cv)
    return cv

# ---------------------------------------------------------------- 全息投影（幽灵频道）
def holo(name):
    """一张模糊的洋红人脸轮廓 + 扫描线 + 错位的横条，游戏里单独闪、偶尔错位。"""
    w, h = 120, 150; img = np.zeros((h, w, 4), np.float32); c = hexc("#e0409a")
    rng = random.Random(99)
    for y in range(h):
        for x in range(w):
            u = (x - w / 2) / (w * 0.32); v = (y - h * 0.45) / (h * 0.36)
            d = u * u + v * v
            face = d < 1 and not (abs(u + 0.38) < 0.14 and abs(v + 0.15) < 0.07) and not (abs(u - 0.38) < 0.14 and abs(v + 0.15) < 0.07)
            edge = 0.85 < d < 1.0
            mouth = abs(v - 0.45) < 0.04 and abs(u) < 0.3
            neck = abs(u) < 0.32 and 0.9 < v < 1.5
            a = 0
            if face: a = 0.18
            if edge or mouth: a = 0.6
            if neck: a = 0.12
            if y % 3 == 0: a *= 0.3                                            # 扫描线
            if a > 0: img[y, x] = [*c, a]
    for k in range(6):                                                         # 错位的横条
        y0 = rng.randrange(h - 6); hh = rng.randint(2, 5); off = rng.randint(-10, 10)
        img[y0:y0 + hh] = np.roll(img[y0:y0 + hh], off, axis=1)
    return img

# ---------------------------------------------------------------- 巨柱
PW, PH, PREFL = 116, 900, 170
FONT = {"0": ["###", "#.#", "#.#", "#.#", "###"], "1": [".#.", "##.", ".#.", ".#.", "###"], "2": ["###", "..#", "###", "#..", "###"],
        "3": ["###", "..#", "###", "..#", "###"], "4": ["#.#", "#.#", "###", "..#", "..#"], "5": ["###", "#..", "###", "..#", "###"],
        "6": ["###", "#..", "###", "#.#", "###"], "7": ["###", "..#", "..#", ".#.", ".#."], "8": ["###", "#.#", "###", "#.#", "###"],
        "9": ["###", "#.#", "###", "..#", "###"], "P": ["##.", "#.#", "##.", "#..", "#.."], "-": ["...", "...", "###", "...", "..."]}

def pillar(seed, label):
    rng = random.Random(seed)
    wt = PW + 60; total = PH + PREFL; mx = wt // 2; w = PW
    rgb = np.zeros((total, wt, 3), np.float32); a = np.zeros((total, wt), np.float32)
    lit, sh = hexc("#8e9289"), hexc("#151815")
    stain, rust, moss = hexc("#2e322c"), hexc("#5e3c26"), hexc("#25301f")
    fogc = hexc("#6b7470")
    xs = np.arange(wt, dtype=np.float32)
    dx = (xs - mx + 0.5) / (w / 2)
    inside = np.abs(dx) <= 1
    n = np.sqrt(np.clip(1 - dx * dx, 0, 1))
    shade = 0.04 + 0.96 * np.clip(-0.6 * dx + 0.8 * n, 0, 1) ** 1.9          # 圆柱：左前方受光，右边沉进暗里
    shade = shade + 0.18 * np.exp(-((dx + 0.42) / 0.12) ** 2)                # 受光面上一道亮一点的竖带
    shade = shade + 0.07 * np.exp(-((dx - 0.93) / 0.05) ** 2)                # 右边缘一线被雾照亮的轮廓
    dirt = noise2(wt, PH, 18, seed, 3)
    fine = noise2(wt, PH, 3, seed + 1, 2)
    streak = noise2(wt, 1, 2.2, seed + 2)[0]
    for y in range(PH):
        u = y / PH
        lum = shade * (0.72 + 0.32 * dirt[y]) * (0.92 + 0.12 * fine[y])
        q = quant(lum[None, :], 7, 0, y)[0]
        c = lerp(sh[None, :], lit[None, :], q[:, None])
        # 模板拼缝：每 18 列一道浅竖缝，每 60 行一道横缝
        panel = ((xs - mx) % 18 == 0)
        c = np.where(panel[:, None], c * 0.88, c)
        if y % 60 == 0: c = c * 0.7
        if y % 60 == 1: c = c * 1.08
        # 竖向水痕
        st = np.clip((streak - 0.66) * 3.5, 0, 1) * (0.4 + 0.6 * dirt[min(PH - 1, y // 2 + 100)])
        c = lerp(c, stain[None, :], st[:, None])
        # 锈从环缝往下流
        rs = (noise2(wt, 1, 2.0, seed + 3 + y // 60)[0] > 0.84) & ((y % 60) < 30)
        c = np.where(rs[:, None], lerp(c, rust[None, :], 0.5 * (1 - (y % 60) / 40)), c)
        # 水线以上一截：青苔、湿的发黑
        if u > 0.9: c = lerp(c, moss[None, :] * (0.8 + 0.4 * fine[y][:, None]), min(1, (u - 0.9) / 0.1) * 0.85)
        c = lerp(c, fogc[None, :] * 0.55, 0.1)
        top = min(1, u / 0.38)
        vis = inside & (top >= BAYER[y % 4][xs.astype(int) % 4] * 0.999)
        rgb[y][vis] = c[vis]; a[y][vis] = 1
    def px(x, y, c):
        if 0 <= x < wt and 0 <= y < total: rgb[y, x] = c; a[y, x] = 1
    def rect(x0, y0, x1, y1, c):
        for yy in range(y0, y1):
            for xx in range(x0, x1): px(xx, yy, c)
    # 裂缝：随机游走的细黑线
    for k in range(7):
        x = mx + rng.randint(-w // 3, w // 3); y = rng.randint(int(PH * 0.4), PH - 20)
        for j in range(rng.randint(15, 50)):
            if a[y, x] > 0: px(x, y, rgb[y, x] * 0.45)
            y += 1; x += rng.choice((-1, 0, 0, 1))
    # 剥落：一块露出钢筋的破口
    for k in range(3):
        cx = mx + rng.randint(-w // 3, w // 4); cy = rng.randint(int(PH * 0.45), PH - 60); rw = rng.randint(6, 12); rh = rng.randint(5, 9)
        for yy in range(cy - rh, cy + rh):
            for xx in range(cx - rw, cx + rw):
                if ((xx - cx) / rw) ** 2 + ((yy - cy) / rh) ** 2 < 1 and a[yy, xx] > 0:
                    rgb[yy, xx] = rgb[yy, xx] * 0.55
                    if (xx - cx) % 4 == 0 or (yy - cy) % 4 == 0: rgb[yy, xx] = rust * 0.9
    # 线缆槽：右侧一条深色的槽钢，里面三根管子，每隔一段一个卡箍
    cx = mx + int(w * 0.30)
    for y in range(int(PH * 0.22), PH):
        rect(cx - 6, y, cx + 7, y + 1, hexc("#111312"))
        for k, (o, c0) in enumerate(((-4, "#2c2f2c"), (0, "#242624"), (4, "#30302a"))):
            px(cx + o, y, hexc(c0)); px(cx + o + 1, y, hexc(c0) * 0.7)
        if y % 36 == 0: rect(cx - 7, y, cx + 8, y + 2, hexc("#3a3d38"))
    # 一根锈水管，从高处下来，底下一个出水口往外漏水
    gx = mx - int(w * 0.36)
    for y in range(int(PH * 0.55), PH - 30):
        px(gx, y, hexc("#6d3a1c")); px(gx + 1, y, hexc("#8a4a24")); px(gx + 2, y, hexc("#4a2814"))
        if y % 44 == 0: rect(gx - 1, y, gx + 4, y + 2, hexc("#3a2010"))
    for y in range(PH - 30, PH):                                              # 漏下来的水
        if (y * 3) % 7 < 5: px(gx + 1 + (y % 2), y, hexc("#4e5e52"))
    # 检修梯（带护笼）
    lx = mx - int(w * 0.12)
    for y in range(int(PH * 0.34), PH - 4):
        px(lx, y, hexc("#1b1d1b")); px(lx + 8, y, hexc("#1b1d1b"))
        if y % 6 == 0:
            for xx in range(lx, lx + 9): px(xx, y, hexc("#2c2e2b"))
        if y % 18 == 0:
            for xx in range(lx - 2, lx + 11): px(xx, y, hexc("#222422"))
        if y % 3 == 0: px(lx - 2, y, hexc("#222422")); px(lx + 10, y, hexc("#222422"))
    # 喷漆编号
    gx0, gy0 = mx - 44, int(PH * 0.62)
    for i, ch in enumerate(label):
        for r, row in enumerate(FONT[ch]):
            for c2, v in enumerate(row):
                if v == "#":
                    for dy in range(3):
                        for dx2 in range(3):
                            X, Y = gx0 + i * 12 + c2 * 3 + dx2, gy0 + r * 3 + dy
                            if a[Y, X] > 0 and (X * 7 + Y * 3) % 9 != 0: rgb[Y, X] = lerp(rgb[Y, X], hexc("#c9a640"), 0.55)
    # 两圈检修平台：格栅、栏杆、斜撑、设备箱、指示灯；警示灯装在栏杆两头
    lights = []
    for py in (int(PH * 0.50), int(PH * 0.76)):
        for xx in range(mx - w // 2 - 14, mx + w // 2 + 15):
            rect(xx, py, xx + 1, py + 4, hexc("#2d302c") if (xx % 3) else hexc("#1a1c1a"))
            px(xx, py + 4, hexc("#111312"))
            if (xx - mx) % 7 == 0:
                for yy in range(py - 9, py): px(xx, yy, hexc("#1f211f"))
            px(xx, py - 9, hexc("#2a2c29")); px(xx, py - 5, hexc("#222422"))
        for i in range(18):
            px(mx - w // 2 - 12 + i, py + 5 + i, hexc("#141615")); px(mx + w // 2 + 12 - i, py + 5 + i, hexc("#141615"))
        for k in range(rng.randint(2, 3)):                                     # 设备箱
            bx = mx + rng.randint(-w // 2 + 4, w // 2 - 16); bw = rng.randint(8, 14); bh = rng.randint(7, 11)
            rect(bx, py - bh, bx + bw, py, hexc("#2a2e2a")); rect(bx, py - bh, bx + bw, py - bh + 1, hexc("#3c403a"))
            rect(bx + bw - 2, py - bh, bx + bw, py, hexc("#1a1d1a"))
            px(bx + 2, py - bh + 3, hexc("#ffb347")); px(bx + 4, py - bh + 3, hexc("#8ad04a") * 0.8)
        for x in (mx - w // 2 - 16, mx + w // 2 + 16):
            rect(x - 1, py - 6, x + 2, py + 8, hexc("#0f1110"))
            lights.append(dict(x=x, y=py - 8, color="#ff3b2a", size=1, mode="blink", period=round(rng.uniform(1.3, 2.1), 2), phase=round(rng.random() * 2, 2)))
    # 柱脚：一圈宽一点的承台，泡沫
    for y in range(PH - 8, PH):
        for xx in range(mx - w // 2 - 6, mx + w // 2 + 7):
            px(xx, y, lerp(moss, sh, 0.5) * (1.1 if y == PH - 8 else 0.9))
    for xx in range(mx - w // 2 - 9, mx + w // 2 + 10):
        if rng.random() < 0.7: px(xx, PH - 1, hexc("#5a625c"))
        if rng.random() < 0.3: px(xx, PH - 2, hexc("#48504a"))
    # 柱脚系着的小船
    if seed % 2 == 1:
        bx = mx + w // 2 - 4; b = PH - 1
        for y in range(b - 4, b + 1):
            for x in range(bx, bx + 26):
                if x > bx + (y - (b - 4)) and x < bx + 26 - (y - (b - 4)) * 2: px(x, y, hexc("#3a3028") * (1.35 if y == b - 4 else 1))
        for x in range(bx + 5, bx + 14): px(x, b - 9, hexc("#2a2e2a"))
        for y in range(b - 9, b - 4): px(bx + 5, y, hexc("#222522")); px(bx + 13, y, hexc("#222522"))
        for k in range(8): px(bx - k, b - 6 + k // 3, hexc("#3a342c"))         # 缆绳
    # 倒影
    for k in range(PREFL):
        sy = PH - 1 - int(k * 1.3)
        if sy < 0: break
        if k % 3 == 2 and rng.random() < 0.6: continue
        off = int(round(math.sin(k * 0.8) * (0.8 + k * 0.04) + (rng.random() - 0.5) * 2))
        fade = (1 - k / PREFL) ** 1.6 * 0.5
        row = np.roll(rgb[sy], off, axis=0) * 0.5; ra = np.roll(a[sy], off) * fade
        rgb[PH + k] = row; a[PH + k] = ra
    img = np.dstack([rgb, a])
    return img, lights

# ---------------------------------------------------------------- 小贴图
def puff():
    """蒸汽团：中间实、边上抖动的网点。"""
    s = 24; img = np.zeros((s, s, 4), np.float32)
    for y in range(s):
        for x in range(s):
            d = math.hypot(x - s / 2 + 0.5, y - s / 2 + 0.5) / (s / 2)
            v = max(0, 1 - d) ** 0.8
            if v > BAYER[y % 4][x % 4] * 0.9: img[y, x] = [0.75, 0.72, 0.68, min(1, v * 1.3)]
    return img

def clean_lights(ls):
    """灯的坐标一律存成整数，游戏里用 JsonUtility 读。"""
    out = []
    for l in ls:
        d = dict(l); d["x"] = int(round(d["x"])); d["y"] = int(round(d["y"])); d["size"] = int(d.get("size", 1))
        d["w"] = int(d.get("w", 0)); d["h"] = int(d.get("h", 0)); d["period"] = float(d.get("period", 1)); d["phase"] = float(d.get("phase", 0))
        out.append(d)
    return out

def save(arr, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8)).save(path)

def main():
    for name in THEMES:
        cv = far_layer(name)
        save(cv.rgb, os.path.join(OUT, name, "far.png"))
        meta = dict(horizon=HZ, width=FW, height=FH, fog=THEMES[name]["fog"], lights=clean_lights(cv.lights))
        if name == "signal":
            save(holo(name), os.path.join(OUT, name, "holo.png"))
            meta["holo"] = dict(x=FW // 2 + 300, y=HZ - 250, w=120, h=150)
        with open(os.path.join(OUT, name, "meta.json"), "w") as f: json.dump(meta, f, indent=1)
        print(name, len(cv.lights), "lights")
    pls = {}
    for key, seed, label in (("a", 3, "P-07"), ("b", 11, "P-12")):
        img, lights = pillar(seed, label)
        save(img, os.path.join(OUT, f"pillar_{key}.png"))
        pls[key] = dict(baseRow=PH, width=img.shape[1], height=img.shape[0], lights=clean_lights(lights))
    with open(os.path.join(OUT, "pillars.json"), "w") as f: json.dump(pls, f, indent=1)
    save(puff(), os.path.join(OUT, "puff.png"))
    boats = []
    rng = random.Random(77)
    for i, kind in enumerate(("fishing", "tug", "skiff", "barge", "skiff")):
        img, lights, keel = ship_png(THEMES["combat"], rng, kind)
        save(img, os.path.join(OUT, f"boat_{i}.png"))
        boats.append(dict(file=f"boat_{i}.png", keel=int(keel), width=int(img.shape[1]), height=int(img.shape[0]), kind=kind, lights=lights))
    with open(os.path.join(OUT, "boats.json"), "w") as f: json.dump(dict(items=boats), f, indent=1)

if __name__ == "__main__":
    main()
