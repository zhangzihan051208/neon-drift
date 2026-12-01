"""六个 AI 在海报上的半身像：每个人一个符合性格的姿势。坐标和全息像的模型一样（a 向右、f 朝镜头、u 向上，头在 u≈2.6）。"""
from illust import *
M_ = A.mat

def rotmat(axis, ang):
    a = math.radians(ang); c, s = math.cos(a), math.sin(a)
    if axis == "f": return np.array([[c, 0, -s], [0, 1, 0], [s, 0, c]])      # 绕朝镜头的轴：歪头
    if axis == "u": return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])      # 绕竖轴：转头
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])                     # 绕左右轴：点头

class Group:
    """一组部件绕同一个点转（歪头、抬手）。p() 把局部点变换过去。"""
    def __init__(s, pivot, *rots):
        s.c = np.array(pivot, float); s.R = np.eye(3)
        for ax, ang in rots: s.R = rotmat(ax, ang) @ s.R
    def p(s, q): return s.c + s.R @ (np.asarray(q, float) - s.c)
    def ps(s, qs): return [s.p(q) for q in qs]

def finger(f, base, d, L, r, M, bend=0.0, up=(0, 1, 0)):
    """一根手指：三节，bend 往掌心弯（0 伸直，1 握拳）。"""
    d = nrm(d); up = nrm(np.cross(np.cross(d, up), d)) if abs(np.dot(nrm(up), d)) < 0.95 else np.array([0, 0, 1.0])
    pts = [np.array(base, float)]; dd = d.copy()
    for seg, ln in enumerate((0.45, 0.32, 0.23)):
        ang = bend * 1.1
        dd = nrm(dd * math.cos(ang) - up * math.sin(ang)) if seg > 0 or bend > 0 else dd
        pts.append(pts[-1] + dd * L * ln)
    f.tube(A.curve(pts, 3), [r, r * 0.9, r * 0.8, r * 0.7], M, 8)
    f.ell(pts[-1], (r * 0.7,) * 3, M, 6)

def palm(f, wrist, d, side_v, M, w=0.045, L=0.055, thick=0.018):
    """手掌：一块扁的椭球。d：手指方向，side_v：从小指指向食指的方向。"""
    d = nrm(d); sv = nrm(side_v); nv = nrm(np.cross(d, sv))
    c = np.array(wrist, float) + d * L * 0.5
    # 用一个扁盒子近似：两片四边形 + 侧面，用 tube 扫一个扁截面
    f.tube([c - d * L * 0.5, c + d * L * 0.5], [w * 0.85, w], M, 10, flat=thick / w)
    return c, d, sv, nv

