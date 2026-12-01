"""
幽灵频道六个 AI 的全息形象。用 Tools/iso3d.py 的栅格化器搭三维模型，朝镜头（游戏里的正面 s 方向）渲染。
上色：每个部件有自己的底色（皮肤、衣服、金属、霓虹边……），按明暗分档上色；暗部统一压向深紫黑，亮部往暖白走；
再叠一层这个 AI 的主色：轮廓光、扫描线，看起来是投影出来的全息像。会发光的部件（霓虹边、灯、眼睛）单独出一张发光层。

输出到 Assets/StreamingAssets/Channel/：
    <id>.png        游戏里的全息像，8 帧横排（待机：发梢、电缆、燕尾会摆，面具、刻度环会转），每格同宽，脚底对齐格子底边
    <id>_glow.png   同样排法，只有发光的像素（游戏里叠加发光，交给泛光晕开）
    <id>_face.png   对话框用的半身像（同一个模型，放大渲染）
    channel.json    每个 AI 的名字、主色、帧数、格子尺寸
用法：python Tools/ai_gen.py [输出目录] [只出某几个 id，逗号隔开]
"""
import json, math, os, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from iso3d import Mesh, hexc, H2, vn, LIGHT

OUT = sys.argv[1] if len(sys.argv) > 1 and sys.argv[1] != "-" else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "StreamingAssets", "Channel")
ONLY = sys.argv[2].split(",") if len(sys.argv) > 2 else None
VIEW = np.array([1.0, 1.0, 1.0]) / math.sqrt(3)

# 局部坐标 (a, f, u)：a 屏幕向右，f 朝镜头，u 向上。换成世界坐标后，a、u 每单位都是 k 像素，f 每单位往下挪 k/2。
RA = np.array([0.5, -0.5, 0.0]); FA = np.array([0.5, 0.5, 0.0]); UA = np.array([0.0, 0.0, 1.0])
def W(p): p = np.asarray(p, float); return p[0] * RA + p[1] * FA + p[2] * UA
LIGHT_C = W((-0.5, 0.55, 0.65)); LIGHT_C = LIGHT_C / np.linalg.norm(LIGHT_C)      # 人物的主光：左上前方（和场景的天光分开）

# ---------------------------------------------------------------- 材质：输出（亮度，底色编号，轮廓光），最后统一上色
PAL = []                                  # 用到的底色（十六进制），材质里存编号
def pid(hexcol):
    if hexcol not in PAL: PAL.append(hexcol)
    return PAL.index(hexcol)

def mat(color, tone=1.0, rim=0.5, pattern=None, glow=False, alt=None, altmask=None, gmask=None):
    """color：底色。tone：整体亮度。pattern(uv, P) → 亮度乘数（褶、缝线、刻度）。
    glow：自发光（霓虹、灯）。alt + altmask(uv, P) → 布尔：这些像素换成另一种底色（警示条纹、滚边、鳞片腹部）。
    gmask(uv, P) → 布尔：这些像素发光（衣服上的发光缝线、跑马字）。"""
    p0 = pid(color); p1 = pid(alt) if alt else p0
    def m(uv, P, n, fid):
        N = len(uv)
        lam = max(0.0, float(n @ LIGHT_C)); r = max(0.0, 1 - abs(float(n @ VIEW)))
        t = np.full(N, tone * (0.18 + 0.72 * lam) + 0.2 * r ** 2)
        if pattern is not None: t = t * pattern(uv, P)
        pal = np.full(N, float(p0))
        if altmask is not None: pal = np.where(altmask(uv, P), float(p1), pal)
        em = np.full(N, 1.0 if glow else 0.0)
        if gmask is not None: em = np.maximum(em, gmask(uv, P).astype(float))
        if glow: t = 0.75 + 0.25 * lam + 0.0 * t
        rr = np.full(N, rim * r ** 1.5)
        return np.stack([np.clip(t, 0, 1), pal, rr], 1), np.ones(N), em
    return m

def stripes(n, depth=0.35, axis=0, duty=0.5):
    return lambda uv, P: 1 - depth * ((uv[:, axis] * n) % 1 < duty)
def band(axis, lo, hi):
    """uv 某个方向在 [lo, hi) 里的一条带（滚边、发光缝线）。"""
    return lambda uv, P: (uv[:, axis] >= lo) & (uv[:, axis] < hi)
def bands(axis, n, width):
    return lambda uv, P: ((uv[:, axis] * n) % 1) < width
def seams(n_u, n_v, w=0.06):
    """面板接缝：亮度乘数，网格线压暗。"""
    return lambda uv, P: 1 - 0.45 * ((((uv[:, 0] * n_u) % 1) < w) | (((uv[:, 1] * n_v) % 1) < w))

class Fig:
    """在局部坐标里搭模型，底下是 iso3d.Mesh。"""
    def __init__(s, k):
        s.k = k; s.m = Mesh(k); s.marks = []          # marks：要在图上补画的小图案（眼睛等），(局部坐标, 名字)
    def tri(s, a, b, c, mat, uv=((0, 0), (1, 0), (0, 1))): s.m.tri(W(a), W(b), W(c), mat, uv, 0)
    def quad(s, p0, p1, p2, p3, mat, uv=(1, 1)):
        s.tri(p0, p1, p3, mat, ((0, 0), (uv[0], 0), (0, uv[1]))); s.tri(p2, p3, p1, mat, ((uv[0], uv[1]), (0, uv[1]), (uv[0], 0)))
    def ell(s, c, r, mat, n=14, rot=0.0):
        """椭球，r = (ra, rf, ru)；rot 绕 f 轴转（歪头、斜放）。"""
        c = np.array(c, float); ra, rf, ru = r; cs, sn = math.cos(rot), math.sin(rot)
        def P(t, a):
            x, y, z = ra * math.sin(t) * math.cos(a), rf * math.sin(t) * math.sin(a), ru * math.cos(t)
            return c + np.array([x * cs - z * sn, y, x * sn + z * cs])
        h = n // 2
        for i in range(n):
            for j in range(h):
                t0, t1 = math.pi * j / h, math.pi * (j + 1) / h
                a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
                uv = ((i / n, j / h), (i / n, (j + 1) / h), ((i + 1) / n, (j + 1) / h), ((i + 1) / n, j / h))
                s.tri(P(t0, a0), P(t1, a0), P(t1, a1), mat, (uv[0], uv[1], uv[2]))
                s.tri(P(t0, a0), P(t1, a1), P(t0, a1), mat, (uv[0], uv[2], uv[3]))
    def lathe(s, prof, mat, n=18, a0=0.0, a1=2 * math.pi):
        """竖着的旋转体：prof = [(u, ra, rf, ca, cf), ...] 从下到上（ca、cf 是这一圈的圆心偏移）。uv：(绕一圈 0–1, 沿高度 0–1)。"""
        L = len(prof)
        for j in range(L - 1):
            for i in range(n):
                ta, tb = a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n
                def P(q, t): u, ra, rf, ca, cf = q; return (ca + ra * math.cos(t), cf + rf * math.sin(t), u)
                p0, p1, p2, p3 = P(prof[j], ta), P(prof[j], tb), P(prof[j + 1], tb), P(prof[j + 1], ta)
                uv = ((i / n, j / (L - 1)), ((i + 1) / n, j / (L - 1)), ((i + 1) / n, (j + 1) / (L - 1)), (i / n, (j + 1) / (L - 1)))
                s.tri(p0, p1, p2, mat, (uv[0], uv[1], uv[2])); s.tri(p0, p2, p3, mat, (uv[0], uv[2], uv[3]))
    def tube(s, pts, rad, mat, n=10, flat=1.0):
        """沿一串点扫出来的管子，rad 每个点一个半径（或一个数）。flat < 1：截面压扁（缎带、发片）。"""
        pts = [np.array(p, float) for p in pts]; L = len(pts)
        rad = list(rad) if hasattr(rad, "__len__") else [rad] * L
        if len(rad) != L: rad = list(np.interp(np.linspace(0, 1, L), np.linspace(0, 1, len(rad)), rad))   # 半径按控制点给，沿管子插值
        T = [pts[min(i + 1, L - 1)] - pts[max(i - 1, 0)] for i in range(L)]; T = [t / (np.linalg.norm(t) + 1e-9) for t in T]
        ref = np.array([0, 1.0, 0]) if abs(T[0][1]) < 0.9 else np.array([1.0, 0, 0])
        e1 = np.cross(T[0], ref); e1 /= np.linalg.norm(e1)
        rings = []
        for i in range(L):
            e1 = e1 - (e1 @ T[i]) * T[i]; e1 /= np.linalg.norm(e1) + 1e-9; e2 = np.cross(T[i], e1)
            rings.append([pts[i] + rad[i] * (math.cos(2 * math.pi * q / n) * e1 + flat * math.sin(2 * math.pi * q / n) * e2) for q in range(n)])
        for i in range(L - 1):
            for q in range(n):
                a, b, c, d = rings[i][q], rings[i][(q + 1) % n], rings[i + 1][(q + 1) % n], rings[i + 1][q]
                uv = ((q / n, i / (L - 1)), ((q + 1) / n, i / (L - 1)), ((q + 1) / n, (i + 1) / (L - 1)), (q / n, (i + 1) / (L - 1)))
                s.tri(a, b, c, mat, (uv[0], uv[1], uv[2])); s.tri(a, c, d, mat, (uv[0], uv[2], uv[3]))
    def limb(s, a, b, c, r, mat):
        """关节 a→b→c（肩肘腕、胯膝踝），中间加个小球把关节补圆。"""
        s.tube(curve([a, b]), [r[0], r[1]], mat, 8); s.tube(curve([b, c]), [r[1], r[2]], mat, 8); s.ell(b, (r[1],) * 3, mat, 8)
    def ring(s, c, R, r, mat, tilt=0.0, n=40, ticks=0, tick_mat=None):
        """水平放的圆环（tilt 绕 a 轴倾斜），ticks：刻度块数。"""
        c = np.array(c, float); ct, st = math.cos(tilt), math.sin(tilt)
        def P(t): x, y = R * math.cos(t), R * math.sin(t); return c + np.array([x, y * ct, y * st])
        pts = [P(2 * math.pi * i / n) for i in range(n + 1)]
        s.tube(pts, r, mat, 6)
        for i in range(ticks):
            t = 2 * math.pi * i / ticks; p = P(t)
            s.ell(p, (r * 1.8,) * 3, tick_mat or mat, 6)
    def mark(s, p, name, color=None): s.marks.append((np.array(p, float), name, color))

