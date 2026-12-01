"""
（第一版海报，现在只当工具库用：背景、撕纸、贴纸描边、勒索信拼贴字、斜条、星星。新版海报见 poster_gen.py。）
选择界面（AI 协议 / 义体三选一）左边的海报，画风参考《女神异闻录 5》：
底色是这个 AI 的颜色，后面放射状的光芒、斜着切进来的黑色大块（边上是网点渐变），一张撕开的白纸垫在人物后面，
人物（ai_gen.py 的同一个模型，放大渲染）描粗黑边、再套一圈白边，像剪下来贴上去的贴纸；
名字用「勒索信」式的拼贴字：一个字一个方块，黑底白字、白底黑字、彩底黑字轮着来，各自歪一点。

输出到 Assets/StreamingAssets/Channel/：
    poster_<id>.png     六个 AI 的海报（270×400，界面里按整数倍放大）
    poster_clinic.png   义体诊所的海报（义体三选一用）
用法：python Tools/poster_gen.py [输出目录]   （需要中文字体：Noto Sans CJK，见 FONT_* 的路径）
"""
import math, os, sys, glob
import numpy as np
from PIL import Image, ImageDraw, ImageFont

_argv = sys.argv[:]; sys.argv = sys.argv[:1]           # ai_gen 也读命令行参数，导入时先藏起来
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ai_gen as A
sys.argv = _argv

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "StreamingAssets", "Channel")
PW, PH = 270, 400
INK = np.array([12, 10, 14]) / 255; PAPER = np.array([246, 240, 232]) / 255

def find_font(names):
    for n in names:
        hits = glob.glob(f"/usr/share/fonts/**/{n}", recursive=True) + glob.glob(f"C:/Windows/Fonts/{n}")
        if hits: return hits[0]
    raise SystemExit("找不到字体：" + ", ".join(names))
FONT_BLACK = find_font(["NotoSansCJK-Black.ttc", "msyhbd.ttc"])
FONT_SERIF = find_font(["NotoSerifCJK-Bold.ttc", "simsun.ttc"])
FONT_LATIN = find_font(["DejaVuSans-Bold.ttf", "arialbd.ttf"])
def font(path, size, idx=2):
    try: return ImageFont.truetype(path, size, index=idx if path.endswith(".ttc") else 0)
    except Exception: return ImageFont.truetype(path, size)

POSTERS = {   # id: (海报底色, 编号, 中文名, 英文名, 人物渲染 k, 取景：(上沿 z, 下沿 z), 人物横向偏移)
    "nihime": ("#ff4fd8", 1, "霓姬", "NEON HIME", 180, (3.0, 1.45), 6),
    "forgeheart": ("#ff7a2e", 2, "熔心", "FORGEHEART", 160, (3.05, 1.3), 4),
    "doorman": ("#ffcf3a", 3, "门客", "DOORMAN", 160, (3.18, 1.45), -4),
    "serpent": ("#c8d84a", 4, "蛇母", "SERPENT MOTHER", 166, (2.95, 1.3), 4),
    "mirror": ("#c8343e", 5, "镜", "MIRROR", 178, (2.95, 1.45), 0),
    "timeslit": ("#c07af0", 6, "时隙", "TIMESLIT", 146, (3.22, 1.25), 0),
}

def hexc(h): return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], np.float32) / 255
def dilate(m, r):
    out = m.copy()
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            if dx * dx + dy * dy <= r * r + 0.5: out |= np.roll(np.roll(m, dy, 0), dx, 1)
    return out

# ---------------------------------------------------------------- 背景
def background(col, seed):
    rng = np.random.default_rng(seed)
    ys, xs = np.mgrid[0:PH, 0:PW].astype(np.float32)
    c = hexc(col); img = np.tile(c, (PH, PW, 1))
    # 放射状的光芒：从人物后面散开，一条亮一条暗
    cx, cy = PW * 0.62, PH * 0.36
    ang = np.arctan2(ys - cy, xs - cx); k = (np.floor((ang + math.pi) / (2 * math.pi) * 22) % 2) == 0
    img[k] = c * 0.8
    # 斜着切进来的黑色大块，边上网点渐变
    d = (ys - (PH * 0.6 - (xs - PW * 0.5) * 0.42))                     # >0 在线下面
    img[d > 22] = INK
    sp = 6; gx = (xs % sp) - sp / 2 + 0.5; gy = (ys % sp) - sp / 2 + 0.5
    band = (d > -30) & (d <= 22)
    rad = np.clip((d + 30) / 52, 0, 1) * sp * 0.62
    img[band & (gx * gx + gy * gy < rad * rad)] = INK
    # 右上角一条细的黑色斜纹 + 左上一块彩色网点
    d2 = ys - (40 + (xs - PW) * -0.42)
    img[(np.abs(d2) < 4)] = INK
    d3 = np.hypot(xs - 30, ys - 70); rad3 = np.clip(1 - d3 / 70, 0, 1) * 2.2
    g2x = (xs % 5) - 2; g2y = (ys % 5) - 2
    img[(g2x * g2x + g2y * g2y < rad3 * rad3)] = c * 0.6
    return img