# ================================================================ 霓姬：偶像的比 V 眨眼
def nihime(cam):
    f = fig(cam)
    SHADE.update({"#f6dce6": "#eaa6c0", "#ee4fa6": "#b0287a", "#5c3a6c": "#3a2048", "#3a1d44": "#24102c", "#c9b8d6": "#8a7aa0", "#2a1730": "#170a1c"})
    SK = M_("#f6dce6", 1.3); HR = M_("#ee4fa6", 1.0, 0.5)
    SUIT = M_("#3a1d44", 0.95); JK = M_("#5c3a6c", 1.0); MET = M_("#c9b8d6", 1.0)
    NEON = M_("#ff5fd0", glow=True); GOLD = M_("#ffc46a", glow=True); GLOVE = M_("#2a1730", 0.95)
    # 上身（略往前探、往她的右边歪一点）
    body = Group((0, 0, 1.9), ("f", -4), ("u", 0))
    def L(z, ra, rf, cf=0.0): return (z, ra, rf, 0, cf)
    pts = [L(1.5, 0.13, 0.1), L(1.8, 0.125, 0.095), L(1.92, 0.12, 0.092), L(2.06, 0.158, 0.115, 0.01), L(2.2, 0.175, 0.105), L(2.3, 0.14, 0.085), L(2.36, 0.07, 0.06)]
    # lathe 不能直接变换，先在局部搭再统一转：用 Group 的旋转包一层 W
    base_W = A.W
    A.W = lambda q: base_W(body.p(q))
    f.lathe(pts, SUIT, 28)
    f.ell((0, 0.115, 2.08), (0.035, 0.015, 0.035), NEON, 8, rot=0.785)
    f.lathe([(2.02, 0.19, 0.13, 0, -0.005), (2.14, 0.198, 0.128, 0, -0.005), (2.26, 0.205, 0.122, 0, 0), (2.34, 0.13, 0.095, 0, 0), (2.46, 0.08, 0.072, 0, 0)], JK, 34, a0=-math.pi * 0.3, a1=math.pi * 1.3)
    for s in (-1, 1):
        f.tube(A.curve([(0.06 * s, 0.115, 2.42), (0.1 * s, 0.135, 2.2), (0.15 * s, 0.135, 1.99)]), 0.008, NEON, 5)
        f.ell((0.22 * s, -0.005, 2.26), (0.1, 0.09, 0.075), JK, 14)
        f.tube(A.curve([(0.13 * s, 0.065, 2.315), (0.23 * s, 0.075, 2.335), (0.31 * s, 0.03, 2.25)]), 0.008, NEON, 4)
    f.lathe([(1.74, 0.16, 0.12, 0, 0), (1.82, 0.155, 0.115, 0, 0)], M_("#241228", 0.8), 22)
    for i in range(7):
        a = math.pi * (0.15 + 0.7 * i / 6); f.ell((0.16 * math.cos(a), 0.12 * math.sin(a), 1.78), (0.011,) * 3, NEON if i % 2 else GOLD, 6)
    f.tube([(0, 0, 2.3), (0, 0.01, 2.47)], 0.047, SK, 12)
    f.ring((0, 0.008, 2.38), 0.054, 0.011, NEON, n=18)
    # 左手（画面右）比 V：手腕在脸旁边
    sh = np.array((0.23, 0.0, 2.24)); el = np.array((0.36, 0.12, 2.12)); wr = np.array((0.27, 0.2, 2.5))
    f.tube([sh, el], [0.04, 0.034], SK, 10); f.ell(el, (0.034,) * 3, SK, 8)
    f.tube([el, wr], [0.034, 0.026], GLOVE, 10)
    f.ring(wr - nrm(wr - el) * 0.02, 0.029, 0.008, NEON, tilt=1.3, n=14)
    c, d, sv, nv = palm(f, wr, (-0.15, 0.25, 1), (-1, 0.1, 0.1), SK, 0.042, 0.06, 0.02)
    tip = c + d * 0.03
    finger(f, tip + sv * 0.014, nrm(d + sv * 0.25), 0.085, 0.0105, SK)            # 食指
    finger(f, tip - sv * 0.008, nrm(d - sv * 0.22), 0.09, 0.0105, SK)            # 中指
    finger(f, tip - sv * 0.028, d, 0.06, 0.0095, SK, bend=1.0, up=nv)             # 无名指（弯）
    finger(f, tip - sv * 0.044, d, 0.05, 0.0085, SK, bend=1.0, up=nv)            # 小指（弯）
    finger(f, c + sv * 0.035 - d * 0.01, nrm(sv * 0.6 + d * 0.4 + nv * 0.5), 0.05, 0.011, SK, bend=0.5, up=nv)   # 拇指压着
    # 右手（画面左）拿麦克风到下巴前
    sh = np.array((-0.22, 0.0, 2.24)); el = np.array((-0.27, 0.18, 2.0)); wr = np.array((-0.17, 0.26, 2.2))
    f.tube([sh, el], [0.04, 0.034], SK, 10); f.ell(el, (0.034,) * 3, SK, 8)
    f.tube([el, wr], [0.034, 0.026], GLOVE, 10)
    f.ring(wr - nrm(wr - el) * 0.02, 0.029, 0.008, NEON, tilt=1.2, n=14)
    f.ell(wr + np.array((0.03, 0.02, 0.02)), (0.045, 0.04, 0.05), SK, 12)
    for q in range(4): f.tube([wr + np.array((0.05, 0.03 + q * 0.0, 0.0 + q * 0.018)), wr + np.array((0.075, 0.055, q * 0.018))], 0.011, SK, 6)
    mic0 = wr + np.array((0.05, 0.05, -0.04)); mic1 = mic0 + np.array((0.04, 0.02, 0.17))
    f.tube([mic0, mic1], [0.016, 0.02], M_("#3a2a40", 0.9), 10)
    f.ell(mic1 + np.array((0.005, 0.008, 0.035)), (0.034, 0.034, 0.04), M_("#cfc0d8", 1.0, pattern=A.stripes(6, 0.35, 1)), 12)
    f.ring(mic1, 0.024, 0.007, NEON, n=14)
    # 头：往她的右边歪 12°，略低头
    hd = Group((0, 0.02, 2.46), ("f", 12))
    A.W = lambda q: base_W(body.p(hd.p(q)))
    HC = (0, 0.03, 2.64)
    anime_head(f, HC, 0.165, SK, jaw=0.5, chin_fwd=0.18, n=44)
    f.ell((0, -0.02, 2.69), (0.188, 0.175, 0.2), M_("#ee4fa6", 1.0, 0.5, alt="#ffa8dc", altmask=lambda uv, P: (uv[:, 1] > 0.22) & (uv[:, 1] < 0.28)), 40)   # 后脑的头发（一圈高光）
    for i, x in enumerate((-0.15, -0.1, -0.05, 0.0, 0.05, 0.1, 0.15)):            # 刘海：尖尖的一缕缕
        strand(f, (x * 0.7, 0.07, 2.84), [(x * 0.25, 0.08, -0.05), (x * 0.4 + 0.01 * (i % 2), 0.12, -0.12), (x * 0.45, 0.13, -0.2 + 0.02 * (i % 3))], 0.04, HR, 0.4)
    for s in (-1, 1):                                                               # 鬓发：顺着脸颊下来
        strand(f, (0.14 * s, 0.07, 2.76), [(0.03 * s, 0.04, -0.12), (0.03 * s, 0.06, -0.24), (0.01 * s, 0.07, -0.33)], 0.035, HR, 0.45)
    # 双马尾：往两边甩开
    for s in (-1, 1):
        root = np.array((0.18 * s, -0.04, 2.78))
        for k2, (spread, drop, w) in enumerate(((0.52, 1.3, 0.09), (0.4, 1.15, 0.06), (0.58, 1.05, 0.05))):
            strand(f, root, [(0.18 * s, -0.04, 0.06), (spread * 0.8 * s, -0.06, -0.15), (spread * s, -0.05, -0.55), (spread * 0.85 * s, -0.03, -drop + 0.2), (spread * 1.05 * s, 0.0, -drop)], w, HR, 0.55, 10)
        f.ell(root, (0.055, 0.055, 0.06), MET, 12)
        f.ring(root + np.array((0.02 * s, 0, 0)), 0.052, 0.012, NEON, tilt=1.4, n=16)
    # 猫耳耳机
    f.ring((0, -0.01, 2.69), 0.205, 0.014, MET, tilt=1.45, n=36)
    for s in (-1, 1):
        f.ell((0.19 * s, 0.0, 2.62), (0.04, 0.06, 0.07), MET, 14)
        f.tube(A.curve([(0.225 * s, -0.045, 2.62), (0.225 * s, 0.0, 2.675), (0.225 * s, 0.045, 2.62), (0.225 * s, 0.0, 2.565), (0.225 * s, -0.045, 2.62)], 4), 0.009, NEON, 5)
        f.tri((0.08 * s, 0.0, 2.85), (0.19 * s, -0.02, 2.82), (0.15 * s, -0.01, 3.0), MET)
        f.tri((0.1 * s, 0.014, 2.86), (0.17 * s, 0.002, 2.845), (0.145 * s, 0.008, 2.95), NEON)
    f.tube(A.curve([(0.2, 0.045, 2.58), (0.15, 0.16, 2.5), (0.07, 0.2, 2.5)]), 0.009, MET, 5)
    f.ell((0.06, 0.205, 2.5), (0.016,) * 3, NEON, 8)
    face = dict(eyeL=hd.p((-0.062, 0.168, 2.625)), eyeR=hd.p((0.062, 0.168, 2.625)), mouth=hd.p((0.0, 0.19, 2.5)),
                browL=hd.p((-0.062, 0.17, 2.7)), browR=hd.p((0.062, 0.17, 2.7)), blushL=hd.p((-0.1, 0.15, 2.57)), blushR=hd.p((0.1, 0.15, 2.57)))
    face = {k_: body.p(v) for k_, v in face.items()}
    A.W = base_W
    return f, face

def nihime_face(img, cam, origin, face, k):
    img = eye(img, cam, origin, face["eyeL"], k, "#ff4fd8", wink=True, side=-1)
    img = eye(img, cam, origin, face["eyeR"], k, "#ff4fd8", look=(-0.3, 0.1), side=1)
    img = mouth(img, cam, origin, face["mouth"], k, "smile")
    from PIL import ImageDraw
    im = Image.fromarray((img * 255).astype(np.uint8)); d = ImageDraw.Draw(im)
    for key in ("blushL", "blushR"):                                               # 脸红的斜线
        x, y = cam.proj(face[key]) + origin
        for q in range(3): d.line([x - k * 0.02 + q * k * 0.014, y + k * 0.01, x - k * 0.01 + q * k * 0.014, y - k * 0.008], fill=(240, 110, 150, 255), width=max(2, int(k * 0.006)))
    return np.array(im).astype(np.float32) / 255

def arm(f, sh, el, wr, r, MU, MF=None, joint=True):
    sh, el, wr = map(lambda v: np.array(v, float), (sh, el, wr))
    f.tube([sh, el], [r[0], r[1]], MU, 12)
    if joint: f.ell(el, (r[1],) * 3, MU, 10)
    f.tube([el, wr], [r[1], r[2]], MF or MU, 12)
    return sh, el, wr

