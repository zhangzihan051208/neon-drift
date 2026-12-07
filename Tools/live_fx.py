"""用法：python Tools/live_fx.py（在仓库根目录运行；会先调 live_split 重新切层，再加特效）。
给分层立绘加每个 AI 的专属小动画（逐帧画好，横排成一张图；游戏里按 fps / period 播）。纯代码，不花钱。
镜：镜面扫过一道反光 + 闪星；霓姬：电弧噼啪 + 星星眼闪；熔心：头灯和炉栅明暗 + 火星上飘；
门客：单片眼镜闪光 + 锁孔一呼一吸；蛇母：眼睛泛光 + 酸液滴落；时隙：表盘指针走动（分针每秒跳一格）。"""
import json, math, os, random
import numpy as np, cv2
from PIL import Image, ImageDraw, ImageFilter
W, H = 540, 800

def hexc(h, a=255): return tuple(int(h[i:i+2], 16) for i in (1, 3, 5)) + (a,)
def blank(): return Image.new('RGBA', (W, H), (0, 0, 0, 0))
def star(d, cx, cy, r, col, w=None):
    w = w or max(1.5, r * 0.18)
    d.polygon([(cx, cy - r), (cx + w, cy - w), (cx + r, cy), (cx + w, cy + w), (cx, cy + r), (cx - w, cy + w), (cx - r, cy), (cx - w, cy - w)], fill=col)
def glow(img, rad):
    g = img.filter(ImageFilter.GaussianBlur(rad)); out = blank(); out.alpha_composite(g); out.alpha_composite(img); return out
def mask_img(img, m):
    a = np.asarray(img).copy(); a[..., 3] = (a[..., 3].astype(np.float32) * (m.astype(np.float32) / 255)).astype(np.uint8); return Image.fromarray(a)

def add_anim(out, meta, name, frames, fps, period=0.0, delay=0.0, follow='', body_prescale=False):
    """frames：整张画布大小的 RGBA 帧。裁到所有帧的并集，横排（每帧左右留 2px 空，避免取样串帧）。"""
    arrs = [np.asarray(f) for f in frames]
    al = np.max([a[..., 3] for a in arrs], axis=0)
    ys, xs = np.nonzero(al > 2)
    x0, x1, y0, y1 = max(0, xs.min() - 2), min(W, xs.max() + 3), max(0, ys.min() - 2), min(H, ys.max() + 3)
    fw, fh = x1 - x0, y1 - y0
    if body_prescale:                                              # 和 body 层一样预缩 1/1.02（游戏里按底边中点放大）
        s = 1 / 1.02; nx0 = W / 2 + (x0 - W / 2) * s; ny0 = H + (y0 - H) * s
        cw, ch = max(1, round(fw * s)), max(1, round(fh * s))
        crops = [Image.fromarray(a[y0:y1, x0:x1]).resize((cw, ch), Image.LANCZOS) for a in arrs]; x0, y0, fw, fh = nx0, ny0, cw, ch
    else:
        crops = [Image.fromarray(a[y0:y1, x0:x1]) for a in arrs]
    pad = 2; sheet = Image.new('RGBA', ((fw + 2 * pad) * len(crops), fh), (0, 0, 0, 0))
    for i, c in enumerate(crops): sheet.paste(c, (i * (fw + 2 * pad) + pad, 0))
    sheet.save(os.path.join(out, name + '.png'))
    L = dict(name=name, kind='anim', x=float(x0) - pad, y=float(y0), w=float(fw + 2 * pad), h=float(fh), frames=len(frames), fps=fps, period=period, delay=delay, follow=follow)
    meta['layers'].insert(len(meta['layers']) - 1, L)              # 放在 frame（名字条、边框）下面

def eye_centers(meta):
    return sorted([(l['x'] + l['w'] / 2, l['y'] + l['h'] / 2) for l in meta['layers'] if l['kind'] == 'eyes'])

def sparkle(cx, cy, n, rmax, col='#ffffff', tint=None):
    fr = []
    for i in range(n):
        u = math.sin(math.pi * (i + 1) / (n + 1)); im = blank(); d = ImageDraw.Draw(im)
        if tint: d.ellipse([cx - rmax * u * 0.9, cy - rmax * u * 0.9, cx + rmax * u * 0.9, cy + rmax * u * 0.9], fill=hexc(tint, int(90 * u)))
        star(d, cx, cy, rmax * u, hexc(col, 255)); star(d, cx, cy, rmax * u * 0.45, hexc(col, 255), w=1.2)
        fr.append(glow(im, 3))
    return fr

