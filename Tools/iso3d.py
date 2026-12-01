"""
小型等距建模器：用三角形 / 四边形搭模型，按游戏的 2:1 等距视角栅格化成像素图（带深度缓冲）。
游戏里一格在屏幕上是 64×32 像素的菱形：世界坐标 (x, y, z)（格、格、格高）投影到图片像素：
    px = (x - y) * k,   py = (x + y) * k/2 - z * k        k = 每格多少像素（游戏里 32）
离镜头越近 x + y + z 越大。材质是 numpy 向量化的函数，按面上的 (u, v)、世界坐标、法线给颜色。
backdrop_gen.py（远景的楼、船）和 props_gen.py（房间里的布景）共用。
"""
import math
import numpy as np

LIGHT = np.array([-0.55, 0.35, 0.76]); LIGHT = LIGHT / np.linalg.norm(LIGHT)      # 左上方来的冷光（夜里的天光）

class Mesh:
    def __init__(s, k=32):
        s.k = k; s.tris = []                    # (p0,p1,p2, uv0,uv1,uv2, mat, fid)
    # ---------------------------------------------------------------- 基本形状
    def tri(s, p0, p1, p2, mat, uv=((0, 0), (1, 0), (0, 1)), fid=0):
        s.tris.append((np.array(p0, float), np.array(p1, float), np.array(p2, float), np.array(uv[0], float), np.array(uv[1], float), np.array(uv[2], float), mat, fid))
    def quad(s, o, u, v, mat, fid=0, uscale=1.0, vscale=1.0):
        """平行四边形 o + a·u + b·v，a、b ∈ [0,1]；uv 按 (a·uscale, b·vscale) 传给材质（用来按真实尺寸铺窗格）。"""
        o, u, v = np.array(o, float), np.array(u, float), np.array(v, float)
        s.tri(o, o + u, o + v, mat, ((0, 0), (uscale, 0), (0, vscale)), fid)
        s.tri(o + u + v, o + v, o + u, mat, ((uscale, vscale), (0, vscale), (uscale, 0)), fid)
    def box(s, x0, y0, z0, x1, y1, z1, mat, top=None, left=None, right=None, back=False):
        """长方体：只画朝镜头的三面（顶、y = y1 的左前面、x = x1 的右前面）。各面可以单独给材质；uv 按格计。"""
        w, d, h = x1 - x0, y1 - y0, z1 - z0
        s.quad((x0, y0, z1), (w, 0, 0), (0, d, 0), top or mat, 1, w, d)                    # 顶
        s.quad((x0, y1, z0), (w, 0, 0), (0, 0, h), left or mat, 2, w, h)                   # 左前面（沿 x）
        s.quad((x1, y1, z0), (0, -d, 0), (0, 0, h), right or mat, 3, d, h)                 # 右前面（沿 -y，u 从前角往后）
        if back:
            s.quad((x0, y0, z0), (0, d, 0), (0, 0, h), right or mat, 4, d, h)
            s.quad((x0, y0, z0), (w, 0, 0), (0, 0, h), left or mat, 5, w, h)
    def cyl(s, cx, cy, z0, z1, r, mat, n=20, cap=None, ry=None):
        """竖着的圆柱（n 个面拼）。cap：顶盖材质（None 不画）。ry：椭圆柱的另一半径。"""
        ry = ry or r
        for i in range(n):
            a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            p0 = (cx + r * math.cos(a0), cy + ry * math.sin(a0)); p1 = (cx + r * math.cos(a1), cy + ry * math.sin(a1))
            s.quad((p0[0], p0[1], z0), (p1[0] - p0[0], p1[1] - p0[1], 0), (0, 0, z1 - z0), mat, 6, 1.0 / n * 2 * math.pi * r, z1 - z0)
            s.tris[-1] = s.tris[-1][:3] + (np.array([i / n, 0.0]), np.array([(i + 1) / n, 0.0]), np.array([i / n, z1 - z0])) + s.tris[-1][6:]
            s.tris[-2] = s.tris[-2][:3] + (np.array([(i + 1) / n, z1 - z0]), np.array([i / n, z1 - z0]), np.array([(i + 1) / n, 0.0])) + s.tris[-2][6:]
            if cap: s.tri((cx, cy, z1), (p0[0], p0[1], z1), (p1[0], p1[1], z1), cap, ((0.5, 0.5), (0.5 + 0.5 * math.cos(a0), 0.5 + 0.5 * math.sin(a0)), (0.5 + 0.5 * math.cos(a1), 0.5 + 0.5 * math.sin(a1))), 1)
    def hcyl(s, p0, p1, r, mat, n=12):
        """横着的圆柱（管子、油桶横放）：从 p0 到 p1。"""
        p0, p1 = np.array(p0, float), np.array(p1, float); ax = p1 - p0; L = np.linalg.norm(ax); ax = ax / L
        up = np.array([0, 0, 1.0]) if abs(ax[2]) < 0.9 else np.array([1.0, 0, 0])
        e1 = np.cross(ax, up); e1 /= np.linalg.norm(e1); e2 = np.cross(ax, e1)
        for i in range(n):
            a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            q0 = p0 + r * (math.cos(a0) * e1 + math.sin(a0) * e2); q1 = p0 + r * (math.cos(a1) * e1 + math.sin(a1) * e2)
            s.quad(q0, q1 - q0, p1 - p0, mat, 7, 1.0, L)
            s.tris[-1] = s.tris[-1][:3] + (np.array([i / n, 0.0]), np.array([(i + 1) / n, 0.0]), np.array([i / n, L])) + s.tris[-1][6:]
            s.tris[-2] = s.tris[-2][:3] + (np.array([(i + 1) / n, L]), np.array([i / n, L]), np.array([(i + 1) / n, 0.0])) + s.tris[-2][6:]
        for (pc, sgn) in ((p0, -1), (p1, 1)):                                # 两头的端盖
            for i in range(n):
                a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
                s.tri(pc, pc + r * (math.cos(a0) * e1 + math.sin(a0) * e2), pc + r * (math.cos(a1) * e1 + math.sin(a1) * e2), mat, ((0.5, 0.5), (0, 0), (1, 1)), 8)
    def sphere(s, c, r, mat, n=10):
        c = np.array(c, float)
        for i in range(n):
            for j in range(n // 2):
                t0, t1 = math.pi * j / (n // 2), math.pi * (j + 1) / (n // 2)
                a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
                P = lambda t, a: c + r * np.array([math.sin(t) * math.cos(a), math.sin(t) * math.sin(a), math.cos(t)])
                s.tri(P(t0, a0), P(t1, a0), P(t1, a1), mat, ((i / n, j / n), (i / n, (j + 1) / n), ((i + 1) / n, (j + 1) / n)), 9)
                s.tri(P(t0, a0), P(t1, a1), P(t0, a1), mat, ((i / n, j / n), ((i + 1) / n, (j + 1) / n), ((i + 1) / n, j / n)), 9)
    def wire(s, pts, mat, r=0.02):
        """一串点连成的细线（电线、绳子、栏杆）：画成很细的横管。"""
        for a, b in zip(pts[:-1], pts[1:]):
            if np.linalg.norm(np.array(b) - np.array(a)) > 1e-6: s.hcyl(a, b, r, mat, n=4)
    def sag(s, a, b, drop, n=12):
        a, b = np.array(a, float), np.array(b, float)
        return [a + (b - a) * t - np.array([0, 0, drop * 4 * t * (1 - t)]) for t in np.linspace(0, 1, n)]
    # ---------------------------------------------------------------- 栅格化
    def proj(s, p):
        k = s.k
        return np.array([(p[0] - p[1]) * k, (p[0] + p[1]) * k / 2 - p[2] * k])
    def render(s, pad=3, outline=(14, 15, 14), pivot_world=None):
        """返回 RGBA（0–1 浮点）、发光蒙版、支点像素坐标（默认原点 (0,0,0) 的位置）。"""
        if not s.tris: return np.zeros((1, 1, 4)), np.zeros((1, 1)), (0, 0)
        pts = np.array([s.proj(p) for t in s.tris for p in t[:3]])
        mn = np.floor(pts.min(0)) - pad; mx = np.ceil(pts.max(0)) + pad
        W, H = int(mx[0] - mn[0]) + 1, int(mx[1] - mn[1]) + 1
        rgb = np.zeros((H, W, 3), np.float32); alpha = np.zeros((H, W), np.float32); glow = np.zeros((H, W), np.float32)
        depth = np.full((H, W), -1e9, np.float32)
        for (p0, p1, p2, t0, t1, t2, mat, fid) in s.tris:
            a, b, c = s.proj(p0) - mn, s.proj(p1) - mn, s.proj(p2) - mn
            n = np.cross(p1 - p0, p2 - p0); nl = np.linalg.norm(n)
            if nl < 1e-9: continue
            n = n / nl
            if n @ np.array([1, 1, 1.0]) < 0: n = -n                       # 朝镜头的那一面
            x0, y0 = int(max(0, math.floor(min(a[0], b[0], c[0])))), int(max(0, math.floor(min(a[1], b[1], c[1]))))
            x1, y1 = int(min(W - 1, math.ceil(max(a[0], b[0], c[0])))), int(min(H - 1, math.ceil(max(a[1], b[1], c[1]))))
            if x1 < x0 or y1 < y0: continue
            ys, xs = np.mgrid[y0:y1 + 1, x0:x1 + 1]
            px_ = xs + 0.5; py_ = ys + 0.5
            den = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
            if abs(den) < 1e-9: continue
            w0 = ((b[1] - c[1]) * (px_ - c[0]) + (c[0] - b[0]) * (py_ - c[1])) / den
            w1 = ((c[1] - a[1]) * (px_ - c[0]) + (a[0] - c[0]) * (py_ - c[1])) / den
            w2 = 1 - w0 - w1
            e = -1e-4
            m = (w0 >= e) & (w1 >= e) & (w2 >= e)
            if not m.any(): continue
            P = w0[..., None] * p0 + w1[..., None] * p1 + w2[..., None] * p2
            d = P.sum(-1) + 0.0005 * fid
            m &= d > depth[ys, xs]
            if not m.any(): continue
            uv = w0[..., None] * t0 + w1[..., None] * t1 + w2[..., None] * t2
            col, al, em = mat(uv[m], P[m], n, fid)
            if col is None: continue
            keep = al > 0.5
            yy, xx = ys[m][keep], xs[m][keep]
            rgb[yy, xx] = col[keep]; alpha[yy, xx] = 1; glow[yy, xx] = em[keep]; depth[yy, xx] = d[m][keep]
        if outline is not None:                                             # 描一圈深色外轮廓
            o = np.array(outline, np.float32) / 255
            a = alpha > 0
            edge = np.zeros_like(a)
            edge[1:] |= a[:-1]; edge[:-1] |= a[1:]; edge[:, 1:] |= a[:, :-1]; edge[:, :-1] |= a[:, 1:]
            edge &= ~a
            rgb[edge] = o; alpha[edge] = 1
        pv = s.proj(np.zeros(3) if pivot_world is None else np.array(pivot_world, float)) - mn
        return np.dstack([rgb, alpha]), glow, (pv[0], pv[1])

# ---------------------------------------------------------------- 材质
def H2(x, y, s):
    x = np.asarray(x, np.int64); y = np.asarray(y, np.int64)
    h = (x * 374761393 + y * 668265263 + s * 1442695041) & 0xffffffff
    h = ((h ^ (h >> 13)) * 1274126177) & 0xffffffff
    return ((h ^ (h >> 16)) & 0xffff) / 65535.0
def vn(x, y, s):
    x0 = np.floor(x); y0 = np.floor(y); fx = x - x0; fy = y - y0
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
    a = H2(x0, y0, s); b = H2(x0 + 1, y0, s); c = H2(x0, y0 + 1, s); d = H2(x0 + 1, y0 + 1, s)
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

def shade(n, ambient=0.38):
    """面的明暗：顶面最亮，左前面中等，右前面暗（和现有素材一样的受光方向）。"""
    return ambient + (1 - ambient) * max(0.0, float(n @ LIGHT))

def hexc(h): return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], np.float32) / 255