def open_hand(f, wr, d, sv, M, size=1.0, spread=1.0, bend=0.15, thumb=0.4):
    c, d, sv, nv = palm(f, wr, d, sv, M, 0.042 * size, 0.06 * size, 0.02 * size)
    tip = c + d * 0.03 * size
    for i, (o, L) in enumerate(((0.022, 0.08), (0.007, 0.088), (-0.009, 0.082), (-0.024, 0.066))):
        finger(f, tip + sv * o * size, nrm(d + sv * (o / 0.03) * 0.22 * spread), L * size, 0.0105 * size, M, bend=bend, up=nv)
    finger(f, c + sv * 0.035 * size - d * 0.015 * size, nrm(sv * 0.8 + d * 0.3 + nv * 0.3 * thumb), 0.055 * size, 0.012 * size, M, bend=0.2, up=nv)
    return c, d, sv, nv

# ================================================================ 熔心：三爪钳伸向镜头，另一只手举着全息排班板
def forgeheart(cam):
    f = fig(cam)
    SHADE.update({"#6a4a3c": "#3a2620", "#5e4c46": "#33262a", "#d8822c": "#8a3e1a", "#e8b23a": "#9a5a1a", "#b8aca0": "#6a5c5a", "#30262a": "#1a1214", "#e08a30": "#8e3c16"})
    IRON = M_("#5e4c46", 1.0); DARK = M_("#2e2422", 0.9); PAINT = M_("#d8822c", 1.0)
    HAZ = M_("#e8b23a", 1.0, alt="#2a2020", altmask=lambda uv, P: (((P[:, 0] - P[:, 2]) * 7) % 1) < 0.5)
    STEEL = M_("#b8aca0", 1.05); RUB = M_("#30262a", 0.85, pattern=A.stripes(14, 0.25, 1))
    FIRE = M_("#ffa53a", glow=True); EMB = M_("#ff6a2a", glow=True)
    f.lathe([(1.0, 0.28, 0.22, 0, 0), (1.5, 0.33, 0.25, 0, 0), (1.75, 0.38, 0.28, 0, 0.01), (2.05, 0.41, 0.3, 0, 0.02), (2.3, 0.38, 0.26, 0, 0), (2.42, 0.26, 0.18, 0, 0)],
            M_("#6a4a3c", 1.0, alt="#c8742a", altmask=lambda uv, P: (uv[:, 1] > 0.55) & (uv[:, 1] < 0.78)), 36)
    for z in (1.7, 2.0, 2.28): f.ring((0, 0.01, z), 0.385 if z < 2.2 else 0.37, 0.016, STEEL, n=44, ticks=16, tick_mat=IRON)
    f.quad((-0.19, 0.315, 1.76), (0.19, 0.315, 1.76), (0.17, 0.285, 2.14), (-0.17, 0.285, 2.14), DARK)
    f.quad((-0.15, 0.32, 1.8), (0.15, 0.32, 1.8), (0.14, 0.295, 2.1), (-0.14, 0.295, 2.1), M_("#ff7a2e", glow=True))
    for i in range(6): f.tube([(-0.15, 0.325, 1.82 + i * 0.05), (0.15, 0.325, 1.82 + i * 0.05)], 0.011, DARK, 6)
    for x in (-0.25, 0.25):
        f.tube([(x, 0.27, 2.2), (x, 0.32, 2.2)], 0.058, STEEL, 16)
    for x, h in ((-0.3, 3.1), (-0.44, 2.92)):
        f.tube([(x, -0.24, 2.05), (x, -0.26, h)], [0.066, 0.056], IRON, 14)
        f.ring((x, -0.26, h - 0.04), 0.063, 0.02, STEEL, n=16); f.ell((x, -0.26, h + 0.02), (0.045, 0.045, 0.03), FIRE, 10)
    for s in (-1, 1):
        f.ell((0.43 * s, 0, 2.3), (0.18, 0.17, 0.14), HAZ, 20)
        f.ring((0.43 * s, 0, 2.27), 0.172, 0.014, DARK, tilt=0.15 * s, n=28)
    # 画面右边的手：三爪钳朝镜头伸过来
    sh, el, wr = arm(f, (0.46, 0, 2.2), (0.5, 0.35, 2.12), (0.2, 0.72, 2.38), (0.09, 0.085, 0.095), IRON, PAINT)
    f.tube([sh + (0, 0.1, -0.05), el + (0, 0.08, 0.05)], 0.022, STEEL, 8)
    for q in range(3): f.ell(el + (wr - el) * (0.35 + q * 0.15) + np.array((0, 0, 0.085)), (0.04, 0.012, 0.012), EMB, 6)
    f.ell(wr, (0.1, 0.1, 0.09), DARK, 14)
    d = nrm(wr - el)
    for q in range(3):
        a = q * 2 * math.pi / 3 + 0.3
        side = nrm(np.cross(d, (0, 0, 1))); up = nrm(np.cross(side, d))
        o = side * math.cos(a) + up * math.sin(a)
        f.tube(A.curve([wr + d * 0.05, wr + d * 0.14 + o * 0.11, wr + d * 0.24 + o * 0.08, wr + d * 0.28 + o * 0.03]), [0.032, 0.026, 0.018, 0.008], STEEL, 8)
    f.ell(wr + d * 0.07, (0.05,) * 3, FIRE, 10)
    # 画面左边的手：举着全息排班板
    sh, el, wr = arm(f, (-0.46, 0, 2.2), (-0.62, 0.05, 2.0), (-0.52, 0.18, 2.42), (0.09, 0.085, 0.095), IRON, PAINT)
    f.ell(wr, (0.09, 0.09, 0.08), DARK, 12)
    x0, x1, z0, z1 = -0.8, -0.38, 2.45, 2.95; fy = 0.22
    f.quad((x0, fy, z0), (x1, fy + 0.05, z0), (x1, fy + 0.05, z1), (x0, fy, z1), M_("#3a1e14", 0.7))
    for i in range(4):
        x = x0 + (x1 - x0) * i / 3; f.tube([(x, fy + 0.05 * i / 3 + 0.006, z0), (x, fy + 0.05 * i / 3 + 0.006, z1)], 0.005, FIRE, 4)
    for j in range(7):
        z = z0 + (z1 - z0) * j / 6; f.tube([(x0, fy + 0.006, z), (x1, fy + 0.056, z)], 0.005, FIRE if j in (0, 6) else EMB, 4)
    for (i, j) in ((0, 0), (1, 2), (2, 1), (0, 3), (2, 4), (1, 5), (0, 5)):
        xa = x0 + (x1 - x0) * (i + 0.2) / 3; xb = x0 + (x1 - x0) * (i + 0.8) / 3; za = z0 + (z1 - z0) * (j + 0.25) / 6; zb = z0 + (z1 - z0) * (j + 0.75) / 6
        fa = fy + 0.05 * (i + 0.2) / 3 + 0.008; fb = fy + 0.05 * (i + 0.8) / 3 + 0.008
        f.quad((xa, fa, za), (xb, fb, za), (xb, fb, zb), (xa, fa, zb), M_("#ffb860", glow=True))
    # 头：头盔 + 焊接面罩（一道亮缝）+ 安全帽头灯，略往前低
    hd = Group((0, 0.02, 2.45), ("x", -8), ("f", -6))
    base_W = A.W; A.W = lambda q: base_W(hd.p(q))
    f.tube([(0, 0, 2.38), (0, 0.02, 2.5)], 0.1, RUB, 14)
    f.ell((0, 0.04, 2.66), (0.2, 0.2, 0.21), IRON, 44)
    f.quad((-0.17, 0.24, 2.6), (0.17, 0.24, 2.6), (0.17, 0.205, 2.74), (-0.17, 0.205, 2.74), DARK)
    f.quad((-0.14, 0.25, 2.655), (0.14, 0.25, 2.655), (0.14, 0.245, 2.675), (-0.14, 0.245, 2.675), M_("#ffb040", glow=True))
    for s in (-1, 1):
        for q in range(4): f.tube([(0.17 * s, 0.13, 2.55 + q * 0.032), (0.205 * s, 0.05, 2.55 + q * 0.032)], 0.008, DARK, 4)
    f.lathe([(2.74, 0.28, 0.28, 0, 0.04), (2.765, 0.28, 0.28, 0, 0.04), (2.78, 0.21, 0.21, 0, 0.03)], PAINT, 32)
    f.ell((0, 0.03, 2.78), (0.205, 0.205, 0.155), M_("#e08a30", 1.0), 44)
    f.tube([(0, 0.2, 2.83), (0, 0.25, 2.83)], 0.048, STEEL, 14); f.ell((0, 0.255, 2.83), (0.038, 0.01, 0.038), M_("#fff0c0", glow=True), 10)
    A.W = base_W
    return f, {}