def curve(ctrl, n=0):
    """控制点连成平滑的曲线（Catmull-Rom），n = 每段插几个点。"""
    ctrl = [np.array(p, float) for p in ctrl]
    if len(ctrl) < 3 and n == 0: return ctrl
    n = n or 5; out = []
    P = [ctrl[0]] + ctrl + [ctrl[-1]]
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for j in range(n):
            t = j / n
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(ctrl[-1]); return out


# ---------------------------------------------------------------- 上色
SHADOW = hexc("#150a1a")                  # 暗部统一压向深紫黑
WARM = hexc("#fff3e8")

def ramp(base, t):
    """底色 + 亮度 → 颜色。0–0.5 从深紫黑到底色，0.5–1 从底色往暖白走一部分。"""
    lo = np.clip(t / 0.5, 0, 1)[..., None]; hi = np.clip((t - 0.5) / 0.5, 0, 1)[..., None]
    a = SHADOW + (base * 0.92 - SHADOW) * lo ** 0.9
    b = base * 0.92 + (base * 0.35 + WARM * 0.65 - base * 0.92) * hi * 0.85
    return np.where(t[..., None] < 0.5, a, b)

def colorize(val, pal, rim, glow, main, levels=6, scan=0.84, scan_period=3, tint=0.14):
    """val 亮度、pal 底色编号、rim 轮廓光、glow 发光。main：这个 AI 的主色（全息色调、轮廓光、扫描线都用它）。"""
    c_main = hexc(main)
    t = np.floor(val * levels + 0.5) / levels                                     # 分档：像素画的硬边明暗
    col = np.zeros(val.shape + (3,), np.float32)
    for i, h in enumerate(PAL):
        m = pal == i
        if m.any(): col[m] = ramp(hexc(h), t[m])
    col = col * (1 - tint) + (col.mean(-1, keepdims=True) * 0.4 + c_main * 0.6) * col.max(-1, keepdims=True) * tint * 1.4   # 全息的主色调
    rq = np.floor(np.clip(rim, 0, 1) * 3 + 0.5) / 3
    col = col + (c_main * 0.7 + WARM * 0.3 - col) * (rq * 0.55)[..., None]          # 轮廓光（主色）
    # 发光的部件：底色提亮，不受明暗影响太多
    gcol = np.zeros_like(col)
    for i, h in enumerate(PAL):
        m = (pal == i) & (glow > 0.5)
        if m.any(): b = hexc(h); gcol[m] = (b * 0.55 + WARM * 0.45)[None] * (0.82 + 0.18 * t[m])[:, None]
    g = glow[..., None] > 0.5
    col = np.where(g, gcol, col)
    rows = (np.arange(val.shape[0]) % scan_period == scan_period - 1)[:, None, None]
    col = np.where(rows & ~g, col * scan, col)                                     # 扫描线
    return np.clip(col, 0, 1), np.where(g, gcol, 0)

def raster(m, pad, mn=None, size=None):
    """和 iso3d.Mesh.render 一样的栅格化，输出亮度、底色编号、轮廓光、发光、深度。mn/size 固定画布（动画各帧对齐）。"""
    pts = np.array([m.proj(p) for t in m.tris for p in t[:3]])
    if mn is None:
        mn = np.floor(pts.min(0)) - pad; mx = np.ceil(pts.max(0)) + pad
        size = (int(mx[0] - mn[0]) + 1, int(mx[1] - mn[1]) + 1)
    Wd, H = size
    buf = np.zeros((H, Wd, 3), np.float32); alpha = np.zeros((H, Wd), bool); glow = np.zeros((H, Wd), np.float32)
    depth = np.full((H, Wd), -1e9, np.float32)
    for (p0, p1, p2, t0, t1, t2, mt, fid) in m.tris:
        a, b, c = m.proj(p0) - mn, m.proj(p1) - mn, m.proj(p2) - mn
        n = np.cross(p1 - p0, p2 - p0); nl = np.linalg.norm(n)
        if nl < 1e-12: continue
        n = n / nl
        if n @ np.array([1, 1, 1.0]) < 0: n = -n
        x0, y0 = int(max(0, math.floor(min(a[0], b[0], c[0])))), int(max(0, math.floor(min(a[1], b[1], c[1]))))
        x1, y1 = int(min(Wd - 1, math.ceil(max(a[0], b[0], c[0])))), int(min(H - 1, math.ceil(max(a[1], b[1], c[1]))))
        if x1 < x0 or y1 < y0: continue
        ys, xs = np.mgrid[y0:y1 + 1, x0:x1 + 1]; px_ = xs + 0.5; py_ = ys + 0.5
        den = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(den) < 1e-12: continue
        w0 = ((b[1] - c[1]) * (px_ - c[0]) + (c[0] - b[0]) * (py_ - c[1])) / den
        w1 = ((c[1] - a[1]) * (px_ - c[0]) + (a[0] - c[0]) * (py_ - c[1])) / den
        w2 = 1 - w0 - w1
        msk = (w0 >= -1e-4) & (w1 >= -1e-4) & (w2 >= -1e-4)
        if not msk.any(): continue
        P = w0[..., None] * p0 + w1[..., None] * p1 + w2[..., None] * p2
        d = P.sum(-1)
        msk &= d > depth[ys, xs]
        if not msk.any(): continue
        uv = w0[..., None] * t0 + w1[..., None] * t1 + w2[..., None] * t2
        col, al, em = mt(uv[msk], P[msk], n, fid)
        yy, xx = ys[msk], xs[msk]
        buf[yy, xx] = col; alpha[yy, xx] = True; glow[yy, xx] = em; depth[yy, xx] = d[msk]
    return buf, alpha, glow, depth, mn, size

def render(fig, main, pad=4, scan=0.84, scan_period=3, mn=None, size=None, inner=0.1):
    """返回（RGBA 0–1，发光层 RGBA，mn，size）。inner：前后两块深度差超过这个值的地方，后面那块描一条暗线。"""
    buf, a, glow, depth, mn, size = raster(fig.m, pad, mn, size)
    val, pal, rim = buf[..., 0], buf[..., 1].round().astype(int), buf[..., 2]
    line = np.zeros_like(a)
    for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        nb = np.roll(np.roll(depth, dy, 0), dx, 1); na = np.roll(np.roll(a, dy, 0), dx, 1)
        line |= a & na & (nb - depth > inner)
    val = np.where(line & (glow < 0.5), val * 0.3, val)
    rim = np.where(line, 0, rim)
    col, gcol = colorize(val, pal, rim, glow, main, scan=scan, scan_period=scan_period)
    edge = np.zeros_like(a)                                              # 外轮廓：深色，带一点主色
    edge[1:] |= a[:-1]; edge[:-1] |= a[1:]; edge[:, 1:] |= a[:, :-1]; edge[:, :-1] |= a[:, 1:]
    edge &= ~a
    col[edge] = SHADOW * 0.7 + hexc(main) * 0.12
    out = np.dstack([col, (a | edge).astype(np.float32)])
    gl = np.dstack([gcol, (glow > 0.5).astype(np.float32)])
    draw_marks(out, gl, fig, mn, depth, main)
    return out, gl, mn, size

