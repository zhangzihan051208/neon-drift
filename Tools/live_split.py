"""用法：python Tools/live_split.py（在仓库根目录运行）。原图（Nano Banana Pro 生成，540×800）在 images/角色/幽灵频道/海报原图/。
把一张平涂碎片风海报拆成 LivePortrait 用的分层（不花钱，纯代码）。
层：bg(整张，预缩 1/1.03 抵消游戏里的放大) / back(头周围一圈碎片，羽化) / body(脖子以下，预缩 1/1.02) /
head(脸，椭圆羽化，眼睛位置用 inpaint 补成脸色) / eyes*(按亮色抠的眼睛，每只一层，用来眨眼) / frame(沿用名字条和边框)。"""
import json, os, sys, shutil
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import live_cutout
import numpy as np, cv2
from PIL import Image
W, H = 540, 800
# 每个角色：头心、头椭圆半径、脖子、眼睛搜索框、眼睛颜色判据
P = {
 'nihime':    dict(hc=(255,360), r=(88,92),   neck=(255,455), eb=(180,305,315,380), eye='bright'),
 'forgeheart':dict(hc=(270,340), r=(128,165), neck=(270,505), eb=(205,325,335,385), eye='bright'),
 'doorman':   dict(hc=(315,320), r=(150,180), neck=(305,500), eb=(220,320,410,390), eye='bright'),
 'serpent':   dict(hc=(268,215), r=(112,125), neck=(268,340), eb=(190,190,340,252), eye='bright'),
 'mirror':    dict(hc=(275,390), r=(130,185), neck=(275,600), eb=(150,280,400,500), eye='sat'),
 'timeslit':  dict(hc=(270,300), r=(118,122), neck=(270,420), eb=None, eye=None),
}
def ellipse_mask(c, r, grow=0):
    m = np.zeros((H, W), np.uint8)
    cv2.ellipse(m, (int(c[0]), int(c[1])), (int(r[0]+grow), int(r[1]+grow)), 0, 0, 360, 255, -1)
    return m