# ================================================================ 门客：摘帽欠身，掌心托着一把全息钥匙
def doorman(cam):
    f = fig(cam)
    SHADE.update({"#5e2434": "#341020", "#f0e4cc": "#c8a88a", "#c89a4a": "#7a5222", "#a07a30": "#5a3e14", "#24141a": "#120a0e", "#3a1824": "#1e0a12"})
    COAT = M_("#5e2434", 1.0); TRIM = M_("#ffcf3a", glow=True); CREAM = M_("#f0e4cc", 1.1); BRASS = M_("#c89a4a", 1.05)
    VEST = M_("#a07a30", 1.0, pattern=lambda uv, P: 1 - 0.25 * (((P[:, 0] - P[:, 2]) * 30) % 1 < 0.3))
    body = Group((0, 0, 1.6), ("x", -16))                                 # 欠身：上身往前倾（朝镜头）
    base_W = A.W; A.W = lambda q: base_W(body.p(q))
    f.lathe([(1.45, 0.17, 0.12, 0, 0), (1.75, 0.16, 0.11, 0, 0), (2.0, 0.21, 0.14, 0, 0), (2.28, 0.25, 0.13, 0, 0), (2.4, 0.13, 0.09, 0, 0)], COAT, 32)
    f.quad((-0.11, 0.125, 1.6), (0.11, 0.125, 1.6), (0.07, 0.14, 2.3), (-0.07, 0.14, 2.3), VEST)
    f.quad((-0.045, 0.142, 2.1), (0.045, 0.142, 2.1), (0.05, 0.15, 2.32), (-0.05, 0.15, 2.32), CREAM)
    for z in (1.7, 1.82, 1.94): f.ell((0.0, 0.138, z), (0.016,) * 3, TRIM, 6)
    f.tube(A.curve([(0.0, 0.14, 1.85), (0.09, 0.15, 1.76), (0.14, 0.13, 1.82)]), 0.006, TRIM, 4)
    f.ell((0, 0.172, 2.33), (0.08, 0.032, 0.034), M_("#ffcf3a", 1.0), 10); f.ell((0, 0.2, 2.33), (0.02,) * 3, TRIM, 6)
    for s in (-1, 1):
        f.tube([(0.07 * s, 0.15, 2.32), (0.14 * s, 0.14, 2.02), (0.12 * s, 0.135, 1.8)], [0.035, 0.03, 0.01], COAT, 8, flat=0.4)
        f.tube([(0.095 * s, 0.163, 2.32), (0.165 * s, 0.153, 2.02), (0.13 * s, 0.148, 1.8)], 0.006, TRIM, 4)
        f.ell((0.22 * s, 0.0, 2.27), (0.088, 0.082, 0.072), COAT, 14)
        f.tube(A.curve([(0.15 * s, 0.06, 2.33), (0.24 * s, 0.05, 2.335), (0.31 * s, 0.0, 2.24)]), 0.007, TRIM, 4)
    # 画面左边的手：把高礼帽从头上摘下来举在一旁
    sh, el, wr = arm(f, (-0.24, 0, 2.24), (-0.4, 0.06, 2.42), (-0.3, 0.1, 2.78), (0.05, 0.045, 0.04), COAT)
    f.ring(wr - nrm(wr - el) * 0.03, 0.044, 0.009, TRIM, tilt=1.2, n=14)
    open_hand(f, wr, (0.3, 0.1, 1), (1, 0, 0), CREAM, 1.05, 0.7, 0.6)
    hat = Group(wr + np.array((0.12, 0.02, 0.12)), ("f", -22))
    hc = wr + np.array((0.12, 0.02, 0.12))
    def H(q): return hat.p(hc + np.array(q))
    A.W = lambda q: base_W(body.p(q))
    hb = [H((0, 0, z)) for z in (0, 0.02, 0.03, 0.1, 0.38, 0.4)]
    A.W = lambda q: base_W(body.p(hat.p(q)))
    f.lathe([(hc[2] - 0.02, 0.245, 0.245, hc[0], hc[1]), (hc[2], 0.245, 0.245, hc[0], hc[1]), (hc[2] + 0.01, 0.15, 0.15, hc[0], hc[1])], M_("#24141a", 0.9), 32)
    f.lathe([(hc[2], 0.14, 0.14, hc[0], hc[1]), (hc[2] + 0.08, 0.14, 0.14, hc[0], hc[1]), (hc[2] + 0.36, 0.152, 0.152, hc[0], hc[1]), (hc[2] + 0.38, 0.0, 0.0, hc[0], hc[1])], M_("#3a1824", 0.95), 30)
    f.ring((hc[0], hc[1], hc[2] + 0.05), 0.145, 0.02, TRIM, n=32)
    A.W = lambda q: base_W(body.p(q))
    # 画面右边的手：往前一摊，掌心上浮着一把发光的钥匙
    sh, el, wr = arm(f, (0.24, 0, 2.24), (0.4, 0.25, 2.02), (0.44, 0.62, 2.06), (0.05, 0.045, 0.04), COAT)
    f.ring(wr - nrm(wr - el) * 0.03, 0.044, 0.009, TRIM, tilt=1.2, n=14)
    open_hand(f, wr, (0.05, 1, 0.1), (-1, 0, 0), CREAM, 1.1, 1.1, 0.25)
    kc = wr + np.array((0.0, 0.1, 0.17))
    f.ring(kc + (0, 0, 0.07), 0.042, 0.009, TRIM, tilt=1.4, n=16)
    f.tube([kc + (0, 0, 0.03), kc - (0, 0, 0.11)], 0.009, TRIM, 6)
    f.tube([kc - (0, 0, 0.065), kc - (0.035, 0, 0.065)], 0.008, TRIM, 4); f.tube([kc - (0, 0, 0.095), kc - (0.028, 0, 0.095)], 0.008, TRIM, 4)
    # 头：黄铜面板，略低下来
    hd = Group((0, 0.02, 2.45), ("x", -10))
    A.W = lambda q: base_W(body.p(hd.p(q)))
    f.tube([(0, 0.0, 2.38), (0, 0.01, 2.48)], 0.05, BRASS, 12)
    f.ring((0, 0.005, 2.43), 0.055, 0.01, TRIM, n=18)
    f.ell((0, 0.01, 2.62), (0.15, 0.15, 0.18), M_("#c89a4a", 1.05), 48)
    f.tube(A.curve([(-0.14, 0.06, 2.55), (0.0, 0.155, 2.5), (0.14, 0.06, 2.55)]), 0.006, M_("#7a5222", 1.0), 4)   # 面板下沿一道接缝
    face = {"keyhole": body.p(hd.p((0, 0.165, 2.62)))}
    A.W = base_W
    return f, face

