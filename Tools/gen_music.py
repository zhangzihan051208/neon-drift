"""
NEON DRIFT 背景音乐（占位版）合成器：振荡器、滤波、包络、混响全部用代码做，不用任何采样。
风格要求和音效一致：不吵、朴素、高频削掉；音乐整体比音效小，峰值压到 -9 dBFS。
每首 16 小节，无缝循环（混响尾巴折回开头）。输出 16 bit 立体声 32 kHz WAV。
"""
import sys
import numpy as np
from scipy.signal import butter, lfilter, fftconvolve
from scipy.io import wavfile
SR = 32000
RNG = np.random.default_rng(7)

def mtof(m): return 440.0 * 2 ** ((m - 69) / 12)
def tt(n): return np.arange(n) / SR
def lp(x, f, o=2):
    f = min(f, SR * 0.45); b, a = butter(o, f / (SR / 2), 'low'); return lfilter(b, a, x)
def hp(x, f, o=2):
    b, a = butter(o, f / (SR / 2), 'high'); return lfilter(b, a, x)
def bp(x, f1, f2, o=2):
    b, a = butter(o, [f1 / (SR / 2), min(f2, SR * 0.45) / (SR / 2)], 'band'); return lfilter(b, a, x)
def adsr(n, a=0.01, d=0.1, s=0.7, r=0.1, hold=None):
    """hold：按住多少秒（之后进入释放）。"""
    t = tt(n); hold = (n / SR - r) if hold is None else hold
    e = np.where(t < a, t / max(a, 1e-4), s + (1 - s) * np.exp(-(t - a) / max(d, 1e-4)))
    rel = np.clip(1 - (t - hold) / max(r, 1e-4), 0, 1)
    return e * np.where(t > hold, rel, 1)
def saw(f, n, ph=0.0):
    p = (f * tt(n) + ph) % 1.0; dt = f / SR
    y = 2 * p - 1
    # polyblep 去混叠
    m1 = p < dt; t1 = p[m1] / dt; y[m1] -= t1 + t1 - t1 * t1 - 1
    m2 = p > 1 - dt; t2 = (p[m2] - 1) / dt; y[m2] -= t2 * t2 + t2 + t2 + 1
    return y
def sq(f, n, pw=0.5): return np.sign(np.sin(2 * np.pi * f * tt(n)) - np.cos(np.pi * pw))
def sine(f, n, ph=0.0): return np.sin(2 * np.pi * f * tt(n) + ph)
def tri(f, n): return 2 * np.abs(2 * ((f * tt(n)) % 1) - 1) - 1
def noise(n): return RNG.standard_normal(n)

# ---------------------------------------------------------------- 乐器
def pad(m, dur, bright=1800, det=0.12, a=0.6, r=1.2):
    n = int(SR * (dur + r)); f = mtof(m); y = 0
    for k, d in enumerate((-det, 0, det, -det * 0.5)):
        y = y + saw(f * 2 ** (d / 12), n, ph=k * 0.27)
    y = lp(y / 4, bright, 2); return y * adsr(n, a, 0.8, 0.8, r, hold=dur)
def epiano(m, dur, vel=0.8, r=0.6):              # FM 电钢琴
    n = int(SR * (dur + r)); f = mtof(m); t = tt(n)
    mod = np.sin(2 * np.pi * f * 1.0 * t) * (2.2 * np.exp(-t * 3.5))
    y = np.sin(2 * np.pi * f * t + mod) + 0.25 * np.sin(2 * np.pi * f * 4 * t) * np.exp(-t * 9)
    return lp(y, 3500) * adsr(n, 0.004, 1.2, 0.35, r, hold=dur) * vel
def pluck(m, dur, bright=0.5, damp=0.996):      # Karplus–Strong 拨弦（古筝 / 竖琴），按周期成块计算
    f = mtof(m); n = int(SR * (dur + 1.0)); N = max(2, int(round(SR / f)))
    blk = lp(noise(N) * 0.5, 800 + 5000 * bright, 1); out = []
    for _ in range(n // N + 1):
        out.append(blk); blk = damp * 0.5 * (blk + np.roll(blk, -1))
    out = np.concatenate(out)[:n]
    return out * adsr(n, 0.002, 1.0, 1.0, 0.25, hold=dur + 0.7)
def bass(m, dur, cut=600, kind='saw', dist=0.0):
    n = int(SR * (dur + 0.05)); f = mtof(m)
    y = saw(f, n) * 0.6 + sine(f / 2, n) * 0.6 if kind == 'saw' else sine(f, n) + 0.3 * sine(f * 2, n)
    y = lp(y, cut, 2)
    if dist > 0: y = np.tanh(y * (1 + dist * 6)) / np.tanh(1 + dist * 6)
    return y * adsr(n, 0.005, 0.15, 0.75, 0.05, hold=dur)
def lead(m, dur, vib=0.15, cut=2400, kind='sq'):
    n = int(SR * (dur + 0.3)); f = mtof(m); t = tt(n)
    v = 1 + (2 ** (vib / 12) - 1) * np.sin(2 * np.pi * 5.2 * t) * np.clip((t - 0.15) * 3, 0, 1)
    ph = np.cumsum(f * v) / SR
    if kind == 'sq': y = np.sign(np.sin(2 * np.pi * ph)) * 0.6 + np.sin(2 * np.pi * ph) * 0.4
    elif kind == 'flute': y = np.sin(2 * np.pi * ph) + 0.15 * np.sin(4 * np.pi * ph) + 0.05 * noise(n) * np.exp(-t * 6)
    else: y = 2 * (ph % 1) - 1
    return lp(y, cut, 2) * adsr(n, 0.03, 0.2, 0.8, 0.25, hold=dur)
def choir(m, dur, a=0.8, r=1.5):               # 合唱：几个正弦叠出元音共振峰
    n = int(SR * (dur + r)); f = mtof(m); t = tt(n); y = 0
    for k, d in enumerate((-0.08, 0, 0.08)):
        ff = f * 2 ** (d / 12); src = saw(ff, n, ph=k * 0.3)
        y = y + bp(src, 600, 1200, 2) * 0.8 + bp(src, 220, 500, 2)
    return lp(y / 3, 2600) * adsr(n, a, 1.0, 0.85, r, hold=dur)
def bell(m, dur, r=1.5):
    n = int(SR * (dur + r)); f = mtof(m); t = tt(n)
    y = np.sin(2 * np.pi * f * t + 1.5 * np.sin(2 * np.pi * f * 3.5 * t) * np.exp(-t * 2))
    return y * np.exp(-t * 2.2)
# 鼓
def kick(v=1.0, dur=0.45):
    n = int(SR * dur); t = tt(n); f = 45 + 90 * np.exp(-t * 28)
    y = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 7) + 0.3 * lp(noise(n), 1500) * np.exp(-t * 80)
    return y * v
def snare(v=0.8, dur=0.3, tone=190):
    n = int(SR * dur); t = tt(n)
    y = bp(noise(n), 900, 6000) * np.exp(-t * 18) * 0.9 + np.sin(2 * np.pi * tone * t) * np.exp(-t * 25) * 0.5
    return y * v
def hat(v=0.3, dur=0.06, open_=False):
    n = int(SR * (0.3 if open_ else dur)); t = tt(n)
    return hp(noise(n), 7000, 2) * np.exp(-t * (12 if open_ else 70)) * v
def tom(m, v=0.8):
    n = int(SR * 0.5); t = tt(n); f = mtof(m) * (1 + 0.5 * np.exp(-t * 20))
    return (np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 6) + 0.2 * lp(noise(n), 800) * np.exp(-t * 30)) * v
def clang(v=0.6):                               # 金属敲击（熔炉区）
    n = int(SR * 0.9); t = tt(n); y = 0
    for r_, a_ in ((1, 1), (2.76, 0.6), (5.4, 0.4), (8.93, 0.25)):
        y = y + np.sin(2 * np.pi * 310 * r_ * t) * a_ * np.exp(-t * (3 + r_))
    return lp(y, 5000) * v
def shaker(v=0.2):
    n = int(SR * 0.08); t = tt(n); return bp(noise(n), 4000, 9000) * np.exp(-t * 40) * v
def crackle(n, dens=6):
    y = np.zeros(n); idx = RNG.integers(0, n, int(n / SR * dens)); y[idx] = RNG.uniform(-1, 1, len(idx))
    return lp(y, 3000) * 0.5