def mirror(src, out, meta):
    rgb = np.asarray(Image.open(src).convert('RGB')); hsv = cv2.cvtColor(rgb[..., ::-1].copy(), cv2.COLOR_BGR2HSV)
    glass = ((hsv[..., 2] > 170) & (hsv[..., 1] < 70)).astype(np.uint8) * 255
    e = np.zeros((H, W), np.uint8); cv2.ellipse(e, (275, 390), (122, 178), 0, 0, 360, 255, -1); glass &= e
    glass = cv2.morphologyEx(glass, cv2.MORPH_CLOSE, np.ones((5, 5), np.uint8))
    ys, xs = np.nonzero(glass); gx0, gx1, gy0, gy1 = xs.min(), xs.max(), ys.min(), ys.max()
    fr = []
    n = 14
    for i in range(n):
        u = i / (n - 1); im = blank(); d = ImageDraw.Draw(im)
        c = gx0 - 120 + (gx1 - gx0 + 240) * u                        # 斜着扫过去
        for off, wid, al in ((0, 40, 185), (54, 14, 235)):
            x = c + off; k = 0.6
            d.polygon([(x - wid, gy0 - 20), (x + wid, gy0 - 20), (x + wid - (gy1 - gy0 + 40) * k, gy1 + 20), (x - wid - (gy1 - gy0 + 40) * k, gy1 + 20)], fill=(255, 255, 255, al))
        fr.append(mask_img(im.filter(ImageFilter.GaussianBlur(2)), glass))
    fr += sparkle(gx1 - 25, gy0 + 40, 6, 26, tint='#e8d8de')
    add_anim(out, meta, 'fx_glint', fr, fps=24, period=3.4, delay=0.6, follow='head')

def bolt(d, x, y, ang, length, col, rng):
    pts = [(x, y)]; n = 6
    for k in range(1, n + 1):
        t = k / n; px = x + math.cos(ang) * length * t + rng.uniform(-9, 9); py = y + math.sin(ang) * length * t + rng.uniform(-9, 9); pts.append((px, py))
    d.line(pts, fill=col, width=5, joint='curve'); d.line(pts, fill=(255, 255, 255, 255), width=2)

def nihime(src, out, meta):
    rng = random.Random(3); spots = [(110, 230), (420, 210), (150, 520), (400, 470), (300, 140)]
    fr = []
    for i in range(7):
        im = blank(); d = ImageDraw.Draw(im)
        if i < 6:
            for (x, y) in rng.sample(spots, 2): bolt(d, x, y, rng.uniform(0, 2 * math.pi), rng.uniform(40, 75), hexc('#ff7ac8'), rng)
        fr.append(glow(im, 4))
    add_anim(out, meta, 'fx_arcs', fr, fps=14, period=2.3, follow='')
    ec = eye_centers(meta)
    if ec: cx, cy = ec[-1]; add_anim(out, meta, 'fx_star', sparkle(cx, cy, 8, 22, tint='#ff7ac8'), fps=16, period=3.1, delay=1.2, follow='head')

def forgeheart(src, out, meta):
    rgb = np.asarray(Image.open(src).convert('RGB')); hsv = cv2.cvtColor(rgb[..., ::-1].copy(), cv2.COLOR_BGR2HSV)
    hot = ((hsv[..., 2] > 170) & (hsv[..., 1] > 120)).astype(np.uint8) * 255
    grill = np.zeros_like(hot); grill[425:495, 200:340] = hot[425:495, 200:340]
    lamp = np.zeros_like(hot); lamp[245:300, 240:300] = hot[245:300, 240:300]
    fr = []; n = 12
    for i in range(n):
        u = 0.5 + 0.5 * math.sin(2 * math.pi * i / n); f = 0.55 + 0.45 * random.Random(i).random()
        im = blank(); d = ImageDraw.Draw(im)
        r = 26 + 10 * u; d.ellipse([270 - r, 272 - r, 270 + r, 272 + r], fill=(255, 210, 120, int(70 + 60 * u)))
        for k in range(4):
            a = math.radians(45 * k + 8 * u); L = 40 + 16 * u
            d.line([(270 - math.cos(a) * L, 272 - math.sin(a) * L), (270 + math.cos(a) * L, 272 + math.sin(a) * L)], fill=(255, 230, 170, int(110 * u)), width=2)
        g = Image.fromarray(np.dstack([np.full((H, W), 255, np.uint8), np.full((H, W), 220, np.uint8), np.full((H, W), 140, np.uint8), (grill * 0.55 * f).astype(np.uint8)]))
        im.alpha_composite(g); fr.append(im.filter(ImageFilter.GaussianBlur(2.5)))
    add_anim(out, meta, 'fx_heat', fr, fps=10, follow='head')
    rng = random.Random(7); parts = [(rng.uniform(40, 500), rng.uniform(0, 1), rng.uniform(2, 4), rng.uniform(-0.6, 0.6)) for _ in range(26)]
    fr = []; n = 24
    for i in range(n):
        im = blank(); d = ImageDraw.Draw(im)
        for (x, ph, s, sw) in parts:
            p = (ph + i / n) % 1.0; y = 780 - p * 700; xx = x + math.sin(p * 9 + x) * 14 + sw * p * 60
            a = int(255 * min(1, (1 - p) * 2.2))
            d.rectangle([xx - s / 2, y - s, xx + s / 2, y + s], fill=(255, 170, 60, a))
        fr.append(glow(im, 2))
    add_anim(out, meta, 'fx_embers', fr, fps=12, follow='')