def draw_marks(img, gl, fig, mn, depth, main):
    """脸上的小图案（眼睛、面罩亮缝、锁孔、镜面、表盘）。按 k 缩放：游戏里的小图只有一两个像素，半身像里是完整的形状。"""
    k = fig.k; H, Wd = img.shape[:2]
    for p, name, color in fig.marks:
        c = hexc(color or main); hi = c * 0.45 + WARM * 0.55; dark = SHADOW * 0.8 + c * 0.1; mid = c * 0.55 + SHADOW * 0.45
        def put(x, y, col, g=False):
            x, y = int(round(x)), int(round(y))
            if 0 <= x < Wd and 0 <= y < H and img[y, x, 3] > 0:
                img[y, x, :3] = col
                if g: gl[y, x, :3] = col; gl[y, x, 3] = 1
        def disc(cx, cy, rx, ry, col, g=False):
            for yy in range(int(cy - ry) - 1, int(cy + ry) + 2):
                for xx in range(int(cx - rx) - 1, int(cx + rx) + 2):
                    if ((xx + 0.5 - cx) / max(rx, 0.5)) ** 2 + ((yy + 0.5 - cy) / max(ry, 0.5)) ** 2 <= 1: put(xx, yy, col, g)
        def seg(x0, y0, x1, y1, col, w=1, g=False):
            n = int(max(abs(x1 - x0), abs(y1 - y0)) * 2) + 1
            for i in range(n + 1):
                q = i / n; x, y = x0 + (x1 - x0) * q, y0 + (y1 - y0) * q
                if w <= 1: put(x, y, col, g)
                else: disc(x, y, w / 2, w / 2, col, g)
        x, y = fig.m.proj(W(p)) - mn
        xi, yi = int(x), int(y)
        if not (0 <= xi < Wd and 0 <= yi < H) or W(p).sum() < depth[yi, xi] - 0.08: continue    # 被挡住了
        if name == "eye":                                   # 发光的眼睛
            if k < 45: put(x - 0.5, y - 0.5, hi, True)
            else:
                rx, ry = k * 0.026, k * 0.034
                disc(x, y, rx * 1.15, ry * 1.1, dark); disc(x, y + ry * 0.12, rx * 0.7, ry * 0.75, c * 0.8 + WARM * 0.2, True)
                put(x - rx * 0.3, y - ry * 0.35, WARM, True)
                seg(x - rx * 1.5, y - ry * 1.15, x + rx * 1.3, y - ry * 1.3, dark, max(1, k / 55))
        elif name == "mouth":
            if k >= 45: seg(x - k * 0.018, y, x + k * 0.018, y, mid, max(1, k / 70))
        elif name == "tattoo":                              # 眼下一小串出厂编号似的亮点
            if k >= 45:
                for i in range(3): put(x + i * max(1, k / 55), y, hi, True)
        elif name == "visor":
            w, h = k * 0.14, max(1, k * 0.022)
            for yy in range(int(round(y - h / 2)), int(round(y + h / 2)) + (1 if h <= 1 else 0)): seg(x - w, yy, x + w, yy, hi, 1, True)
            if k >= 45:
                for i in range(-3, 4): put(x + i * w / 3.5, y - h, WARM, True)
        elif name == "keyhole":
            r = k * 0.045; L = k * 0.1; e = max(1, k / 50)
            disc(x, y - r * 0.6, r + e, r + e, hi, True)
            for i in range(int(L) + 2):
                q = i / max(1, L); disc(x, y + i - r * 0.3, r * (0.45 + 0.55 * q) + e, 0.6, hi, True)
            disc(x, y - r * 0.6, r, r, dark)
            for i in range(int(L) + 1):
                q = i / max(1, L); disc(x, y + i - r * 0.3, r * (0.45 + 0.55 * q) * (1 if k >= 45 else 0.5), 0.6, dark)
        elif name == "mirror":
            rx, ry = k * 0.105, k * 0.145; e = max(1, k / 50)
            disc(x, y, rx + e, ry + e, hexc("#d8a850") * 0.9)
            for yy in range(int(y - ry) - 1, int(y + ry) + 2):           # 镜面：上半偏粉、下半偏金，像反着光
                q = np.clip((yy - (y - ry)) / (2 * ry), 0, 1)
                col = hexc("#f4e4ec") * (1 - q) + hexc("#c89a70") * q
                for xx in range(int(x - rx) - 1, int(x + rx) + 2):
                    if ((xx + 0.5 - x) / rx) ** 2 + ((yy + 0.5 - y) / ry) ** 2 <= 1: put(xx, yy, col * 0.85 + WARM * 0.1)
            seg(x - rx * 0.55, y + ry * 0.25, x + rx * 0.15, y - ry * 0.65, WARM, max(1, k / 45), True)
            if k >= 45: seg(x - rx * 0.1, y + ry * 0.45, x + rx * 0.4, y - ry * 0.15, WARM, 1, True)
        elif name == "mask":
            if k >= 25:
                put(x - k * 0.04, y, dark); put(x + k * 0.04, y, dark)
                if k >= 45:
                    disc(x - k * 0.04, y, k * 0.02, k * 0.012, dark); disc(x + k * 0.04, y, k * 0.02, k * 0.012, dark)
                    seg(x - k * 0.02, y + k * 0.055, x + k * 0.02, y + k * 0.055, dark)
        elif name == "clock":
            R = k * 0.1
            for i in range(72):
                a = 2 * math.pi * i / 72; put(x + R * math.cos(a), y + R * 1.1 * math.sin(a), hexc("#e0b060"))
            for i in range(12):
                a = 2 * math.pi * i / 12
                if k >= 45: seg(x + R * 0.72 * math.cos(a), y + R * 0.8 * math.sin(a), x + R * 0.86 * math.cos(a), y + R * 0.95 * math.sin(a), hi, 1, True)
            seg(x, y, x + R * 0.1, y - R * 0.75, hi, max(1, k / 50), True); seg(x, y, x + R * 0.55, y + R * 0.15, hi, max(1, k / 50), True)
            put(x, y, WARM, True)
        elif name == "watch":
            R = k * 0.055
            if k >= 45:
                for i in range(30):
                    a = 2 * math.pi * i / 30; put(x + R * math.cos(a), y + R * math.sin(a), hi, True)
                seg(x, y, x, y - R * 0.7, hi, 1, True); seg(x, y, x + R * 0.5, y, hi, 1, True)
            else: put(x, y, hi, True)
        elif name == "dot":                                  # 指示灯
            if k >= 45: disc(x, y, k * 0.012, k * 0.012, hi, True)
            else: put(x, y, hi, True)

# ================================================================ 六个 AI 的模型（t：动画相位 0–1）
def nrm(v): v = np.array(v, float); return v / (np.linalg.norm(v) + 1e-9)

def hand(f, wrist, d, M, size=1.0, spread=1.0, curl=0.0):
    """手：手掌 + 四根手指 + 拇指。d：手指朝向。curl > 0 手指往掌心弯（握东西）。"""
    w = np.array(wrist, float); d = nrm(d)
    side = nrm(np.cross(d, [0, 1, 0])) if abs(d[1]) < 0.9 else nrm(np.cross(d, [0, 0, 1]))
    up = nrm(np.cross(side, d))
    pc = w + d * 0.045 * size
    f.ell(pc, (0.032 * size, 0.022 * size, 0.04 * size), M, 8)
    for i in range(4):
        o = (i - 1.5) * 0.017 * size * spread
        a = pc + d * 0.03 * size + side * o
        L = (0.05 - 0.008 * abs(i - 1.5)) * size
        b = a + d * L * (1 - curl * 0.4) - up * L * curl
        f.tube([a, b], [0.008 * size, 0.006 * size], M, 4)
    th = pc + side * 0.03 * size - up * 0.005
    f.tube([th, th + side * 0.025 * size + d * 0.025 * size], [0.009 * size, 0.006 * size], M, 4)