def solid(color, grit=0.12, seed=1, emissive=False, stain=None, rust=None):
    """纯色 + 颗粒 + 大块脏斑（+ 从上往下的锈痕）。"""
    c0 = hexc(color) if isinstance(color, str) else np.array(color, np.float32)
    def m(uv, P, n, fid):
        N = len(uv)
        k = shade(n) if not emissive else 1.0
        g = 1 + (H2((P[:, 0] * 97).astype(int) + (P[:, 2] * 131).astype(int), (P[:, 1] * 89).astype(int), seed) - 0.5) * 2 * grit
        blot = vn(P[:, 0] * 3 + P[:, 2] * 2.3, P[:, 1] * 3 + P[:, 2] * 1.7, seed + 3)
        g = g * (1 - 0.25 * (blot > 0.68))
        col = c0[None, :] * (k * g)[:, None]
        if rust is not None and n[2] < 0.5:                                # 竖面上从顶往下流的锈
            r = hexc(rust)
            streak = (vn(P[:, 0] * 18 + P[:, 1] * 18, P[:, 2] * 0.8, seed + 5) > 0.62)
            col = np.where(streak[:, None], col * 0.5 + r[None, :] * k * 0.5, col)
        return np.clip(col, 0, 1), np.ones(N), np.full(N, 1.0 if emissive else 0.0)
    return m