# ---------------------------------------------------------------- 编曲
class Track:
    def __init__(s, bpm, bars=16, beats=4):
        s.bpm, s.bars, s.beats = bpm, bars, beats
        s.spb = 60.0 / bpm; s.L = int(SR * s.spb * beats * bars)
        s.tail = int(SR * 4.0)
        s.bus = {}
    def buf(s, name):
        if name not in s.bus: s.bus[name] = np.zeros((s.L + s.tail, 2))
        return s.bus[name]
    def add(s, name, beat, sig, gain=1.0, pan=0.0):
        b = s.buf(name); i = int(round(beat * s.spb * SR))
        if i >= len(b): return
        sig = sig[:len(b) - i] * gain
        b[i:i + len(sig), 0] += sig * np.sqrt(0.5 - pan * 0.5)
        b[i:i + len(sig), 1] += sig * np.sqrt(0.5 + pan * 0.5)
    def render(s, sends, duck=None, master_lp=9000, peak_db=-9.0, width=1.0, rev_len=2.6, rev_decay=2.4, rev_lp=4500, rev_gain=0.035):
        """sends：{bus: (音量, 混响量)}；duck：被底鼓压的 bus 列表。"""
        L, T = s.L, s.tail; dry = np.zeros((L + T, 2)); wet = np.zeros((L + T, 2))
        kick_env = None
        if duck and 'kick' in s.bus:
            k = np.abs(s.bus['kick'][:, 0]); k = lp(k, 8, 1); kick_env = 1 - 0.55 * np.clip(k / (k.max() + 1e-9) * 2.5, 0, 1)
        for name, b in s.bus.items():
            g, rv = sends.get(name, (1.0, 0.2))
            x = b * g
            if duck and name in duck and kick_env is not None: x = x * kick_env[:, None]
            dry += x; wet += x * rv
        # 混响：两路不同的衰减噪声做卷积，左右不相关
        ir_n = int(SR * rev_len); t = tt(ir_n)
        irs = [lp(noise(ir_n), rev_lp) * np.exp(-t * rev_decay) for _ in range(2)]
        for c in range(2):
            irs[c][:int(SR * 0.02)] = 0
            rv = fftconvolve(wet[:, c], irs[c])[:L + T] * rev_gain
            dry[:, c] += rv
        mid = (dry[:, 0] + dry[:, 1]) / 2; side = (dry[:, 0] - dry[:, 1]) / 2 * width
        dry = np.stack([mid + side, mid - side], 1)
        dry = np.stack([lp(dry[:, c], master_lp, 2) for c in range(2)], 1)
        out = dry[:L].copy(); out[:T] += dry[L:L + T]          # 尾巴折回开头：无缝循环
        out = np.tanh(out / (np.abs(out).max() + 1e-9) * 1.4)  # 轻微软削波
        out = out / np.abs(out).max() * 10 ** (peak_db / 20)
        # 首尾 2 ms 交叉，避免接缝的小咔哒
        return out
def save(path, x):
    wavfile.write(path, SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))


# ================================================================ 曲目

# 零的主题（所有曲子里都会以不同乐器出现）：主音 → 小三度 → 大二度 → 下五度，再往上回到小三度
THEME = [(0, 1), (3, .5), (2, .5), (-5, 2), (-2, 1), (0, 1), (3, 1.5), (2, .5)]
def theme(tr, bus, start_beat, root, inst, gain=1.0, pan=0.0, stretch=1.0, octave=0):
    b = start_beat
    for iv, d in THEME:
        tr.add(bus, b, inst(root + iv + 12 * octave, d * stretch * tr.spb * 0.95), gain, pan); b += d * stretch
def chord_notes(root, kind):
    return [root + i for i in {'m': (0, 3, 7), 'M': (0, 4, 7), 'm7': (0, 3, 7, 10), 'M7': (0, 4, 7, 11), '7': (0, 4, 7, 10),
                                'sus': (0, 5, 7), 'dim': (0, 3, 6), 'add9': (0, 4, 7, 14), 'm9': (0, 3, 7, 10, 14)}[kind]]