def keyhole_face(img, cam, origin, face, k):
    from PIL import ImageDraw
    x, y = cam.proj(face["keyhole"]) + origin
    im = Image.fromarray((img * 255).astype(np.uint8)); d = ImageDraw.Draw(im)
    r = k * 0.045; L = k * 0.1; e = max(3, k * 0.012)
    gold = (255, 226, 120, 255); dark = (20, 12, 10, 255)
    d.ellipse([x - r - e, y - r * 1.6 - e, x + r + e, y + r * 0.4 + e], fill=gold)
    d.polygon([(x - r * 0.5 - e, y), (x + r * 0.5 + e, y), (x + r + e, y + L + e), (x - r - e, y + L + e)], fill=gold)
    d.ellipse([x - r, y - r * 1.6, x + r, y + r * 0.4], fill=dark)
    d.polygon([(x - r * 0.5, y), (x + r * 0.5, y), (x + r, y + L), (x - r, y + L)], fill=dark)
    return np.array(im).astype(np.float32) / 255
doorman_face = keyhole_face

# 每个人的镜头：k（每单位多少像素）、侧转角度、主色、暗部色调、头（局部坐标）放在画面上哪个像素
FRAME = {
    "nihime": dict(k=600, yaw=18, main="#ff4fd8", tint="#3a1840", head=(0, 0.03, 2.64), at=(280, 270)),
    "forgeheart": dict(k=420, yaw=-18, main="#ff7a2e", tint="#3a1a10", head=(0, 0.04, 2.66), at=(270, 300), persp=2.4),
    "doorman": dict(k=430, yaw=20, main="#ffcf3a", tint="#2a1408", head=(0, 0.02, 2.62), at=(300, 400)),
}

# ================================================================ 蛇母：把试剂管举到眼前端详，蛇尾从肩后绕到前面
def serpent(cam):
    f = fig(cam)
    SHADE.update({"#ddd8c4": "#8e9070", "#e4dccc": "#b8a890", "#7c8c34": "#3e4a18", "#d8cc78": "#8a8a3a", "#34342c": "#1a1a14", "#4a5a2a": "#28321a", "#2e3420": "#181c10"})
    ACID = M_("#c8f04a", glow=True); SKIN = M_("#e4dccc", 1.25); RUBBER = M_("#34342c", 0.9); METAL = M_("#8c8a78", 1.0)
    COAT = M_("#ddd8c4", 1.0, alt="#4a5a2a", altmask=lambda uv, P: (uv[:, 0] > 0.2) & (uv[:, 0] < 0.3))
    SUIT = M_("#2e3420", 0.9, gmask=lambda uv, P: (np.abs(np.sin(P[:, 2] * 60 + P[:, 0] * 25)) < 0.07) & (uv[:, 0] > 0.15) & (uv[:, 0] < 0.35))
    SC = lambda uv, P: 1 - 0.18 * ((((uv[:, 1] * 90) % 1) < 0.4) ^ (((uv[:, 0] * 12 + 0.5 * (np.floor(uv[:, 1] * 90) % 2)) % 1) < 0.5))
    SCALE = M_("#7c8c34", 1.0, pattern=SC, alt="#d8cc78", altmask=lambda uv, P: (uv[:, 0] > 0.55) & (uv[:, 0] < 0.95))
    # 蛇尾：从身后升起，绕过画面左边的肩膀，在胸前垂下来
    ctrl = [(-0.1, -0.25, 1.3), (-0.4, -0.25, 1.8), (-0.44, 0.02, 2.18), (-0.26, 0.3, 2.12), (0.0, 0.42, 1.95), (0.22, 0.44, 1.82), (0.4, 0.38, 1.74)]
    pts = A.curve(ctrl, 8); L = len(pts)
    f.tube(pts, [0.15 - 0.11 * (i / (L - 1)) ** 1.3 for i in range(L)], SCALE, 20)
    for i in range(4, L - 4, 3):
        p = np.array(pts[i]); r = 0.15 - 0.11 * (i / (L - 1)) ** 1.3
        f.ell(p + np.array((0, 0, r * 0.95)), (0.022, 0.022, 0.018), ACID, 8)
    tip = np.array(pts[-1]); d = nrm(tip - np.array(pts[-3]))
    f.tube([tip, tip + d * 0.16], [0.03, 0.004], METAL, 10); f.tube([tip - d * 0.02, tip + d * 0.07], 0.03, ACID, 10)
    # 身体（往画面右转一点，看着举起来的试剂管）
    f.lathe([(1.3, 0.25, 0.19, 0, 0), (1.8, 0.16, 0.12, 0, 0), (2.05, 0.19, 0.13, 0, 0), (2.25, 0.22, 0.13, 0, 0), (2.36, 0.13, 0.09, 0, 0)], COAT, 34, a0=math.pi * 0.62, a1=math.pi * 2.38)
    f.lathe([(1.35, 0.22, 0.17, 0, -0.01), (1.8, 0.15, 0.11, 0, 0), (2.05, 0.18, 0.12, 0, 0), (2.3, 0.15, 0.1, 0, 0)], SUIT, 30)
    for s in (-1, 1): f.tube([(0.07 * s, 0.12, 2.32), (0.1 * s, 0.13, 1.9), (0.12 * s, 0.17, 1.4)], 0.02, M_("#4a5a2a", 0.9), 6, flat=0.5)
    f.quad((0.13, 0.12, 2.04), (0.19, 0.1, 2.04), (0.19, 0.1, 2.12), (0.13, 0.12, 2.12), ACID)
    # 画面右边的手：试剂管举到眼前
    sh, el, wr = arm(f, (0.22, 0, 2.22), (0.38, 0.12, 2.06), (0.3, 0.3, 2.5), (0.055, 0.047, 0.036), COAT)
    f.ring(wr - nrm(wr - el) * 0.03, 0.04, 0.012, M_("#4a5a2a", 0.9), tilt=1.2, n=14)
    c, d_, sv, nv = palm(f, wr, (0, 0.3, 1), (-1, 0, 0), SKIN, 0.04, 0.05, 0.02)
    for i in range(3): finger(f, c + d_ * 0.02 + sv * (0.015 - i * 0.015), nrm(-sv * 0.3 + nv * 0.6 + d_ * 0.3), 0.06, 0.0095, SKIN, bend=0.6, up=nv)
    v0 = wr + np.array((-0.03, 0.06, 0.03)); v1 = v0 + np.array((-0.01, 0.0, 0.15))
    f.tube([v0, v1], 0.03, M_("#c8c8b8", 1.0), 14); f.tube([v0 + (0, 0, 0.01), v0 + (-0.006, 0, 0.1)], 0.025, ACID, 12)
    f.tube([v1 - (0, 0, 0.02), v1 + (0, 0, 0.03)], 0.036, RUBBER, 12)
    for q in range(3): f.ell(v0 + np.array((-0.003 * q, 0.012, 0.03 + q * 0.025)), (0.006,) * 3, M_("#f0ffc0", glow=True), 5)
    # 画面左边的手：机械护臂搭在蛇尾上
    sh, el, wr = arm(f, (-0.22, 0, 2.22), (-0.3, 0.12, 1.95), (-0.12, 0.34, 2.05), (0.055, 0.047, 0.04), COAT, METAL)
    f.tube([el + (0, 0.03, 0.03), wr + (0, 0.03, 0.04)], 0.02, ACID, 8)
    open_hand(f, wr, (0.6, 0.4, 0.2), (0, 0, 1), METAL, 1.0, 1.1, 0.5)
    # 头：兜帽 + 防毒面具，转向试剂管
    hd = Group((0, 0.02, 2.45), ("u", 24), ("x", -4))
    base_W = A.W; A.W = lambda q: base_W(hd.p(q))
    anime_head(f, (0, 0.03, 2.62), 0.15, SKIN, jaw=0.45, chin_fwd=0.15, n=40)
    f.ell((0, -0.03, 2.65), (0.22, 0.22, 0.25), M_("#ddd8c4", 1.0), 40)
    f.tube(A.curve([(-0.18, 0.12, 2.4), (-0.205, 0.19, 2.64), (0, 0.205, 2.88), (0.205, 0.19, 2.64), (0.18, 0.12, 2.4)], 8), 0.034, M_("#4a5a2a", 0.95), 8)
    for i, x in enumerate((-0.1, -0.04, 0.03, 0.09)):
        strand(f, (x, 0.12, 2.8), [(x * 0.2, 0.05, -0.06), (x * 0.3, 0.07, -0.14), (x * 0.25, 0.07, -0.2)], 0.035, M_("#5a6a2a", 1.0), 0.4)
    f.ell((0, 0.14, 2.52), (0.095, 0.085, 0.075), RUBBER, 24)
    f.tube([(0, 0.21, 2.5), (0, 0.25, 2.5)], 0.032, METAL, 12)
    for s in (-1, 1):
        f.tube([(0.06 * s, 0.16, 2.5), (0.16 * s, 0.21, 2.47)], 0.048, M_("#5a5a4c", 1.0, pattern=A.stripes(4, 0.35, 1)), 14)
        f.ell((0.168 * s, 0.215, 2.47), (0.024, 0.024, 0.042), ACID, 10)
        f.tube(A.curve([(0.12 * s, 0.1, 2.48), (0.16 * s, 0.02, 2.4), (0.12 * s, -0.05, 2.32)]), 0.012, RUBBER, 6)
    face = {"eyeL": hd.p((-0.055, 0.15, 2.64)), "eyeR": hd.p((0.055, 0.15, 2.64))}
    A.W = base_W
    return f, face

