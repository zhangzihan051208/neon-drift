"""
幽灵频道 AI 出场的短乐句（入侵时播，约 4 秒），全部用代码合成，和 gen_music.py / gen_sfx.py 同一套做法与响度规则：
高频削掉（7 kHz 以下）、不吵、峰值压到 -6 dB 以下，音乐会在播放时让开。

每段都是：一下很短的「频道入侵」故障声（每个 AI 染上自己的味道）→ 这个 AI 自己的动机、乐器和拟音 → 混响尾巴。
和积水区的音乐一样落在 D 上，接在 D 小调的环境乐上面不打架。

    霓姬  退役偶像：电火花 → 「开演」一记鼓 → 老广告歌一样的城市流行小乐句（FM 钟琴 + 方波琶音 + 合成人声），
          最后一个长音被磁带拖慢、往下掉，远处一阵欢呼刚起就断掉（观众早就不在了）
    熔心  工厂调度：蒸汽一喷 → 三音的上下班汽笛 → 锻锤一样的金属敲击节奏 + 失真低音（弗里几亚的半音下行）→ 打卡机「咔-嗵」→ 炉火噼啪
    门客  老派门童：锁芯一格一格拨开、钥匙一拧 → 前台服务铃「叮」→ 八音盒的三拍子小圆舞曲（彬彬有礼，但中间有一个不对劲的音）
          → 低处一个阴沉的铜管和弦 → 很轻的一声调制解调器握手（他是黑客的武器）
    蛇母  制药 AI：毒气「嘶——」→ 一串冒上来的气泡 → 像蛇一样滑来滑去的弯音正弦旋律（半音、三全音），下面两下很轻的心跳 → 玻璃试管「叮叮」
    镜    伪装 AI：倒放的玻璃声吸进来 → 同一句四个音先后被钢片琴、电钢琴、口哨模仿三遍（左、右、中，一遍比一遍晚、一遍比一遍不像）
          → 玻璃长音垫在下面 → 一声镜面「叮」
    时隙  交易 AI：钟表滴答越走越慢、越走越低 → 一个和弦像磁带被按停一样掉下去 → 四下钟声，每一下都有一个慢半拍的回声，
          钟声前面先有一点倒放的吸气（他总在先看见未来）→ 零星的行情数据音 → 最后一声低钟，滴答停了

输出：Assets/StreamingAssets/Audio/sfx/ai_<id>_1.wav（44.1 kHz 立体声 16 bit），游戏里 Sfx.Play("ai_<id>")。
用法：python Tools/gen_ai_sting.py [输出目录]   （需要 numpy、scipy）
"""
import os, sys
import numpy as np
from scipy.signal import butter, lfilter, fftconvolve
from scipy.io import wavfile

SR = 44100
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "StreamingAssets", "Audio", "sfx")
RNG = np.random.default_rng(11)

# ---------------------------------------------------------------- 基础
def mtof(m): return 440.0 * 2 ** ((m - 69) / 12)
def tt(n): return np.arange(n) / SR
def N(d): return int(SR * d)
def noise(n): return RNG.standard_normal(n)
def lp(x, f, o=2):
    f = min(f, SR * 0.45); b, a = butter(o, f / (SR / 2), 'low'); return lfilter(b, a, x)
def hp(x, f, o=2):
    b, a = butter(o, f / (SR / 2), 'high'); return lfilter(b, a, x)
def bp(x, f1, f2, o=2):
    b, a = butter(o, [f1 / (SR / 2), min(f2, SR * 0.45) / (SR / 2)], 'band'); return lfilter(b, a, x)
def adsr(n, a=0.01, d=0.1, s=0.7, r=0.1, hold=None):
    t = tt(n); hold = (n / SR - r) if hold is None else hold
    e = np.where(t < a, t / max(a, 1e-4), s + (1 - s) * np.exp(-(t - a) / max(d, 1e-4)))
    return e * np.where(t > hold, np.clip(1 - (t - hold) / max(r, 1e-4), 0, 1), 1)
def saw(f, n, ph=0.0):
    p = (np.cumsum(np.broadcast_to(f, (n,))) / SR + ph) % 1.0
    return 2 * p - 1
def osc_sine(freq):
    return np.sin(2 * np.pi * np.cumsum(freq) / SR)
