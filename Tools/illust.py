"""
海报用的「插画渲染」：和游戏里的等距斜俯视不同，这里是正面、略微俯视的镜头，可以让人物侧转（yaw）、整张图歪一点（roll）。
上色按动漫的赛璐璐：每个部件只有亮、暗两档（加一点高光），暗部偏这个 AI 的深色；粗黑外轮廓、内线（前后错开的地方 + 不同部件的交界），
背光那一侧描一道主色的轮廓光；会发光的部件再晕开一圈。
"""
import math, os, sys
import numpy as np
from PIL import Image, ImageFilter

_argv = sys.argv[:]; sys.argv = sys.argv[:1]
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ai_gen as A
sys.argv = _argv
hexc = A.hexc

def nrm(v): v = np.array(v, float); return v / (np.linalg.norm(v) + 1e-9)

class Cam:
    """yaw：人物往右转多少度（正数露出左脸）；pitch：镜头在上面往下看多少度。"""
    def __init__(s, k, yaw=0.0, pitch=8.0, light=(-0.55, 0.6, 0.6), persp=3.2, ref=0.3):
        s.k = k; y = math.radians(yaw); p = math.radians(pitch); s.D = persp; s.ref = ref
        s.R = np.array([[math.cos(y), -math.sin(y), 0], [math.sin(y), math.cos(y), 0], [0, 0, 1.0]])
        s.view = np.array([0, math.cos(p), math.sin(p)]); s.cp, s.sp = math.cos(p), math.sin(p)
        s.light = nrm(light)
    def install(s):
        A.W = lambda q: s.R @ np.asarray(q, float)          # Fig 搭模型时经过 W：在这里转身
        A.LIGHT_C = s.light; A.VIEW = s.view
    def proj(s, p):
        """带一点透视：离镜头近的东西大一些（伸向镜头的手更有冲击力）。"""
        sc = s.D / max(0.5, s.D - (p @ s.view - s.ref)) if s.D else 1.0
        return np.array([p[0] * s.k * sc, -(p[2] * s.cp - p[1] * s.sp) * s.k * sc])

def fig(cam):
    cam.install()
    f = A.Fig(cam.k)
    f.m.proj = cam.proj
    return f

def raster(m, cam, W_, H_, origin):
    """origin：世界原点在图上的像素位置。"""
    Wd, H = W_, H_
    buf = np.zeros((H, Wd, 3), np.float32); alpha = np.zeros((H, Wd), bool); glow = np.zeros((H, Wd), np.float32)
    depth = np.full((H, Wd), -1e9, np.float32); nx = np.zeros((H, Wd), np.float32)
    off = np.array(origin, float)
    for (p0, p1, p2, t0, t1, t2, mt, fid) in m.tris:
        a, b, c = cam.proj(p0) + off, cam.proj(p1) + off, cam.proj(p2) + off
        n = np.cross(p1 - p0, p2 - p0); nl = np.linalg.norm(n)
        if nl < 1e-12: continue
        n = n / nl
        if n @ cam.view < 0: n = -n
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
        d = P @ cam.view
        msk &= d > depth[ys, xs]
        if not msk.any(): continue
        uv = w0[..., None] * t0 + w1[..., None] * t1 + w2[..., None] * t2
        col, al, em = mt(uv[msk], P[msk], n, fid)
        yy, xx = ys[msk], xs[msk]
        buf[yy, xx] = col; alpha[yy, xx] = True; glow[yy, xx] = em; depth[yy, xx] = d[msk]; nx[yy, xx] = n[0]
    return buf, alpha, glow, depth, nx

def dilate(m, r):
    out = m.copy()
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            if dx * dx + dy * dy <= r * r + 0.5: out |= np.roll(np.roll(m, dy, 0), dx, 1)
    return out

def blur2d(x, r, passes=3):
    """近似高斯模糊：横竖各做几遍盒式模糊（只用 numpy）。"""
    for _ in range(passes):
        for ax in (0, 1):
            c = np.cumsum(np.pad(x, [(r + 1, r) if i == ax else (0, 0) for i in range(2)], mode="edge"), axis=ax)
            x = (np.take(c, range(2 * r + 1, c.shape[ax]), axis=ax) - np.take(c, range(0, c.shape[ax] - 2 * r - 1), axis=ax)) / (2 * r + 1)
    return x

INK = hexc("#100c14")
SHADE = {}            # 某种底色的暗部单独指定（皮肤的暗部要偏粉、偏暖，不能发灰）

