"""把海报原图里的形象抠出来（透明底），给对话框用：去掉白纸底、底部噪点、伸出去的故障横条，
剪影里被围住的浅色（镜子的镜面、牙、高光）留着。"""
import numpy as np, cv2
from PIL import Image
def silhouette(rgb):
    """整张画布大小的剪影遮罩（0/255）：白纸底、底部噪点、伸出去的故障横条以外的部分。"""
    h, w = rgb.shape[:2]
    hsv = cv2.cvtColor(rgb[..., ::-1].copy(), cv2.COLOR_BGR2HSV); S, V = hsv[..., 1].astype(np.float32), hsv[..., 2].astype(np.float32)
    g = V; mu = cv2.blur(g, (9, 9)); sd = np.sqrt(np.maximum(cv2.blur(g * g, (9, 9)) - mu * mu, 0))
    lowsat = cv2.blur(S, (9, 9)) < 60
    paper = ((S < 45) & (V > 200)) | (lowsat & (sd > 30))           # 白纸，或者黑白噪点（低饱和、明暗跳得厉害）
    ink = (~paper).astype(np.uint8) * 255
    core = cv2.morphologyEx(ink, cv2.MORPH_OPEN, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9)))   # 去掉细横条、小点
    n, lab, st, _ = cv2.connectedComponentsWithStats(core)
    big = max(range(1, n), key=lambda i: st[i, 4]); core = ((lab == big) | ((st[lab, 4] > 0.15 * st[big, 4]) & (lab > 0))).astype(np.uint8) * 255
    keep = cv2.bitwise_and(ink, cv2.dilate(core, np.ones((7, 7), np.uint8)))   # 尖刺的细尖补回来
    # 被剪影围住的洞（镜面、牙、眼白）全部补上
    pad = cv2.copyMakeBorder(keep, 1, 1, 1, 1, cv2.BORDER_CONSTANT, 0); ff = pad.copy(); m = np.zeros((h + 4, w + 4), np.uint8)
    cv2.floodFill(ff, m, (0, 0), 255); holes = cv2.bitwise_not(ff)[1:-1, 1:-1]
    return cv2.bitwise_or(keep, holes)
def cutout(src, dst, H=420):
    rgb = np.asarray(Image.open(src).convert('RGB'))
    a = cv2.GaussianBlur(silhouette(rgb), (0, 0), 0.7)
    out = np.dstack([rgb, a]); ys, xs = np.nonzero(a > 8); y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    im = Image.fromarray(out[y0:y1, x0:x1]); s = H / im.height
    im = im.resize((max(1, round(im.width * s)), H), Image.LANCZOS); im.save(dst); return im
if __name__ == '__main__':
    ids = ['nihime', 'forgeheart', 'doorman', 'serpent', 'mirror', 'timeslit']
    ims = [cutout(f'{i}_540.png', f'out/{i}_cut.png') for i in ids]
    W = sum(i.width for i in ims) + 20 * len(ims); sheet = Image.new('RGBA', (W, 440), (20, 14, 26, 255)); x = 10
    for i in ims: sheet.alpha_composite(i, (x, 10)); x += i.width + 20
    sheet.convert('RGB').save('_cut.png')