def lp_sweep(x, f0, f1, curve=1.0, block=256):
    """滤波器截止频率从 f0 扫到 f1（分块近似）。"""
    y = np.zeros_like(x); zi = None; nb = len(x) // block + 1
    for i in range(nb):
        s = i * block; e = min(len(x), s + block)
        if s >= e: break
        q = (i / max(1, nb - 1)) ** curve; f = f0 * (f1 / f0) ** q
        b, a = butter(2, min(f, SR * 0.45) / (SR / 2), 'low')
        if zi is None: zi = np.zeros(max(len(a), len(b)) - 1)
        y[s:e], zi = lfilter(b, a, x[s:e], zi=zi)
    return y

# ---------------------------------------------------------------- 乐器 / 拟音
def fm_bell(m, dur, ratio=3.5, idx=1.6, decay=2.2):
    n = N(dur); t = tt(n); f = mtof(m)
    return np.sin(2 * np.pi * f * t + idx * np.sin(2 * np.pi * f * ratio * t) * np.exp(-t * 2.5)) * np.exp(-t * decay)
def celesta(m, dur=1.6):
    n = N(dur); t = tt(n); f = mtof(m)
    y = np.sin(2 * np.pi * f * t) + 0.35 * np.sin(2 * np.pi * f * 4 * t) * np.exp(-t * 6) + 0.2 * np.sin(2 * np.pi * f * 2 * t) * np.exp(-t * 3)
    return y * np.exp(-t * 2.6) * np.minimum(1, t / 0.002)
def musicbox(m, dur=1.4):
    n = N(dur); t = tt(n); f = mtof(m)
    y = np.sin(2 * np.pi * f * t) + 0.5 * np.sin(2 * np.pi * f * 5.95 * t) * np.exp(-t * 9) + 0.25 * np.sin(2 * np.pi * f * 2.01 * t) * np.exp(-t * 4)
    return y * np.exp(-t * 3.2) * np.minimum(1, t / 0.001)
def epiano(m, dur, vel=0.8, r=0.6):
    n = N(dur + r); f = mtof(m); t = tt(n)
    mod = np.sin(2 * np.pi * f * t) * (2.2 * np.exp(-t * 3.5))
    y = np.sin(2 * np.pi * f * t + mod) + 0.25 * np.sin(2 * np.pi * f * 4 * t) * np.exp(-t * 9)
    return lp(y, 3500) * adsr(n, 0.004, 1.2, 0.35, r, hold=dur) * vel
def sqpluck(m, dur=0.22, cut=2600, pw=0.35):
    n = N(dur + 0.25); t = tt(n); f = mtof(m)
    y = np.sign(np.sin(2 * np.pi * f * t) - np.cos(np.pi * pw)) * 0.6 + saw(f * 1.003, n) * 0.4
    return lp_sweep(y, cut, 300, 0.35) * np.exp(-t * 7)
def brass(m, dur, a=0.5, r=1.2, cut=1800, vib=0.1):
    n = N(dur + r); t = tt(n); f = mtof(m); y = 0
    v = 1 + (2 ** (vib / 12) - 1) * np.sin(2 * np.pi * 5.0 * t) * np.clip((t - 0.4) * 1.5, 0, 1)
    for k, det in enumerate((-0.09, 0.0, 0.1)): y = y + saw(f * 2 ** (det / 12) * v, n, k * 0.31)
    return lp_sweep(y / 3, 300, cut, 0.6) * adsr(n, a, 1.0, 0.85, r, hold=dur)
def voice(m, dur, vowel=(700, 1150), vib=0.18, glide=None):
    """合成人声（像老偶像歌里的人声合成器）：锯齿过两个元音共振峰，带揉音。glide：(结束音高偏移半音, 从第几秒开始掉)。"""
    n = N(dur + 0.4); t = tt(n); f = np.full(n, mtof(m))
    f = f * (1 + (2 ** (vib / 12) - 1) * np.sin(2 * np.pi * 5.5 * t) * np.clip((t - 0.25) * 2, 0, 1))
    if glide: f = f * 2 ** (glide[0] * np.clip((t - glide[1]) / max(0.01, dur - glide[1]), 0, 1) ** 1.6 / 12)
    src = saw(f, n) + 0.5 * saw(f * 1.004, n, 0.4)
    y = bp(src, vowel[0] * 0.8, vowel[0] * 1.25) * 1.0 + bp(src, vowel[1] * 0.85, vowel[1] * 1.2) * 0.6 + bp(src, 180, 400) * 0.5
    return lp(y, 3200) * adsr(n, 0.04, 0.3, 0.85, 0.35, hold=dur)