def cel(f, cam, size, origin, main, shade_tint, light_col=None, rim_col=None, thr=0.47, line=2, outline=4, inner=0.035):
    """赛璐璐上色。返回 RGBA（0–1）、发光层、深度图。"""
    W_, H_ = size
    buf, a, glow, depth, nx = raster(f.m, cam, W_, H_, origin)
    t, pal = buf[..., 0], buf[..., 1].round().astype(int)
    # 明暗先在同一个部件里糊一下再分档：平面三角形拼出来的台阶状明暗交界变成顺滑的弧线
    r_ = max(2, int(cam.k * 0.012))
    tb = np.zeros_like(t)
    for i in np.unique(pal[a]):
        m = (pal == i) & a
        num = blur2d(np.where(m, t, 0).astype(np.float32), r_)
        den = blur2d(m.astype(np.float32), r_)
        tb[m] = (num[m] / np.maximum(den[m], 1e-3))
    t = np.where(a, tb, t)
    tint = hexc(shade_tint); c_main = hexc(main)
    col = np.zeros((H_, W_, 3), np.float32)
    for i, h in enumerate(A.PAL):
        m = (pal == i) & a
        if not m.any(): continue
        base = hexc(h)
        lit = np.minimum(1, base * 1.02)
        shd = hexc(SHADE[h]) if h in SHADE else base * 0.55 + tint * 0.45 * (0.6 + 0.4 * base.max())
        hi = base * 0.55 + A.WARM * 0.45
        tt = t[m]
        cc = np.where((tt >= thr)[:, None], lit, shd)
        cc = np.where((tt >= 0.9)[:, None], hi, cc)
        col[m] = cc
    g = (glow > 0.5) & a
    for i, h in enumerate(A.PAL):
        m = g & (pal == i)
        if m.any(): col[m] = hexc(h) * 0.5 + A.WARM * 0.5
    # 内线：前后错开（后面那块描线）+ 不同部件交界
    ln = np.zeros_like(a)
    for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        nb = np.roll(np.roll(depth, dy, 0), dx, 1); na = np.roll(np.roll(a, dy, 0), dx, 1); npal = np.roll(np.roll(pal, dy, 0), dx, 1)
        ln |= a & na & (nb - depth > inner)
        ln |= a & na & (npal != pal) & (nb > depth) & ~g
    if line > 1: ln = dilate(ln, line - 1) & a
    col[ln & ~g] = INK * 0.9 + col[ln & ~g] * 0.1
    # 轮廓光：背光（右）那一侧，贴着外轮廓几像素
    rc = hexc(rim_col or main)
    r = max(2, int(cam.k * 0.012))
    right_edge = a & ~np.roll(a, -r, 1) & ~ln
    col[right_edge & ~g] = col[right_edge & ~g] * 0.25 + rc * 0.75
    # 外轮廓
    edge = dilate(a, outline) & ~a
    out = np.zeros((H_, W_, 4), np.float32)
    out[a, :3] = col[a]; out[a, 3] = 1
    out[edge, :3] = INK; out[edge, 3] = 1
    gl = np.zeros((H_, W_, 4), np.float32); gl[g, :3] = col[g]; gl[g, 3] = 1
    return out, gl, depth, a