def serpent_face(img, cam, origin, face, k):
    # 眯着的发光眼睛：只露下半截
    img = eye(img, cam, origin, face["eyeL"], k, "#c8f04a", look=(0.8, -0.1), side=-1, size=0.85, yaw_squash=0.8)
    img = eye(img, cam, origin, face["eyeR"], k, "#c8f04a", look=(0.8, -0.1), side=1, size=0.85, yaw_squash=0.95)
    return img

# ================================================================ 镜：一只手捂着镜子脸，指缝里露出镜面；另一只手拿着一张面具
def mirror(cam):
    f = fig(cam)
    SHADE.update({"#ece2e6": "#a898b0", "#3a3238": "#1e1820", "#8a2434": "#4a0e1c", "#6a1a28": "#3a0a14", "#f2e6dc": "#b8a090", "#c8343e": "#7a1420"})
    BD = M_("#ece2e6", 1.15, 0.6); J = M_("#3a3238", 0.9); GOLD = M_("#e0b45a", glow=True)
    CAPE = M_("#8a2434", 0.95, alt="#e0b45a", altmask=lambda uv, P: uv[:, 1] > 0.93)
    f.ell((0, 0, 1.55), (0.18, 0.13, 0.13), BD, 24)
    f.ell((0, 0, 1.76), (0.09, 0.08, 0.08), J, 16)
    f.lathe([(1.8, 0.13, 0.1, 0, 0), (2.0, 0.17, 0.12, 0, 0.01), (2.25, 0.2, 0.12, 0, 0), (2.34, 0.12, 0.08, 0, 0)], BD, 32)
    for z in (1.95, 2.15): f.ring((0, 0.0, z), 0.165 if z < 2.1 else 0.19, 0.005, J, n=36)
    f.ell((0.0, 0.125, 2.08), (0.045, 0.012, 0.055), M_("#f0d8e8", glow=True), 8, rot=0.785)
    f.tube([(0, 0, 2.3), (0, 0, 2.46)], 0.045, J, 12)
    for s in (-1, 1): f.ell((0.22 * s, 0, 2.24), (0.065,) * 3, J, 14)
    f.lathe([(1.2, 0.3, 0.25, -0.04, -0.01), (1.9, 0.24, 0.16, -0.02, 0), (2.3, 0.26, 0.15, 0, 0), (2.38, 0.14, 0.1, 0, 0)], CAPE, 34, a0=math.pi * 0.62, a1=math.pi * 1.75)
    f.lathe([(2.36, 0.12, 0.1, 0, -0.01), (2.56, 0.16, 0.14, 0, -0.02)], M_("#6a1a28", 0.95), 24, a0=math.pi * 0.85, a1=math.pi * 2.15)
    f.ell((0.12, 0.08, 2.3), (0.035, 0.015, 0.035), GOLD, 8)
    # 头：蛋形，正面一面金框镜子
    hd = Group((0, 0.0, 2.45), ("f", -10))
    base_W = A.W; A.W = lambda q: base_W(hd.p(q))
    f.ell((0, 0.0, 2.64), (0.15, 0.15, 0.2), BD, 44)
    # 镜面：贴在脸前面的一块椭圆（上半偏粉、下半偏金、一道斜的反光），外面一圈金框
    c = np.array((0, 0.142, 2.64)); rx, rz = 0.105, 0.145; n = 40
    MIR = M_("#f4e4ec", 1.3, 0.0, alt="#e0b088", altmask=lambda uv, P: uv[:, 1] < 0.42)
    GL = M_("#fffaf4", glow=True)
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        p0 = c + np.array((rx * math.cos(a0), 0.012 * math.sin(a0) ** 2, rz * math.sin(a0))); p1 = c + np.array((rx * math.cos(a1), 0.012 * math.sin(a1) ** 2, rz * math.sin(a1)))
        f.tri(c + np.array((0, 0.012, 0)), p0, p1, MIR, ((0.5, 0.5), (0.5 + 0.5 * math.cos(a0), 0.5 + 0.5 * math.sin(a0)), (0.5 + 0.5 * math.cos(a1), 0.5 + 0.5 * math.sin(a1))))
    rim = [c + np.array((rx * 1.04 * math.cos(2 * math.pi * i / 48), 0.0, rz * 1.04 * math.sin(2 * math.pi * i / 48))) for i in range(49)]
    f.tube(rim, 0.012, M_("#e0b45a", 1.1), 8)
    f.tube([c + np.array((-0.06, 0.016, -0.04)), c + np.array((0.02, 0.016, 0.1))], 0.008, GL, 6, flat=0.4)
    f.tube([c + np.array((-0.01, 0.016, -0.07)), c + np.array((0.045, 0.016, 0.03))], 0.004, GL, 6, flat=0.4)
    face = {}
    A.W = base_W
    # 画面右边的手：捂住镜子脸的右上，手指张开
    sh, el, wr = arm(f, (0.22, 0, 2.24), (0.34, 0.18, 2.12), (0.13, 0.28, 2.6), (0.05, 0.045, 0.035), BD, BD)
    f.ell(el, (0.05,) * 3, J, 10)
    open_hand(f, wr, (-0.35, 0.05, 1), (-1, 0, -0.2), BD, 1.25, 1.5, 0.12)
    # 画面左边的手：垂在胸前，指尖挂着一张白面具
    sh, el, wr = arm(f, (-0.22, 0, 2.24), (-0.3, 0.12, 1.95), (-0.12, 0.3, 1.92), (0.05, 0.045, 0.035), BD, BD)
    f.ell(el, (0.05,) * 3, J, 10)
    open_hand(f, wr, (0.5, 0.4, -0.5), (0, 0, 1), BD, 1.1, 1.0, 0.5)
    MK = [("#f2e6dc", "#c83a4a", (-0.06, 0.42, 1.86), 0.25), ("#c8343e", "#2a1418", (-0.36, 0.12, 2.6), -0.3), ("#e0b45a", "#3a2418", (0.38, 0.08, 2.2), 0.35)]
    masks = []
    for (m1, m2, c, rot) in MK:
        c = np.array(c)
        f.ell(c, (0.1, 0.035, 0.13), M_(m1, 1.15, 0.4), 24, rot=rot)
        f.ell(c + np.array([0, -0.015, 0.1]), (0.11, 0.03, 0.05), M_(m2, 0.95), 16, rot=rot)
        for sx in (-1, 1): f.ell(c + np.array([sx * 0.04 * math.cos(rot), 0.03, 0.02 + sx * 0.04 * math.sin(rot)]), (0.022, 0.01, 0.013), M_("#1a1014", 0.6), 10, rot=rot)
        f.tube([c + np.array((-0.025, 0.033, -0.06)), c + np.array((0.025, 0.033, -0.06))], 0.006, M_("#1a1014", 0.6), 4)
        masks.append((c + np.array([0, 0.04, 0.02]), rot))
    face["masks"] = masks
    return f, face