def whistle(m, dur, vib=0.25):
    n = N(dur + 0.3); t = tt(n); f = mtof(m) * (1 + (2 ** (vib / 12) - 1) * np.sin(2 * np.pi * 5.4 * t) * np.clip((t - 0.15) * 3, 0, 1))
    y = osc_sine(f) + 0.06 * bp(noise(n), mtof(m) * 0.8, mtof(m) * 1.3)
    return lp(y, 2600) * adsr(n, 0.06, 0.2, 0.85, 0.3, hold=dur)
def glass(m, dur, a=0.6, r=1.6):
    n = N(dur + r); t = tt(n); f = mtof(m)
    y = np.sin(2 * np.pi * f * t) + 0.3 * np.sin(2 * np.pi * f * 2 * t + 0.4) + 0.12 * np.sin(2 * np.pi * f * 3 * t)
    return y * adsr(n, a, 1.0, 0.9, r, hold=dur) * (1 + 0.05 * np.sin(2 * np.pi * 4.3 * t))
def church_bell(m, dur=3.0, decay=1.2):
    n = N(dur); t = tt(n); f = mtof(m); y = 0
    for r_, a_, d_ in ((0.5, 0.6, 0.7), (1, 1, 1), (1.19, 0.5, 1.3), (1.5, 0.35, 1.6), (2, 0.4, 2), (2.74, 0.2, 3), (3.76, 0.12, 4)):
        y = y + np.sin(2 * np.pi * f * r_ * t) * a_ * np.exp(-t * decay * d_)
    return y * np.minimum(1, t / 0.002)
def kick(v=1.0, dur=0.5):
    n = N(dur); t = tt(n); f = 42 + 95 * np.exp(-t * 26)
    return (osc_sine(f) * np.exp(-t * 6.5) + 0.25 * lp(noise(n), 1500) * np.exp(-t * 80)) * v
def gated_snare(v=0.8):
    n = N(0.36); t = tt(n)
    y = bp(noise(n), 900, 6000) * np.exp(-t * 16) * 0.9 + np.sin(2 * np.pi * 185 * t) * np.exp(-t * 25) * 0.5
    y = y + lp(hp(noise(n), 600), 5500) * 0.35 * (t < 0.26) * np.exp(-t * 3)
    y[N(0.26):] *= np.linspace(1, 0, n - N(0.26)) ** 3
    return y * v
def clang(f0=310, v=0.6, dur=1.2, decay=3.0):
    n = N(dur); t = tt(n); y = 0
    for r_, a_ in ((1, 1), (2.76, 0.6), (5.4, 0.35), (8.93, 0.2)):
        y = y + np.sin(2 * np.pi * f0 * r_ * t) * a_ * np.exp(-t * (decay + r_))
    y = y + bp(noise(n), 1500, 5000) * np.exp(-t * 60) * 0.6
    return lp(y, 5500) * v
def click(f=2500, v=0.5, dur=0.03):
    n = N(dur); t = tt(n)
    return (bp(noise(n), f * 0.6, f * 1.4) * 0.7 + np.sin(2 * np.pi * f * t) * 0.5) * np.exp(-t * 180) * v
def hiss(dur, f1=2500, f2=6500, a=0.3, r=0.6):
    n = N(dur); return bp(noise(n), f1, f2) * adsr(n, a, 0.5, 0.8, r)
def crackle(dur, dens=40, f=3000):
    n = N(dur); y = np.zeros(n); idx = RNG.integers(0, n, int(dur * dens)); y[idx] = RNG.uniform(-1, 1, len(idx))
    return bp(y, f * 0.4, f * 1.6) * 2.5