def bloom(img, gl, radius=6, amount=0.9):
    """发光部件晕开一圈（叠加）。"""
    g = Image.fromarray((gl * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(radius))
    ga = np.array(g).astype(np.float32) / 255
    out = img.copy(); out[..., :3] = np.clip(out[..., :3] + ga[..., :3] * ga[..., 3:4] * amount, 0, 1)
    out[..., 3] = np.maximum(out[..., 3], ga[..., 3] * 0.0)
    return out

# ---------------------------------------------------------------- 动漫脸
def anime_head(f, c, R, M, jaw=0.48, chin_fwd=0.12, n=28):
    """动漫脸型的头：上半是球，下半往下巴收窄、往前一点。c：头的中心（局部坐标），R：半径。"""
    c = np.array(c, float)
    def P(th, ph):
        s_ = max(0.0, (th - math.pi * 0.5) / (math.pi * 0.5))
        sx = 1 - jaw * s_ ** 1.6
        x = R * math.sin(th) * math.cos(ph) * sx
        y = R * math.sin(th) * math.sin(ph) * (1 - 0.15 * s_) + R * chin_fwd * s_ ** 2
        z = R * math.cos(th) * (1 + 0.18 * s_)
        return c + np.array([x, y, z])
    h = n // 2
    for i in range(n):
        for j in range(h):
            t0, t1 = math.pi * j / h, math.pi * (j + 1) / h
            p0, p1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            f.tri(P(t0, p0), P(t1, p0), P(t1, p1), M); f.tri(P(t0, p0), P(t1, p1), P(t0, p1), M)

def strand(f, root, ctrl, w, M, flat=0.35, n=6):
    """一缕尖头的发束：root 起点，ctrl 后面几个控制点（相对 root），w 根部宽度。"""
    pts = A.curve([np.array(root, float)] + [np.array(root, float) + np.array(c, float) for c in ctrl], 6)
    L = len(pts); rr = [w * (1 - i / (L - 1)) ** 0.8 + 0.002 for i in range(L)]
    f.tube(pts, rr, M, n, flat=flat)

def eye(img, cam, origin, p, k, iris, look=(0, 0), wink=False, side=1, size=1.0, lash="#100c14", yaw_squash=1.0):
    """动漫眼睛（画在图上）：上眼线、虹膜（上暗下亮）、瞳孔、两个高光、下眼线。wink：闭成一道弯线。"""
    from PIL import ImageDraw
    x, y = cam.proj(np.asarray(p, float)) + origin
    w = k * 0.062 * size * yaw_squash; h = k * 0.07 * size
    im = Image.fromarray((img * 255).astype(np.uint8)); d = ImageDraw.Draw(im)
    lc = tuple(int(v * 255) for v in hexc(lash)) + (255,)
    lw = max(2, int(k * 0.011))
    if wink:
        d.arc([x - w, y - h * 0.2, x + w, y + h * 0.9], 200, 340, fill=lc, width=lw)
        d.line([x + side * w * 0.95, y + h * 0.15, x + side * w * 1.25, y - h * 0.1], fill=lc, width=lw)
    else:
        ic = hexc(iris)
        # 眼白
        d.ellipse([x - w, y - h * 0.75, x + w, y + h * 0.85], fill=(250, 244, 240, 255))
        # 虹膜：上暗下亮
        ix, iy = x + look[0] * w * 0.3, y + look[1] * h * 0.2
        iw, ih = w * 0.72, h * 0.82
        for q in range(int(ih * 2)):
            yy = iy - ih + q; tq = q / (ih * 2)
            cc = ic * (0.35 + 0.75 * tq) + A.WARM * 0.15 * tq
            xr = iw * math.sqrt(max(0, 1 - ((yy - iy) / ih) ** 2))
            d.line([ix - xr, yy, ix + xr, yy], fill=tuple(int(min(1, v) * 255) for v in cc) + (255,))
        d.ellipse([ix - iw * 0.45, iy - ih * 0.5, ix + iw * 0.45, iy + ih * 0.45], fill=tuple(int(v * 255) for v in ic * 0.25) + (255,))
        d.ellipse([ix - iw * 0.62, iy - ih * 0.72, ix - iw * 0.05, iy - ih * 0.12], fill=(255, 252, 248, 255))
        d.ellipse([ix + iw * 0.2, iy + ih * 0.3, ix + iw * 0.5, iy + ih * 0.6], fill=(255, 252, 248, 230))
        # 上眼线（粗、两头翘）+ 下眼线
        d.arc([x - w * 1.12, y - h * 0.92, x + w * 1.12, y + h * 1.1], 195, 345, fill=lc, width=lw + 2)
        d.line([x + side * w * 1.0, y - h * 0.35, x + side * w * 1.32, y - h * 0.62], fill=lc, width=lw)
        d.arc([x - w * 0.8, y - h * 0.6, x + w * 0.8, y + h * 0.95], 40, 140, fill=lc, width=max(1, lw - 1))
    return np.array(im).astype(np.float32) / 255

def brow(img, cam, origin, p, k, side=1, angle=0.0, col="#100c14", size=1.0):
    from PIL import ImageDraw
    x, y = cam.proj(np.asarray(p, float)) + origin
    im = Image.fromarray((img * 255).astype(np.uint8)); d = ImageDraw.Draw(im)
    w = k * 0.06 * size; a = math.radians(angle) * side
    pts = [(x - w * math.cos(a), y + w * math.sin(a) * side), (x + w * math.cos(a), y - w * math.sin(a) * side)]
    d.line(pts, fill=tuple(int(v * 255) for v in hexc(col)) + (255,), width=max(2, int(k * 0.01)))
    return np.array(im).astype(np.float32) / 255

def mouth(img, cam, origin, p, k, kind="smile", col="#7a2a40"):
    from PIL import ImageDraw
    x, y = cam.proj(np.asarray(p, float)) + origin
    im = Image.fromarray((img * 255).astype(np.uint8)); d = ImageDraw.Draw(im)
    w = k * 0.035; lc = tuple(int(v * 255) for v in hexc(col)) + (255,)
    if kind == "smile":
        d.chord([x - w, y - w * 0.5, x + w, y + w * 0.9], 0, 180, fill=lc)
        d.chord([x - w * 0.6, y + w * 0.1, x + w * 0.6, y + w * 0.8], 0, 180, fill=(232, 120, 140, 255))
    elif kind == "line":
        d.line([x - w * 0.7, y, x + w * 0.7, y + w * 0.1], fill=lc, width=max(2, int(k * 0.007)))
    return np.array(im).astype(np.float32) / 255