# ================================================================ 霓姬
def nihime(f, t):
    """霓姬：退役偶像。光纤双马尾、猫耳耳机、短夹克 + 紧身衣、霓虹裙摆、厚底长靴。一手打招呼，一手拿麦。"""
    sw = math.sin(t * 2 * math.pi)
    SK = mat("#f2d4e2", 1.05)                                    # 皮肤
    HR = mat("#e8489e", 1.0, 0.6)                               # 头发
    SUIT = mat("#3a1d44", 0.9)                                   # 紧身衣
    JK = mat("#5c3a6c", 1.0, pattern=seams(4, 3, 0.07))       # 夹克（暗紫金属感，带接缝）
    SKIRT = mat("#6e2160", 0.9, pattern=stripes(18, 0.35), alt="#ff5fd0", altmask=lambda uv, P: uv[:, 1] < 0.14, gmask=lambda uv, P: uv[:, 1] < 0.09)
    BOOT = mat("#2a1730", 0.9, alt="#ff5fd0", altmask=band(0, 0.0, 0.05), gmask=band(0, 0.0, 0.05))
    MET = mat("#b9a9c6", 1.0)
    NEON = mat("#ff5fd0", glow=True)
    GOLD = mat("#ffc46a", glow=True)
    # 腿：厚底长靴（侧面一道霓虹线）、膝盖护甲、露一截大腿
    for s in (-1, 1):
        f.limb((0.085 * s, 0, 1.52), (0.1 * s, 0.03, 0.92), (0.085 * s, 0, 0.3), (0.074, 0.06, 0.05), SK)
        f.tube(curve([(0.1 * s, 0.03, 1.12), (0.098 * s, 0.025, 0.85), (0.088 * s, 0.01, 0.5), (0.085 * s, 0, 0.14)]), [0.074, 0.068, 0.062, 0.062], BOOT, 12)
        f.tube([(0.1 * s, 0.03, 1.15), (0.1 * s, 0.03, 1.11)], 0.078, NEON, 12)                 # 靴口一圈霓虹
        f.ell((0.1 * s, 0.085, 0.92), (0.05, 0.03, 0.06), MET, 8)                             # 护膝
        f.ell((0.085 * s, 0.07, 0.09), (0.062, 0.12, 0.06), mat("#2a1730", 0.9), 10)
        f.lathe([(0.0, 0.07, 0.13, 0.085 * s, 0.05), (0.05, 0.072, 0.135, 0.085 * s, 0.05)], NEON, 12)   # 发光鞋底
    # 裙子：外层百褶 + 发光裙边，里层衬裙
    f.lathe([(1.42, 0.37, 0.31, 0, 0), (1.62, 0.26, 0.21, 0, 0), (1.8, 0.155, 0.115, 0, 0)], SKIRT, 28)
    f.lathe([(1.47, 0.3, 0.25, 0, 0.0), (1.6, 0.22, 0.18, 0, 0), (1.76, 0.15, 0.11, 0, 0)], mat("#e7a8d4", 1.0, pattern=stripes(14, 0.3)), 20)
    # 腰带：一圈小指示灯
    f.lathe([(1.76, 0.158, 0.118, 0, 0), (1.83, 0.152, 0.112, 0, 0)], mat("#241228", 0.8), 18)
    for i in range(7):
        a = math.pi * (0.15 + 0.7 * i / 6); f.ell((0.158 * math.cos(a), 0.118 * math.sin(a), 1.795), (0.012,) * 3, NEON if i % 2 else GOLD, 5)
    # 上身：紧身衣 + 胸口发光核心
    f.lathe([(1.8, 0.145, 0.108, 0, 0), (1.92, 0.13, 0.1, 0, 0), (2.06, 0.168, 0.12, 0, 0.01), (2.22, 0.185, 0.11, 0, 0), (2.32, 0.11, 0.08, 0, 0)], SUIT, 20)
    f.ell((0, 0.115, 2.08), (0.035, 0.015, 0.035), NEON, 6, rot=0.785)                      # 菱形核心
    # 短夹克：高领、肩甲、边缘一圈霓虹
    f.lathe([(1.98, 0.2, 0.135, 0, -0.005), (2.12, 0.205, 0.13, 0, -0.005), (2.26, 0.21, 0.125, 0, 0), (2.36, 0.12, 0.095, 0, 0), (2.44, 0.085, 0.075, 0, 0)],
            JK, 22, a0=-math.pi * 0.35, a1=math.pi * 1.35)
    for s in (-1, 1):
        f.tube(curve([(0.06 * s, 0.11, 2.42), (0.1 * s, 0.13, 2.2), (0.15 * s, 0.13, 1.99)]), 0.011, NEON, 5)          # 前襟霓虹边
        f.ell((0.215 * s, -0.005, 2.26), (0.095, 0.085, 0.07), JK, 10)                     # 肩甲
        f.tube(curve([(0.13 * s, 0.06, 2.31), (0.23 * s, 0.07, 2.33), (0.3 * s, 0.03, 2.25)]), 0.01, NEON, 4)
    f.tube([(0, 0, 2.3), (0, 0.005, 2.46)], 0.048, SK, 8)                                      # 脖子
    f.ring((0, 0.005, 2.38), 0.055, 0.012, NEON, n=14)                                         # 发光颈环（接口）
    # 右手举起来打招呼；左手拿麦
    f.limb((0.22, 0, 2.2), (0.4, 0.05, 2.36), (0.46 + 0.04 * sw, 0.07, 2.66), (0.045, 0.04, 0.034), SK)
    f.tube([(0.31, 0.03, 2.3), (0.4, 0.05, 2.36), (0.45 + 0.04 * sw, 0.065, 2.6)], [0.05, 0.047, 0.04], mat("#2a1730", 0.9), 8)   # 长手套
    f.ring((0.45 + 0.04 * sw, 0.065, 2.6), 0.042, 0.01, NEON, tilt=1.2, n=10)
    hand(f, (0.465 + 0.04 * sw, 0.07, 2.68), (0.05, 0.02, 1.0), SK, 1.15, 1.3)
    f.limb((-0.22, 0, 2.2), (-0.3, 0.14, 1.98), (-0.15, 0.2, 2.22), (0.045, 0.04, 0.034), SK)
    f.tube([(-0.27, 0.1, 2.05), (-0.3, 0.14, 1.98), (-0.17, 0.195, 2.19)], [0.05, 0.047, 0.04], mat("#2a1730", 0.9), 8)
    f.ell((-0.13, 0.21, 2.25), (0.04, 0.035, 0.045), SK, 8)
    f.tube([(-0.12, 0.22, 2.2), (-0.095, 0.23, 2.42)], [0.017, 0.021], mat("#3a2a40", 0.9), 6)  # 麦克风
    f.ell((-0.09, 0.235, 2.47), (0.034, 0.034, 0.04), mat("#cfc0d8", 1.0, pattern=stripes(5, 0.35, 1)), 8)
    f.ring((-0.093, 0.233, 2.43), 0.025, 0.007, NEON, n=10)
    # 头
    f.ell((0, 0.02, 2.62), (0.165, 0.155, 0.195), SK, 18)
    f.ell((0, -0.03, 2.68), (0.19, 0.17, 0.2), HR, 18)
    for i, x in enumerate((-0.13, -0.075, -0.02, 0.035, 0.09, 0.14)):                        # 刘海
        f.tube(curve([(x * 0.8, 0.1, 2.86), (x, 0.16, 2.75), (x * 1.08, 0.168, 2.66 - 0.025 * (i % 2))]), [0.042, 0.037, 0.008], HR, 6)
    for s in (-1, 1):                                                                          # 鬓发
        f.tube(curve([(0.15 * s, 0.07, 2.74), (0.168 * s, 0.1, 2.56), (0.15 * s, 0.11, 2.4)]), [0.038, 0.033, 0.008], HR, 6)
    # 双马尾：头发 + 里面两缕发光的光纤
    for s in (-1, 1):
        ph = sw * 0.05 * s
        for k2, (off, rmax, ln) in enumerate(((0.0, 0.085, 1.0), (0.05, 0.05, 0.9))):
            ctrl = [(0.17 * s, -0.05 - off, 2.78), (0.34 * s, -0.09 - off, 2.76), (0.46 * s + ph, -0.11 - off, 2.45), (0.43 * s + ph * 1.5, -0.1, 2.0),
                    (0.36 * s + ph * 2, -0.08, 1.62 + (1 - ln) * 0.4), (0.42 * s + ph * 2.5, -0.06, 1.38 + (1 - ln) * 0.4), (0.5 * s + ph * 2.5, -0.05, 1.45 + (1 - ln) * 0.4)]
            pts = curve(ctrl, 5)
            rr = [rmax * max(0.0, math.sin(math.pi * min(1, (i + 2) / (len(pts) + 1)))) ** 0.7 for i in range(len(pts))]; rr[-1] = 0.008
            f.tube(pts, rr, mat("#e8489e", 1.0 - 0.12 * k2, 0.6, pattern=lambda uv, P: 1 - 0.18 * ((uv[:, 0] * 6) % 1 < 0.3)), 10, flat=0.75)
            if k2 == 0:
                fib = curve([np.array(c) + np.array([0.02 * s, 0.07, 0]) for c in ctrl[1:]], 5)
                f.tube(fib, 0.009, NEON, 4)
        f.ell((0.19 * s, -0.05, 2.79), (0.052, 0.052, 0.056), MET, 8)                       # 发圈：金属环 + 发光
        f.ring((0.205 * s, -0.05, 2.79), 0.05, 0.012, NEON, tilt=1.4, n=12)
    # 猫耳耳机：耳罩 + 发光环 + 两只三角耳朵 + 麦克风臂
    f.ring((0, -0.01, 2.69), 0.2, 0.013, MET, tilt=1.45, n=28)
    for s in (-1, 1):
        f.ell((0.185 * s, 0.0, 2.62), (0.035, 0.055, 0.065), MET, 10)
        f.tube(curve([(0.215 * s, -0.04, 2.62), (0.215 * s, 0.0, 2.67), (0.215 * s, 0.04, 2.62), (0.215 * s, 0.0, 2.57), (0.215 * s, -0.04, 2.62)], 3), 0.009, NEON, 4)
        tip = (0.15 * s, -0.01, 2.98)
        f.tri((0.08 * s, 0.0, 2.84), (0.18 * s, -0.02, 2.82), tip, MET)
        f.tri((0.1 * s, 0.012, 2.85), (0.165 * s, 0.0, 2.84), (0.14 * s, 0.006, 2.94), NEON)
    f.tube(curve([(0.2, 0.04, 2.58), (0.15, 0.15, 2.5), (0.07, 0.19, 2.5)]), 0.009, MET, 4)
    f.ell((0.06, 0.195, 2.5), (0.016,) * 3, NEON, 6)
    f.mark((-0.062, 0.165, 2.62), "eye"); f.mark((0.062, 0.165, 2.62), "eye"); f.mark((0, 0.175, 2.52), "mouth")
    f.mark((0.075, 0.16, 2.575), "tattoo", "#ff5fd0")
    # 身边漂着的几颗全息小星
    for i, (x, z) in enumerate(((0.62, 2.95), (-0.6, 2.3), (0.66, 1.9))):
        bob = 0.04 * math.sin(t * 2 * math.pi + i * 2)
        c = np.array((x, 0.0, z + bob)); r = 0.05 - 0.01 * i
        for a in range(4):
            ang = a * math.pi / 2
            f.tri(c, c + np.array([r * 0.3 * math.cos(ang + math.pi / 4), 0, r * 0.3 * math.sin(ang + math.pi / 4)]), c + np.array([r * math.cos(ang), 0, r * math.sin(ang)]), GOLD if i == 0 else NEON)
            f.tri(c, c + np.array([r * math.cos(ang), 0, r * math.sin(ang)]), c + np.array([r * 0.3 * math.cos(ang - math.pi / 4), 0, r * 0.3 * math.sin(ang - math.pi / 4)]), GOLD if i == 0 else NEON)