def torn_paper(cx, cy, w, h, seed, ang=-0.12):
    """一张撕开的纸：多边形，边上锯齿。"""
    rng = np.random.default_rng(seed); pts = []
    ca, sa = math.cos(ang), math.sin(ang)
    corners = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    for i in range(4):
        (x0, y0), (x1, y1) = corners[i], corners[(i + 1) % 4]
        n = 9
        for j in range(n):
            q = j / n; x = x0 + (x1 - x0) * q; y = y0 + (y1 - y0) * q
            j_ = rng.uniform(-5, 5) if j % 2 else rng.uniform(-1, 1)
            nx, ny = (y1 - y0), -(x1 - x0); L = math.hypot(nx, ny); x += nx / L * j_; y += ny / L * j_
            pts.append((cx + x * ca - y * sa, cy + x * sa + y * ca))
    return pts

def poly_mask(pts):
    im = Image.new("L", (PW, PH), 0); ImageDraw.Draw(im).polygon(pts, fill=255); return np.array(im) > 0

def star(draw, x, y, r, fill):
    pts = []
    for i in range(8):
        a = i * math.pi / 4 - math.pi / 2; rr = r if i % 2 == 0 else r * 0.32
        pts.append((x + rr * math.cos(a), y + rr * math.sin(a)))
    draw.polygon(pts, fill=fill)

# ---------------------------------------------------------------- 人物
def figure(name, k, frame):
    fn, main = A.CHARS[name]
    f = A.Fig(k); fn(f, 0.0)
    img, gl, mn, size = A.render(f, main, scan=1.0, inner=0.08)
    top = f.m.proj(A.W((0, 0, frame[0])))[1] - mn[1]; bot = f.m.proj(A.W((0, 0, frame[1])))[1] - mn[1]
    img = img[max(0, int(top)):int(bot)]
    rgb = img[..., :3]; a = img[..., 3] > 0
    lum = rgb @ np.array([0.3, 0.55, 0.15])
    rgb = np.where((lum < 0.16)[..., None] & a[..., None], INK, rgb)                    # 暗部压成墨黑
    rgb = np.clip((rgb - 0.5) * 1.12 + 0.52, 0, 1)                                       # 对比拉高一点
    return rgb, a

def sticker(rgb, a, ink=2, white=3):
    """描粗黑边，外面再套一圈白边。"""
    pad = ink + white + 2
    H, Wd = a.shape
    R = np.zeros((H + pad * 2, Wd + pad * 2, 3)); M = np.zeros((H + pad * 2, Wd + pad * 2), bool)
    R[pad:pad + H, pad:pad + Wd] = rgb; M[pad:pad + H, pad:pad + Wd] = a
    m1 = dilate(M, ink); m2 = dilate(m1, white)
    out = np.zeros(R.shape); out[m2] = PAPER; out[m1] = INK; out[M] = R[M]
    return out, m2

def paste(img, src, msk, x, y, angle=0.0):
    """把 src（带蒙版）贴到 img 的 (x, y)（左上角），可以先转一个角度（最近邻，保持像素）。"""
    if angle:
        rgba = np.dstack([src, msk.astype(np.float32)])
        pil = Image.fromarray((rgba * 255).astype(np.uint8)).rotate(angle, Image.NEAREST, expand=True)
        arr = np.array(pil).astype(np.float32) / 255; src, msk = arr[..., :3], arr[..., 3] > 0.5
    H, Wd = msk.shape
    for yy in range(H):
        ty = y + yy
        if not 0 <= ty < PH: continue
        x0 = max(0, x); x1 = min(PW, x + Wd)
        if x1 <= x0: continue
        m = msk[yy, x0 - x:x1 - x]
        img[ty, x0:x1][m] = src[yy, x0 - x:x1 - x][m]
    return src.shape

