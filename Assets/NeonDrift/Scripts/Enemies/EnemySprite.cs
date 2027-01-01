using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 敌人的八方向像素动画（PixelLab 出图）。读 StreamingAssets/Enemies/&lt;id&gt;/：
    ///   &lt;动作&gt;_&lt;方向&gt;.png  一个方向一张横条，每格 cell×cell；方向 s se e ne n nw w sw
    ///   meta.json        每个动作每个方向的帧数、脚底横坐标（pivotX），格子大小 _cell，脚底离顶 _feetFromTop
    /// 某个方向缺图时，用左右相邻、和朝向同一侧的方向代替（比如朝正下走缺图，就看目标在左还是右，用左下或右下）。
    /// 预警混黄、挨打闪白用 Hidden/NeonDrift/SpriteTint 着色器，不用为每帧另存一份图。
    /// </summary>
    public class EnemySprite : MonoBehaviour
    {
        public static readonly string[] Dirs = { "e", "ne", "n", "nw", "w", "sw", "s", "se" };    // 角度 0°、45°……逆时针

        class Anim { public bool gold; public Sprite[][] frames = new Sprite[8][]; }
        class Set { public Dictionary<string, Anim> anims = new Dictionary<string, Anim>(); }
        static readonly Dictionary<string, Set> cache = new Dictionary<string, Set>();
        static Material tintMat;

        public SpriteRenderer sr;
        Set set;
        string anim = "idle";
        float t, fps = 8f;
        bool loop = true, hold;
        int dir = 6;                       // 正下
        float flashT, flashDur;
        Color flashCol;
        float warnAmt;
        MaterialPropertyBlock mpb;
        static readonly int FlashId = Shader.PropertyToID("_Flash");

        public bool Ready => set != null;
        public string Current => anim;
        /// <summary>不循环的动作（开枪、受击、死亡）播完了吗。</summary>
        public bool Done => !loop && t * fps >= Count(anim) - 0.001f;

        public static EnemySprite Attach(Transform parent, string id, float scale, int order = 0)
        {
            var s = Load(id, scale);
            if (s == null) return null;
            var go = new GameObject("Body");                  // 叫 Body：HitPunch 挨打压扁会动它
            go.transform.SetParent(parent, false);
            var es = go.AddComponent<EnemySprite>();
            es.set = s;
            es.sr = go.AddComponent<SpriteRenderer>();
            es.sr.sortingOrder = order;
            if (tintMat == null)
            {
                var sh = Shader.Find("Hidden/NeonDrift/SpriteTint");
                tintMat = sh != null ? new Material(sh) : Sprites.Unlit;
            }
            es.sr.sharedMaterial = tintMat;
            es.mpb = new MaterialPropertyBlock();
            es.Apply();
            return es;
        }

        // 与 BossEnemy.ArtId 和 ArtScale 一致。其他比例仍走各自的原图集加载流程。
        const string PumpId = "boss";
        const float PumpScale = 2f;

        internal static BossPngBuffer PrefetchBoss()
        {
            if (cache.ContainsKey(PumpId + "@" + PumpScale)) return null;
            return BossPngBuffer.Begin(Path.Combine(Application.streamingAssetsPath, "Enemies", PumpId));
        }

        internal static byte[] ReadStrip(string path)
        {
            var root = GameRoot.I;
            var bytes = root ? root.BossPngs?.Take(path) : null;
            return bytes ?? File.ReadAllBytes(path);
        }

        static Set Load(string id, float scale)
        {
            var root = id == PumpId && scale == PumpScale ? GameRoot.I : null;
            try { return LoadSet(id, scale, root ? root.BossPngs : null); }
            finally { if (root) root.DropBossPngs(); }
        }

        static Set LoadSet(string id, float scale, BossPngBuffer prepared)
        {
            string key = id + "@" + scale;
            if (cache.TryGetValue(key, out var hit) && hit != null) return hit;
            string dir = Path.Combine(Application.streamingAssetsPath, "Enemies", id);
            string metaPath = Path.Combine(dir, "meta.json");
            if (!File.Exists(metaPath)) { Debug.LogWarning($"[敌人美术] 没找到 {metaPath}"); return null; }
            string meta = File.ReadAllText(metaPath);
            int cell = Num(meta, "_cell", 224), feet = Num(meta, "_feetFromTop", 187);
            float ppu = 56f / scale;                            // 和零同样的像素密度：零 PPU 56
            var s = new Set();
            foreach (var png in Directory.GetFiles(dir, "*.png"))
            {
                string name = Path.GetFileNameWithoutExtension(png);
                int us = name.LastIndexOf('_');
                if (us <= 0) continue;
                string an = name.Substring(0, us), d = name.Substring(us + 1);
                int di = System.Array.IndexOf(Dirs, d);
                if (di < 0) continue;
                var tex = prepared?.PeekTexture(png);
                bool reused = tex != null;
                if (!reused)
                {
                    tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    bool loaded = false;
                    try
                    {
                        if (!ImageConversion.LoadImage(tex, ReadStrip(png))) continue;
                        loaded = true;
                    }
                    finally { if (!loaded) Object.Destroy(tex); }
                }
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                bool gold = (an == "windup" && (id == "brute" || id == "stabber" || id == "scavenger"))
                    || (an == "aim" && id == "gunner")
                    || (id == "boss" && an.EndsWith("_windup", System.StringComparison.Ordinal));
                if (gold || (an != "death" && (id == "scavenger" || id == "stabber" || id == "gunner" || id == "brute")))
                    StreetRim(tex, cell, gold: gold);
                float px = PivotX(meta, an, d);
                var pivot = new Vector2(px, (cell - 1 - feet) / (float)cell);
                int n = tex.width / cell;
                var frames = new Sprite[n];
                for (int i = 0; i < n; i++) frames[i] = Sprite.Create(tex, new Rect(i * cell, 0, cell, cell), pivot, ppu, 0, SpriteMeshType.FullRect);
                if (!s.anims.TryGetValue(an, out var a)) s.anims[an] = a = new Anim();
                a.frames[di] = frames;
                a.gold = gold;
                if (reused && n > 0) prepared.MarkUsed(png);
            }
            if (!s.anims.ContainsKey("idle")) { Debug.LogWarning($"[敌人美术] {id} 缺少 idle"); return null; }
            cache[key] = s;
            prepared?.Commit();
            return s;
        }

        /// <summary>街灯擦亮朝上和朝左的内沿。第三行给肩头和兜帽留半色，缩小时仍有轮廓。</summary>
        internal static void StreetRim(Texture2D tex, int cell, Color32[] pixels = null, bool gold = false)
        {
            int w = tex.width, h = tex.height;
            if (cell < 3 || w % cell != 0 || h < 3) return;
            // 通常直接写已解码的图。炮台复用它算支点的数组，其他像素格式由 Unity 转成 RGBA。
            if (pixels == null && tex.format != TextureFormat.RGBA32) pixels = tex.GetPixels32();
            var raw = pixels == null ? tex.GetPixelData<Color32>(0) : default;
            int Alpha(int i) => pixels == null ? raw[i].a : pixels[i].a;
            bool changed = false;
            for (int y = 1; y < h; y++)
            for (int start = y * w; start < (y + 1) * w; start += cell)
            {
                int end = start + cell;
                for (int i = start; i < end; i++)
                {
                    Color32 c = pixels == null ? raw[i] : pixels[i];
                    if (c.a < 160) continue;
                    // 后面须有实色支撑，避开孤立火星。查邻点只读 alpha，横向绝不串到相邻帧。
                    int k = 0;
                    if (y + 1 < h && Alpha(i - w) >= 128)
                    {
                        if (Alpha(i + w) < 48) k = 232;
                        else if (y + 2 < h && Alpha(i + w * 2) < 48) k = 169;
                        else if (y + 3 < h && Alpha(i + w * 3) < 48) k = 82;
                    }
                    if (i > start && i + 1 < end && Alpha(i + 1) >= 128)
                    {
                        if (Alpha(i - 1) < 48) k = Mathf.Max(k, 210);
                        else if (i >= start + 2 && Alpha(i - 2) < 48) k = Mathf.Max(k, 143);
                        else if (i >= start + 3 && Alpha(i - 3) < 48) k = Mathf.Max(k, 68);
                    }
                    if (gold)
                    {
                        // 只处理独立的蓄力图。金色随原画明度变化，暗部不铺同一层黄。
                        int light = (54 * c.r + 183 * c.g + 19 * c.b) >> 8;
                        int glow = Mathf.Min(255, 24 + 2 * light);
                        c.r = (byte)((166 * c.r + 90 * glow + 128) >> 8);
                        c.g = (byte)((166 * c.g + 70 * glow + 128) >> 8);
                        c.b = (byte)((166 * c.b + 16 * glow + 128) >> 8);
                        // 向光面最亮。背光面只加一道更细的反光，避免整圈同粗。
                        if (i > start && i + 1 < end && Alpha(i - 1) >= 128 && Alpha(i + 1) < 48)
                            k = Mathf.Max(k, 184);
                        if (y + 1 < h && Alpha(i + w) >= 128 && Alpha(i - w) < 48)
                            k = Mathf.Max(k, 135);
                        if (k > 0) k = Mathf.Min(255, k + 32);
                    }
                    else if (k == 0) continue;
                    // 亮边不压低原有高光，闪白和倒戈仍在着色器内处理。
                    c.r += (byte)(Mathf.Max(0, 255 - c.r) * k >> 8);
                    c.g += (byte)(Mathf.Max(0, (gold ? 215 : 191) - c.g) * k >> 8);
                    c.b += (byte)(Mathf.Max(0, (gold ? 91 : 130) - c.b) * k >> 8);
                    if (pixels == null) raw[i] = c; else pixels[i] = c;
                    changed = true;
                }
            }
            if (!changed) return;
            if (pixels != null) tex.SetPixels32(pixels);
            tex.Apply(false);
        }

        // meta.json 很小，手动取数，不引入 JSON 库
        static int Num(string json, string key, int def)
        {
            int i = json.IndexOf("\"" + key + "\"");
            if (i < 0) return def;
            i = json.IndexOf(':', i) + 1;
            int j = i; while (j < json.Length && (char.IsDigit(json[j]) || json[j] == ' ' || json[j] == '.')) j++;
            return int.TryParse(json.Substring(i, j - i).Trim().Split('.')[0], out var v) ? v : def;
        }

        static float PivotX(string json, string anim, string dir)
        {
            int a = json.IndexOf("\"" + anim + "\"");
            if (a < 0) return 0.5f;
            int d = json.IndexOf("\"" + dir + "\"", a);
            if (d < 0) return 0.5f;
            int p = json.IndexOf("\"pivotX\"", d);
            if (p < 0) return 0.5f;
            p = json.IndexOf(':', p) + 1;
            int j = p; while (j < json.Length && "0123456789. -".IndexOf(json[j]) >= 0) j++;
            return float.TryParse(json.Substring(p, j - p).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0.5f;
        }

        int Count(string an) { var f = Frames(an, dir); return f != null ? f.Length : 1; }

        Sprite[] Frames(string an, int d)
        {
            if (!set.anims.TryGetValue(an, out var a)) a = set.anims["idle"];
            if (a.frames[d] != null) return a.frames[d];
            // 缺这个方向：先试同一侧的相邻方向，再试另一侧，再往外一格
            for (int k = 1; k <= 4; k++)
            {
                int side = side_ >= 0 ? 1 : -1;
                int d1 = ((d + side * k) % 8 + 8) % 8, d2 = ((d - side * k) % 8 + 8) % 8;
                if (a.frames[d1] != null) return a.frames[d1];
                if (a.frames[d2] != null) return a.frames[d2];
            }
            return set.anims["idle"].frames[6] ?? set.anims["idle"].frames[0];
        }
        float side_ = 1f, lastTurn = -1f;

        /// <summary>朝向：按方向向量选八方向之一。</summary>
        public void Face(Vector2 v)
        {
            if (v.sqrMagnitude < 0.0001f) return;
            float ang = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
            // 防抖：方向在两个八分之一的交界附近来回晃时不换图（要偏出当前方向 30° 以上才换），
            // 而且两次换方向之间至少隔 0.3 秒，避免一帧一个方向地闪
            if (Mathf.Abs(Mathf.DeltaAngle(ang, dir * 45f)) < 30f) return;
            if (Time.time - lastTurn < 0.3f) return;
            int nd = ((Mathf.RoundToInt(ang / 45f) % 8) + 8) % 8;
            if (nd != dir) lastTurn = Time.time;
            dir = nd;
            // 正上 / 正下缺图时，朝哪边偏取决于向量的 x：正上（2）逆时针 +1 是左上；正下（6）逆时针 +1 是右下
            side_ = dir == 2 ? (v.x < 0 ? 1 : -1) : dir == 6 ? (v.x > 0 ? 1 : -1) : 1;
        }

        /// <summary>换动作。同一个动作重复调用不会从头播；restart 强制从头。</summary>
        public void Play(string an, float framesPerSecond, bool looping, bool restart = false)
        {
            if (!set.anims.ContainsKey(an)) an = "idle";
            if (an != anim || restart) t = 0f;
            anim = an; fps = framesPerSecond; loop = looping; hold = false;
        }

        // 指定非循环动作的入点，不改其他动作的起拍或取帧速度。
        internal void PlayFrom(string clip, int firstFrame, float rate)
        {
            Play(clip, rate, false, true);
            if (anim == clip && rate > 0f) t = Mathf.Clamp(firstFrame, 0, Count(clip) - 1) / rate;
        }

        // 由招式的物理计时驱动当前姿态，白闪和预警色仍由 LateUpdate 更新。
        internal void SamplePose(string clip, float elapsed, float rate)
        {
            Play(clip, rate, false);
            t = Mathf.Max(0f, elapsed);
            hold = true;
        }

        float flashAmt = 0.25f;
        /// <summary>闪一下：amount 是最亮那一刻混进去多少颜色（0.2 左右就是很淡的一层），然后在 dur 秒里淡掉。</summary>
        public void Flash(Color c, float dur, float amount = 0.2f) { flashCol = c; flashT = flashDur = dur; flashAmt = amount; }
        public void Warn(float amount) => warnAmt = amount;

        void LateUpdate()
        {
            if (set == null) return;
            if (!hold) t += Time.deltaTime;
            if (flashT > 0f) flashT -= Time.deltaTime;
            Apply();
        }

        void Apply()
        {
            var f = Frames(anim, dir);
            int i = Mathf.FloorToInt(t * fps);
            i = loop ? i % f.Length : Mathf.Min(i, f.Length - 1);
            sr.sprite = f[i];
            bool cue = warnAmt > 0f && set.anims.TryGetValue(anim, out var clip) && clip.gold;
            Color fc = new Color(1f, 0.82f, 0.25f, cue ? 0f : warnAmt);
            if (flashT > 0f) fc = new Color(flashCol.r, flashCol.g, flashCol.b, Mathf.Max(warnAmt, flashAmt * flashT / Mathf.Max(0.001f, flashDur)));
            sr.GetPropertyBlock(mpb);
            mpb.SetColor(FlashId, fc);
            sr.SetPropertyBlock(mpb);
        }

        /// <summary>死后留在地上的尸体：播完死亡动作，停在最后一帧，过一会儿淡出。</summary>
        public static void Corpse(Transform parent, Vector3 pos, string id, float scale, Vector2 facing, float stay = 8f)
        {
            var root = new GameObject("Corpse_" + id);
            root.transform.SetParent(parent, true);
            root.transform.position = pos;
            var es = Attach(root.transform, id, scale);
            if (es == null) { Destroy(root); return; }
            es.Face(facing);
            es.Play("death", 10f, false, true);
            var sg = root.AddComponent<UnityEngine.Rendering.SortingGroup>();
            sg.sortingOrder = 1000 - Mathf.RoundToInt(pos.y * 20f) - 40;     // 和活人一样按 y 排，但稍微靠后：走过去时人盖在尸体上
            root.AddComponent<Fade>().stay = stay;
        }

        class Fade : MonoBehaviour
        {
            public float stay;
            float t;
            SpriteRenderer sr;
            void Start() => sr = GetComponentInChildren<SpriteRenderer>();
            void Update()
            {
                t += Time.deltaTime;
                if (t < stay) return;
                float a = 1f - (t - stay) / 1.5f;
                if (sr != null) { var c = sr.color; c.a = a; sr.color = c; }
                if (a <= 0f) Destroy(gameObject);
            }
        }
    }

    // 后台只读 PNG 字节。DecodeFrame、LoadSet 和 Cancel 在主线程中创建、接管或释放纹理。
    internal sealed class BossPngBuffer
    {
        const int Capacity = 8 * 1024 * 1024;
        readonly string dir;
        readonly Dictionary<string, byte[]> ready = new Dictionary<string, byte[]>(128, System.StringComparer.Ordinal);
        readonly Queue<string> waiting = new Queue<string>(128);
        // 以下两个容器只归主线程使用，不在文件读取锁里调用 Unity。
        readonly Dictionary<string, Texture2D> decoded = new Dictionary<string, Texture2D>(128, System.StringComparer.Ordinal);
        readonly List<string> used = new List<string>(128);
        volatile bool cancelled;

        BossPngBuffer(string dir) { this.dir = dir; }

        internal static BossPngBuffer Begin(string dir)
        {
            try
            {
                var job = new BossPngBuffer(dir);
                var worker = new System.Threading.Thread(job.Fill)
                {
                    IsBackground = true,
                    Priority = System.Threading.ThreadPriority.Lowest
                };
                worker.Start();
                return job;
            }
            catch (System.Exception) { return null; } // 不支持线程或启动失败时沿用同步读取。
        }

        void Fill()
        {
            try
            {
                int remaining = Capacity, count = 0;
                foreach (string path in Directory.EnumerateFiles(dir, "*.png"))
                {
                    if (cancelled || remaining == 0 || count >= 128) return;
                    byte[] data;
                    try { data = ReadBounded(path, remaining); }
                    catch (IOException) { continue; }
                    catch (System.UnauthorizedAccessException) { continue; }
                    if (data == null) continue;
                    lock (ready)
                    {
                        if (cancelled) return;
                        ready[path] = data;
                        waiting.Enqueue(path);
                    }
                    remaining -= data.Length;
                    count++;
                }
            }
            catch (System.Exception) { } // 预读失败不影响主线程按原清单读取未命中的文件。
        }

        byte[] ReadBounded(string path, int remaining)
        {
            using (var file = File.OpenRead(path))
            {
                long n = file.Length;
                if (n <= 0 || n > remaining || cancelled) return null;
                var data = new byte[(int)n];
                int offset = 0;
                while (offset < data.Length)
                {
                    if (cancelled) return null;
                    int read = file.Read(data, offset, data.Length - offset);
                    if (read == 0) return null;
                    offset += read;
                }
                return data;
            }
        }

        // 锁只保护字典。未完成的文件直接回落，主线程不等磁盘或工作线程。
        internal byte[] Take(string path)
        {
            lock (ready)
            {
                if (!ready.TryGetValue(path, out var bytes)) return null;
                ready.Remove(path);
                return bytes;
            }
        }

        internal void DecodeFrame(int limit)
        {
            for (int i = 0; i < limit; i++)
            {
                string path;
                byte[] data;
                lock (ready)
                {
                    if (cancelled || waiting.Count == 0) return;
                    path = waiting.Dequeue();
                    if (!ready.TryGetValue(path, out data)) continue;
                    ready.Remove(path);
                }

                Texture2D tex = null;
                try
                {
                    tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(tex, data)) continue;
                    decoded.Add(path, tex);
                    tex = null;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[敌人美术] 预解码失败，进房重新读取 {path}：{ex.Message}");
                }
                finally { if (tex) Object.Destroy(tex); }
            }
        }

        internal Texture2D PeekTexture(string path) =>
            decoded.TryGetValue(path, out var tex) ? tex : null;

        internal void MarkUsed(string path) => used.Add(path);

        // 真正发布完整图集后才转移所有权。中断、缺 idle 或清单变化时未接管的纹理仍由 Cancel 释放。
        internal void Commit()
        {
            foreach (var path in used) decoded.Remove(path);
            used.Clear();
        }

        internal void Cancel()
        {
            cancelled = true;
            lock (ready)
            {
                ready.Clear();
                waiting.Clear();
            }
            foreach (var tex in decoded.Values) if (tex) Object.Destroy(tex);
            decoded.Clear();
            used.Clear();
        }
    }
}