# ================================================================ 熔心
def forgeheart(f, t):
    """熔心：熔炉区的工厂调度 AI。锅炉胸膛里一口发光的炉膛，胸前两块压力表；安全帽带头灯、焊接面罩一道亮缝；
    警示条纹肩甲、液压臂（活塞杆、肘关节、散热口）、三爪钳；左手托着一块全息排班板；下半身是垂下来的电缆，接头发光。"""
    sw = math.sin(t * 2 * math.pi)
    IRON = mat("#5e4c46", 1.0, pattern=seams(3, 4, 0.05))
    DARK = mat("#2e2422", 0.9)
    PAINT = mat("#d8822c", 1.0)
    HAZ = mat("#e8b23a", 1.0, alt="#2a2020", altmask=lambda uv, P: (((P[:, 0] - P[:, 1]) * 5 + P[:, 2] * 5) % 1) < 0.5)
    STEEL = mat("#b8aca0", 1.05)
    RUB = mat("#30262a", 0.85, pattern=stripes(14, 0.25, 1))
    FIRE = mat("#ffa53a", glow=True)
    EMB = mat("#ff6a2a", glow=True)
    # 电缆和软管（代替腿），接头发光
    for i, (x, fo, ln, r) in enumerate(((-0.2, 0.05, 0.85, 0.04), (-0.08, 0.12, 1.05, 0.05), (0.06, 0.1, 0.95, 0.045), (0.19, 0.04, 0.8, 0.04), (0.12, -0.08, 1.15, 0.035), (-0.14, -0.08, 1.0, 0.035), (0.0, 0.0, 1.2, 0.03))):
        ph = sw * 0.03 * (1 if i % 2 else -1)
        pts = curve([(x, fo, 1.45), (x * 1.1 + ph, fo + 0.02, 1.45 - ln * 0.45), (x * 0.9 - ph, fo, 1.45 - ln * 0.8), (x * 1.2 + ph * 2, fo + 0.04, 1.45 - ln)], 5)
        f.tube(pts, [r, r * 0.9, r * 0.75, r * 0.6], RUB if i % 3 else mat("#4a3a30", 0.9, pattern=stripes(8, 0.3, 1)), 8)
        end = pts[-1]
        f.tube([end, end + np.array([0, 0, -0.06])], r * 0.9, STEEL, 8)
        f.ell(end + np.array([0, 0, -0.07]), (r * 0.6,) * 3, EMB if i % 2 == 0 else FIRE, 6)
    # 骨盆铁箍
    f.lathe([(1.36, 0.25, 0.19, 0, 0), (1.55, 0.3, 0.23, 0, 0)], DARK, 20)
    f.ring((0, 0, 1.5), 0.302, 0.022, STEEL, n=28, ticks=10, tick_mat=IRON)
    # 胸膛：锅炉
    f.lathe([(1.52, 0.29, 0.22, 0, 0), (1.75, 0.36, 0.27, 0, 0.01), (2.05, 0.4, 0.29, 0, 0.02), (2.3, 0.37, 0.25, 0, 0), (2.42, 0.25, 0.17, 0, 0)],
            mat("#6a4a3c", 1.0, pattern=stripes(8, 0.15, 1), alt="#c8742a", altmask=lambda uv, P: (uv[:, 1] > 0.55) & (uv[:, 1] < 0.8)), 24)
    for z in (1.7, 2.0, 2.28): f.ring((0, 0.01, z), 0.37 if z < 2.2 else 0.36, 0.017, STEEL, n=30, ticks=12, tick_mat=IRON)   # 铆钉箍
    # 炉门：铁框 + 发光格栅 + 把手
    f.quad((-0.19, 0.305, 1.76), (0.19, 0.305, 1.76), (0.17, 0.275, 2.14), (-0.17, 0.275, 2.14), DARK)
    f.quad((-0.15, 0.31, 1.8), (0.15, 0.31, 1.8), (0.14, 0.285, 2.1), (-0.14, 0.285, 2.1), mat("#ff7a2e", glow=True))
    for i in range(6):
        z = 1.82 + i * 0.05
        f.tube([(-0.15, 0.315, z), (0.15, 0.315, z)], 0.011, DARK, 4)
    f.tube([(-0.08, 0.33, 2.17), (0.08, 0.33, 2.17)], 0.016, STEEL, 6)
    # 压力表 ×2
    for x in (-0.24, 0.24):
        f.tube([(x, 0.27, 2.2), (x, 0.31, 2.2)], 0.055, STEEL, 12)
        f.mark((x, 0.32, 2.2), "dot", "#ffc46a")
    # 背后：两根排气管（顶上冒火光）+ 一个冷却罐
    for x, h in ((-0.28, 3.0), (-0.42, 2.82)):
        f.tube([(x, -0.24, 2.05), (x, -0.26, h)], [0.065, 0.055], IRON, 10)
        f.ring((x, -0.26, h - 0.04), 0.062, 0.02, STEEL, n=12)
        f.ring((x, -0.25, h - 0.3), 0.065, 0.012, PAINT, n=12)
        f.ell((x, -0.26, h + 0.01), (0.04, 0.04, 0.02), FIRE, 8)
    f.tube([(0.3, -0.22, 2.0), (0.3, -0.24, 2.55)], 0.1, PAINT, 12)
    f.ring((0.3, -0.23, 2.45), 0.1, 0.012, STEEL, n=14); f.ring((0.3, -0.23, 2.1), 0.1, 0.012, STEEL, n=14)
    # 背后的软管从肩上绕到手臂
    for s in (-1, 1): f.tube(curve([(0.15 * s, -0.2, 2.35), (0.35 * s, -0.12, 2.45), (0.5 * s, 0.0, 2.3)]), 0.028, RUB, 6)
    # 肩甲（警示斜纹）+ 铆钉
    for s in (-1, 1):
        f.ell((0.42 * s, 0, 2.3), (0.17, 0.16, 0.13), HAZ, 14)
        f.ring((0.42 * s, 0, 2.27), 0.165, 0.014, DARK, tilt=0.15 * s, n=20)
    # 液压臂
    for s, (el, wr) in ((1, ((0.55, 0.06, 1.95), (0.58, 0.18, 1.62))), (-1, ((-0.6, 0.1, 2.0), (-0.42, 0.32, 2.05)))):
        sh = np.array((0.45 * s, 0, 2.22)); el = np.array(el); wr = np.array(wr)
        f.tube([sh, el], [0.09, 0.08], IRON, 10); f.ell(el, (0.09,) * 3, DARK, 10)
        f.tube([el, wr], [0.085, 0.095], PAINT, 10)
        f.tube([sh + (0, 0.1, -0.05), el + (0, 0.1, 0.05)], 0.022, STEEL, 6)      # 活塞杆
        f.tube([sh + (0, 0.1, -0.05), sh + (el - sh) * 0.45 + (0, 0.1, 0)], 0.034, DARK, 6)   # 活塞缸
        mid = el + (wr - el) * 0.5
        for q in range(3):                                                          # 前臂散热口
            p = mid + (wr - el) * (q - 1) * 0.12
            f.ell(p + np.array([0, 0.085, 0]), (0.04, 0.012, 0.012), EMB, 6)
        f.ell(wr, (0.1, 0.1, 0.08), DARK, 10)
    for q in range(3):                                                              # 右手三爪钳
        a = q * 2 * math.pi / 3 + 0.4
        f.tube(curve([(0.58, 0.18, 1.58), (0.58 + 0.09 * math.cos(a), 0.18 + 0.09 * math.sin(a), 1.47), (0.58 + 0.05 * math.cos(a), 0.18 + 0.05 * math.sin(a), 1.36)]), [0.03, 0.024, 0.012], STEEL, 6)
    f.ell((0.58, 0.18, 1.6), (0.05,) * 3, mat("#ffa53a", glow=True), 6)
    # 左手托着的全息排班板：暗底 + 发光的格线，几格亮着（在班的人）
    x0, x1, z0, z1 = -0.64, -0.26, 2.02, 2.42
    fy = lambda x: 0.43 + (x - x0) / (x1 - x0) * 0.04
    f.quad((x0, fy(x0), z0), (x1, fy(x1), z0), (x1, fy(x1), z1), (x0, fy(x0), z1), mat("#3a1e14", 0.7))
    for i in range(4):
        x = x0 + (x1 - x0) * i / 3; f.tube([(x, fy(x) + 0.005, z0), (x, fy(x) + 0.005, z1)], 0.005, FIRE, 3)
    for j in range(6):
        z = z0 + (z1 - z0) * j / 5; f.tube([(x0, fy(x0) + 0.005, z), (x1, fy(x1) + 0.005, z)], 0.005, FIRE if j in (0, 5) else EMB, 3)
    for (i, j) in ((0, 0), (1, 2), (2, 1), (0, 3), (2, 4), (1, 4)):
        xa = x0 + (x1 - x0) * (i + 0.2) / 3; xb = x0 + (x1 - x0) * (i + 0.8) / 3; za = z0 + (z1 - z0) * (j + 0.25) / 5; zb = z0 + (z1 - z0) * (j + 0.75) / 5
        f.quad((xa, fy(xa) + 0.006, za), (xb, fy(xb) + 0.006, za), (xb, fy(xb) + 0.006, zb), (xa, fy(xa) + 0.006, zb), mat("#ffb860", glow=True))
    # 头：安全帽（头灯）+ 焊接面罩
    f.tube([(0, 0, 2.38), (0, 0.02, 2.5)], 0.1, RUB, 10)
    f.ell((0, 0.04, 2.66), (0.2, 0.2, 0.21), IRON, 16)
    f.quad((-0.17, 0.235, 2.6), (0.17, 0.235, 2.6), (0.17, 0.2, 2.74), (-0.17, 0.2, 2.74), DARK)
    for s in (-1, 1):                                                               # 面罩两侧的进气格栅
        for q in range(3): f.tube([(0.17 * s, 0.13, 2.56 + q * 0.035), (0.2 * s, 0.05, 2.56 + q * 0.035)], 0.008, DARK, 4)
    f.lathe([(2.74, 0.27, 0.27, 0, 0.04), (2.76, 0.27, 0.27, 0, 0.04), (2.78, 0.21, 0.21, 0, 0.03)], PAINT, 22)   # 帽檐
    f.ell((0, 0.03, 2.78), (0.2, 0.2, 0.15), mat("#e08a30", 1.0, pattern=stripes(3, 0.15, 0)), 16)
    f.tube([(0, 0.2, 2.82), (0, 0.24, 2.82)], 0.045, STEEL, 10)                  # 头灯
    f.ell((0, 0.245, 2.82), (0.035, 0.01, 0.035), mat("#fff0c0", glow=True), 8)
    f.mark((0, 0.24, 2.67), "visor", "#ff9a3a")