def zap(dur=0.35, f0=1800, f1=200):
    """电火花：往下扫的方波嗡 + 几下爆裂。"""
    n = N(dur); t = tt(n); f = f0 * (f1 / f0) ** (t / dur)
    buzz = np.sign(np.sin(2 * np.pi * np.cumsum(f) / SR)) * 0.4 + np.sign(np.sin(2 * np.pi * 120 * t)) * 0.25
    return lp(buzz, 3500) * np.exp(-t * 6) + crackle(dur, 120, 2500) * np.exp(-t * 5) * 0.6
def breach(color=1.0, dur=0.32):
    """频道入侵的故障声：一串跳来跳去的方波短音 + 降采样噪声，最后一个次低频往下掉。color 改变音高（每个 AI 染上自己的味道）。"""
    n = N(dur); y = np.zeros(n); i = 0
    while i < n - N(0.06):
        L = N(RNG.uniform(0.012, 0.035)); f = RNG.choice([330, 495, 660, 990, 1320]) * color
        seg = np.sign(np.sin(2 * np.pi * f * tt(min(L, n - i)))) * RNG.uniform(0.3, 0.7)
        if RNG.random() < 0.4: seg = np.repeat(RNG.uniform(-1, 1, len(seg) // 40 + 1), 40)[:len(seg)]
        y[i:i + len(seg)] = seg; i += L + N(RNG.uniform(0, 0.015))
    t = tt(n)
    sub = osc_sine(110 * color * (0.3 / 1) ** (t / dur)) * np.exp(-t * 4) * 0.6
    return lp(y, 4200) * 0.5 + sub
def tape_stop(x, start, dur):
    """从 start 秒开始，在 dur 秒内像磁带被按停一样减速到停。"""
    s = N(start); L = N(dur)
    if s >= len(x): return x
    seg = x[s:]; t = np.arange(L) / L
    rate = (1 - t) ** 1.5
    pos = np.cumsum(rate); pos = pos[pos < len(seg) - 1]
    out = np.interp(pos, np.arange(len(seg)), seg) * np.linspace(1, 0, len(pos)) ** 0.5
    return np.concatenate([x[:s], out])
def wow(x, depth=0.0015, rate=0.7):
    """磁带走带不稳：慢慢变的音高。"""
    t = tt(len(x)); d = depth * SR * (np.sin(2 * np.pi * rate * t) + 0.4 * np.sin(2 * np.pi * rate * 2.3 * t + 1))
    return np.interp(np.arange(len(x)) + d, np.arange(len(x)), x)

# ---------------------------------------------------------------- 混音台
class Mix:
    def __init__(s, dur):
        s.n = N(dur); s.dry = np.zeros((s.n, 2)); s.wet = np.zeros((s.n, 2))
    def add(s, t, x, gain=1.0, pan=0.0, rev=0.25):
        i = N(t)
        if i >= s.n: return
        x = x[:s.n - i] * gain
        l, r = np.sqrt(0.5 - pan * 0.5), np.sqrt(0.5 + pan * 0.5)
        s.dry[i:i + len(x), 0] += x * l; s.dry[i:i + len(x), 1] += x * r
        s.wet[i:i + len(x), 0] += x * l * rev; s.wet[i:i + len(x), 1] += x * r * rev
    def echo(s, t, x, gain, delay, fb=0.45, taps=4, pan=0.0, rev=0.3, cut=2500):
        """乒乓回声：左右交替，一下比一下暗。"""
        y = x
        for k in range(taps):
            y = lp(y, cut) * fb
            s.add(t + delay * (k + 1), y, gain, (-0.6 if k % 2 == 0 else 0.6) + pan * 0.3, rev)
    def render(s, rev_len=2.4, rev_decay=2.2, rev_lp=4500, rev_gain=0.05, peak=0.5, rms_db=-19.0):
        n_ir = N(rev_len); t = tt(n_ir); out = s.dry.copy()
        for c in range(2):
            ir = lp(noise(n_ir), rev_lp) * np.exp(-t * rev_decay); ir[:N(0.015)] = 0
            out[:, c] += fftconvolve(s.wet[:, c], ir)[:s.n] * rev_gain
        out = np.stack([lp(out[:, c], 7000, 2) for c in range(2)], 1)
        out = out * (10 ** (rms_db / 20) / np.sqrt((out ** 2).mean() + 1e-12))
        k = peak * 0.8; a = np.abs(out)
        out = np.where(a > k, np.sign(out) * (k + (peak - k) * np.tanh((a - k) / (peak - k))), out)
        f = N(0.25); out[-f:] *= np.linspace(1, 0, f)[:, None]; out[:40] *= np.linspace(0, 1, 40)[:, None]
        return out

def layer(*xs):
    """几段长短不一的声音叠在一起（短的补零）。"""
    n = max(len(x) for x in xs); return sum(np.pad(x, (0, n - len(x))) for x in xs)

def save(name, x):
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))