def T_loading():    # 加载画面：A 小调 84 拍（和开始页面同调同速，接过去不突兀）。意象是零的记忆备份在重启：
                    # 很轻的「心跳」、一串一串的数据琶音、慢慢亮起来的长音，最后一句零的主题像在想起什么
    tr = Track(84); prog = [(57, 'm9'), (53, 'M7'), (50, 'm9'), (52, 'sus')]
    rng = np.random.default_rng(31)
    for bar in range(16):
        r, k = prog[(bar // 2) % 4]; b0 = bar * 4
        if bar % 2 == 0:
            for i, m in enumerate(chord_notes(r, k)[:4]): tr.add('pad', b0, pad(m, 8 * tr.spb, 1300, 0.1, 1.6, 2.4), 0.15, (i - 1.5) * 0.35)
            tr.add('sub', b0, bass(r - 24, 8 * tr.spb, 160, 'sine'), 0.12)
        for bt in (0, 0.42):                                    # 心跳：咚、咚（很闷）
            tr.add('beat', b0 + bt, hp(kick(0.5 if bt == 0 else 0.32, 0.35), 55), 0.22)
        notes = chord_notes(r + 24, k)
        dens = 0.35 + 0.4 * min(1.0, bar / 8)                   # 数据琶音：一开始稀，越来越密，像在一块一块读回来
        for e in range(16):
            if rng.random() < dens:
                m = notes[(e * 3 + bar) % len(notes)] + (12 if e % 8 == 7 else 0)
                tr.add('data', b0 + e * 0.25, pluck(m, 0.15, 0.4, 0.993), 0.13, ((e % 4) - 1.5) * 0.3)
        if bar % 4 == 3: tr.add('bell', b0 + 3, bell(notes[0] + 12, 0.3, 2.0), 0.04, 0.4)
    theme(tr, 'lead', 48, 69, lambda m, d: lead(m, d, 0.15, 1700, 'flute'), 0.12, 0.0)
    n = tr.L; t = tt(n)
    hum = 0.002 * (np.sin(2 * np.pi * 60 * t) + 0.6 * np.sin(2 * np.pi * 120 * t))       # 显像管的电流声
    tr.buf('room')[:n] += np.stack([hum, hum], 1)
    tr.buf('room')[:n] += np.stack([lp(hp(noise(n), 1500), 5000), lp(hp(noise(n), 1500), 5000)], 1) * 0.008
    return tr.render({'pad': (1, 0.6), 'sub': (1, 0.0), 'beat': (1, 0.1), 'data': (1, 0.55), 'bell': (1, 0.8), 'lead': (1, 0.7), 'room': (1, 0)},
                     master_lp=6500, rev_len=3.5, rev_decay=1.7, rev_lp=5000)


def T_clinic():     # 回声诊所：F 大调 lo-fi，76 拍，电钢琴 + 唱片噪声
    tr = Track(76); prog = [(53, 'M7'), (52, 'm7'), (50, 'm7'), (48, 'M7')]
    for bar in range(16):
        r, k = prog[bar % 4]
        for i, m in enumerate(chord_notes(r, k)):
            tr.add('ep', bar * 4, epiano(m, 1.6 * tr.spb, 0.5), 0.3, (i - 1.5) * 0.2)
            tr.add('ep', bar * 4 + 2.5, epiano(m, 1.2 * tr.spb, 0.35), 0.22, (i - 1.5) * 0.2)
        tr.add('bass', bar * 4, bass(r - 12, 1.5 * tr.spb, 250, 'sine'), 0.5); tr.add('bass', bar * 4 + 2.5, bass(r - 12, 1.0 * tr.spb, 250, 'sine'), 0.4)
        tr.add('kick', bar * 4, kick(0.7), 0.5); tr.add('kick', bar * 4 + 2.5, kick(0.5), 0.4)
        tr.add('snare', bar * 4 + 1, snare(0.4, tone=170), 0.35); tr.add('snare', bar * 4 + 3, snare(0.45, tone=170), 0.35)
        for e in range(8): tr.add('hat', bar * 4 + e * 0.5 + (0.08 if e % 2 else 0), hat(0.25 if e % 2 else 0.18), 0.5)
    theme(tr, 'lead', 32, 65, lambda m, d: epiano(m, d, 0.9), 0.32, 0.15)
    tr.buf('vinyl')[:tr.L, 0] += crackle(tr.L) * 0.12; tr.buf('vinyl')[:tr.L, 1] += crackle(tr.L) * 0.12
    return tr.render({'ep': (1, 0.3), 'bass': (1, 0.02), 'kick': (1, 0.05), 'snare': (1, 0.25), 'hat': (1, 0.1), 'lead': (1, 0.4), 'vinyl': (1, 0)},
                     duck=['ep', 'bass'], master_lp=5500)

def T_dragon():     # 龙门夜市：D 小调五声，108 拍，古筝拨弦 + 太鼓 + 笛
    tr = Track(108); pent = [62, 65, 67, 69, 72, 74, 77, 79]; prog = [(50, 'm'), (46, 'M'), (48, 'M'), (45, 'm')]
    for bar in range(16):
        r, k = prog[bar % 4]
        tr.add('drone', bar * 4, pad(r - 12, 4 * tr.spb, 700, 0.05, 0.3, 0.6), 0.2)
        tr.add('drone', bar * 4, pad(r - 5, 4 * tr.spb, 900, 0.05, 0.3, 0.6), 0.1)
        pat = [0, 2, 4, 3, 5, 4, 2, 1] if bar % 2 == 0 else [4, 5, 7, 5, 4, 2, 3, 2]
        for e, p in enumerate(pat):
            if e % 4 == 3 and bar % 4 == 3: continue
            tr.add('zheng', bar * 4 + e * 0.5, pluck(pent[p], 0.4, 0.7, 0.997), 0.3, -0.3 + 0.08 * p)
        for bt, m in ((0, 45), (1.5, 45), (2, 52), (3, 45), (3.5, 48)):
            tr.add('taiko', bar * 4 + bt, tom(m, 1.0 if bt in (0, 2) else 0.6), 0.45)
        if bar % 2: tr.add('snare', bar * 4 + 3.75, snare(0.4, 0.15, 300), 0.25)
        for e in range(4): tr.add('hat', bar * 4 + e + 0.5, shaker(0.3), 0.6, 0.3)
    theme(tr, 'flute', 16, 74, lambda m, d: lead(m, d, 0.3, 3000, 'flute'), 0.17, 0.15)
    theme(tr, 'flute', 48, 74, lambda m, d: lead(m, d, 0.3, 3000, 'flute'), 0.15, -0.15)
    return tr.render({'drone': (1, 0.3), 'zheng': (1, 0.45), 'taiko': (1, 0.2), 'snare': (1, 0.3), 'hat': (1, 0.1), 'flute': (1, 0.6)}, master_lp=8000)

def T_foundry():    # 熔炉区：C 弗里几亚，118 拍，工业：失真贝斯 + 金属敲击 + 蒸汽
    tr = Track(118); prog = [48, 49, 48, 46]
    for bar in range(16):
        r = prog[bar % 4]
        for e in range(16):
            if e in (0, 3, 6, 8, 11, 14): tr.add('bass', bar * 4 + e * 0.25, bass(r - 12 + (1 if e == 14 else 0), 0.22 * tr.spb, 900, dist=0.7), 0.4)
        for bt in (0, 1, 2, 3): tr.add('kick', bar * 4 + bt, kick(0.9), 0.55)
        tr.add('snare', bar * 4 + 1, snare(0.7, tone=150), 0.35); tr.add('snare', bar * 4 + 3, snare(0.7, tone=150), 0.35)
        tr.add('clang', bar * 4 + 2.5, clang(0.6), 0.25, 0.4)
        if bar % 2: tr.add('clang', bar * 4 + 3.75, clang(0.4), 0.18, -0.4)
        for e in range(8): tr.add('hat', bar * 4 + e * 0.5 + 0.25, hat(0.3), 0.4, -0.2)
        if bar % 4 == 3:
            n = int(SR * 1.2); tr.add('steam', bar * 4 + 2, hp(noise(n), 2500) * np.exp(-tt(n) * 3), 0.05, 0.3)
        tr.add('pad', bar * 4, pad(r + 12, 4 * tr.spb, 900, 0.2), 0.12); tr.add('pad', bar * 4, pad(r + 19, 4 * tr.spb, 900, 0.2), 0.08)
    theme(tr, 'lead', 32, 60, lambda m, d: lead(m, d, 0.05, 1600, 'saw'), 0.13, 0)
    return tr.render({'bass': (1, 0.05), 'kick': (1, 0.05), 'snare': (1, 0.3), 'clang': (1, 0.5), 'hat': (1, 0.1), 'steam': (1, 0.3), 'pad': (1, 0.4), 'lead': (1, 0.5)},
                     duck=['bass', 'pad'], master_lp=7500)

def T_sunken():     # 沉没港：F# 小调，72 拍，水下：深垫音 + 气泡琶音 + 次低频
    tr = Track(72); prog = [(54, 'm9'), (50, 'M7'), (57, 'add9'), (52, 'sus')]
    for bar in range(16):
        r, k = prog[(bar // 2) % 4]
        if bar % 2 == 0:
            for i, m in enumerate(chord_notes(r, k)): tr.add('pad', bar * 4, pad(m, 8 * tr.spb, 800, 0.15, 1.5, 2.5), 0.15, (i - 2) * 0.3)
            tr.add('sub', bar * 4, bass(r - 24, 8 * tr.spb, 120, 'sine'), 0.55)
        for e in range(8):
            if (e * 3 + bar) % 5 < 2:
                m = chord_notes(r + 24, k)[(e + bar) % 3]; tr.add('bubble', bar * 4 + e * 0.5, bell(m, 0.2, 1.0), 0.07, ((e % 4) - 1.5) * 0.4)
        for e in range(4): tr.add('shaker', bar * 4 + e + 0.5, shaker(0.25), 0.35, 0.2)
        if bar % 2 == 0: tr.add('kick', bar * 4, kick(0.5), 0.35)
    theme(tr, 'lead', 32, 66, lambda m, d: lead(m, d, 0.1, 1100, 'flute'), 0.14, 0, stretch=1.0)
    n = tr.L; tr.buf('water')[:n] += np.stack([lp(noise(n), 300), lp(noise(n), 300)], 1) * 0.05
    return tr.render({'pad': (1, 0.6), 'sub': (1, 0.0), 'bubble': (1, 0.8), 'shaker': (1, 0.2), 'kick': (1, 0.1), 'lead': (1, 0.8), 'water': (1, 0)}, master_lp=4500)

def T_biodome():    # 生物穹顶：G# 小调，92 拍，起伏的有机垫音 + 滴答 + 弯音
    tr = Track(92); prog = [(56, 'm'), (52, 'M'), (51, 'M'), (50, 'dim')]
    for bar in range(16):
        r, k = prog[bar % 4]; n = int(SR * (4 * tr.spb + 1.2))
        for i, m in enumerate(chord_notes(r, k)):
            p = pad(m, 4 * tr.spb, 1400, 0.25); w = 0.6 + 0.4 * np.sin(2 * np.pi * (tr.bpm / 60 / 2) * tt(len(p)) + i)
            tr.add('pad', bar * 4, p * w, 0.13, (i - 1) * 0.35)
        for e in range(16):
            if (e * 5 + bar * 3) % 7 < 3: tr.add('click', bar * 4 + e * 0.25, hp(noise(int(SR * 0.02)), 2000) * np.exp(-tt(int(SR * 0.02)) * 200), 0.25, ((e * 7) % 5 - 2) * 0.3)
        for bt in (0, 1.75, 2.5): tr.add('kick', bar * 4 + bt, kick(0.6), 0.45)
        tr.add('snare', bar * 4 + 3, snare(0.5, tone=230), 0.3)
        tr.add('bass', bar * 4, bass(r - 24, 1.5 * tr.spb, 400), 0.4); tr.add('bass', bar * 4 + 2.5, bass(r - 24 + 7, 1.2 * tr.spb, 400), 0.35)
    def bendlead(m, d):
        n = int(SR * (d + 0.3)); t = tt(n); f = mtof(m) * (1 - 0.06 * np.exp(-t * 6)); y = np.sin(2 * np.pi * np.cumsum(f) / SR)
        return lp(np.tanh(y * 1.5), 1800) * adsr(n, 0.03, 0.3, 0.7, 0.3, hold=d)
    theme(tr, 'lead', 16, 68, bendlead, 0.16, 0.1); theme(tr, 'lead', 48, 68, bendlead, 0.14, -0.1)
    return tr.render({'pad': (1, 0.5), 'click': (1, 0.3), 'kick': (1, 0.05), 'snare': (1, 0.4), 'bass': (1, 0.05), 'lead': (1, 0.6)}, duck=['pad'], master_lp=6500)

def T_tower():      # 天穹塔：C 利底亚，96 拍，干净冷：竖琴 + 合唱 + 克制的鼓
    tr = Track(96); prog = [(48, 'M7'), (50, 'M'), (47, 'm7'), (52, 'm')]
    for bar in range(16):
        r, k = prog[bar % 4]
        for i, m in enumerate(chord_notes(r + 12, k)[:3]): tr.add('choir', bar * 4, choir(m, 4 * tr.spb), 0.12, (i - 1) * 0.4)
        notes = chord_notes(r + 24, k)
        for e in range(8): tr.add('harp', bar * 4 + e * 0.5, pluck(notes[[0, 1, 2, 1, 2, 3 % len(notes), 2, 1][e] % len(notes)], 0.4, 0.9, 0.998), 0.18, -0.4 + e * 0.1)
        tr.add('bass', bar * 4, bass(r - 12, 3.5 * tr.spb, 260, 'sine'), 0.4)
        tr.add('kick', bar * 4, kick(0.55), 0.4); tr.add('kick', bar * 4 + 2, kick(0.45), 0.35)
        tr.add('snare', bar * 4 + 3, snare(0.35, tone=260), 0.25)
        for e in range(4): tr.add('hat', bar * 4 + e + 0.5, hat(0.15), 0.3, 0.3)
    theme(tr, 'lead', 32, 72, lambda m, d: bell(m, d, 1.5), 0.12, 0.1)
    return tr.render({'choir': (1, 0.7), 'harp': (1, 0.5), 'bass': (1, 0.05), 'kick': (1, 0.1), 'snare': (1, 0.5), 'hat': (1, 0.2), 'lead': (1, 0.7)}, master_lp=8500, width=1.2)

def T_deepweb():    # 深网：Eb 大调蒸汽波，72 拍，慢下来的电钢琴 + 门限混响军鼓
    tr = Track(72); prog = [(51, 'M7'), (48, 'm7'), (56, 'M7'), (46, '7')]
    for bar in range(16):
        r, k = prog[bar % 4]
        for i, m in enumerate(chord_notes(r, k)):
            ep = epiano(m, 3.5 * tr.spb, 0.5); w = 1 + 0.004 * np.sin(2 * np.pi * 0.7 * tt(len(ep)))  # 走带抖动
            tr.add('ep', bar * 4, np.interp(np.cumsum(w) - w[0], np.arange(len(ep)), ep), 0.25, (i - 1.5) * 0.3)
        tr.add('bass', bar * 4, bass(r - 12, 2 * tr.spb, 300, 'sine'), 0.45); tr.add('bass', bar * 4 + 2.5, bass(r - 12 + 7, 1.2 * tr.spb, 300, 'sine'), 0.35)
        tr.add('kick', bar * 4, kick(0.7), 0.5); tr.add('kick', bar * 4 + 2.5, kick(0.5), 0.4)
        sn = snare(0.7, 0.6, 200); sn[int(SR * 0.25):] = 0; tr.add('snare', bar * 4 + 1, sn, 0.3); tr.add('snare', bar * 4 + 3, sn, 0.3)
    theme(tr, 'lead', 16, 63, lambda m, d: lead(m, d, 0.25, 2000, 'saw'), 0.11, 0.2, stretch=1.0)
    return tr.render({'ep': (1, 0.6), 'bass': (1, 0.05), 'kick': (1, 0.1), 'snare': (1, 0.9), 'lead': (1, 0.8)}, duck=['ep'], master_lp=6000, width=1.3)

def T_boss(final=False):   # Boss：D 小调 140 拍（最终 Boss：A 小调 132 拍 + 合唱）
    tr = Track(132 if final else 140); base = 45 if final else 50
    prog = [(base, 'm'), (base - 4, 'M'), (base - 7, 'm'), (base - 5, 'M')]
    for bar in range(16):
        r, k = prog[bar % 4]
        for e in range(16):
            tr.add('bass', bar * 4 + e * 0.25, bass(r - 12 + (12 if e % 4 == 2 else 0), 0.2 * tr.spb, 1100, dist=0.6), 0.36)
        for bt in (0, 0.75, 1.5, 2, 2.75, 3.5): tr.add('kick', bar * 4 + bt, kick(1.0), 0.6)
        tr.add('snare', bar * 4 + 1, snare(0.9), 0.5); tr.add('snare', bar * 4 + 3, snare(0.9), 0.5)
        if bar % 4 == 3: [tr.add('snare', bar * 4 + 3 + i * 0.25, snare(0.5), 0.3) for i in range(4)]
        for e in range(16): tr.add('hat', bar * 4 + e * 0.25, hat(0.3 if e % 2 else 0.18), 0.4, 0.25)
        for i, m in enumerate(chord_notes(r + 12, k)): tr.add('pad', bar * 4, pad(m, 4 * tr.spb, 2000, 0.15), 0.1, (i - 1) * 0.4)
        if final:
            for i, m in enumerate(chord_notes(r + 12, k)): tr.add('choir', bar * 4, choir(m, 4 * tr.spb, 0.3, 0.8), 0.1, (i - 1) * 0.4)
        for e in range(8):
            m = chord_notes(r + 24, k)[[0, 2, 1, 2][e % 4]]; tr.add('arp', bar * 4 + e * 0.5, lead(m, 0.4 * tr.spb, 0, 2600, 'saw'), 0.06, 0.4 if e % 2 else -0.4)
    for sb in (0, 16, 32, 48):
        theme(tr, 'lead', sb + 4, base + 12 + (12 if sb >= 32 else 0), lambda m, d: lead(m, d, 0.12, 2600, 'sq'), 0.15, 0)
    return tr.render({'bass': (1, 0.03), 'kick': (1, 0.05), 'snare': (1, 0.3), 'hat': (1, 0.1), 'pad': (1, 0.4), 'choir': (1, 0.6), 'arp': (1, 0.3), 'lead': (1, 0.4)},
                     duck=['bass', 'pad', 'arp', 'choir'], master_lp=9000)


# ================================================================ 积水区（长曲，探索：悲伤破败 / 战斗：略激昂）
# 积水区：D 小调 70 拍，56 小节 ≈ 3 分 12 秒，分 7 段（前奏 / A / B / A2 / 废墟 / B2 / 尾声），
# 探索版和战斗版同调同速同长度，游戏里两条同时起播、按战斗状态交叉。
BARS = 56; BPM = 70
# 每段 8 小节，每个和弦 2 小节：(根音 MIDI, 和弦)
SECTIONS = [
    ('intro', [(50, 'm9'), (46, 'M7'), (50, 'm9'), (45, 'sus')]),
    ('A',     [(50, 'm'), (46, 'M7'), (43, 'm7'), (45, 'sus')]),
    ('B',     [(46, 'M'), (41, 'M'), (43, 'm'), (50, 'm')]),
    ('A2',    [(50, 'm'), (46, 'M7'), (43, 'm7'), (45, '7')]),
    ('ruin',  [(43, 'm9'), (50, 'm'), (51, 'M7'), (45, 'sus')]),
    ('B2',    [(46, 'M'), (41, 'M'), (43, 'm'), (45, 'sus')]),
    ('outro', [(50, 'm9'), (46, 'M7'), (43, 'm9'), (45, 'sus')]),
]
def chord_at(bar):
    sec, prog = SECTIONS[bar // 8]; return sec, prog[(bar % 8) // 2]
def CN(root, kind): return [root + i for i in {'m': (0, 3, 7), 'M': (0, 4, 7), 'm7': (0, 3, 7, 10), 'M7': (0, 4, 7, 11), '7': (0, 4, 7, 10),
                                               'sus': (0, 5, 7), 'm9': (0, 3, 7, 10, 14)}[kind]]

def piano(m, dur, vel=0.7, det=(-7, 6), bright=1.0):
    """旧立式钢琴：带非谐的分音 + 两根弦微微跑调 + 击弦噪声。det：两根弦各偏多少音分；bright：音色亮度（探索版用清亮的）。"""
    f = mtof(m); hold = min(dur, 5.0); n = int(SR * (hold + 1.6)); t = tt(n); y = np.zeros(n)
    for dc in det:                                          # 两根弦差几个到十几个音分
        fd = f * 2 ** (dc / 1200)
        for k in range(1, 9 if bright <= 1 else 13):
            fk = k * fd * np.sqrt(1 + 0.0005 * k * k)
            if fk > SR * 0.42: break
            y += np.sin(2 * np.pi * fk * t + k) * (vel ** (0.5 + k * 0.25)) / k ** 1.2 * np.exp(-t * (0.7 + 0.55 * k))
    nh = int(SR * 0.03); y[:nh] += lp(noise(nh), 2500) * np.exp(-tt(nh) * 120) * 0.3 * vel
    rel = np.clip(1 - (t - hold) / 0.35, 0, 1); y *= np.where(t > hold, rel, 1)
    return lp(y, min((1800 + 2400 * vel) * bright, SR * 0.42)) * 0.35

def whistle(m, d, vib=0.25, cut=2200):                               # 远处的口哨 / 特雷门琴似的主旋律
    n = int(SR * (d + 0.6)); t = tt(n); f = mtof(m)
    v = 1 + (2 ** (vib / 12) - 1) * np.sin(2 * np.pi * 4.6 * t) * np.clip((t - 0.25) * 2, 0, 1)
    ph = np.cumsum(f * v) / SR
    y = np.sin(2 * np.pi * ph) + 0.08 * np.sin(4 * np.pi * ph) + 0.03 * lp(noise(n), 3000)
    return lp(y, cut) * adsr(n, 0.12, 0.3, 0.85, 0.5, hold=d)

def strings(m, d, a=0.8, r=1.0, cut=1600):
    n = int(SR * (d + r)); f = mtof(m); t = tt(n); y = 0
    for k, det in enumerate((-0.1, 0.0, 0.11)):
        vib = 1 + 0.003 * np.sin(2 * np.pi * (5 + k * 0.4) * t + k)
        y = y + saw(f * 2 ** (det / 12), n, ph=k * 0.31) * vib
    return lp(y / 3, cut, 2) * adsr(n, a, 0.6, 0.85, r, hold=d)

def glass(m, d, a=2.0, r=3.0):                            # 玻璃一样的高音长音：正弦 + 八度 + 一点五度泛音，慢起慢收
    n = int(SR * (d + r)); t = tt(n); f = mtof(m)
    y = np.sin(2 * np.pi * f * t) + 0.35 * np.sin(2 * np.pi * 2 * f * t + 1) + 0.12 * np.sin(2 * np.pi * 3.003 * f * t + 2)
    y *= 1 + 0.15 * np.sin(2 * np.pi * 0.23 * t + m)
    return y * adsr(n, a, 1.0, 0.9, r, hold=d)

def celesta(m, dur=0.4, r=2.2):                            # 钢片琴：清亮、短促、尾巴长
    n = int(SR * (dur + r)); t = tt(n); f = mtof(m)
    y = np.sin(2 * np.pi * f * t + 0.8 * np.sin(2 * np.pi * f * 4 * t) * np.exp(-t * 6)) + 0.2 * np.sin(2 * np.pi * f * 2 * t) * np.exp(-t * 3)
    return lp(y, 7000) * np.exp(-t * 1.6) * adsr(n, 0.002, 0.2, 1.0, 0.3, hold=dur + r - 0.3)

def staccato(m, d): return strings(m, d, 0.01, 0.12, 2000) * adsr(int(SR * (d + 0.12)), 0.01, 0.08, 0.5, 0.1, hold=d)

def static_burst(dur):                                      # 坏掉的收音机：一小段杂讯 + 调频哨音
    n = int(SR * dur); t = tt(n)
    y = bp(noise(n), 900, 2800) * 0.5 + 0.15 * np.sin(2 * np.pi * np.cumsum(1400 + 500 * np.sin(2 * np.pi * 0.7 * t)) / SR)
    return y * np.sin(np.pi * t / dur) ** 2

def creak(dur=2.5):                                         # 远处铁皮被风吹得吱呀
    n = int(SR * dur); t = tt(n); y = np.zeros(n)
    fc = 300 + 160 * np.sin(2 * np.pi * 0.35 * t + 1)
    src = noise(n) * (0.5 + 0.5 * np.sin(2 * np.pi * 23 * t) ** 8)
    for i in range(0, n - 512, 512):                        # 分段带通：中心频率慢慢滑
        seg = src[i:i + 1024]; y[i:i + len(seg)] += bp(seg, fc[i] * 0.9, fc[i] * 1.1) * np.hanning(len(seg))
    return lp(y, 1500) * np.sin(np.pi * t / dur)

THEME = [(0, 1), (3, .5), (2, .5), (-5, 2), (-2, 1), (0, 1), (3, 1.5), (2, .5)]

def build(combat):
    tr = Track(BPM, bars=BARS); rng = np.random.default_rng(11)   # 两版用同一个种子：钢琴的「缺音」位置一样
    if not combat: tr.tail = int(SR * 6.5)                 # 探索版混响长，尾巴留够再折回开头
    airy = not combat                                      # 探索版：空灵、清亮
    pno = (lambda m, d, v: piano(m, d, v, det=(-5, 4), bright=1.8)) if airy else piano
    crng = np.random.default_rng(23)                       # 钢片琴单独一个种子，不影响钢琴的缺音位置
    for bar in range(BARS):
        sec, (r, k) = chord_at(bar); b0 = bar * 4; first = bar % 2 == 0
        notes = CN(r, k)
        # 低沉的长音垫底
        if first:
            tr.add('drone', b0, pad(r - 12, 8 * tr.spb, 500, 0.06, 1.5, 2.0), 0.22 if combat else 0.15)
            if sec != 'ruin' or combat:
                for i, m in enumerate(notes[:4]): tr.add('pad', b0, strings(m + 12, 8 * tr.spb, 1.6, 2.2, 1800 if airy else 1500), 0.06 if airy else 0.07, (i - 1.5) * 0.35)
        # 钢琴分解和弦：八分音符，随机缺几个音（破败），时间有一点点不准
        arp = [0, 2, 1, 3, 2, 1, 2, 3]
        dens = {'intro': 0.55, 'A': 0.75, 'B': 0.8, 'A2': 0.8, 'ruin': 0.35, 'B2': 0.75, 'outro': 0.5}[sec]
        for e in range(8):
            keep = rng.random() < dens; jit = rng.uniform(0.0, 0.05); vel = rng.uniform(0.45, 0.75)
            if not keep: continue
            m = (notes + [n_ + 12 for n_ in notes])[arp[e] % (len(notes) + 2)] + 12
            tr.add('piano', b0 + e * 0.5 + jit, pno(m, 0.9 * tr.spb, vel), 0.5 if not combat else 0.32, -0.25 + 0.07 * e)
        if first and sec in ('A', 'A2', 'B', 'B2'):           # 左手低音
            tr.add('piano', b0, pno(r, 3.5 * tr.spb, 0.6), 0.35 if airy else 0.3, -0.2)
        # 远处的钟，偶尔一声
        if bar % 4 == 2 and rng.random() < 0.7: tr.add('bell', b0 + 2.5, bell(notes[-1] + 24, 0.3, 2.5), 0.05, 0.5 * (1 if bar % 8 else -1))
        if airy:
            if first:                                       # 高处的玻璃长音 + 无词合唱，空灵感主要靠它们
                for i, m in enumerate(notes[1:4]): tr.add('glass', b0, glass(m + 24, 8 * tr.spb), 0.028, (i - 1) * 0.6)
                if sec != 'intro': [tr.add('choir', b0, choir(m + 12, 8 * tr.spb, 1.5, 2.5), 0.05, (i - 1) * 0.5) for i, m in enumerate(notes[:3])]
            if sec in ('A', 'B', 'A2', 'B2', 'outro'):        # 钢片琴：零星几个高音，像水滴落在玻璃上
                for e in range(8):
                    if crng.random() < 0.28: tr.add('celesta', b0 + e * 0.5, celesta(notes[crng.integers(len(notes))] + 24), 0.05, crng.uniform(-0.7, 0.7))
        if not combat:
            if sec == 'ruin' and bar % 2 == 1: tr.add('fx', b0 + rng.uniform(0, 2), static_burst(rng.uniform(0.6, 1.4)), 0.05, rng.uniform(-0.6, 0.6))
            if bar % 8 == 5: tr.add('fx', b0 + 1, creak(2.8), 0.12, 0.6 if bar % 16 < 8 else -0.6)
        else:
            # 战斗：脉冲贝斯 + 鼓 + 弦乐断奏 + 鼓边过门
            for e in range(8):
                m = r - 12 + (12 if e in (3, 7) else 0)
                tr.add('bass', b0 + e * 0.5, bass(m, 0.42 * tr.spb, 520, dist=0.35), 0.42)
            light = sec == 'intro' and bar < 4
            for bt in (0, 0.75, 2, 2.75) if not light else (0, 2):
                tr.add('kick', b0 + bt, kick(0.9), 0.55)
            if not light:
                tr.add('snare', b0 + 1, snare(0.75, tone=180), 0.4); tr.add('snare', b0 + 3, snare(0.75, tone=180), 0.4)
                if bar % 2: tr.add('snare', b0 + 3.75, snare(0.3, 0.12, 220), 0.2)
            for e in range(16): tr.add('hat', b0 + e * 0.25, hat(0.28 if e % 2 else 0.16), 0.42, 0.25)
            if sec not in ('intro', 'ruin'):
                for e in range(8):
                    m = notes[[0, 1, 2, 1][e % 4] % len(notes)] + 12
                    tr.add('stac', b0 + e * 0.5, staccato(m, 0.35 * tr.spb), 0.09, 0.35 if e % 2 else -0.35)
            if bar % 8 == 7:
                for i, (bt, m) in enumerate(((2, 50), (2.5, 47), (3, 45), (3.5, 43))): tr.add('tom', b0 + bt, tom(m, 0.8), 0.35, -0.3 + i * 0.2)
            if bar % 8 == 0: tr.add('tom', b0, tom(38, 1.0), 0.3)
    # 主题：A / A2 / B2 段，探索版是远处的口哨，战斗版更靠前一点（弦乐 + 口哨叠在一起）
    def theme(start, root, gain, inst):
        b = start
        for iv, d in THEME: tr.add('lead', b, inst(root + iv, d * tr.spb * 0.95), gain, 0.1); b += d
    for sec_i, root in ((1, 74), (3, 74), (5, 77)):
        for half in (0, 16):
            st = sec_i * 32 + half
            if combat: theme(st, root, 0.2, lambda m, d: strings(m, d, 0.06, 0.4, 2400)); theme(st, root + 12, 0.08, whistle)
            else: theme(st, root, 0.15, lambda m, d: whistle(m, d, 0.25, 3000)); theme(st, root + 12, 0.018, lambda m, d: glass(m, d, 0.08, 1.2))
    if not combat:  # 尾声：钢琴自己弹一遍主题，弹到一半断掉
        b = 6 * 32 + 16
        for j, (iv, d) in enumerate(THEME[:5]): tr.add('piano', b, pno(74 + iv, d * tr.spb, 0.5), 0.45, 0.1); b += d
    # 雨声 + 唱片噪声
    n = tr.L; tr.buf('rain')[:n] += np.stack([lp(hp(noise(n), 1200), 5000), lp(hp(noise(n), 1200), 5000)], 1) * (0.014 if not combat else 0.013)
    tr.buf('rain')[:n] += np.stack([crackle(n, 4), crackle(n, 4)], 1) * (0.065 if airy else 0.08)
    # 钢琴总线：轻微降位深，有一点「旧」的颗粒
    if combat:                                            # 战斗版钢琴：轻微降位深，有一点「旧」的颗粒（探索版要清亮，不做）
        p = tr.buf('piano'); pk = np.abs(p).max() + 1e-9; tr.bus['piano'] = lp(np.round(p / pk * 400) / 400 * pk, 5000)
    sends = {'drone': (1, 0.3), 'pad': (1, 0.6), 'piano': (1, 0.45), 'bell': (1, 0.9), 'fx': (1, 0.6), 'lead': (1, 0.7), 'rain': (1, 0),
             'bass': (1, 0.04), 'kick': (1, 0.05), 'snare': (1, 0.3), 'hat': (1, 0.08), 'stac': (1, 0.35), 'tom': (1, 0.3),
             'glass': (1, 0.9), 'choir': (1, 0.9), 'celesta': (1, 0.8)}
    if airy:                                              # 探索版：混响更长更亮，主旋律和钢琴更「湿」
        sends.update({'piano': (1, 0.6), 'lead': (1, 0.9), 'pad': (1, 0.7)})
        return tr.render(sends, master_lp=8500, width=1.15, rev_len=5.0, rev_decay=1.3, rev_lp=5500, rev_gain=0.03)
    return tr.render(sends, duck=['pad', 'bass', 'stac', 'drone'] if combat else None, master_lp=6000 if not combat else 7500)

def tape(x, depth_ms=3.0):
    """磁带走带不稳：整首做周期性的轻微变速（整数个周期，循环接缝处不跳）。两版用同一条曲线，叠着放不会错位。"""
    L = len(x); i = np.arange(L)
    off = depth_ms / 1000 * SR * (0.7 * np.sin(2 * np.pi * i / L * 37) + 0.3 * np.sin(2 * np.pi * i / L * 151))
    pos = (i + off) % L
    return np.stack([np.interp(pos, i, x[:, c], period=L) for c in range(2)], 1)

def dropouts(x, seed=5, count=5, depth=0.45, dull=False):
    """破败感：偶尔「信号不好」，音量掉下去、声音发闷，零点几秒后恢复。"""
    L = len(x); rng = np.random.default_rng(seed); env = np.ones(L)
    for _ in range(count):
        c = rng.integers(int(SR * 6), L - int(SR * 6)); w = int(SR * rng.uniform(0.25, 0.6))
        env[c - w: c + w] = np.minimum(env[c - w: c + w], 1 - depth * np.hanning(2 * w))
    if not dull: return x * env[:, None]
    d = np.stack([lp(x[:, c], 700) for c in range(2)], 1)
    return x * env[:, None] + d * (1 - env[:, None]) * 0.6

def area1_v2(combat):
    y = tape(build(combat))
    if combat: return y
    y = y + np.stack([hp(y[:, c], 2000) for c in range(2)], 1) * 0.7   # 探索版：2 kHz 以上提亮约 4.5 dB（比最亮的那版收一些）
    return dropouts(y)


# ================================================================ 赛博朋克音色（开始页面、加载画面）
def lp_sweep(x, f0, f1, curve=1.0, block=256):
    """随时间变化的低通（滤波器扫频）：从 f0 扫到 f1。分块计算，块之间带着滤波器状态。"""
    from scipy.signal import lfilter_zi
    y = np.zeros_like(x); n = len(x); zi = None
    for i in range(0, n, block):
        u = (i / max(1, n - 1)) ** curve
        f = min(SR * 0.45, max(40.0, f0 + (f1 - f0) * u))
        b, a = butter(2, f / (SR / 2), 'low')
        if zi is None: zi = lfilter_zi(b, a) * x[0]
        y[i:i + block], zi = lfilter(b, a, x[i:i + block], zi=zi)
    return y

def brass(m, dur, a=0.9, r=2.2, cut=2200, vib=0.12):
    """CS-80 那种合成器铜管（《银翼杀手》的声音）：几根跑调的锯齿波，滤波器慢慢打开，带一点揉弦。"""
    n = int(SR * (dur + r)); t = tt(n); f = mtof(m); y = 0
    v = 1 + (2 ** (vib / 12) - 1) * np.sin(2 * np.pi * 5.0 * t) * np.clip((t - 0.6) * 1.5, 0, 1)
    for k, det in enumerate((-0.09, 0.0, 0.1)):
        ph = np.cumsum(f * 2 ** (det / 12) * v) / SR + k * 0.31
        y = y + 2 * (ph % 1.0) - 1
    env = adsr(n, a, 1.0, 0.85, r, hold=dur)
    y = lp_sweep(y / 3, 350, cut, 0.6) * env
    return y

def sqpluck(m, dur=0.18, cut=2600, pw=0.35):
    """方波拨弦：滤波器包络很快合上，赛博朋克琶音的标准音色。"""
    n = int(SR * (dur + 0.25)); t = tt(n); f = mtof(m)
    y = np.sign(np.sin(2 * np.pi * f * t) - np.cos(np.pi * pw)) * 0.6 + saw(f * 1.003, n) * 0.4
    return lp_sweep(y, cut, 300, 0.35) * np.exp(-t * 7)

def synthbass(m, dur, cut=700, env_amt=900):
    """模拟合成器贝斯：锯齿 + 次低八度方波，滤波器带一点起音包络。"""
    n = int(SR * (dur + 0.04)); t = tt(n); f = mtof(m)
    y = saw(f, n) * 0.6 + np.sign(np.sin(np.pi * f * t)) * 0.35
    y = lp_sweep(y, cut + env_amt, cut, 0.3)
    return np.tanh(y * 1.6) / np.tanh(1.6) * adsr(n, 0.004, 0.12, 0.7, 0.03, hold=dur)

def gated_snare(v=0.8):
    """门限混响军鼓（八十年代合成器流行的那种「啪——」然后一刀切掉）。"""
    n = int(SR * 0.32); t = tt(n)
    y = snare(v, 0.32, 185)[:n] + lp(hp(noise(n), 600), 5500) * 0.35 * v * (t < 0.24) * np.exp(-t * 3)
    y[int(SR * 0.24):] *= np.linspace(1, 0, n - int(SR * 0.24)) ** 3
    return y

def glitch(dur=0.25):
    """数据故障声：降采样的噪声 + 跳来跳去的方波短音。"""
    n = int(SR * dur); t = tt(n); y = np.zeros(n); i = 0
    while i < n:
        L = int(SR * RNG.uniform(0.01, 0.04)); f = RNG.choice([330, 660, 990, 1320, 2200])
        seg = np.sign(np.sin(2 * np.pi * f * tt(min(L, n - i)))) * RNG.uniform(0.3, 0.8)
        if RNG.random() < 0.4: seg = np.repeat(RNG.uniform(-1, 1, len(seg) // 32 + 1), 32)[:len(seg)]
        y[i:i + len(seg)] = seg; i += L + int(SR * RNG.uniform(0, 0.02))
    return lp(y, 4000) * np.sin(np.pi * t / dur) ** 0.5

def delay_bus(tr, name, sec, fb=0.4, taps=5, mix=0.5):
    """乒乓延迟：左右来回的回声（琶音和主旋律用）。"""
    if name not in tr.bus: return
    x = tr.bus[name].copy(); d = int(SR * sec); out = tr.bus[name]
    for k in range(1, taps + 1):
        if k * d >= len(x): break
        src = x[:-k * d].mean(1) * (fb ** k) * mix
        out[k * d:, k % 2] += lp(src, 3500)


# ================================================================ 开始页面（主题曲）
# A 小调 76 拍，48 小节 ≈ 2 分 32 秒，6 段：雨夜前奏 / 主题 / 回应 / 霓虹 / 主题再现 / 尾声。
# 零的主题在这里完整地出现两次（口哨、合唱），其他曲子里都是它的片段。亮度和积水区探索曲一致：不刺耳。
TITLE_SECTIONS = [
    ('intro', [(57, 'm9'), (53, 'M7'), (57, 'm9'), (52, 'sus')]),
    ('theme', [(57, 'm'), (53, 'M7'), (50, 'm7'), (52, 'sus')]),
    ('answer', [(53, 'M'), (48, 'M'), (50, 'm'), (57, 'm')]),
    ('neon', [(50, 'm9'), (57, 'm'), (58, 'M7'), (52, 'sus')]),
    ('reprise', [(57, 'm'), (53, 'M7'), (50, 'm7'), (52, '7')]),
    ('outro', [(57, 'm9'), (53, 'M7'), (50, 'm9'), (52, 'sus')]),
]

def T_title2():
    tr = Track(76, bars=48); tr.tail = int(SR * 6.0); rng = np.random.default_rng(47)
    pno = lambda m, d, v: piano(m, d, v, det=(-5, 4), bright=1.6)
    for bar in range(48):
        sec, prog = TITLE_SECTIONS[bar // 8]; r, k = prog[(bar % 8) // 2]; b0 = bar * 4; first = bar % 2 == 0
        notes = CN(r, k)
        if first:
            tr.add('drone', b0, pad(r - 12, 8 * tr.spb, 450, 0.06, 1.5, 2.0), 0.14)
            if sec != 'intro':
                for i, m in enumerate(notes[:4]): tr.add('pad', b0, strings(m + 12, 8 * tr.spb, 1.8, 2.4, 1700), 0.055, (i - 1.5) * 0.35)
            for i, m in enumerate(notes[1:4]): tr.add('glass', b0, glass(m + 24, 8 * tr.spb), 0.022 if sec != 'intro' else 0.03, (i - 1) * 0.6)
            if sec in ('reprise', 'neon'): [tr.add('choir', b0, choir(m + 12, 8 * tr.spb, 1.5, 2.5), 0.05, (i - 1) * 0.5) for i, m in enumerate(notes[:3])]
        # 钢琴：前奏只有零星几个音，之后是缓慢的分解和弦，随机缺几个音
        dens = {'intro': 0.3, 'theme': 0.7, 'answer': 0.75, 'neon': 0.55, 'reprise': 0.8, 'outro': 0.4}[sec]
        arp = [0, 2, 1, 3, 2, 1, 2, 3]
        for e in range(8):
            keep = rng.random() < dens; jit = rng.uniform(0.0, 0.05); vel = rng.uniform(0.4, 0.7)
            if keep:
                m = (notes + [n_ + 12 for n_ in notes])[arp[e] % (len(notes) + 2)] + 12
                tr.add('piano', b0 + e * 0.5 + jit, pno(m, 0.9 * tr.spb, vel), 0.42, -0.25 + 0.07 * e)
        if first and sec not in ('intro', 'outro'): tr.add('piano', b0, pno(r, 3.5 * tr.spb, 0.55), 0.3, -0.2)
        # 霓虹段：一串很轻的合成器琶音，像远处招牌在闪
        if sec == 'neon':
            for e in range(8):
                m = notes[[0, 1, 2, 1][e % 4] % len(notes)] + 24
                tr.add('neon', b0 + e * 0.5, lead(m, 0.35 * tr.spb, 0, 1800, 'saw'), 0.04, 0.4 if e % 2 else -0.4)
        # 回应和再现：很慢的心跳一样的鼓（半速），不抢
        if sec in ('answer', 'reprise'):
            tr.add('kick', b0, kick(0.55), 0.35)
            if bar % 2: tr.add('kick', b0 + 2.5, kick(0.35), 0.25)
            tr.add('snare', b0 + 2, snare(0.35, 0.3, 190), 0.16)
        if bar % 4 == 2 and rng.random() < 0.6: tr.add('bell', b0 + 2.5, celesta(notes[-1] + 24), 0.04, 0.5 * (1 if bar % 8 else -1))
    # 零的主题：主题段口哨完整一遍；回应段低八度的弦乐接一句；再现段口哨 + 合唱 + 高八度玻璃一起
    def theme_at(start, root, gain, inst, pan=0.1):
        b = start
        for iv, d in THEME: tr.add('lead', b, inst(root + iv, d * tr.spb * 0.95), gain, pan); b += d
    theme_at(1 * 32, 69, 0.15, lambda m, d: whistle(m, d, 0.25, 2800))
    theme_at(1 * 32 + 16, 69, 0.13, lambda m, d: whistle(m, d, 0.25, 2800))
    theme_at(2 * 32 + 16, 57, 0.12, lambda m, d: strings(m, d, 0.1, 0.6, 1400), -0.1)
    theme_at(4 * 32, 69, 0.15, lambda m, d: whistle(m, d, 0.25, 2800))
    theme_at(4 * 32, 69, 0.05, lambda m, d: choir(m, d, 0.2, 1.0), -0.1)
    theme_at(4 * 32 + 16, 81, 0.02, lambda m, d: glass(m, d, 0.08, 1.2))
    b = 5 * 32 + 16                                              # 尾声：钢琴弹半句主题，停住，接回前奏
    for iv, d in THEME[:4]: tr.add('piano', b, pno(69 + iv, d * tr.spb, 0.45), 0.4, 0.1); b += d
    n = tr.L
    tr.buf('rain')[:n] += np.stack([lp(hp(noise(n), 1200), 5000), lp(hp(noise(n), 1200), 5000)], 1) * 0.016
    tr.buf('rain')[:n] += np.stack([crackle(n, 3), crackle(n, 3)], 1) * 0.05
    t = tt(n); hum = 0.0015 * (np.sin(2 * np.pi * 60 * t) + 0.6 * np.sin(2 * np.pi * 120 * t)) * (0.7 + 0.3 * np.sin(2 * np.pi * t / (tr.L / SR) * 3))
    tr.buf('rain')[:n] += np.stack([hum, hum], 1)                # 霓虹灯管的电流声，很轻
    sends = {'drone': (1, 0.3), 'pad': (1, 0.7), 'glass': (1, 0.9), 'choir': (1, 0.9), 'piano': (1, 0.6), 'neon': (1, 0.6),
             'kick': (1, 0.1), 'snare': (1, 0.6), 'bell': (1, 0.8), 'lead': (1, 0.85), 'rain': (1, 0)}
    y = tr.render(sends, master_lp=7000, width=1.15, rev_len=5.0, rev_decay=1.3, rev_lp=5000, rev_gain=0.03)
    return tape(y)


# ================================================================ 开始页面（赛博朋克主题曲）
# A 小调 90 拍，48 小节 ≈ 2 分 8 秒。参考《银翼杀手》的 CS-80 铜管 + 暗黑合成器波的脉冲贝斯和门限混响鼓。
# 6 段：雨夜前奏（铜管长音、琶音的滤波器慢慢打开）/ 贝斯进来 / 主题（鼓全进，铜管奏零的主题）/
#      故障间奏（鼓抽掉，数据故障声、收音机杂讯）/ 主题升八度 / 尾声（滤波器合上，回到雨里）。
CYBER_PROG = [(57, 'm9'), (53, 'M7'), (50, 'm9'), (52, 'sus')]

def T_title3():
    tr = Track(90, bars=48); tr.tail = int(SR * 6.0); rng = np.random.default_rng(2077)
    secs = ['intro', 'build', 'main', 'break', 'main2', 'outro']
    for bar in range(48):
        sec = secs[bar // 8]; r, k = CYBER_PROG[(bar % 8) // 2]; b0 = bar * 4; first = bar % 2 == 0
        notes = CN(r, k); u = (bar % 8) / 8
        if first:                                                # 铜管长音：每两小节一个和弦
            for i, m in enumerate(notes[:4]): tr.add('brass', b0, brass(m, 8 * tr.spb, 1.2, 2.5, 1500 if sec in ('intro', 'outro', 'break') else 1900), 0.09, (i - 1.5) * 0.4)
            tr.add('sub', b0, bass(r - 24, 8 * tr.spb, 140, 'sine'), 0.1 if sec != 'intro' else 0.06)
        # 琶音：十六分音符，前奏里滤波器慢慢打开，尾声里慢慢合上
        cut = {'intro': 700 + 1600 * u, 'outro': 2300 - 1600 * u, 'break': 1400}.get(sec, 2300)
        pat = [0, 2, 3, 1, 2, 3, 0, 2]
        for e in range(16):
            if sec == 'break' and e % 2: continue
            m = notes[pat[e % 8] % len(notes)] + 24 + (12 if e % 16 == 14 else 0)
            tr.add('arp', b0 + e * 0.25, sqpluck(m, 0.12, cut), 0.075, 0.3 if e % 2 else -0.3)
        # 贝斯：八分（贝斯段）→ 十六分脉冲（主题段）
        if sec in ('build', 'main', 'main2'):
            step = 0.5 if sec == 'build' else 0.25
            for e in range(int(4 / step)):
                if sec != 'build' and e % 8 == 7: continue
                m = r - 12 + (12 if (sec != 'build' and e % 4 == 2) else 0)
                tr.add('bass', b0 + e * step, synthbass(m, step * tr.spb * 0.85, 500 if sec == 'build' else 650), 0.24)
        # 鼓：半速的感觉（底鼓 1、2.5 拍，门限军鼓在第 3 拍），镲很轻
        if sec in ('main', 'main2'):
            for bt in (0, 1.5) if bar % 2 == 0 else (0, 1.5, 2.75): tr.add('kick', b0 + bt, hp(kick(0.9), 45), 0.4)
            tr.add('snare', b0 + 2, gated_snare(0.8), 0.32)
            for e in range(8): tr.add('hat', b0 + e * 0.5 + 0.25 * (e % 2 == 1 and bar % 4 == 3), hat(0.22 if e % 2 else 0.12), 0.32, 0.25)
            if bar % 8 == 7: [tr.add('snare', b0 + 3 + i * 0.25, gated_snare(0.35 + 0.1 * i), 0.18) for i in range(4)]
        elif sec == 'build':
            tr.add('kick', b0, hp(kick(0.7), 45), 0.32)
            if bar >= 12: [tr.add('hat', b0 + e * 0.5, hat(0.15), 0.25, 0.25) for e in range(8)]
        # 故障间奏：数据故障声、收音机杂讯、偶尔一声往下掉的次低音
        if sec == 'break':
            if rng.random() < 0.7: tr.add('glitch', b0 + rng.choice([1.5, 2.75, 3.25]), glitch(rng.uniform(0.15, 0.35)), 0.06, rng.uniform(-0.6, 0.6))
            if bar % 4 == 0:
                n_ = int(SR * 1.5); t_ = tt(n_); drop = np.sin(2 * np.pi * np.cumsum(70 * np.exp(-t_ * 1.2) + 30) / SR) * np.exp(-t_ * 2)
                tr.add('sub', b0, drop, 0.16)
        if bar % 8 == 0 and sec in ('main', 'main2'):          # 段落开头一记往下掉的次低音
            n_ = int(SR * 1.2); t_ = tt(n_); tr.add('sub', b0, np.sin(2 * np.pi * np.cumsum(90 * np.exp(-t_ * 2) + 35) / SR) * np.exp(-t_ * 2.5), 0.14)
    # 零的主题：CS-80 铜管独奏（主题段），升八度再来（第二个主题段），间奏里方波拨弦奏半句
    def theme_at(start, root, gain, inst, pan=0.0):
        b = start
        for iv, d in THEME: tr.add('lead', b, inst(root + iv, d * tr.spb * 0.95), gain, pan); b += d
    lead_brass = lambda m, d: brass(m, d, 0.06, 0.7, 2400, 0.22)
    theme_at(2 * 32, 69, 0.15, lead_brass); theme_at(2 * 32 + 16, 69, 0.15, lead_brass)
    theme_at(4 * 32, 81, 0.12, lead_brass); theme_at(4 * 32 + 16, 81, 0.12, lead_brass)
    theme_at(4 * 32, 69, 0.06, lambda m, d: brass(m, d, 0.06, 0.7, 1600, 0.15), -0.2)
    b = 3 * 32 + 8
    for iv, d in THEME[:5]: tr.add('lead', b, sqpluck(81 + iv, d * tr.spb * 0.5, 2200), 0.08, 0.2); b += d
    delay_bus(tr, 'arp', 0.75 * tr.spb, 0.38, 4, 0.5)
    delay_bus(tr, 'lead', 0.75 * tr.spb, 0.35, 4, 0.45)
    n = tr.L; t = tt(n)
    tr.buf('rain')[:n] += np.stack([lp(hp(noise(n), 1200), 5000), lp(hp(noise(n), 1200), 5000)], 1) * 0.014
    hum = 0.0018 * (np.sin(2 * np.pi * 60 * t) + 0.6 * np.sin(2 * np.pi * 120 * t))
    tr.buf('rain')[:n] += np.stack([hum, hum], 1)                # 霓虹灯管的电流声
    sends = {'brass': (1, 0.8), 'sub': (1, 0.0), 'arp': (1, 0.45), 'bass': (1, 0.03), 'kick': (1, 0.05), 'snare': (1, 0.35),
             'hat': (1, 0.1), 'glitch': (1, 0.5), 'lead': (1, 0.75), 'rain': (1, 0)}
    y = tr.render(sends, duck=['brass', 'bass', 'arp'], master_lp=7000, width=1.2, rev_len=5.0, rev_decay=1.2, rev_lp=5000, rev_gain=0.03)
    return tape(y, 2.0)

def T_loading2():   # 加载画面（赛博朋克版）：A 小调 84 拍，16 小节。零的备份在重启：心跳、越来越密的方波数据琶音、
                    # 调制解调器似的数据啁啾、偶尔的数据故障声、低处的铜管长音，最后一句铜管主题
    tr = Track(84); rng = np.random.default_rng(31)
    for bar in range(16):
        r, k = CYBER_PROG[(bar // 2) % 4]; b0 = bar * 4
        notes = CN(r, k)
        if bar % 2 == 0:
            for i, m in enumerate(notes[:3]): tr.add('brass', b0, brass(m, 8 * tr.spb, 1.5, 2.4, 1100), 0.07, (i - 1) * 0.4)
            tr.add('sub', b0, bass(r - 24, 8 * tr.spb, 150, 'sine'), 0.06)
        for bt in (0, 0.42): tr.add('beat', b0 + bt, hp(kick(0.5 if bt == 0 else 0.32, 0.35), 55), 0.22)   # 心跳
        dens = 0.3 + 0.55 * min(1.0, bar / 10)                   # 数据琶音：越来越密，像记忆一块块读回来
        for e in range(16):
            if rng.random() < dens:
                m = notes[(e * 3 + bar) % len(notes)] + 24 + (12 if e % 8 == 7 else 0)
                tr.add('data', b0 + e * 0.25, sqpluck(m, 0.08, 1400 + 600 * min(1.0, bar / 10)), 0.07, ((e % 4) - 1.5) * 0.3)
        if rng.random() < 0.5:                                   # 数据啁啾：很短的扫频方波
            n_ = int(SR * 0.09); t_ = tt(n_); f_ = 1200 + 1800 * t_ / 0.09
            tr.add('chirp', b0 + rng.choice([1.75, 2.5, 3.5]), np.sign(np.sin(2 * np.pi * np.cumsum(f_) / SR)) * np.exp(-t_ * 20), 0.02, rng.uniform(-0.5, 0.5))
        if bar % 4 == 3: tr.add('glitch', b0 + 3.25, glitch(0.2), 0.04, 0.3)
    b = 48
    for iv, d in THEME: tr.add('lead', b, brass(69 + iv, d * tr.spb * 0.95, 0.06, 0.7, 2000, 0.2), 0.11, 0.0); b += d
    delay_bus(tr, 'data', 0.75 * tr.spb, 0.35, 3, 0.45)
    n = tr.L; t = tt(n)
    hum = 0.002 * (np.sin(2 * np.pi * 60 * t) + 0.6 * np.sin(2 * np.pi * 120 * t))
    tr.buf('room')[:n] += np.stack([hum, hum], 1)
    tr.buf('room')[:n] += np.stack([lp(hp(noise(n), 1500), 5000), lp(hp(noise(n), 1500), 5000)], 1) * 0.007
    return tr.render({'brass': (1, 0.7), 'sub': (1, 0.0), 'beat': (1, 0.1), 'data': (1, 0.5), 'chirp': (1, 0.4), 'glitch': (1, 0.5), 'lead': (1, 0.7), 'room': (1, 0)},
                     master_lp=6500, rev_len=3.5, rev_decay=1.7, rev_lp=5000)


TRACK_SR = {'area1_calm': 22050, 'area1_combat': 22050, 'title': 22050}
TRACKS = {
    'loading': T_loading2, 'title': T_title3, 'clinic': T_clinic, 'area1_calm': lambda: area1_v2(False), 'area1_combat': lambda: area1_v2(True),
    'dragon': T_dragon, 'foundry': T_foundry, 'sunken': T_sunken, 'biodome': T_biodome, 'tower': T_tower,
    'deepweb': T_deepweb, 'boss': lambda: T_boss(False), 'boss_final': lambda: T_boss(True),
}
def loudness(x, rms_db=-20.0, peak_db=-6.0):
    """统一响度：RMS 到 -20 dBFS，峰值软限到 -6 dBFS（分层的两条分轨响度一样，推拉时不忽大忽小）。"""
    y = x * (10 ** (rms_db / 20) / np.sqrt((x ** 2).mean()))
    lim = 10 ** (peak_db / 20); k = lim * 0.8; a = np.abs(y)
    return np.where(a > k, np.sign(y) * (k + (lim - k) * np.tanh((a - k) / (lim - k))), y)

if __name__ == '__main__':
    import os, sys, time
    out = sys.argv[1] if len(sys.argv) > 1 else 'out'; os.makedirs(out, exist_ok=True)
    only = sys.argv[2:] or list(TRACKS)
    for name in only:
        SR = TRACK_SR.get(name, 32000)                   # 长曲子用 22.05 kHz：高频本来就削掉了，省内存
        t0 = time.time(); x = loudness(TRACKS[name]()); save(f'{out}/{name}.wav', x); print(name, round(len(x) / SR, 1), 's', round(time.time() - t0, 1))