# ================================================================ 门客
def doorman(f, t):
    """门客：老派门童。高礼帽（发光金帽带）、酒红燕尾服配金色滚边、金纹马甲、奶白手套和鞋罩；
    脸是一块黄铜面板，中间一个发光的锁孔；欠身行礼，一手抚胸，另一只手掌心向上托着一把全息钥匙。"""
    sw = math.sin(t * 2 * math.pi)
    lean = 0.08
    COAT = mat("#5e2434", 1.0)
    TRIM = mat("#ffcf3a", glow=True)
    CREAM = mat("#f0e4cc", 1.05)
    VEST = mat("#a07a30", 1.0, pattern=lambda uv, P: 1 - 0.25 * (((P[:, 0] - P[:, 1]) * 18 + P[:, 2] * 18) % 1 < 0.3))
    PANTS = mat("#24181e", 0.9, pattern=lambda uv, P: 1 - 0.3 * (np.abs(uv[:, 0] - 0.25) < 0.03))
    BRASS = mat("#c89a4a", 1.05)
    # 腿：西裤 + 奶白鞋罩 + 尖头皮鞋
    for s in (-1, 1):
        f.tube([(0.09 * s, 0, 1.55), (0.085 * s, 0.01, 0.9), (0.08 * s, 0, 0.2)], [0.085, 0.072, 0.066], PANTS, 10)
        f.tube([(0.08 * s, 0, 0.26), (0.08 * s, 0.01, 0.1)], [0.07, 0.075], CREAM, 10)
        f.ell((0.08 * s, 0.07, 0.07), (0.066, 0.14, 0.06), mat("#1c1216", 0.9), 10)
        f.ell((0.08 * s, 0.18, 0.07), (0.03, 0.03, 0.02), TRIM, 6)
    # 燕尾：后面两片长下摆，金滚边
    for s in (-1, 1):
        pts = curve([(0.1 * s, -0.08, 1.72), (0.14 * s, -0.12, 1.3), (0.12 * s + 0.02 * sw, -0.16, 0.9)], 5)
        f.tube(pts, [0.1, 0.09, 0.03], mat("#5e2434", 1.0, alt="#ffcf3a", altmask=lambda uv, P: (uv[:, 0] % 0.5) < 0.04, gmask=lambda uv, P: (uv[:, 0] % 0.5) < 0.04), 10, flat=0.35)
    def L(z, ra, rf): return (z, ra, rf, 0, lean * (z - 1.5))
    f.lathe([L(1.5, 0.17, 0.12), L(1.75, 0.16, 0.11), L(2.0, 0.21, 0.14), L(2.28, 0.25, 0.13), L(2.4, 0.13, 0.09)], COAT, 22)
    f.ring((0, lean * 0.02, 1.52), 0.17, 0.012, TRIM, n=20)                                         # 下摆金边
    # 马甲（金纹）+ 衬衣 + 领结
    f.quad((-0.11, 0.125 + lean * 0.2, 1.6), (0.11, 0.125 + lean * 0.2, 1.6), (0.07, 0.14 + lean * 0.8, 2.3), (-0.07, 0.14 + lean * 0.8, 2.3), VEST)
    f.quad((-0.045, 0.132 + lean * 0.6, 2.1), (0.045, 0.132 + lean * 0.6, 2.1), (0.05, 0.142 + lean * 0.82, 2.32), (-0.05, 0.142 + lean * 0.82, 2.32), CREAM)
    for z in (1.7, 1.82, 1.94): f.ell((0.0, 0.135 + lean * (z - 1.5) * 1.05, z), (0.016,) * 3, TRIM, 5)
    f.tube(curve([(0.0, 0.14 + lean * 0.4, 1.85), (0.09, 0.15 + lean * 0.3, 1.76), (0.14, 0.13 + lean * 0.3, 1.82)]), 0.007, TRIM, 4)   # 怀表链
    f.ell((0, 0.165 + lean * 0.85, 2.33), (0.075, 0.03, 0.032), mat("#ffcf3a", 1.0), 8)
    f.ell((0, 0.19 + lean * 0.85, 2.33), (0.02,) * 3, TRIM, 6)
    for s in (-1, 1):                                                                               # 翻领 + 金滚边
        f.tube([(0.07 * s, 0.14 + lean * 0.8, 2.32), (0.14 * s, 0.13 + lean * 0.5, 2.02), (0.12 * s, 0.13 + lean * 0.3, 1.8)], [0.035, 0.03, 0.01], COAT, 6, flat=0.4)
        f.tube([(0.095 * s, 0.155 + lean * 0.8, 2.32), (0.165 * s, 0.145 + lean * 0.5, 2.02), (0.13 * s, 0.14 + lean * 0.3, 1.8)], 0.007, TRIM, 4)
        f.ell((0.22 * s, lean * 0.75, 2.27), (0.085, 0.08, 0.07), COAT, 10)
        f.tube(curve([(0.15 * s, lean * 0.75 + 0.06, 2.33), (0.24 * s, lean * 0.75 + 0.05, 2.33), (0.3 * s, lean * 0.75, 2.24)]), 0.008, TRIM, 4)   # 肩线
    # 右手抚胸
    f.tube([(0.24, lean * 0.75, 2.24), (0.27, 0.16, 1.98)], [0.052, 0.046], COAT, 8); f.ell((0.27, 0.16, 1.98), (0.046,) * 3, COAT, 8)
    f.tube([(0.27, 0.16, 1.98), (0.1, 0.24, 2.1)], [0.046, 0.042], COAT, 8)
    f.ring((0.11, 0.235, 2.095), 0.042, 0.009, TRIM, tilt=1.2, n=10)
    hand(f, (0.09, 0.245, 2.1), (-1, 0.15, 0.35), CREAM, 1.1, 0.9)
    # 左手往外一摊，托着全息钥匙
    f.tube([(-0.24, lean * 0.75, 2.24), (-0.36, 0.08, 1.9)], [0.052, 0.046], COAT, 8); f.ell((-0.36, 0.08, 1.9), (0.046,) * 3, COAT, 8)
    f.tube([(-0.36, 0.08, 1.9), (-0.56, 0.16, 1.79)], [0.046, 0.042], COAT, 8)
    f.ring((-0.565, 0.162, 1.785), 0.044, 0.01, TRIM, tilt=1.3, n=10)
    hand(f, (-0.6, 0.17, 1.79), (-1, 0.25, -0.05), CREAM, 1.15, 1.2, -0.3)
    kc = np.array((-0.7, 0.2, 1.98 + 0.03 * sw))                                                    # 钥匙
    f.ring(kc + (0, 0, 0.07), 0.04, 0.008, TRIM, tilt=1.4, n=12)
    f.tube([kc + (0, 0, 0.03), kc - (0, 0, 0.1)], 0.008, TRIM, 4)
    f.tube([kc - (0, 0, 0.06), kc - (0.03, 0, 0.06)], 0.007, TRIM, 4); f.tube([kc - (0, 0, 0.09), kc - (0.025, 0, 0.09)], 0.007, TRIM, 4)
    # 脖子：发光的接口环
    f.tube([(0, lean * 0.9, 2.38), (0, lean, 2.48)], 0.05, BRASS, 8)
    f.ring((0, lean * 0.95, 2.43), 0.055, 0.01, TRIM, n=14)
    # 头：黄铜面板 + 锁孔；高礼帽
    hc = (0, lean * 1.1 + 0.01, 2.62)
    f.ell(hc, (0.15, 0.15, 0.18), mat("#c89a4a", 1.05, pattern=seams(6, 4, 0.04)), 18)
    f.lathe([(2.74, 0.245, 0.245, 0.0, lean * 1.1), (2.76, 0.245, 0.245, 0.0, lean * 1.1), (2.77, 0.15, 0.15, 0.01, lean * 1.1)], mat("#24141a", 0.9), 22)
    f.lathe([(2.76, 0.14, 0.14, 0.01, lean * 1.1), (2.84, 0.14, 0.14, 0.015, lean * 1.1), (3.12, 0.152, 0.152, 0.03, lean * 1.1), (3.14, 0.0, 0.0, 0.03, lean * 1.1)], mat("#3a1824", 0.95), 20)
    f.ring((0.013, lean * 1.1, 2.81), 0.145, 0.02, TRIM, n=26)
    f.ell((0.1, lean * 1.1 + 0.1, 2.82), (0.025, 0.012, 0.03), mat("#c89a4a", 1.0), 6)          # 帽带上的小锁扣
    f.mark((0, lean * 1.1 + 0.16, 2.62), "keyhole", "#ffcf3a")