D = 62   # D4

# ================================================================ 霓姬
def nihime():
    m = Mix(4.6)
    m.add(0.0, zap(0.38, 2400, 300), 0.5, 0.15, 0.2)
    m.add(0.02, breach(1.25), 0.35, -0.1, 0.1)
    # 「开演」：底鼓 + 门限混响军鼓 + 一个往上刷的方波琶音
    m.add(0.36, kick(1.0), 0.9, 0, 0.05); m.add(0.36, gated_snare(0.9), 0.45, 0, 0.35)
    for i, iv in enumerate((0, 4, 7, 12, 16, 19)):                     # F 大调往上刷
        m.add(0.36 + i * 0.045, sqpluck(65 + iv, 0.1, 3000), 0.16, -0.5 + i * 0.2, 0.3)
    # 老广告歌一样的四句小乐句：FM 钟琴主旋律 + 方波和弦拍 + 合成人声叠在主旋律上
    beat = 0.24; t0 = 0.62
    mel = [(81, 1), (79, 0.5), (77, 0.5), (79, 1), (72, 1), (77, 1), (81, 1), (84, 2.6)]   # A G F G C F A C（最后一个长音）
    b = 0
    for k, (p, d) in enumerate(mel):
        tt0 = t0 + b * beat
        m.add(tt0, fm_bell(p, 1.4, 3.0, 1.2, 2.6), 0.22, 0.2, 0.35)
        if k < len(mel) - 1: m.add(tt0, voice(p - 12, d * beat * 0.9, (650, 1100), 0.12), 0.16, -0.1, 0.4)
        b += d
    last_t = t0 + (b - mel[-1][1]) * beat
    m.add(last_t, voice(84 - 12, 1.6, (700, 1200), 0.25, glide=(-2.2, 0.55)), 0.2, 0, 0.5)    # 长音被拖慢往下掉
    for k, ch in enumerate(((65, 69, 72), (60, 64, 67), (62, 65, 69), (65, 69, 72))):    # F C Dm F 的方波和弦拍
        for j in range(2):
            for p in ch: m.add(t0 + (k * 2 + j) * beat * 1.0, sqpluck(p, 0.08, 2000), 0.05, 0.4, 0.2)
    m.add(t0, kick(0.7), 0.5, 0, 0.05); m.add(t0 + 4 * beat, kick(0.7), 0.5, 0, 0.05)
    m.add(t0 + 2 * beat, gated_snare(0.6), 0.25, 0, 0.3); m.add(t0 + 6 * beat, gated_snare(0.6), 0.25, 0, 0.3)
    m.echo(last_t, fm_bell(84, 1.2, 3.0, 1.2, 2.6), 0.18, beat * 1.5, 0.5, 4)
    # 远处一阵欢呼刚起来就断掉
    cn = N(1.0); crowd = bp(noise(cn), 500, 2600) * (0.6 + 0.4 * lp(np.abs(noise(cn)), 12)) * np.clip(tt(cn) / 0.6, 0, 1)
    crowd[N(0.62):] *= np.exp(-np.arange(cn - N(0.62)) / (SR * 0.02))
    m.add(last_t + 0.15, crowd, 0.12, 0, 0.6)
    m.add(last_t + 0.8, crackle(1.2, 30, 2200) * np.exp(-tt(N(1.2)) * 3), 0.25, 0.3, 0.2)
    out = m.render(rev_len=2.8, rev_decay=1.8, rev_gain=0.06)
    return np.stack([wow(out[:, c], 0.0012, 0.6) for c in range(2)], 1)