# ================================================================ 时隙：一只手把怀表垂到镜头前，另一只手竖起一根手指（「还没到时候」）
def timeslit(cam):
    f = fig(cam)
    SHADE.update({"#34204a": "#1a0e28", "#3c2652": "#1e1030", "#c89a58": "#7a5228", "#140a1e": "#0a0410"})
    BR = M_("#c89a58", 1.1); LAV = M_("#e0c0ff", glow=True)
    TICK = lambda uv, P: (((P[:, 2] * 40) % 1) < 0.5) & ((np.floor(P[:, 2] * 40) % 3) != 0)
    RB = M_("#34204a", 0.95, alt="#c07af0", altmask=lambda uv, P: (np.abs(uv[:, 0] - 0.2) < 0.01) | (np.abs(uv[:, 0] - 0.3) < 0.01),
            gmask=lambda uv, P: ((np.abs(uv[:, 0] - 0.2) < 0.01) | (np.abs(uv[:, 0] - 0.3) < 0.01)) & TICK(uv, P))
    f.lathe([(1.0, 0.16, 0.14, 0, 0), (1.3, 0.12, 0.1, 0, 0), (1.45, 0.11, 0.1, 0, 0), (1.8, 0.2, 0.15, 0, 0), (2.2, 0.31, 0.2, 0, 0), (2.38, 0.2, 0.15, 0, 0)], RB, 40)
    f.ring((0, 0, 1.3), 0.13, 0.028, LAV, n=28)
    for s in (-1, 1):
        c = np.array((0.27 * s, 0.0, 2.28))
        f.lathe([(2.24, 0.13, 0.12, c[0], 0), (2.3, 0.13, 0.12, c[0], 0), (2.33, 0.08, 0.075, c[0], 0)], BR, 30)
        for q in range(12):
            a = 2 * math.pi * q / 12; f.ell(c + np.array([0.14 * math.cos(a), 0.13 * math.sin(a), -0.01]), (0.022, 0.022, 0.025), BR, 8)
        f.ell(c + np.array([0, 0, 0.06]), (0.03,) * 3, LAV, 10)
    # 画面右边的手：怀表垂到镜头前
    sh, el, wr = arm(f, (0.27, 0, 2.22), (0.36, 0.25, 2.1), (0.22, 0.6, 2.32), (0.09, 0.08, 0.075), M_("#3c2652", 0.95))
    f.ring(wr - nrm(wr - el) * 0.03, 0.075, 0.012, BR, tilt=1.2, n=18)
    hand_c = wr + nrm(wr - el) * 0.05
    for i in range(4): finger(f, hand_c + np.array((-0.02 + i * 0.013, 0.0, 0.0)), (0, 0.2, -1), 0.07, 0.008, BR, bend=0.5, up=(0, 1, 0))
    chain = [hand_c + np.array((0, 0.02, -0.05 - 0.05 * q)) + np.array((0.01 * math.sin(q), 0, 0)) for q in range(6)]
    f.tube(chain, 0.006, BR, 4)
    wc = chain[-1] + np.array((0, 0.0, -0.1))
    WATCH_FACE = M_("#f0d8ff", glow=True)
    n = 40; R = 0.09
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        f.tri(wc + np.array((0, 0.012, 0)), wc + np.array((R * math.cos(a0), 0.012, R * math.sin(a0))), wc + np.array((R * math.cos(a1), 0.012, R * math.sin(a1))), WATCH_FACE)
    f.tube([wc + np.array((R * 1.05 * math.cos(2 * math.pi * i / 48), 0.0, R * 1.05 * math.sin(2 * math.pi * i / 48))) for i in range(49)], 0.016, BR, 8)
    f.ell(wc + np.array((0, 0, R + 0.03)), (0.02,) * 3, BR, 8)
    for i in range(12):
        a = 2 * math.pi * i / 12; f.ell(wc + np.array((R * 0.82 * math.cos(a), 0.016, R * 0.82 * math.sin(a))), (0.007,) * 3, M_("#6a3a9a", 1.0), 5)
    f.tube([wc + np.array((0, 0.02, 0)), wc + np.array((0.005, 0.02, 0.065))], 0.005, M_("#3a1a5a", 1.0), 4, flat=0.5)
    f.tube([wc + np.array((0, 0.02, 0)), wc + np.array((0.045, 0.02, -0.015))], 0.005, M_("#3a1a5a", 1.0), 4, flat=0.5)
    # 画面左边的手：竖一根手指
    sh, el, wr = arm(f, (-0.27, 0, 2.22), (-0.42, 0.12, 2.0), (-0.36, 0.22, 2.4), (0.09, 0.08, 0.075), M_("#3c2652", 0.95))
    f.ring(wr - nrm(wr - el) * 0.03, 0.075, 0.012, BR, tilt=1.2, n=18)
    c, d_, sv, nv = palm(f, wr + np.array((0, 0, 0.02)), (0.05, 0.1, 1), (1, 0, 0), BR, 0.036, 0.05, 0.018)
    finger(f, c + d_ * 0.025 + sv * 0.016, d_, 0.1, 0.009, BR)
    for i in range(3): finger(f, c + d_ * 0.02 - sv * (0.0 + i * 0.013), d_, 0.06, 0.008, BR, bend=1.0, up=nv)
    # 兜帽 + 表盘脸
    hd = Group((0, 0.0, 2.45), ("f", 6))
    base_W = A.W; A.W = lambda q: base_W(hd.p(q))
    f.ell((0, -0.02, 2.6), (0.22, 0.22, 0.26), M_("#3c2652", 0.95), 44)
    f.tube(A.curve([(-0.2, 0.1, 2.36), (-0.215, 0.18, 2.6), (0, 0.205, 2.86), (0.215, 0.18, 2.6), (0.2, 0.1, 2.36)], 8), 0.032, BR, 8)
    f.ell((0, 0.08, 2.58), (0.155, 0.07, 0.185), M_("#140a1e", 0.4), 30)
    cf = np.array((0, 0.2, 2.58)); R = 0.12
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        f.tri(cf + np.array((0, 0.01, 0)), cf + np.array((R * math.cos(a0), 0.0, R * math.sin(a0) * 1.1)), cf + np.array((R * math.cos(a1), 0.0, R * math.sin(a1) * 1.1)), M_("#d8b0ff", glow=True))
    f.tube([cf + np.array((R * 1.06 * math.cos(2 * math.pi * i / 48), -0.004, R * 1.16 * math.sin(2 * math.pi * i / 48))) for i in range(49)], 0.012, BR, 8)
    for i in range(12):
        a = 2 * math.pi * i / 12; f.ell(cf + np.array((R * 0.82 * math.cos(a), 0.012, R * 0.9 * math.sin(a))), (0.008,) * 3, M_("#5a2a8a", 1.0), 5)
    f.tube([cf + np.array((0, 0.016, 0)), cf + np.array((0.008, 0.016, 0.08))], 0.006, M_("#2a0e44", 1.0), 4, flat=0.5)
    f.tube([cf + np.array((0, 0.016, 0)), cf + np.array((0.055, 0.016, -0.015))], 0.006, M_("#2a0e44", 1.0), 4, flat=0.5)
    A.W = base_W
    # 两道刻度环斜着扫过画面，头顶一圈小光环
    def dial(c, Rr, tilt, roll, n_ticks):
        c = np.array(c, float); ct, st = math.cos(tilt), math.sin(tilt); cr, sr = math.cos(roll), math.sin(roll)
        def P(a):
            x, y, z = Rr * math.cos(a), Rr * math.sin(a) * ct, Rr * math.sin(a) * st
            return c + np.array([x * cr - z * sr, y, x * sr + z * cr])
        f.tube([P(2 * math.pi * i / 90) for i in range(91)], 0.018, BR, 8)
        for i in range(n_ticks):
            a = 2 * math.pi * i / n_ticks; f.ell(P(a), (0.026 if i % 3 == 0 else 0.017,) * 3, LAV if i % 3 == 0 else M_("#8a6a3a", 1.0), 8)
    dial((0, 0, 2.1), 0.5, 0.32, 0.22, 24)
    dial((0, -0.02, 2.98), 0.19, 0.3, -0.1, 8)
    return f, {}