# ================================================================ 蛇母
def serpent(f, t):
    """蛇母：生物穹顶的制药 AI。骨白色实验服（橄榄色内衬）、兜帽、防毒面具（滤罐发光）；里面是带发光脉络的紧身衣；
    下半身一条盘在地上的蛇尾：橄榄鳞片、浅黄腹部、背上一串发光脊节，尾尖是一根针管。右手举试剂管，左臂是带针筒的机械护臂，背后两根输液管接到尾巴上。"""
    sw = math.sin(t * 2 * math.pi)
    ACID = mat("#c8f04a", glow=True)
    COAT = mat("#ddd8c4", 1.0, pattern=lambda uv, P: 1 - 0.3 * (np.abs(uv[:, 0] - 0.25) < 0.02), alt="#4a5a2a", altmask=lambda uv, P: (uv[:, 0] > 0.18) & (uv[:, 0] < 0.32))
    SUIT = mat("#2e3420", 0.9, gmask=lambda uv, P: (np.abs(np.sin(P[:, 2] * 40 + P[:, 0] * 15)) < 0.09) & (uv[:, 0] > 0.15) & (uv[:, 0] < 0.35))
    SKIN = mat("#e4dccc", 1.05)
    RUBBER = mat("#34342c", 0.9)
    METAL = mat("#8c8a78", 1.0)
    # 蛇尾
    pts = []
    for i in range(70):
        q = i / 69
        if q < 0.25:
            u = q / 0.25; pts.append((0.0 + 0.05 * u, 0.0 - 0.15 * u, 1.45 - 0.95 * u))
        else:
            u = (q - 0.25) / 0.75; ang = -math.pi / 2 + u * 3.6 * math.pi; R = 0.42 - 0.18 * u
            pts.append((R * math.cos(ang) + 0.05, R * math.sin(ang) * 0.8, 0.5 - 0.42 * min(1, u * 1.6) + 0.04 * max(0, u - 0.85) * 20 * (1 + 0.1 * sw)))
    rr = [0.17 - 0.03 * (i / 69) if i < 47 else 0.14 * (69 - i) / 22 + 0.012 for i in range(70)]
    SC = lambda uv, P: 1 - 0.28 * ((((uv[:, 1] * 70) % 1) < 0.4) ^ (((uv[:, 0] * 10 + 0.5 * (np.floor(uv[:, 1] * 70) % 2)) % 1) < 0.5))
    f.tube(pts, rr, mat("#7c8c34", 1.0, pattern=SC, alt="#d8cc78", altmask=lambda uv, P: (uv[:, 0] > 0.55) & (uv[:, 0] < 0.95)), 14)
    for i in range(18, 64, 4):                                                                       # 背上的发光脊节
        p = np.array(pts[i]); nb = np.array(pts[i + 1]) - p
        up = np.array([0, 0, 1.0]); f.ell(p + up * rr[i] * 0.95, (0.025, 0.025, 0.02), ACID, 6)
    tip = np.array(pts[-1]); d = nrm(np.array(pts[-1]) - np.array(pts[-3]))
    f.tube([tip, tip + d * 0.12], [0.02, 0.004], METAL, 6); f.tube([tip - d * 0.03, tip + d * 0.05], 0.022, ACID, 6)   # 尾尖针管
    # 背后两根输液管：从背上接到尾巴
    back = [i for i in range(20, 60) if pts[i][1] < -0.2]
    for s, i in ((-1, back[0]), (1, back[len(back) // 2])):
        f.tube(curve([(0.1 * s, -0.12, 2.2), (0.22 * s, -0.28, 1.9), (0.5 * (0.22 * s + pts[i][0]), -0.36, 1.2), (pts[i][0], pts[i][1], pts[i][2] + 0.14)], 5), 0.016, mat("#9ab84a", glow=True), 5)
    # 实验服下摆 + 上身
    f.lathe([(1.28, 0.31, 0.25, 0, 0), (1.55, 0.22, 0.17, 0, 0), (1.8, 0.16, 0.12, 0, 0), (2.05, 0.19, 0.13, 0, 0), (2.25, 0.22, 0.13, 0, 0), (2.36, 0.13, 0.09, 0, 0)], COAT, 24,
            a0=math.pi * 0.62, a1=math.pi * 2.38)
    f.lathe([(1.35, 0.27, 0.21, 0, -0.01), (1.8, 0.15, 0.11, 0, 0), (2.05, 0.18, 0.12, 0, 0), (2.3, 0.15, 0.1, 0, 0)], SUIT, 18)           # 敞开的衣襟里露出紧身衣
    for s in (-1, 1): f.tube([(0.07 * s, 0.12, 2.32), (0.1 * s, 0.13, 1.9), (0.13 * s, 0.2, 1.3)], 0.022, mat("#4a5a2a", 0.9), 5, flat=0.5)   # 衣襟（内衬色）
    f.ring((0, 0, 1.8), 0.155, 0.018, RUBBER, n=20)
    f.quad((0.13, 0.12, 2.04), (0.19, 0.1, 2.04), (0.19, 0.1, 2.12), (0.13, 0.12, 2.12), ACID)          # 胸牌
    f.quad((-0.24, 0.09, 1.9), (-0.17, 0.11, 1.9), (-0.17, 0.11, 1.98), (-0.24, 0.09, 1.98), mat("#e8c840", 1.0))   # 臂章（生物危害黄）
    # 右手举试剂管
    f.limb((0.22, 0, 2.22), (0.36, 0.08, 1.98), (0.32, 0.22, 2.3), (0.06, 0.05, 0.04), COAT)
    f.ring((0.32, 0.22, 2.29), 0.045, 0.014, mat("#4a5a2a", 0.9), n=10)
    hand(f, (0.315, 0.235, 2.3), (0, 0.2, 1), SKIN, 1.0, 0.8, 0.9)
    f.tube([(0.31, 0.26, 2.31), (0.32, 0.27, 2.6)], 0.03, mat("#c8c8b8", 1.0), 8)
    f.tube([(0.31, 0.26, 2.33), (0.315, 0.265, 2.48)], 0.024, ACID, 8)
    f.tube([(0.318, 0.27, 2.58), (0.32, 0.27, 2.63)], 0.033, RUBBER, 8)
    # 左臂：机械护臂 + 针筒
    f.limb((-0.22, 0, 2.22), (-0.3, 0.04, 1.9), (-0.32, 0.12, 1.6), (0.06, 0.05, 0.04), COAT)
    f.tube([(-0.305, 0.06, 1.86), (-0.32, 0.11, 1.62)], [0.06, 0.055], METAL, 10)
    f.tube([(-0.36, 0.1, 1.86), (-0.37, 0.14, 1.6)], 0.022, mat("#c8c8b8", 1.0), 6)
    f.tube([(-0.36, 0.1, 1.82), (-0.37, 0.135, 1.66)], 0.017, ACID, 6)
    f.tube([(-0.37, 0.14, 1.6), (-0.375, 0.16, 1.5)], 0.004, METAL, 4)
    hand(f, (-0.32, 0.13, 1.57), (0, 0.15, -1), METAL, 1.0, 0.9, 0.2)
    # 头：兜帽 + 防毒面具
    f.ell((0, 0.02, 2.6), (0.15, 0.15, 0.18), SKIN, 16)
    f.ell((0, -0.03, 2.64), (0.22, 0.22, 0.25), mat("#ddd8c4", 1.0, pattern=stripes(10, 0.12, 1)), 18)
    f.tube(curve([(-0.18, 0.12, 2.42), (-0.2, 0.19, 2.64), (0, 0.2, 2.86), (0.2, 0.19, 2.64), (0.18, 0.12, 2.42)]), 0.035, mat("#4a5a2a", 0.95), 6)
    f.ell((0, 0.13, 2.53), (0.09, 0.08, 0.07), RUBBER, 12)
    f.tube([(0, 0.2, 2.5), (0, 0.23, 2.5)], 0.03, METAL, 8)
    for s in (-1, 1):
        f.tube([(0.06 * s, 0.15, 2.5), (0.15 * s, 0.2, 2.47)], 0.046, mat("#5a5a4c", 1.0, pattern=stripes(4, 0.35, 1)), 10)
        f.ell((0.158 * s, 0.205, 2.47), (0.022, 0.022, 0.04), ACID, 6)
        f.tube(curve([(0.12 * s, 0.1, 2.48), (0.16 * s, 0.02, 2.4), (0.12 * s, -0.05, 2.32)]), 0.012, RUBBER, 4)   # 面具绑带
    f.mark((-0.055, 0.15, 2.63), "eye", "#d8ff6a"); f.mark((0.055, 0.15, 2.63), "eye", "#d8ff6a")

# ================================================================ 镜
def mirror(f, t):
    """镜：想要身体的伪装 AI。珍珠白的人台身体，面板接缝、石墨色球形关节；半边深红披风（金边、高领），胸口一块镜片核心；
    脸是一面镜子（金框）；一只手抬到脸边，像在照镜子；身边绕着三张它模仿过的面具（白、红、金）。"""
    sw = math.sin(t * 2 * math.pi)
    BD = mat("#ece2e6", 1.0, 0.6, pattern=seams(3, 5, 0.035))
    J = mat("#3a3238", 0.9)
    CAPE = mat("#8a2434", 0.95, pattern=stripes(16, 0.22, 0), alt="#d8a850", altmask=lambda uv, P: uv[:, 1] < 0.05)
    GOLD = mat("#e0b45a", glow=True)
    for s in (-1, 1):
        f.tube([(0.09 * s, 0, 1.55), (0.1 * s, 0.02, 0.95)], [0.085, 0.06], BD, 10)
        f.ell((0.1 * s, 0.02, 0.92), (0.055,) * 3, J, 8)
        f.tube([(0.1 * s, 0.02, 0.88), (0.09 * s, 0, 0.2)], [0.058, 0.042], BD, 10)
        f.ell((0.09 * s, 0.0, 0.17), (0.04,) * 3, J, 8)
        f.ell((0.09 * s, 0.06, 0.08), (0.05, 0.1, 0.05), BD, 8)
        f.ring((0.1 * s, 0.02, 0.92), 0.058, 0.006, mat("#c8a0b0", glow=True), tilt=0.2, n=12)          # 关节里一圈微光
    f.ell((0, 0, 1.55), (0.18, 0.13, 0.13), BD, 14)
    f.ell((0, 0, 1.76), (0.09, 0.08, 0.08), J, 10)
    f.lathe([(1.8, 0.13, 0.1, 0, 0), (2.0, 0.17, 0.12, 0, 0.01), (2.25, 0.2, 0.12, 0, 0), (2.34, 0.12, 0.08, 0, 0)], BD, 20)
    f.ell((0.0, 0.125, 2.08), (0.04, 0.012, 0.05), mat("#f0d8e8", glow=True), 6, rot=0.785)          # 胸口镜片
    f.tube([(0, 0, 2.3), (0, 0, 2.46)], 0.045, J, 8)
    for s in (-1, 1): f.ell((0.22 * s, 0, 2.24), (0.06,) * 3, J, 8)
    f.limb((0.22, 0, 2.24), (0.3, 0.06, 1.95), (0.2, 0.2, 2.28), (0.05, 0.045, 0.035), BD)
    f.ell((0.3, 0.06, 1.95), (0.05,) * 3, J, 8)
    hand(f, (0.19, 0.21, 2.3), (-0.3, 0.1, 1), BD, 1.1, 1.1)
    f.limb((-0.22, 0, 2.24), (-0.27, 0.02, 1.92), (-0.28, 0.06, 1.6), (0.05, 0.045, 0.035), BD)
    f.ell((-0.27, 0.02, 1.92), (0.05,) * 3, J, 8)
    hand(f, (-0.28, 0.06, 1.58), (0, 0.1, -1), BD, 1.1, 0.9, 0.3)
    # 半边披风 + 高领 + 金边
    f.lathe([(0.7, 0.3, 0.25, -0.05, -0.02), (1.3, 0.27, 0.2, -0.04, -0.01), (1.9, 0.24, 0.16, -0.02, 0), (2.3, 0.26, 0.15, 0, 0), (2.38, 0.14, 0.1, 0, 0)],
            CAPE, 22, a0=math.pi * 0.62, a1=math.pi * 1.75)
    f.lathe([(2.36, 0.12, 0.1, 0, -0.01), (2.52, 0.15, 0.13, 0, -0.02)], mat("#6a1a28", 0.95), 16, a0=math.pi * 0.85, a1=math.pi * 2.15)
    a0 = math.pi * 0.62
    f.tube([(-0.05 + 0.3 * math.cos(a0), -0.02 + 0.25 * math.sin(a0), 0.7), (0.26 * math.cos(a0), 0.15 * math.sin(a0), 2.3)], 0.01, GOLD, 4)
    f.ell((0.12, 0.08, 2.3), (0.035, 0.015, 0.035), GOLD, 6)                                          # 披风扣
    # 头：光滑蛋形 + 镜面脸
    f.ell((0, 0.0, 2.64), (0.15, 0.15, 0.2), BD, 18)
    f.mark((0, 0.15, 2.64), "mirror")
    # 三张面具
    MK = [("#f2e6dc", "#c83a4a"), ("#c8343e", "#2a1418"), ("#e0b45a", "#3a2418")]
    for i in range(3):
        a = t * 2 * math.pi + i * 2 * math.pi / 3
        c = np.array((0.52 * math.cos(a), 0.32 * math.sin(a) + 0.06, 2.05 + 0.18 * math.sin(a + i) + 0.22 * i))
        f.ell(c, (0.1, 0.035, 0.13), mat(MK[i][0], 1.05, 0.4), 12)
        f.ell(c + np.array([0, -0.015, 0.1]), (0.11, 0.03, 0.05), mat(MK[i][1], 0.95), 10)
        f.tube([c + (-0.1, 0, 0.0), c + (-0.15, -0.02, -0.08)], 0.006, mat("#e0b45a", glow=True), 3)    # 面具的系带（发光的数据线）
        f.mark(c + np.array([0, 0.04, 0.02]), "mask")

# ================================================================ 时隙
def timeslit(f, t):
    """时隙：害怕未来的交易 AI。深紫长袍收成沙漏的形状，前襟两道发光的行情跑马条；黄铜齿轮肩甲、腰上一圈发光的“沙漏颈”；
    兜帽（黄铜边）里是一面发光表盘；黄铜细指捧着怀表；身边两道黄铜刻度环、头顶一圈小光环，都在慢慢转。"""
    sw = math.sin(t * 2 * math.pi)
    BR = mat("#c89a58", 1.05)
    LAV = mat("#e0c0ff", glow=True)
    TICK = lambda uv, P: ((np.floor(P[:, 2] * 34 + t * 8) % 3) != 0) & (((P[:, 2] * 34) % 1) < 0.55)
    RB = mat("#34204a", 0.95, pattern=stripes(12, 0.2, 0), alt="#c07af0", altmask=lambda uv, P: (np.abs(uv[:, 0] - 0.2) < 0.012) | (np.abs(uv[:, 0] - 0.3) < 0.012),
             gmask=lambda uv, P: ((np.abs(uv[:, 0] - 0.2) < 0.012) | (np.abs(uv[:, 0] - 0.3) < 0.012)) & TICK(uv, P))
    f.lathe([(0.18, 0.4, 0.34, 0, 0), (0.6, 0.3, 0.26, 0, 0), (1.15, 0.14, 0.12, 0, 0), (1.45, 0.11, 0.1, 0, 0), (1.8, 0.2, 0.15, 0, 0), (2.2, 0.31, 0.2, 0, 0), (2.38, 0.2, 0.15, 0, 0)], RB, 26)
    f.ring((0, 0, 0.2), 0.395, 0.022, BR, n=40, ticks=24, tick_mat=mat("#8a6a3a", 1.0))
    f.ring((0, 0, 1.3), 0.13, 0.03, LAV, n=20)
    f.ring((0, 0, 1.36), 0.12, 0.012, BR, n=18); f.ring((0, 0, 1.24), 0.125, 0.012, BR, n=18)
    # 齿轮肩甲
    for s in (-1, 1):
        c = np.array((0.27 * s, 0.0, 2.28))
        f.lathe([(2.24, 0.13, 0.12, c[0], 0), (2.3, 0.13, 0.12, c[0], 0), (2.33, 0.08, 0.075, c[0], 0)], BR, 20)
        for q in range(10):
            a = 2 * math.pi * q / 10; f.ell(c + np.array([0.14 * math.cos(a), 0.13 * math.sin(a), -0.01]), (0.022, 0.022, 0.025), BR, 5)
        f.ell(c + np.array([0, 0, 0.06]), (0.03,) * 3, LAV, 6)
    # 大袖子 + 黄铜细指捧怀表
    for s in (-1, 1):
        f.lathe([(1.55, 0.13, 0.12, 0.27 * s, 0.12), (1.85, 0.1, 0.09, 0.28 * s, 0.08), (2.2, 0.08, 0.08, 0.27 * s, 0.0)], mat("#3c2652", 0.95), 14)
        f.ring((0.27 * s, 0.12, 1.56), 0.125, 0.012, BR, tilt=0.15, n=16)
        hand(f, (0.19 * s, 0.17, 1.52), (-0.6 * s, 0.4, -0.4), BR, 1.0, 1.0, 0.5)
    f.tube(curve([(-0.15, 0.22, 1.58), (0, 0.26, 1.35), (0.15, 0.22, 1.58)]), 0.007, BR, 4)
    f.ell((0.0, 0.27, 1.27 + 0.02 * sw), (0.08, 0.025, 0.08), BR, 12)
    f.mark((0.0, 0.3, 1.27 + 0.02 * sw), "watch", "#e0c0ff")
    # 兜帽 + 表盘
    f.ell((0, -0.02, 2.6), (0.22, 0.22, 0.26), mat("#3c2652", 0.95), 18)
    f.tube(curve([(-0.2, 0.1, 2.38), (-0.21, 0.18, 2.6), (0, 0.2, 2.84), (0.21, 0.18, 2.6), (0.2, 0.1, 2.38)]), 0.032, BR, 6)
    f.ell((0, 0.1, 2.58), (0.15, 0.08, 0.18), mat("#140a1e", 0.4), 12)
    f.mark((0, 0.19, 2.58), "clock", "#d8b0ff")
    # 刻度环：外环黄铜 + 发光刻度，按动画相位转
    def dial(c, R, tilt, n_ticks, phase):
        c = np.array(c, float); ct, st = math.cos(tilt), math.sin(tilt)
        P = lambda a: c + np.array([R * math.cos(a), R * math.sin(a) * ct, R * math.sin(a) * st])
        f.tube([P(2 * math.pi * i / 56) for i in range(57)], 0.016, BR, 6)
        for i in range(n_ticks):
            a = 2 * math.pi * i / n_ticks + phase
            f.ell(P(a), (0.024 if i % 3 == 0 else 0.016,) * 3, LAV if i % 3 == 0 else mat("#8a6a3a", 1.0), 5)
    dial((0, 0, 2.0), 0.56, 0.18, 12, t * 2 * math.pi / 12)
    dial((0, 0, 1.0), 0.6, -0.12, 8, -t * 2 * math.pi / 8)
    dial((0, -0.02, 2.98), 0.17, 0.25, 6, t * 2 * math.pi / 6)

CHARS = {
    "nihime": (nihime, "#ff4fd8"),
    "forgeheart": (forgeheart, "#ff7a2e"),
    "doorman": (doorman, "#ffcf3a"),
    "serpent": (serpent, "#c8d84a"),
    "mirror": (mirror, "#e6d6dc"),
    "timeslit": (timeslit, "#c07af0"),
}

# ================================================================ 出图
if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    K, KF, FR = 34, 100, 8
    HEAD = {"nihime": 2.6, "forgeheart": 2.58, "doorman": 2.84, "serpent": 2.6, "mirror": 2.62, "timeslit": 2.6}
    NAMES = {"nihime": ("霓姬", "NEON HIME"), "forgeheart": ("熔心", "FORGEHEART"), "doorman": ("门客", "DOORMAN"),
             "serpent": ("蛇母", "SERPENT MOTHER"), "mirror": ("镜", "MIRROR"), "timeslit": ("时隙", "TIMESLIT")}
    mp = os.path.join(OUT, "channel.json")
    meta = json.load(open(mp, encoding="utf-8")) if ONLY and os.path.exists(mp) else {"items": []}
    for name, (fn, col) in CHARS.items():
        if ONLY and name not in ONLY: continue
        figs = []
        for i in range(FR):
            f = Fig(K); fn(f, i / FR); figs.append(f)
        pts = np.array([f.m.proj(p) for f in figs for t in f.m.tris for p in t[:3]])
        mn = np.floor(pts.min(0)) - 3; mx = np.ceil(pts.max(0)) + 3
        size = (int(mx[0] - mn[0]) + 1, int(mx[1] - mn[1]) + 1)
        res = [render(f, col, mn=mn.copy(), size=size) for f in figs]
        alpha = np.max([r[0][..., 3] for r in res], 0)
        rows = np.where(alpha.max(1) > 0)[0]; bottom = int(rows.max()) + 1         # 底边裁到最低的不透明像素下面一行
        w, h = size[0], bottom
        strip = np.concatenate([r[0][:bottom] for r in res], 1)
        gstrip = np.concatenate([r[1][:bottom] for r in res], 1)
        Image.fromarray((strip * 255).astype(np.uint8)).save(os.path.join(OUT, f"{name}.png"))
        Image.fromarray((gstrip * 255).astype(np.uint8)).save(os.path.join(OUT, f"{name}_glow.png"))
        pvx = (Fig(K).m.proj(W((0, 0, 0)))[0] - mn[0]) / w
        # 半身像
        f = Fig(KF); fn(f, 0.0)
        img, gl, mnf, _ = render(f, col, scan=0.88)
        c = f.m.proj(W((0, 0.1, HEAD[name] - 0.12))) - mnf
        S = 112; x0, y0 = int(c[0] - S / 2), int(c[1] - S / 2)
        face = np.zeros((S, S, 4), np.float32)
        sx0, sy0 = max(0, x0), max(0, y0); sx1, sy1 = min(img.shape[1], x0 + S), min(img.shape[0], y0 + S)
        face[sy0 - y0:sy1 - y0, sx0 - x0:sx1 - x0] = img[sy0:sy1, sx0:sx1]
        face[..., 3] *= np.clip((S - 1 - np.arange(S)) / 22.0, 0, 1)[:, None]          # 下边渐隐
        Image.fromarray((face * 255).astype(np.uint8)).save(os.path.join(OUT, f"{name}_face.png"))
        item = {"id": name, "zh": NAMES[name][0], "en": NAMES[name][1], "color": col.lstrip("#"),
                "frames": FR, "w": int(w), "h": int(h), "pivotX": round(float(pvx), 4)}
        meta["items"] = [it for it in meta["items"] if it["id"] != name] + [item]
        print(name, w, h)
    order = list(CHARS.keys()); meta["items"].sort(key=lambda it: order.index(it["id"]))
    with open(mp, "w", encoding="utf-8") as fp: json.dump(meta, fp, ensure_ascii=False, indent=1)
