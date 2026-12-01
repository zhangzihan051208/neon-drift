using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 背景音乐：从 StreamingAssets/Audio/music 读 WAV（代码合成，见 Tools/gen_music.py），全部无缝循环。
    /// 不用别处来调用：每帧看一眼游戏状态，自己决定放哪首。
    ///   加载画面 → loading；开始页面 → title；跑图中 → 当前区域的曲子；黑市 → clinic（诊所那首温暖的 lo-fi）；Boss 房 → boss。
    /// 区域曲子如果有「平静 / 战斗」两条同长度的分轨（xxx_calm + xxx_combat），两条同时起播、永远对齐，
    /// 战斗房开打时把战斗分轨推上去，清完房再慢慢退下来。换曲子时两首交叉淡化。
    /// 音乐整体比音效小一档（Base），设置里有单独的「音乐音量」。
    /// 曲子比较长（积水区一首 3 分多钟），WAV 在后台线程里解码，解码好了再开始放，不卡画面。
    /// 不盖住打斗声：① 战斗时音乐整体压低、并削掉高频（把清脆的频段让给枪声和打击声）；
    /// ② 每次武器、命中、爆炸声响起时音乐瞬间让一让，零点几秒后回来（Sfx 里调用 Duck）。
    /// </summary>
    public static class Music
    {
        /// <summary>整体音量基准：音乐垫在下面，不抢枪声和提示音。</summary>
        public static float Base = 0.38f;
        /// <summary>设置界面里的音乐音量（0–1）。</summary>
        public static float UserMusic = 1f;
        /// <summary>当前区域（以后有了区域切换就改这里）：area1 积水区、dragon 龙门夜市、foundry 熔炉区、sunken 沉没港、biodome 生物穹顶、tower 天穹塔、deepweb 深网。</summary>
        public static string Region = "area1";

        const float FadeTrack = 2.0f;      // 换曲交叉淡化（秒）
        const float LayerUp = 1.2f;        // 战斗分轨推上来
        const float LayerDown = 4.0f;      // 清完房退下去，慢一点
        const float CombatGain = 0.8f;     // 战斗时音乐整体再低一点
        const float CombatCut = 4500f;     // 战斗时音乐的低通截止频率（平时不削）
        static float duck, duckNow;        // 0–1：打斗声响起时要让多少 / 现在让了多少（50 毫秒压下去，避免音量突跳）

        /// <summary>打斗声响起时让一让：amount 0–1，立刻压下去，大约 0.35 秒回来。</summary>
        public static void Duck(float amount) { duck = Mathf.Max(duck, Mathf.Clamp01(amount)); }

        static float holdAmt, holdEnd;
        /// <summary>在 seconds 秒里一直让开 amount（AI 出场的乐句这类较长的声音用），之后照常 0.35 秒回来。</summary>
        public static void Hold(float amount, float seconds) { holdAmt = Mathf.Clamp01(amount); holdEnd = Time.unscaledTime + seconds; duck = Mathf.Max(duck, holdAmt); }

        class Deck
        {
            public AudioSource main, layer;
            public AudioLowPassFilter mainLp, layerLp;
            public string name;
            public float fade, layerMix;   // 0–1
        }

        static Deck a, b;                  // a：正在放的；b：正在淡出的
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        static readonly HashSet<string> missing = new HashSet<string>();
        static readonly Dictionary<string, Task<Wav.Pcm>> loading = new Dictionary<string, Task<Wav.Pcm>>();
        enum St { Missing, Loading, Ready }
        static GameObject host;

        /// <summary>开机就要用的曲子：加载画面、开始页面、第一个区域。加载曲排第一，最先解码好。</summary>
        static readonly string[] Preload = { "loading", "title", "area1_calm", "area1_combat" };

        /// <summary>开机预加载完成了多少（0–1），加载画面的进度条用。</summary>
        public static float PreloadProgress
        {
            get
            {
                int done = 0;
                foreach (var n in Preload)
                    if (cache.ContainsKey(n) || missing.Contains(n) || (loading.TryGetValue(n, out var t) && t.IsCompleted)) done++;
                return done / (float)Preload.Length;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (host != null) return;
            host = new GameObject("[Music]");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<Runner>();
            a = NewDeck(); b = NewDeck();
            foreach (var n in Preload) Get(n, out _);                     // 开机就在后台解码（加载画面等它们）
        }

        static Deck NewDeck()
        {
            var d = new Deck();
            (d.main, d.mainLp) = Src(); (d.layer, d.layerLp) = Src();
            return d;
        }

        /// <summary>每条音轨单独一个物体：低通滤波器只作用在同一个物体上的音源。</summary>
        static (AudioSource, AudioLowPassFilter) Src()
        {
            var go = new GameObject("Track"); go.transform.SetParent(host.transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.priority = 0;
            var f = go.AddComponent<AudioLowPassFilter>(); f.cutoffFrequency = 22000f; f.lowpassResonanceQ = 1f;
            return (s, f);
        }

        class Runner : MonoBehaviour { void Update() => Tick(Time.unscaledDeltaTime); }

        /// <summary>现在该放哪首、战斗分轨要不要上。</summary>
        static void Want(out string track, out bool combat)
        {
            combat = false;
            if (LoadingScreen.Active) { track = "loading"; return; }      // 开机加载画面
            if (Menus.I == null) { track = null; return; }                  // 菜单还没建好（刚启动），先不出声
            if (Menus.OnTitle) { track = "title"; return; }
            var g = GameRoot.I;
            if (g == null) { track = null; return; }
            var room = g.Room;
            track = Region;
            if (room != null)
            {
                if (room.Kind == RoomKind.Shop) track = "clinic";
                else if (room.Kind == RoomKind.Boss) track = "boss";
                else if (room.Kind == RoomKind.Combat) combat = room.Started && !room.Cleared;
                else combat = HostileAlive();                               // 幽灵频道房的入侵也算开打
            }
            if (g.Player != null && g.Player.IsDead) combat = false;
        }

        static bool HostileAlive()
        {
            foreach (var e in Enemy.All) if (e != null && !e.Allied) return true;
            return false;
        }

        static bool loggedCombat;
        static float loggedMix = -1f;

        static void Tick(float dt)
        {
            Want(out var track, out bool combat);
            if (combat != loggedCombat) { loggedCombat = combat; Debug.Log(combat ? "[状态] 音乐：进入战斗，战斗分轨推上来" : "[状态] 音乐：战斗结束，退回探索"); }
            if (track != a.name)
            {
                if (track != null && !Start(b, track)) track = a.name;   // 文件没有就保持现状
                else { var t = a; a = b; b = t; if (track == null) a.name = null; }
            }
            duck = Mathf.MoveTowards(duck, 0f, dt / 0.35f);
            if (Time.unscaledTime < holdEnd) duck = Mathf.Max(duck, holdAmt);
            duckNow = duckNow < duck ? Mathf.MoveTowards(duckNow, duck, dt / 0.05f) : duck;
            float user = Base * GameSettings.Master * UserMusic * (1f - duckNow);
            a.fade = Mathf.MoveTowards(a.fade, a.name != null ? 1f : 0f, dt / FadeTrack);
            b.fade = Mathf.MoveTowards(b.fade, 0f, dt / FadeTrack);
            float target = combat && a.layer.clip != null ? 1f : 0f;
            a.layerMix = Mathf.MoveTowards(a.layerMix, target, dt / (target > a.layerMix ? LayerUp : LayerDown));
            Apply(a, user); Apply(b, user);
            float lpHz = Mathf.Lerp(22000f, CombatCut, Mathf.Sqrt(a.layerMix));
            a.mainLp.cutoffFrequency = a.layerLp.cutoffFrequency = b.mainLp.cutoffFrequency = b.layerLp.cutoffFrequency = lpHz;
            if (a.layer.clip != null && (a.layerMix >= 1f || a.layerMix <= 0f) && a.layerMix != loggedMix)   // 推拉到位时记一笔，方便确认真的在放
            {
                loggedMix = a.layerMix;
                Debug.Log($"[状态] 音乐：{(a.layerMix >= 1f ? "战斗" : "探索")}分轨已到位  探索音量 {a.main.volume:0.00}  战斗音量 {a.layer.volume:0.00}  "
                        + $"战斗分轨在放={a.layer.isPlaying}  两轨相差 {Mathf.Abs(a.main.timeSamples - a.layer.timeSamples)} 采样  低通 {lpHz:0} Hz");
            }
            if (b.fade <= 0f && b.main.isPlaying) { b.main.Stop(); b.layer.Stop(); b.name = null; }
            if (a.name == null && a.fade <= 0f && a.main.isPlaying) { a.main.Stop(); a.layer.Stop(); }
        }

        /// <summary>等功率交叉：平静和战斗两条分轨响度一致，叠着推拉不会忽大忽小。</summary>
        static void Apply(Deck d, float user)
        {
            float f = d.fade * d.fade * (3f - 2f * d.fade);                   // 平滑一点的淡入淡出曲线
            float m = d.layerMix;
            f *= Mathf.Lerp(1f, CombatGain, m);
            d.main.volume = user * f * (d.layer.clip != null ? Mathf.Cos(m * Mathf.PI * 0.5f) : 1f);
            d.layer.volume = user * f * Mathf.Sin(m * Mathf.PI * 0.5f);
        }

        /// <summary>开始在 d 上放 track。曲子还在后台解码就返回 false，下一帧再试。</summary>
        static bool Start(Deck d, string track)
        {
            var sm = Get(track, out var main);
            if (sm == St.Missing) sm = Get(track + "_calm", out main);
            if (sm != St.Ready) return false;
            if (Get(track + "_combat", out var layer) == St.Loading) return false;   // 分层的两条要一起起播
            d.main.Stop(); d.layer.Stop();
            d.name = track; d.fade = 0f; d.layerMix = 0f;
            d.main.clip = main; d.layer.clip = layer;
            double at = AudioSettings.dspTime + 0.05;                          // 两条分轨同一时刻起播，之后一直对齐
            d.main.PlayScheduled(at);
            if (layer != null) d.layer.PlayScheduled(at);
            Trim(track);
            Debug.Log($"[状态] 音乐：开始播放 {track}（{main.name}{(layer != null ? " + " + layer.name : "，没有战斗分轨")}）");
            return true;
        }

        /// <summary>取一条曲子：已经有了 / 正在后台解码 / 没有这个文件。</summary>
        static St Get(string name, out AudioClip clip)
        {
            if (cache.TryGetValue(name, out clip)) return St.Ready;
            if (missing.Contains(name)) return St.Missing;
            if (!loading.TryGetValue(name, out var task))
            {
                string f = Path.Combine(Application.streamingAssetsPath, "Audio", "music", name + ".wav");
                if (!File.Exists(f)) { missing.Add(name); return St.Missing; }
                loading[name] = Task.Run(() => Wav.Decode(File.ReadAllBytes(f)));
                return St.Loading;
            }
            if (!task.IsCompleted) return St.Loading;
            loading.Remove(name);
            var p = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
            if (p == null) { missing.Add(name); Debug.LogWarning("音乐读不了（要 16 bit PCM WAV）：" + name); return St.Missing; }
            clip = Wav.ToClip(p, name);
            cache[name] = clip;
            return St.Ready;
        }

        /// <summary>只留正在放和正在淡出的曲子在内存里，其他的卸掉（一首立体声 40 秒大约 10 MB）。</summary>
        static void Trim(string keep)
        {
            var drop = new List<string>();
            foreach (var kv in cache)
            {
                string k = kv.Key;
                bool used = Owns(keep, k) || (a.name != null && Owns(a.name, k)) || (b.name != null && Owns(b.name, k));
                if (!used) drop.Add(k);
            }
            foreach (var k in drop) { Object.Destroy(cache[k]); cache.Remove(k); }
        }

        static bool Owns(string track, string clip) => clip == track || clip == track + "_calm" || clip == track + "_combat";
    }
}