def feather(m, k): return cv2.GaussianBlur(m, (0, 0), k)
def prescale(img, s, cx, cy):
    M = np.float32([[1/s, 0, cx - cx/s], [0, 1/s, cy - cy/s]])
    return cv2.warpAffine(img, M, (W, H), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
def save(out, name, rgba, layers, kind):
    a = rgba[..., 3]
    ys, xs = np.nonzero(a > 2)
    if len(xs) == 0: return
    x0, x1, y0, y1 = xs.min(), xs.max()+1, ys.min(), ys.max()+1
    Image.fromarray(rgba[y0:y1, x0:x1]).save(os.path.join(out, name + '.png'))
    layers.append(dict(name=name, kind=kind, x=int(x0), y=int(y0), w=int(x1-x0), h=int(y1-y0)))
def run(cid, src, out, frame):
    p = P[cid]; os.makedirs(out, exist_ok=True)
    rgb = np.asarray(Image.open(src).convert('RGB')); bgr = rgb[..., ::-1].copy()
    hsv = cv2.cvtColor(bgr, cv2.COLOR_BGR2HSV); S_, V_ = hsv[..., 1], hsv[..., 2]
    layers = []
    sil = cv2.GaussianBlur(live_cutout.silhouette(rgb), (0, 0), 0.7).astype(np.float32) / 255   # 只留形象本身，海报的方形底去掉
    # 原图的碎片画到了画布边上，会切出笔直的边：靠近画布边缘的一圈按锯齿渐隐掉
    rng = np.random.default_rng(11)
    def jag(n): return np.repeat(rng.uniform(0, 34, n // 9 + 2), 9)[:n] + rng.uniform(0, 6, n)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    jl, jr, jt = jag(H)[:, None], jag(H)[:, None], jag(W)[None, :]
    fade = np.minimum.reduce([(xx - jl) / 14, (W - 1 - xx - jr) / 14, (yy - jt) / 14, np.full((H, W), 1.0, np.float32)])
    sil = sil * np.clip(fade, 0, 1)
    def rgba(img, alpha, m=None):
        m = sil if m is None else m
        return np.dstack([img, (alpha.astype(np.float32) * m).astype(np.uint8)]).astype(np.uint8)
    # 眼睛：搜索框 ∩ 头椭圆里的亮色块
    eyes = np.zeros((H, W), np.uint8)
    if p['eb']:
        x0, y0, x1, y1 = p['eb']; box = np.zeros((H, W), bool); box[y0:y1, x0:x1] = True
        if p['eye'] == 'bright': cand = (V_ > 150) & (S_ > 90)
        else: cand = (S_ > 110) & (V_ > 80)
        eyes = ((cand & box & (ellipse_mask(p['hc'], p['r']) > 0)) * 255).astype(np.uint8)
        eyes = cv2.morphologyEx(eyes, cv2.MORPH_CLOSE, np.ones((5, 5), np.uint8))
        eyes = cv2.dilate(eyes, np.ones((3, 3), np.uint8))
    # 头：眼睛处补成周围的脸色
    face = cv2.inpaint(bgr, cv2.dilate(eyes, np.ones((5, 5), np.uint8)), 6, cv2.INPAINT_TELEA)[..., ::-1] if eyes.any() else rgb
    head_a = feather(ellipse_mask(p['hc'], p['r'], -6), 7)
    # 背后一圈：比头大的椭圆，减掉头，只取脖子以上
    ring = ellipse_mask(p['hc'], (p['r'][0]*2.1, p['r'][1]*1.9))
    ring[int(p['neck'][1]):] = 0
    ring = feather(ring, 22)
    # 身体：脖子以下
    body = np.zeros((H, W), np.uint8); body[int(p['neck'][1]) - 30:] = 255; body = feather(body, 18)
    bgimg = prescale(rgb, 1.03, W/2, H/2)
    save(out, 'bg', rgba(bgimg, np.full((H, W), 255), prescale(sil, 1.03, W/2, H/2)), layers, 'bg')
    save(out, 'hair', rgba(rgb, ring), layers, 'back')
    bimg = prescale(rgb, 1.02, W/2, H)               # 游戏里身体按底边中点放大 1.02
    bm = prescale(np.dstack([body]*3), 1.02, W/2, H)[..., 0]
    save(out, 'body', rgba(bimg, bm, prescale(sil, 1.02, W/2, H)), layers, 'body')
    save(out, 'head', rgba(face, head_a), layers, 'head')
    n, lab, st, _ = cv2.connectedComponentsWithStats((eyes > 0).astype(np.uint8))
    k = 0
    for i in range(1, n):
        if st[i, 4] < 25: continue
        m = ((lab == i) * 255).astype(np.uint8); m = feather(m, 0.8)
        save(out, f'eyes{k}', rgba(rgb, m), layers, 'eyes'); k += 1
    fr = np.asarray(Image.open(frame).convert('RGBA')).copy()
    edge = np.zeros((H, W), bool); edge[:7] = True; edge[-7:] = True; edge[:, :7] = True; edge[:, -7:] = True
    edge[:100, :390] = False                                        # 左上角的频道标签贴着边，留着
    if fr[0, 0, 3] > 0 or fr[H // 2, 2, 3] > 0: fr[edge] = 0        # 去掉外圈边框（已经去过就不再动）
    Image.fromarray(fr).save(os.path.join(out, 'frame.png'))
    layers.append(dict(name='frame', kind='static', x=0, y=0, w=W, h=H))
    meta = dict(w=W, h=H, neck=[float(v) for v in p['neck']], headc=[float(v) for v in p['hc']], headr=[float(v) for v in p['r']], amp=0.6, layers=layers)
    json.dump(meta, open(os.path.join(out, 'live.json'), 'w'), indent=1)
    # 静态海报（叠上名字条和边框）和对话框头像
    fr = Image.open(frame).convert('RGBA'); post = Image.fromarray(rgb).convert('RGBA'); post.alpha_composite(fr)
    post.convert('RGB').save(os.path.join(out, '_poster.png'))
    s = int(max(p['r']) * 2.3); cx, cy = p['hc']
    x0 = int(min(max(0, cx - s/2), W - s)); y0 = int(min(max(0, cy - s/2), H - s))
    Image.fromarray(rgb).crop((x0, y0, x0+s, y0+s)).resize((224, 224), Image.LANCZOS).save(os.path.join(out, '_face.png'))
    print(cid, 'eyes', k, [l['name'] for l in layers])
if __name__ == '__main__':
    root = 'Assets/StreamingAssets/Channel'
    for cid in P:
        out = f'{root}/live/{cid}'
        run(cid, f'images/角色/幽灵频道/海报原图/{cid}.png', out, f'{out}/frame.png')
        os.replace(f'{out}/_poster.png', f'{root}/poster_{cid}.png'); os.replace(f'{out}/_face.png', f'{root}/{cid}_face.png')