# ================================================================ 熔心
def forgeheart():
    m = Mix(4.6)
    m.add(0.0, breach(0.7), 0.3, 0, 0.1)
    m.add(0.0, hiss(0.7, 1200, 5000, 0.02, 0.5), 0.35, 0.3, 0.2)                     # 蒸汽一喷
    n = N(2.0); roar = lp(noise(n), 300) * adsr(n, 0.4, 1.0, 0.8, 0.8)               # 炉火的低吼
    m.add(0.1, roar, 0.6, 0, 0.1)
    # 上下班汽笛：三个音的和弦（D F A♭，有点刺耳的工厂汽笛），起音时往上滑
    wn = N(1.3); wt = tt(wn)
    wh = 0
    for p in (74, 77, 80):
        f = mtof(p) * (0.94 + 0.06 * np.clip(wt / 0.12, 0, 1))
        wh = wh + osc_sine(f) + 0.2 * osc_sine(f * 2)
    wh = (wh / 3 + 0.25 * bp(noise(wn), 800, 2500)) * adsr(wn, 0.08, 0.3, 0.85, 0.4)
    m.add(0.25, lp(wh, 3000), 0.18, -0.2, 0.45)
    # 锻锤节奏：嗒嗒 当 — 当（金属）+ 失真低音 E♭ → D（弗里几亚半音下行）
    beat = 0.25; t0 = 1.35
    hits = [(0, 420, 0.5), (0.5, 420, 0.4), (1, 300, 0.8), (2, 300, 0.8), (2.5, 420, 0.4), (3, 260, 1.0)]
    for b, f0, v in hits:
        m.add(t0 + b * beat, clang(f0, v, 1.0, 3.5), 0.35, 0.25 if f0 > 350 else -0.15, 0.3)
        m.add(t0 + b * beat, kick(0.6 * v, 0.3), 0.4, 0, 0.05)
    for b, p, d in ((1, 39, 0.9), (3, 38, 1.4)):
        bn = N(d * beat * 4); bt = tt(bn)
        bs = np.tanh(3 * (saw(np.full(bn, mtof(p)), bn) * 0.6 + np.sign(np.sin(np.pi * mtof(p) * bt)) * 0.4)) * adsr(bn, 0.005, 0.2, 0.7, 0.2)
        m.add(t0 + b * beat, lp(bs, 520), 0.45, 0, 0.1)
    # 打卡机：咔-嗵
    m.add(t0 + 4.4 * beat, click(1800, 0.7, 0.04), 0.5, 0.35, 0.2)
    m.add(t0 + 4.4 * beat + 0.09, layer(clang(140, 0.7, 0.4, 9), kick(0.5, 0.25)), 0.45, 0.35, 0.2)
    m.add(t0 + 4.4 * beat + 0.12, fm_bell(86, 1.5, 2.0, 0.6, 2.5), 0.08, 0.35, 0.4)     # 打卡机里的小铃
    m.add(2.6, crackle(2.0, 25, 1800) * np.exp(-tt(N(2.0)) * 1.2), 0.3, -0.3, 0.2)    # 炉火噼啪
    return m.render(rev_len=1.6, rev_decay=3.0, rev_gain=0.06)