def doorman(src, out, meta):
    ec = eye_centers(meta)
    if ec: cx, cy = ec[-1]; add_anim(out, meta, 'fx_monocle', sparkle(cx + 6, cy - 8, 8, 24, tint='#e8b030'), fps=18, period=3.7, delay=0.4, follow='head')
    rgb = np.asarray(Image.open(src).convert('RGB')); hsv = cv2.cvtColor(rgb[..., ::-1].copy(), cv2.COLOR_BGR2HSV)
    gold = ((hsv[..., 2] > 170) & (hsv[..., 1] > 90)).astype(np.uint8) * 255
    key = np.zeros_like(gold); key[495:610, 225:320] = gold[495:610, 225:320]
    key = cv2.dilate(key, np.ones((3, 3), np.uint8)); g = cv2.GaussianBlur(key, (0, 0), 9)
    g = np.clip(g.astype(np.float32) * 2.2 + key * 0.6, 0, 255)
    fr = []; n = 20
    for i in range(n):
        u = 0.5 + 0.5 * math.sin(2 * math.pi * i / n)
        fr.append(Image.fromarray(np.dstack([np.full((H, W), 255, np.uint8), np.full((H, W), 215, np.uint8), np.full((H, W), 110, np.uint8), (g * (0.15 + 0.6 * u)).astype(np.uint8)])))
    add_anim(out, meta, 'fx_keyhole', fr, fps=10, follow='body', body_prescale=True)

def serpent(src, out, meta):
    eyes = np.zeros((H, W), np.uint8)
    for l in meta['layers']:
        if l['kind'] == 'eyes':
            a = np.asarray(Image.open(os.path.join(out, l['name'] + '.png')))[..., 3]
            x, y = int(l['x']), int(l['y']); eyes[y:y + a.shape[0], x:x + a.shape[1]] = np.maximum(eyes[y:y + a.shape[0], x:x + a.shape[1]], a)
    g = cv2.GaussianBlur(eyes, (0, 0), 9).astype(np.float32) * 1.0
    fr = []; n = 20
    for i in range(n):
        u = 0.5 + 0.5 * math.sin(2 * math.pi * i / n)
        fr.append(Image.fromarray(np.dstack([np.full((H, W), 225, np.uint8), np.full((H, W), 255, np.uint8), np.full((H, W), 120, np.uint8), np.clip(g * (0.1 + 0.45 * u), 0, 255).astype(np.uint8)])))
    add_anim(out, meta, 'fx_eyeglow', fr, fps=10, follow='head')
    rgb = np.asarray(Image.open(src).convert('RGB')); hsv = cv2.cvtColor(rgb[..., ::-1].copy(), cv2.COLOR_BGR2HSV)
    acid = (hsv[..., 2] > 170) & (hsv[..., 1] > 120) & (hsv[..., 0] > 25) & (hsv[..., 0] < 45)
    tips = []
    for y in range(360, 720, 2):
        row = np.nonzero(acid[y] & ~acid[min(H - 1, y + 6)])[0]
        for x in row[::7]: tips.append((int(x), y))
    rng = random.Random(5); rng.shuffle(tips); chosen = []
    for t in tips:
        if all(abs(t[0] - c[0]) > 40 for c in chosen): chosen.append(t)
        if len(chosen) == 6: break
    phases = [rng.random() for _ in chosen]
    fr = []; n = 24
    for i in range(n):
        im = blank(); d = ImageDraw.Draw(im)
        for (x, y), ph in zip(chosen, phases):
            p = (ph + i / n) % 1.0
            if p < 0.35: r = 2 + 4 * p / 0.35; d.ellipse([x - r, y - r * 0.4, x + r, y + r * 1.4], fill=hexc('#c8f04a'))
            else:
                q = (p - 0.35) / 0.65; yy = y + q * q * 70; a = int(255 * (1 - q))
                d.ellipse([x - 4, yy - 3, x + 4, yy + 7], fill=hexc('#c8f04a', a))
        fr.append(im)
    add_anim(out, meta, 'fx_drips', fr, fps=12, follow='body', body_prescale=True)

