"""按游戏里同样的动法（ChoiceMenu 里的 LivePortrait）把分层图动起来，出一张 GIF 预览。"""
import json, math, sys, os
import numpy as np
from PIL import Image
def R(deg, px, py):
    a = math.radians(deg); c, s = math.cos(a), math.sin(a)
    return np.array([[1, 0, px], [0, 1, py], [0, 0, 1]]) @ np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]]) @ np.array([[1, 0, -px], [0, 1, -py], [0, 0, 1]])
def S(sx, sy, px, py): return np.array([[sx, 0, px - sx * px], [0, sy, py - sy * py], [0, 0, 1]])
def Tr(x, y): return np.array([[1, 0, x], [0, 1, y], [0, 0, 1.0]])
def frame(d, meta, ims, t, par=(0, 0), blink=1.0, talk=1.0):
    W, H = meta["w"], meta["h"]; nx, ny = meta["neck"]; hx, hy = meta["headc"]
    a = meta.get("amp", 1.0); b = math.sin(2 * math.pi * t / 3.6); th = 1.8 * a * math.sin(0.9 * t)
    px, py = par
    head = Tr(px * 6, py * 4 - 1.5 * b) @ R(th, nx, ny)
    out = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    for i, L in enumerate(meta["layers"]):
        k = L["kind"]; x, y, w, h = L["x"], L["y"], L["w"], L["h"]
        if k == "bg": M = Tr(-px * 4, -py * 3) @ S(1.03, 1.03, W / 2, H / 2)
        elif k == "back": M = Tr(px * 3, py * 2 - b) @ R(th * 0.7 + 2.2 * a * math.sin(1.3 * t + 0.5), hx, hy)
        elif k == "body": M = Tr(px * 4, py * 3) @ S(1.02, 1.02 + 0.012 * b, x + w / 2, y + h)
        elif k == "head": M = head
        elif k == "eyes": M = head @ S(1, blink, x + w / 2, y + h / 2)
        elif k == "mouth": M = head
        elif k == "front": M = head @ R(1.6 * a * math.sin(1.7 * t + 1), hx, hy)
        elif k == "arm": M = Tr(px * 5, py * 4) @ R(2.2 * a * math.sin(1.1 * t + i), x + w / 2, y + h)
        elif k == "fx": M = Tr(px * 8, py * 6 + 7 * math.sin(1.4 * t + i * 1.7))
        elif k == "anim":                                          # 逐帧小动画：period > 0 时每 period 秒播一遍，其余时间不画
            n = L.get("frames", 1); fps = L.get("fps", 12); per = L.get("period", 0); tt = t + L.get("delay", 0)
            f = int((tt % per) * fps) if per > 0 else int(tt * fps) % n
            if f >= n: continue
            fol = L.get("follow", "")
            M = head if fol == "head" else (Tr(px * 4, py * 3) @ S(1.02, 1.02 + 0.012 * b, W / 2, H) if fol == "body" else Tr(px * 8, py * 6))
            M = M @ Tr(x, y); inv = np.linalg.inv(M)
            fw = ims[L["name"]].width // n
            src = ims[L["name"]].crop((f * fw, 0, f * fw + fw, ims[L["name"]].height))
            out.alpha_composite(src.transform((W, H), Image.AFFINE, data=tuple(inv[:2].flatten()), resample=Image.BILINEAR))
            continue
        else: M = np.eye(3)
        M = M @ Tr(x, y)
        inv = np.linalg.inv(M)
        im = ims[L["name"]].transform((W, H), Image.AFFINE, data=tuple(inv[:2].flatten()), resample=Image.BILINEAR)
        out.alpha_composite(im)
    return out
if __name__ == "__main__":
    d = sys.argv[1]; meta = json.load(open(os.path.join(d, "live.json")))
    ims = {L["name"]: Image.open(os.path.join(d, L["name"] + ".png")).convert("RGBA") for L in meta["layers"]}
    frames = []
    for i in range(48):
        t = i / 12
        blink = 0.1 if 30 <= i <= 31 else 1.0
        talk = 1.0
        par = (math.sin(t * 0.8) * 0.8, math.cos(t * 0.6) * 0.4)
        frames.append(frame(d, meta, ims, t, par, blink, talk).convert("RGB"))
    frames[0].save(sys.argv[2], save_all=True, append_images=frames[1:], duration=83, loop=0)