# ---------------------------------------------------------------- 字
def glyph(ch, size, fg, bg, fnt, angle, pad=3):
    """一个「勒索信」字块：方块底 + 字，转一个小角度。返回 RGBA 数组。"""
    f = font(fnt, size)
    l, t, r, b = f.getbbox(ch)
    w, h = r - l + pad * 2, b - t + pad * 2
    im = Image.new("RGBA", (w, h), tuple(int(v * 255) for v in bg) + (255,))
    d = ImageDraw.Draw(im); d.fontmode = "1"
    d.text((pad - l, pad - t), ch, font=f, fill=tuple(int(v * 255) for v in fg) + (255,))
    im = im.rotate(angle, Image.NEAREST, expand=True)
    return np.array(im).astype(np.float32) / 255

def ransom(img, text, x, y, size, col, seed, fonts=None, gap=-2, styles=None):
    rng = np.random.default_rng(seed); cx = x
    fonts = fonts or [FONT_BLACK, FONT_SERIF, FONT_BLACK]
    styles = styles or [(PAPER, INK), (INK, PAPER), (INK, col)]
    for i, ch in enumerate(text):
        if ch == " ": cx += size // 3; continue
        fg, bg = styles[(i + int(seed)) % len(styles)]
        sz = int(size * rng.uniform(0.85, 1.1))
        g = glyph(ch, sz, fg, bg, fonts[(i + int(seed)) % len(fonts)], rng.uniform(-8, 8))
        # 黑色投影
        sh = g[..., 3] > 0.5
        paste(img, np.tile(INK, sh.shape + (1,)), sh, cx + 3, y + int(rng.uniform(-3, 3)) + 3)
        paste(img, g[..., :3], sh, cx, y + int(rng.uniform(-3, 3)))
        cx += g.shape[1] + gap
    return cx

def text(img, s, x, y, size, col, fnt=None, angle=0.0):
    f = font(fnt or FONT_LATIN, size)
    l, t, r, b = f.getbbox(s); w, h = r - l + 2, b - t + 2
    im = Image.new("RGBA", (w, h), (0, 0, 0, 0)); d = ImageDraw.Draw(im); d.fontmode = "1"
    d.text((1 - l, 1 - t), s, font=f, fill=tuple(int(v * 255) for v in col) + (255,))
    arr = np.array(im.rotate(angle, Image.NEAREST, expand=True)).astype(np.float32) / 255
    paste(img, arr[..., :3], arr[..., 3] > 0.5, x, y)

def ribbon(img, x, y, w, h, col, angle):
    """一条斜着的色带（平行四边形）。"""
    im = Image.new("L", (PW, PH), 0); ca, sa = math.cos(angle), math.sin(angle)
    pts = [(x, y), (x + w * ca, y + w * sa), (x + w * ca - h * sa + 8, y + w * sa + h * ca), (x - h * sa + 8, y + h * ca)]
    ImageDraw.Draw(im).polygon(pts, fill=255); m = np.array(im) > 0; img[m] = col

# ---------------------------------------------------------------- 海报
def frame_border(img, col):
    img[:3] = INK; img[-3:] = INK; img[:, :3] = INK; img[:, -3:] = INK
    img[3:4, 3:-3] = col * 0.6; img[-4:-3, 3:-3] = col * 0.6

def poster(pid):
    colh, no, zh, en, k, frame, dx = POSTERS[pid]
    col = hexc(colh); img = background(colh, no)
    # 白纸 + 黑影
    paper = torn_paper(PW * 0.6, PH * 0.36, PW * 0.7, PH * 0.48, no)
    sh = poly_mask([(x + 7, y + 7) for x, y in paper]); img[sh] = INK
    img[poly_mask(paper)] = PAPER
    # 纸上一层浅浅的网点
    ys, xs = np.mgrid[0:PH, 0:PW]; pm = poly_mask(paper)
    img[pm & ((xs + ys) % 7 == 0) & ((xs - ys) % 7 == 0)] = col * 0.35 + PAPER * 0.65
    # 人物
    rgb, a = figure(pid, k, frame)
    st, m = sticker(rgb, a)
    fx = int(PW * 0.53 - st.shape[1] / 2) + dx; fy = 26
    paste(img, st, m, fx, fy, angle=-5)
    # 顶上的斜条：频道名 + 编号
    ribbon(img, -10, 12, 196, 38, INK, -0.1)
    text(img, "GHOST CHANNEL", 8, 13, 11, PAPER, angle=5.7)
    text(img, f"NO.{no:02d}", 140, 2, 13, col, angle=5.7)
    text(img, "幽灵频道", 10, 29, 14, col, FONT_BLACK, angle=5.7)
    # 名字：勒索信拼贴
    end = ransom(img, zh, 14, PH - 118, 50 if len(zh) > 1 else 58, col, no)
    ransom(img, en, 14, PH - 56, 15, col, no + 3, fonts=[FONT_LATIN], gap=-1, styles=[(PAPER, INK), (INK, PAPER), (INK, col), (PAPER, INK)])
    # 几颗星
    im = Image.fromarray((img * 255).astype(np.uint8)); d = ImageDraw.Draw(im)
    rng = np.random.default_rng(no)
    for (x, y, r) in ((PW - 30, 120, 11), (end + 16, PH - 96, 9), (PW - 52, PH - 40, 7)):
        star(d, x + 2, y + 2, r, (12, 10, 14)); star(d, x, y, r, (246, 240, 232))
    img = np.array(im).astype(np.float32) / 255
    frame_border(img, col)
    return img