def timeslit(src, out, meta):
    px, py = 268, 325
    rgb = np.asarray(Image.open(src).convert('RGB')); bgr = rgb[..., ::-1].copy(); hsv = cv2.cvtColor(bgr, cv2.COLOR_BGR2HSV)
    lav = ((hsv[..., 2] > 170) & (hsv[..., 1] < 140)).astype(np.uint8) * 255
    disk = np.zeros((H, W), np.uint8); cv2.circle(disk, (px, py), 58, 255, -1)
    dial = np.zeros((H, W), np.uint8); cv2.circle(dial, (px, py), 100, 255, -1); dial &= cv2.morphologyEx(lav, cv2.MORPH_CLOSE, np.ones((15, 15), np.uint8))
    hands = (disk > 0) & (lav == 0) & (cv2.dilate(dial, np.ones((25, 25), np.uint8)) > 0)
    hands = cv2.dilate(hands.astype(np.uint8) * 255, np.ones((5, 5), np.uint8))
    hands[py + 14:] = 0                                            # 只擦表盘上的指针，别碰下面的笑
    # 把原来的指针从头层上擦掉（补成表盘色），指针改成动画层画
    hl = next(l for l in meta['layers'] if l['name'] == 'head')
    hp = os.path.join(out, 'head.png'); ha = np.asarray(Image.open(hp)).copy()
    x0, y0 = int(hl['x']), int(hl['y']); h_, w_ = ha.shape[:2]
    fixed = cv2.inpaint(bgr, hands, 7, cv2.INPAINT_TELEA)[..., ::-1]
    sub = hands[y0:y0 + h_, x0:x0 + w_] > 0; ha[..., :3][sub] = fixed[y0:y0 + h_, x0:x0 + w_][sub]
    Image.fromarray(ha).save(hp)
    bga = np.asarray(Image.open(os.path.join(out, 'bg.png')).convert('RGB'))     # bg 不改：被头盖住
    clip = cv2.dilate(dial, np.ones((7, 7), np.uint8))
    col = hexc('#3d1580')
    fr = []; n = 12
    for i in range(n):
        im = blank(); d = ImageDraw.Draw(im)
        am = math.radians(-90 + 30 * i); ah = math.radians(-120 + 2.5 * i)
        for ang, L, w in ((ah, 44, 10), (am, 56, 7)):
            ex, ey = px + math.cos(ang) * L, py + math.sin(ang) * L; nx, ny = -math.sin(ang) * w / 2, math.cos(ang) * w / 2
            d.polygon([(px + nx, py + ny), (ex, ey), (px - nx, py - ny)], fill=col)
        d.ellipse([px - 6, py - 6, px + 6, py + 6], fill=col)
        fr.append(mask_img(im, clip))
    add_anim(out, meta, 'fx_hands', fr, fps=1, follow='head')

FX = dict(mirror=mirror, nihime=nihime, forgeheart=forgeheart, doorman=doorman, serpent=serpent, timeslit=timeslit)
def run(cid, src, out):
    mp = os.path.join(out, 'live.json'); meta = json.load(open(mp))
    meta['layers'] = [l for l in meta['layers'] if l.get('kind') != 'anim']
    FX[cid](src, out, meta)
    json.dump(meta, open(mp, 'w'), indent=1); print(cid, [l['name'] for l in meta['layers'] if l['kind'] == 'anim'])
if __name__ == '__main__':
    import sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import live_split
    root = 'Assets/StreamingAssets/Channel'
    for cid in FX:
        out = f'{root}/live/{cid}'; srcimg = f'images/角色/幽灵频道/海报原图/{cid}.png'
        live_split.run(cid, srcimg, out, f'{out}/frame.png')
        os.replace(f'{out}/_poster.png', f'{root}/poster_{cid}.png'); os.replace(f'{out}/_face.png', f'{root}/{cid}_face.png')
        run(cid, srcimg, out)