# ================================================================ 门客
def doorman():
    m = Mix(4.8)
    m.add(0.0, breach(1.0, 0.22), 0.25, 0, 0.1)
    for i in range(5):                                                                # 锁芯一格一格拨开
        m.add(0.08 + i * 0.07, click(2200 + i * 260, 0.5, 0.03), 0.45, -0.2, 0.15)
    m.add(0.5, click(900, 0.9, 0.06) + lp(noise(N(0.06)), 600) * np.exp(-tt(N(0.06)) * 60) * 0.6, 0.6, -0.1, 0.2)   # 钥匙一拧
    m.add(0.62, kick(0.6, 0.3), 0.35, 0, 0.1)
    m.add(0.75, layer(fm_bell(86, 2.4, 2.0, 0.9, 1.6), 0.4 * fm_bell(98, 1.0, 2.0, 0.5, 4)), 0.3, 0.35, 0.4)   # 前台服务铃「叮」
    # 八音盒三拍子小圆舞曲（D 和声小调），第二小节有一个不对劲的升 G（三全音）
    beat = 0.3; t0 = 1.15
    mel = [(74, 1), (77, 0.5), (76, 0.5), (74, 1), (73, 1), (80, 1), (76, 1), (74, 3)]   # D F E D | C# G# E | D
    bassl = [(50, 0), (57, 1), (57, 2), (45, 3), (52, 4), (52, 5), (50, 6)]
    b = 0
    for p, d in mel:
        m.add(t0 + b * beat, musicbox(p, 1.4), 0.3, 0.15, 0.35); b += d
    for p, bb in bassl:
        m.add(t0 + bb * beat, epiano(p, 0.2, 0.7, 0.3), 0.12, -0.25, 0.3)
    # 低处一个阴沉的铜管和弦（D 小大七）
    for p in (38, 50, 53, 57, 61): m.add(t0 + 6 * beat, brass(p, 1.2, 0.35, 1.0, 1300), 0.07, 0, 0.4)
    # 很轻的一声调制解调器握手
    hn = N(0.5); ht = tt(hn); f = np.where(ht < 0.18, 1650, np.where(ht < 0.32, 2100 + 600 * np.sign(np.sin(2 * np.pi * 30 * ht)), 1200))
    hs = (osc_sine(f) * 0.5 + bp(noise(hn), 1500, 3500) * 0.4 * (ht > 0.32)) * adsr(hn, 0.01, 0.2, 0.8, 0.1)
    m.add(3.5, lp(hs, 3500), 0.06, 0.5, 0.2)
    return m.render(rev_len=2.2, rev_decay=2.4, rev_gain=0.05)

# ================================================================ 蛇母
def serpent():
    m = Mix(4.8)
    m.add(0.0, breach(0.85, 0.25), 0.25, 0, 0.1)
    m.add(0.05, hiss(1.2, 3000, 6500, 0.25, 0.7), 0.4, -0.35, 0.25)                 # 毒气「嘶——」
    for i in range(22):                                                               # 气泡：短促往上滑的正弦
        t = RNG.uniform(0.2, 3.6); f0 = RNG.uniform(300, 900); d = RNG.uniform(0.03, 0.07); bn = N(d)
        bub = osc_sine(f0 * (1 + 1.5 * tt(bn) / d)) * np.sin(np.pi * tt(bn) / d)
        m.add(t, bub, RNG.uniform(0.04, 0.09), RNG.uniform(-0.7, 0.7), 0.3)
    # 弯音正弦旋律：在 D、E♭、A♭ 之间像蛇一样滑
    path = [(0.0, 62), (0.35, 62), (0.6, 63), (0.95, 63), (1.1, 62), (1.35, 68), (1.7, 68), (1.95, 67), (2.5, 67), (2.75, 62)]
    dur = 3.0; n = N(dur); t = tt(n)
    pitch = np.interp(t, [p[0] for p in path], [p[1] for p in path])
    pitch = pitch + 0.25 * np.sin(2 * np.pi * 4.2 * t) * np.clip((t - 0.2) * 2, 0, 1)
    f = mtof(pitch)
    lead = osc_sine(f) + 0.25 * osc_sine(f * 2) + 0.1 * osc_sine(f * 3)
    lead = np.tanh(lead * 1.4) * adsr(n, 0.15, 0.5, 0.85, 0.5)
    m.add(0.55, lp(lead, 2200), 0.2, 0.1, 0.4)
    m.echo(0.55, lp(lead, 1500), 0.12, 0.42, 0.45, 3, cut=1500)
    # 下面一层暗暗的垫音（D 加 A♭，不稳）+ 两下心跳
    for p in (38, 44): m.add(0.4, glass(p + 12, 2.6, 0.8, 1.2), 0.05, 0, 0.3)
    for b in (0.9, 1.15, 2.3, 2.55): m.add(b, kick(0.5, 0.35), 0.35, 0, 0.05)
    # 玻璃试管「叮叮」
    for k, tt0 in enumerate((3.45, 3.58)):
        m.add(tt0, fm_bell(96 + k * 3, 1.0, 2.76, 0.4, 5.0), 0.14, 0.45, 0.4)
    return m.render(rev_len=2.4, rev_decay=2.0, rev_gain=0.06)