def clinic_poster():
    """义体诊所：一只托起来的义体手（石墨骨架 + 瓷白手背甲 + 琥珀色指示灯），后面一个大大的十字。"""
    colh = "#ffb347"; col = hexc(colh); img = background(colh, 9)
    ys, xs = np.mgrid[0:PH, 0:PW]
    cross = ((np.abs(xs - 150) < 22) & (np.abs(ys - 150) < 80)) | ((np.abs(xs - 150) < 80) & (np.abs(ys - 150) < 22))
    img[np.roll(np.roll(cross, 6, 0), 6, 1)] = INK; img[cross] = PAPER
    f = A.Fig(200)
    GR = A.mat("#3a3640", 0.95); POR = A.mat("#f0e8e0", 1.05, 0.5); LED = A.mat("#ffb347", glow=True)
    f.tube([(0.0, 0.0, 0.0), (0.02, 0.05, 0.62)], [0.09, 0.075], GR, 12)                 # 前臂骨架
    for i in range(5): f.ring((0.01, 0.02 + i * 0.008, 0.08 + i * 0.12), 0.085 - i * 0.003, 0.012, POR, n=16)
    f.tube([(0.07, 0.07, 0.05), (0.06, 0.1, 0.55)], 0.018, LED, 5)
    f.quad((-0.06, 0.09, 0.15), (0.06, 0.1, 0.15), (0.05, 0.1, 0.5), (-0.05, 0.09, 0.5), POR)   # 前臂甲片
    f.ell((0.02, 0.05, 0.66), (0.06,) * 3, GR, 10)
    A.hand(f, (0.02, 0.06, 0.68), (0.0, 0.15, 1.0), POR, 2.2, 1.25, 0.15)
    for x in (-0.03, 0.0, 0.03, 0.06): f.ell((x - 0.01, 0.1, 0.83), (0.012,) * 3, LED, 5)
    for s in (-1, 1): f.tube(A.curve([(0.05 * s, -0.05, 0.05), (0.18 * s, -0.08, -0.1), (0.25 * s, -0.05, -0.3)]), 0.02, GR, 6)
    rgb, gl, mn, size = A.render(f, colh, scan=1.0)
    a = rgb[..., 3] > 0; r = rgb[..., :3]
    lum = r @ np.array([0.3, 0.55, 0.15]); r = np.where((lum < 0.16)[..., None] & a[..., None], INK, r)
    st, m = sticker(r, a)
    paste(img, st, m, int(PW * 0.5 - st.shape[1] / 2) + 6, 22, angle=-10)
    ribbon(img, -10, 12, 196, 38, INK, -0.1)
    text(img, "RIPPERDOC", 8, 13, 11, PAPER, angle=5.7)
    text(img, "NO.00", 140, 2, 13, col, angle=5.7)
    text(img, "积水区 · 后巷", 10, 29, 14, col, FONT_BLACK, angle=5.7)
    end = ransom(img, "义体诊所", 12, PH - 112, 44, col, 2)
    ransom(img, "CYBERWARE", 14, PH - 56, 15, col, 5, fonts=[FONT_LATIN], gap=-1, styles=[(PAPER, INK), (INK, PAPER), (INK, col), (PAPER, INK)])
    im = Image.fromarray((img * 255).astype(np.uint8)); d = ImageDraw.Draw(im)
    for (x, y, r_) in ((PW - 30, 70, 10), (PW - 44, PH - 40, 7)):
        star(d, x + 2, y + 2, r_, (12, 10, 14)); star(d, x, y, r_, (246, 240, 232))
    img = np.array(im).astype(np.float32) / 255
    frame_border(img, col)
    return img

# 直接运行这个文件不再出图（会覆盖新版海报），出图请用 poster_gen.py
