"""
选择页面左边的海报 + 对话框里的半身像（第三版，「碎片」画风）：
平涂、尖角、锯齿边的矢量风格 —— 爆开的尖刺剪影、黑色的脸、霓虹色眼罩带、同心圆眼睛、锯齿牙、故障横条、底部噪点。
每个 AI 的造型和表情在 Tools/shard_faces.py，画法工具在 Tools/shard.py；海报的版式（顶上斜条、勒索信拼贴字的名字、黑边框）沿用 poster_p5.py。

输出到 Assets/StreamingAssets/Channel/：
    poster_<id>.png   540×800，整张静态海报（备用、文档用）
    live/<id>/        Live2D 式分层：每层一张 png（裁到自己的范围）+ live.json（位置、动法、脖子和头心的转轴），选择页面里分层动起来
    <id>_face.png     224×224，屏幕下方 AI 对话框里的头像（从同一张图裁脸）
用法：python Tools/poster_gen.py [输出目录] [只出某几个，逗号隔开]   （需要 numpy、Pillow、中文字体）
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import shard_faces as F
from shard import W, H, SS, glitch, grain, Canvas, backdrop
import poster_p5 as P1

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "StreamingAssets", "Channel")
ONLY = sys.argv[2].split(",") if len(sys.argv) > 2 else None
PW, PH = 540, 800
INK = np.array([12, 10, 14]) / 255; PAPER = np.array([246, 240, 232]) / 255
INFO = {"nihime": (1, "霓姬", "NEON HIME"), "forgeheart": (2, "熔心", "FORGEHEART"), "doorman": (3, "门客", "DOORMAN"),
        "serpent": (4, "蛇母", "SERPENT MOTHER"), "mirror": (5, "镜", "MIRROR"), "timeslit": (6, "时隙", "TIMESLIT"), "clinic": (0, "义体诊所", "CYBERWARE")}
# 背景三色（铺满整张，不留白）：主色、深底、亮色
BG = {"nihime": ("#c8106e", "#3a0a2a", "#ff7ac8"), "forgeheart": ("#c23a08", "#3a1206", "#ff9a3a"), "doorman": ("#8a1238", "#2a0814", "#e8b030"),
      "serpent": ("#4a6a18", "#16200a", "#c8f04a"), "mirror": ("#a01828", "#2a0810", "#e8d8de"), "timeslit": ("#5a24a8", "#1a0a30", "#c89aff"),
      "clinic": ("#c8701a", "#2e1a0a", "#ffd08a")}
def hexf(h): return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)]) / 255

def art(name, seed=7):
    """画人物（2 倍画布、分层），按脸的位置放大取景。返回：每层取景后的图（2 倍大小）、拼好加了故障和噪点的整张、脸的位置、信息。"""
    rng = np.random.default_rng(seed)
    main, dark, light = BG[name]
    c = Canvas(); backdrop(c, main, dark, light, np.random.default_rng(seed + 11))
    info = getattr(F, name)(c, rng)
    z = info.get("zoom", 1.25); fx, fy = info["face"]
    cw, ch = W / z, H / z; x0 = min(max(0, fx - cw * 0.5), W - cw); y0 = min(max(0, fy - ch * 0.47), H - ch)
    box = (int(x0), int(y0), int(x0 + cw), int(y0 + ch))
    layers = [(n, k, im.crop(box).resize((W, H), Image.BICUBIC)) for n, k, im in c.layers]
    def T(p): return ((p[0] - x0) * z, (p[1] - y0) * z)                  # 原画布坐标 → 取景后（2 倍）坐标
    info["neck_t"], info["headc_t"] = T(info["neck"]), T(info["headc"])
    flat = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    for _, _, im in layers: flat.alpha_composite(im)
    clean = flat.copy()
    face_at = T((fx, fy))
    im = glitch(flat, rng, 12, 50, info["accent"], avoid=(int(face_at[1] - 260 * z), int(face_at[1] + 300 * z))); im = grain(im, rng)
    return layers, im, clean, face_at, info

def overlay(name, col):
    """海报上不动的那一层：顶上的斜条、名字、黑边框（透明底）。画两遍（黑底、白底）求出透明度。"""
    no, zh, en = INFO[name]
    outs = []
    for base in (0.0, 1.0):
        img = np.full((PH, PW, 3), base, np.float32)
        P1.PW, P1.PH = PW, PH
        P1.ribbon(img, -20, 24, 392, 76, INK, -0.1)
        P1.text(img, "GHOST CHANNEL" if name != "clinic" else "RIPPERDOC", 16, 26, 22, PAPER, angle=5.7)
        P1.text(img, f"NO.{no:02d}", 280, 4, 26, col, angle=5.7)
        P1.text(img, "幽灵频道" if name != "clinic" else "积水区 · 后巷", 20, 58, 26, col, P1.FONT_BLACK, angle=5.7)
        P1.ransom(img, zh, 26, PH - 236, (96 if len(zh) <= 2 else 84) if len(zh) > 1 else 112, col, no, gap=-4)
        P1.ransom(img, en, 28, PH - 112, 30, col, no + 3, fonts=[P1.FONT_LATIN], gap=-2, styles=[(PAPER, INK), (INK, PAPER), (INK, col), (PAPER, INK)])
        img[:6] = INK; img[-6:] = INK; img[:, :6] = INK; img[:, -6:] = INK
        img[6:8, 6:-6] = col * 0.6; img[-8:-6, 6:-6] = col * 0.6
        outs.append(img)
    a = np.clip(1 - (outs[1] - outs[0]).max(-1), 0, 1)
    rgb = np.where(a[..., None] > 0.01, outs[0] / np.maximum(a[..., None], 1e-3), 0)
    return np.dstack([np.clip(rgb, 0, 1), a])

def poster(name):
    no, zh, en = INFO[name]
    layers, im, clean, face_at, info = art(name)
    col = hexf(info["main"])
    ov = overlay(name, col)
    base = np.array(im.resize((PW, PH), Image.LANCZOS).convert("RGB")).astype(np.float32) / 255
    img = base * (1 - ov[..., 3:4]) + ov[..., :3] * ov[..., 3:4]
    # 对话框头像：从没加故障的图上裁脸（正方形），224×224，下边渐隐
    fx, fy = face_at; r = 470
    face = clean.crop((int(fx - r), int(fy - r * 0.95), int(fx + r), int(fy + r * 1.05))).resize((224, 224), Image.LANCZOS).convert("RGBA")
    fa = np.array(face).astype(np.float32); fa[..., 3] *= np.clip((223 - np.arange(224)) / 40.0, 0, 1)[:, None]
    return img, Image.fromarray(fa.astype(np.uint8)), layers, ov, info, im

def live(name, layers, ov, info, grain_src, outdir):
    """Live2D 式分层：每层裁到自己的范围存一张，加上不动的噪点层和海报外框层，写 live.json（位置、动法、转轴）。"""
    d = os.path.join(outdir, "live", name); os.makedirs(d, exist_ok=True)
    meta = {"w": PW, "h": PH, "neck": [round(v / SS, 1) for v in info["neck_t"]], "headc": [round(v / SS, 1) for v in info["headc_t"]], "layers": []}
    used = {}
    for n, k, im in layers:
        small = im.resize((PW, PH), Image.LANCZOS)
        bb = small.getbbox()
        if not bb: continue
        if k != "bg":                                                       # 会动的层四周留一点边，转动时不会切到
            bb = (max(0, bb[0] - 2), max(0, bb[1] - 2), min(PW, bb[2] + 2), min(PH, bb[3] + 2))
        else: bb = (0, 0, PW, PH)
        key = n if n not in used else f"{n}{used[n]}"; used[n] = used.get(n, 1) + 1
        small.crop(bb).save(os.path.join(d, key + ".png"))
        meta["layers"].append({"name": key, "kind": k, "x": bb[0], "y": bb[1], "w": bb[2] - bb[0], "h": bb[3] - bb[1]})
    # 噪点：只要黑点（用加了噪点的图减掉干净的图，取变黑的地方）
    g = np.array(grain_src.resize((PW, PH), Image.NEAREST).convert("RGB")).astype(np.int16)
    ys = np.arange(PH)[:, None] / PH
    rng = np.random.default_rng(3); m = (rng.random((PH, PW)) < np.clip((ys - 0.72) / 0.28, 0, 1) ** 1.3 * 0.5)
    gr = np.zeros((PH, PW, 4), np.uint8); gr[m] = (16, 12, 20, 255)
    Image.fromarray(gr).save(os.path.join(d, "grain.png")); meta["layers"].append({"name": "grain", "kind": "static", "x": 0, "y": 0, "w": PW, "h": PH})
    Image.fromarray((ov * 255).astype(np.uint8)).save(os.path.join(d, "frame.png")); meta["layers"].append({"name": "frame", "kind": "static", "x": 0, "y": 0, "w": PW, "h": PH})
    with open(os.path.join(d, "live.json"), "w", encoding="utf-8") as fp: json.dump(meta, fp, ensure_ascii=False, indent=1)

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for n in (ONLY or list(INFO)):
        img, face, layers, ov, info, im = poster(n)
        Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUT, f"poster_{n}.png"))
        live(n, layers, ov, info, im, OUT)
        if n != "clinic": face.save(os.path.join(OUT, f"{n}_face.png"))
        print(n)