FRAME.update({
    "serpent": dict(k=520, yaw=-15, main="#c8d84a", tint="#1e2410", head=(0, 0.03, 2.62), at=(250, 280)),
    "mirror": dict(k=600, yaw=14, main="#c8343e", tint="#2a1020", head=(0, 0.0, 2.64), at=(285, 320)),
    "timeslit": dict(k=430, yaw=-12, main="#c07af0", tint="#1a0e2a", head=(0, 0.0, 2.6), at=(270, 300)),
})

# ================================================================ 义体诊所：一只举起来的义体手（石墨骨架、瓷白甲片、琥珀色指示灯）
def clinic(cam):
    f = fig(cam)
    SHADE.update({"#3a3640": "#1c1a22", "#f0e8e0": "#b8a898", "#ffb347": "#a8641c"})
    GR = M_("#3a3640", 0.95); POR = M_("#f0e8e0", 1.15, 0.5); LED = M_("#ffb347", glow=True)
    sh, el, wr = np.array((0.3, -0.1, 1.2)), np.array((0.15, 0.05, 1.85)), np.array((0.02, 0.12, 2.45))
    f.tube([sh, el], [0.11, 0.095], GR, 16); f.ell(el, (0.1,) * 3, GR, 16); f.tube([el, wr], [0.09, 0.07], GR, 16)
    d = nrm(wr - el)
    for i in range(6):
        p = el + (wr - el) * (0.1 + i * 0.15)
        f.ring(p, 0.088 - i * 0.003, 0.014, POR, tilt=0.35, n=24)
    f.quad(el + np.array((-0.06, 0.09, 0.05)), el + np.array((0.06, 0.09, 0.05)), wr + np.array((0.05, 0.075, -0.06)), wr + np.array((-0.05, 0.075, -0.06)), POR)
    f.tube([el + np.array((0.075, 0.06, 0.05)), wr + np.array((0.06, 0.05, -0.05))], 0.016, LED, 6)
    f.ell(wr, (0.07,) * 3, GR, 14)
    open_hand(f, wr + d * 0.02, (0.0, 0.25, 1), (-1, 0, 0), POR, 2.0, 1.4, 0.18)
    for i in range(4): f.ell(wr + np.array((-0.05 + i * 0.03, 0.08, 0.1)), (0.012,) * 3, LED, 6)
    for s in (-1, 1): f.tube(A.curve([sh + np.array((0.06 * s, 0, 0)), sh + np.array((0.2 * s, -0.05, -0.2)), sh + np.array((0.3 * s, 0.0, -0.45))]), 0.025, GR, 8)
    return f, {}

FRAME.update({"clinic": dict(k=430, yaw=-10, main="#ffb347", tint="#2a1a0a", head=(0.02, 0.12, 2.45), at=(300, 260))})
KEYWORD = {"nihime": "ENCORE", "forgeheart": "OVERTIME", "doorman": "WELCOME", "serpent": "MUTATE", "mirror": "MIMIC", "timeslit": "STANDBY", "clinic": "UPGRADE"}