def glowing(color, k=1.0):
    c0 = hexc(color)
    def m(uv, P, n, fid):
        N = len(uv); return np.tile(np.minimum(1, c0 * k), (N, 1)), np.ones(N), np.ones(N)
    return m

def facade(wall, win_cols, lit=0.15, floor=0.33, bay=0.25, seed=1, shop_floor=False, ac=0.15, curtain=0.3, sign=None):
    """
    楼的立面：按真实尺寸铺窗格（floor 一层多高、bay 一开间多宽，单位格），楼层线、窗框、亮着的窗（有的半拉窗帘）、
    空调外机；shop_floor = 最底层是卷帘门 / 店面。顶面另给材质。
    """
    w0 = hexc(wall); wins = [hexc(c) for c in win_cols]
    def m(uv, P, n, fid):
        N = len(uv); k = shade(n)
        u, v = uv[:, 0], uv[:, 1]
        col = np.tile(w0, (N, 1)) * k
        em = np.zeros(N)
        if n[2] > 0.5:                                                     # 顶面：沥青屋顶，有积水和补丁
            g = vn(P[:, 0] * 4, P[:, 1] * 4, seed + 9)
            col = col * (0.8 + 0.3 * g)[:, None]
            col = np.where((g > 0.72)[:, None], col * 0.6, col)
            return np.clip(col, 0, 1), np.ones(N), em
        fl = np.floor(v / floor); bi = np.floor(u / bay)
        fu = (u / bay) % 1; fv = (v / floor) % 1
        grit = 1 + (H2((u * 61).astype(int), (v * 61).astype(int), seed) - 0.5) * 0.18
        stain = vn(u * 1.3 + fid * 7, v * 0.6, seed + 2)
        col = col * grit[:, None] * (1 - 0.22 * (stain > 0.66))[:, None]
        drip = vn(u * 9, v * 0.25, seed + 4) > 0.7
        col = np.where(drip[:, None], col * 0.82, col)                       # 雨水冲出来的竖印子
        slab = fv < 0.09
        col = np.where(slab[:, None], col * 1.35 + 0.01, col)                # 楼板外沿
        win = (fu > 0.22) & (fu < 0.78) & (fv > 0.3) & (fv < 0.85)
        if shop_floor:
            win &= fl > 0
        r = H2(bi.astype(int) + fid * 1000, fl.astype(int), seed + 11)
        on = win & (r < lit)
        dark = win & ~on
        col = np.where(dark[:, None], col * 0.32 + 0.004, col)
        pick = (H2(bi.astype(int), fl.astype(int), seed + 12) * len(wins)).astype(int) % len(wins)
        wc = np.array(wins)[pick] * (0.6 + 0.4 * H2(bi.astype(int), fl.astype(int), seed + 13))[:, None]
        cur = on & (fv > 0.3 + 0.55 * (H2(bi.astype(int), fl.astype(int), seed + 14) < curtain) * 0.5)  # 窗帘拉了一半
        col = np.where(on[:, None], np.where(cur[:, None], wc, wc * 0.45), col)
        em = np.where(on, 1.0, em)
        frame = win & ((np.abs(fu - 0.5) < 0.04))                            # 窗中梃
        col = np.where(frame[:, None], col * 0.5, col)
        acm = (fu > 0.28) & (fu < 0.62) & (fv > 0.12) & (fv < 0.28) & (H2(bi.astype(int), fl.astype(int), seed + 15) < ac) & (fl > 0)
        col = np.where(acm[:, None], np.tile(hexc("#5a5c58"), (N, 1)) * k * (1 + 0.3 * (fv > 0.24))[:, None], col)
        if shop_floor:
            sf = fl == 0
            shutter = sf & (fv > 0.12) & (fu > 0.06) & (fu < 0.94)
            col = np.where(shutter[:, None], np.tile(hexc("#3c3a36"), (N, 1)) * k * (0.85 + 0.25 * ((v * 40).astype(int) % 2))[:, None], col)
            litshop = sf & shutter & (H2(bi.astype(int), 0, seed + 16) < 0.35) & (fv > 0.5)
            col = np.where(litshop[:, None], np.tile(wins[0], (N, 1)) * 0.8, col); em = np.where(litshop, 1.0, em)
        if sign is not None:                                                 # 竖招牌（一条发光的字）
            su, sv0, sv1, sc = sign
            sg = (np.abs(u - su) < 0.06) & (v > sv0) & (v < sv1) & (fid == 2)
            seg = (((v - sv0) / 0.09).astype(int) % 2 == 0)
            col = np.where(sg[:, None], np.where(seg[:, None], np.tile(hexc(sc), (N, 1)), np.tile(hexc(sc), (N, 1)) * 0.35), col)
            em = np.where(sg & seg, 1.0, em)
        return np.clip(col, 0, 1), np.ones(N), em
    return m