# ================================================================ 镜
def mirror():
    m = Mix(4.8)
    # 倒放的玻璃声吸进来
    rv = celesta(86, 0.9)[::-1] + 0.6 * celesta(81, 0.9)[::-1]
    m.add(0.0, rv, 0.25, 0, 0.5)
    m.add(0.85, breach(1.4, 0.2), 0.2, 0, 0.1)
    # 同一句被模仿三遍：钢片琴（左）→ 电钢琴（右，晚一点、低八度、有一个音不一样）→ 口哨（中，再晚，更不像）
    phrase = [(74, 0.5), (76, 0.5), (81, 1.0), (79, 1.5)]
    beat = 0.26
    def play(t0, inst, shift=0, wrong=None, gain=0.25, pan=0.0):
        b = 0
        for k, (p, d) in enumerate(phrase):
            q = p + shift + (wrong[1] if wrong and wrong[0] == k else 0)
            m.add(t0 + b * beat, inst(q, d * beat), gain, pan, 0.4); b += d
    play(1.0, lambda p, d: celesta(p, 1.5), 0, None, 0.28, -0.6)
    play(1.38, lambda p, d: epiano(p, d, 0.8, 0.6), -12, (2, -1), 0.24, 0.6)
    play(1.8, lambda p, d: whistle(p, d * 0.95), 0, (3, 1), 0.12, 0.0)
    for p in (62, 69, 74): m.add(0.9, glass(p + 12, 2.8, 0.7, 1.4), 0.04, 0, 0.5)
    # 镜面「叮」：两个差一点点的高音叠在一起，带合唱感
    m.add(3.4, fm_bell(98, 1.4, 2.0, 0.5, 2.5) + fm_bell(98.12, 1.4, 2.0, 0.5, 2.5), 0.12, 0, 0.5)
    m.echo(3.4, fm_bell(98, 1.0, 2.0, 0.5, 3), 0.08, 0.18, 0.5, 4, cut=4000)
    return m.render(rev_len=3.0, rev_decay=1.6, rev_gain=0.07)

# ================================================================ 时隙
def timeslit():
    m = Mix(5.0)
    # 滴答越走越慢、越走越低
    t = 0.0; gap = 0.11; f = 3200
    for i in range(9):
        m.add(t, click(f, 0.6, 0.02), 0.4, 0.3 if i % 2 else -0.3, 0.15)
        t += gap; gap *= 1.28; f *= 0.88
    m.add(0.05, breach(0.9, 0.25), 0.2, 0, 0.1)
    # 一个和弦像磁带被按停一样掉下去
    ch = sum(brass(p, 1.2, 0.05, 0.4, 2000) for p in (62, 65, 69, 72)) / 4
    m.add(0.1, tape_stop(ch, 0.25, 0.9), 0.3, 0, 0.3)
    # 四下钟声（D 利底亚），每一下前面一点倒放的吸气，后面一个慢半拍的回声
    beat = 0.42; t0 = 1.3
    for k, p in enumerate((74, 76, 80, 78)):
        tb = t0 + k * beat
        pre = church_bell(p, 0.5, 2.0)[::-1] * np.linspace(0, 1, N(0.5)) ** 2
        m.add(tb - 0.5, pre, 0.06, 0, 0.5)
        m.add(tb, church_bell(p, 2.0, 1.6), 0.13, -0.15, 0.45)
        m.add(tb + beat * 0.5, lp(church_bell(p, 1.6, 2.0), 2200), 0.06, 0.45, 0.6)
    # 零星的行情数据音
    for i in range(10):
        m.add(RNG.uniform(1.4, 3.2), sqpluck(RNG.choice([86, 88, 93, 91]), 0.04, 2200), 0.03, RNG.uniform(-0.6, 0.6), 0.3)
    # 最后一声低钟，滴答停了
    m.add(3.15, church_bell(50, 2.0, 1.0), 0.22, 0, 0.5)
    m.add(3.15, glass(74, 1.0, 0.3, 1.2), 0.04, 0, 0.5)
    return m.render(rev_len=3.2, rev_decay=1.4, rev_gain=0.07)

STINGS = {"nihime": nihime, "forgeheart": forgeheart, "doorman": doorman, "serpent": serpent, "mirror": mirror, "timeslit": timeslit}

if __name__ == "__main__":
    for name, fn in STINGS.items():
        x = fn(); save(f"ai_{name}_1", x)
        print(name, round(len(x) / SR, 2), "s  peak", round(float(np.abs(x).max()), 3))