def stripes(c1, c2, period=0.25, axis=0, seed=1):
    """条纹（遮雨棚、警示条）：沿 u 或 v 交替两种颜色，旧、脏。"""
    a, b = hexc(c1), hexc(c2)
    def m(uv, P, n, fid):
        N = len(uv); k = shade(n)
        t = uv[:, axis] / period
        sel = (np.floor(t) % 2 == 0)
        col = np.where(sel[:, None], a, b) * k
        g = vn(uv[:, 0] * 6, uv[:, 1] * 6, seed)
        col = col * (0.8 + 0.3 * g)[:, None]
        col = np.where((vn(uv[:, 0] * 20, uv[:, 1] * 3, seed + 1) > 0.75)[:, None], col * 0.6, col)   # 水渍
        return np.clip(col, 0, 1), np.ones(N), np.zeros(N)
    return m

def screen(color, seed=1, static=False):
    """显像管 / 屏幕：发光，有扫描线；static = 雪花。"""
    c0 = hexc(color)
    def m(uv, P, n, fid):
        N = len(uv)
        sl = 0.75 + 0.25 * ((np.floor(P[:, 2] * 64) % 2) == 0)
        if static:
            sn = H2((P[:, 0] * 211).astype(int) + (P[:, 1] * 197).astype(int), (P[:, 2] * 223).astype(int), seed)
            col = np.tile(np.array([0.75, 0.72, 0.78]), (N, 1)) * sn[:, None] * sl[:, None]
        else:
            g = vn(uv[:, 0] * 5, uv[:, 1] * 5, seed)
            col = np.tile(c0, (N, 1)) * (0.55 + 0.45 * g)[:, None] * sl[:, None]
        return np.clip(col, 0, 1), np.ones(N), np.ones(N)
    return m

def to_png_array(rgba):
    return (np.clip(rgba, 0, 1) * 255).astype(np.uint8)
