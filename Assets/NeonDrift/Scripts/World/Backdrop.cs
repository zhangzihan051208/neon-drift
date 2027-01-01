using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 平台外面的背景（替换掉原来的纯黑）。按 images/关卡01/概念图_积水区_基准.png 和 docs/关卡/01-积水区.md「场景基准」做。
    /// 图由 Tools/backdrop_gen.py 生成，放在 StreamingAssets/Backdrop/：
    ///   &lt;主题&gt;/far.png + meta.json   天空、雾带、三排楼群、远处巨塔、水上中景、带倒影的水面；会闪的灯、全息投影、蒸汽出口的位置
    ///   pillar_a/b.png + pillars.json   两种混凝土巨柱（所有主题共用）和柱子上警示灯的位置
    ///   puff.png                         蒸汽团
    ///   boat_*.png + boats.json          水上慢慢开过的船（带倒影）和船上灯的位置
    /// 主题跟着当前房间换：小怪房 combat、黑市 shop、随机事件 event、幽灵频道 signal、4 号泵站 boss。
    /// 这里负责：视差（以当前房间的镜头范围中心为锚点）、闪灯、全息投影闪烁、蒸汽、开过的船、飘过水平线的低雾、水面上的雨点涟漪。
    /// 远景图里本身就画了一排远处的巨柱；近处两根大巨柱贴着画面左右两边（像概念图那样把平台框在中间），只跟着镜头轻微错动。
    /// 全部排在平台（-30000 左右）后面。
    /// </summary>
    [DefaultExecutionOrder(100)]                                             // 在 CameraRig 的 LateUpdate 之后
    public class Backdrop : MonoBehaviour
    {
        const float HorizonUp = 1.5f;                                        // 镜头在房间中间时，水平线比画面中线高几格
        const float FarPX = 0.12f, FarPY = 0.12f, PillarPX = 0.3f;           // 视差：越小越远（0 = 贴在屏幕上不动）
        const int OrderFar = -32700, OrderRings = -32694, OrderFarFx = -32690, OrderMist = -32686, OrderPillar = -32680, OrderPillarFx = -32676;
        const float PillarInset = 1.2f;                                      // 近处两根巨柱的中心离画面左右边多少格（柱子一半多露在画面里）
        const float PillarDrift = 1.5f;                                      // 镜头左右走时巨柱最多错开多少格
        const float PillarBaseDown = 3.5f;                                   // 柱脚在水平线下面多少格（离镜头比水平线近）

        static Backdrop inst;
        public static void SetVisible(bool visible)
        {
            if (inst != null) inst.gameObject.SetActive(visible);
        }
        Transform far, farFx, pillars, pillarL, pillarR;
        SpriteRenderer farSr;
        string theme;
        Color fog = new Color(0.42f, 0.45f, 0.44f);
        readonly List<Lamp> lamps = new List<Lamp>();
        readonly List<SpriteRenderer> mist = new List<SpriteRenderer>();
        readonly List<Vector2> steamAt = new List<Vector2>();
        readonly List<Puff> puffs = new List<Puff>();
        SpriteRenderer holo; Vector2 holoPos; float holoGlitch;
        Ring[] rings;
        float ringT, mistX, steamT;

        public static void Setup()
        {
            if (inst != null) return;
            var go = new GameObject("[Backdrop]");
            inst = go.AddComponent<Backdrop>();
            inst.Build();
        }

        // ---------------------------------------------------------------- 读图
        [System.Serializable] class LightDef { public int x, y, size, w, h; public string color, mode; public float period, phase; }
        [System.Serializable] class HoloDef { public int x, y, w, h; }
        [System.Serializable] class FarMeta { public int horizon, width, height; public string fog; public LightDef[] lights; public HoloDef holo; }
        [System.Serializable] class PillarMeta { public int baseRow, width, height; public LightDef[] lights; }
        [System.Serializable] class PillarsMeta { public PillarMeta a, b; }

        static string Dir => Path.Combine(Application.streamingAssetsPath, "Backdrop");

        static Texture2D LoadTex(string path)
        {
            if (!File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            return t.LoadImage(File.ReadAllBytes(path)) ? t : null;
        }

        class Theme { public Sprite far; public FarMeta meta; public Sprite holo; }
        static readonly Dictionary<string, Theme> themes = new Dictionary<string, Theme>();
        static Theme LoadTheme(string name)
        {
            if (themes.TryGetValue(name, out var th)) return th;
            th = null;
            var tex = LoadTex(Path.Combine(Dir, name, "far.png"));
            string mp = Path.Combine(Dir, name, "meta.json");
            if (tex != null && File.Exists(mp))
            {
                var meta = JsonUtility.FromJson<FarMeta>(File.ReadAllText(mp));
                th = new Theme { meta = meta };
                th.far = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, (tex.height - meta.horizon) / (float)tex.height), Sprites.PPU, 0, SpriteMeshType.FullRect);
                var ht = LoadTex(Path.Combine(Dir, name, "holo.png"));
                if (ht != null) th.holo = Sprite.Create(ht, new Rect(0, 0, ht.width, ht.height), new Vector2(0.5f, 0.5f), Sprites.PPU, 0, SpriteMeshType.FullRect);
            }
            themes[name] = th;
            return th;
        }

        // ---------------------------------------------------------------- 搭场景
        void Build()
        {
            far = new GameObject("Far").transform; far.SetParent(transform, false);
            farSr = new GameObject("Sky·City·Water").AddComponent<SpriteRenderer>();
            farSr.transform.SetParent(far, false);
            farSr.sharedMaterial = Sprites.Unlit;
            farSr.sortingOrder = OrderFar;
            farFx = new GameObject("FarFx").transform; farFx.SetParent(far, false);

            // 低雾：三段一样的雾带首尾相接，慢慢往右飘
            var mistTex = MistTexture();
            var mistSprite = Sprite.Create(mistTex, new Rect(0, 0, mistTex.width, mistTex.height), new Vector2(0f, 0.25f), Sprites.PPU, 0, SpriteMeshType.FullRect);
            for (int i = 0; i < 3; i++)
            {
                var m = new GameObject("Mist").AddComponent<SpriteRenderer>();
                m.transform.SetParent(far, false);
                m.sprite = mistSprite; m.sharedMaterial = Sprites.Unlit; m.sortingOrder = OrderMist;
                mist.Add(m);
            }

            // 雨点涟漪（水面上，跟远景一起动）
            rings = new Ring[64];
            for (int i = 0; i < rings.Length; i++)
            {
                var r = new GameObject("Ripple").AddComponent<SpriteRenderer>();
                r.transform.SetParent(far, false);
                r.sharedMaterial = Sprites.Unlit; r.sortingOrder = OrderRings; r.enabled = false;
                rings[i] = new Ring { sr = r, t = -1f };
            }

            // 近处两根巨柱（所有主题共用），左右各一
            pillars = new GameObject("Pillars").transform; pillars.SetParent(transform, false);
            string pj = Path.Combine(Dir, "pillars.json");
            var pm = File.Exists(pj) ? JsonUtility.FromJson<PillarsMeta>(File.ReadAllText(pj)) : null;
            var texA = LoadTex(Path.Combine(Dir, "pillar_a.png")); var texB = LoadTex(Path.Combine(Dir, "pillar_b.png"));
            if (pm != null && texA != null && texB != null)
            {
                pillarL = MakePillar(texA, pm.a);
                pillarR = MakePillar(texB, pm.b);
            }

            // 水上开过的船
            string bj = Path.Combine(Dir, "boats.json");
            if (File.Exists(bj))
            {
                var bm = JsonUtility.FromJson<BoatList>(File.ReadAllText(bj));
                if (bm.items != null)
                    foreach (var it in bm.items)
                    {
                        var t = LoadTex(Path.Combine(Dir, it.file));
                        if (t == null) continue;
                        boatKinds.Add(new BoatKind { def = it, sprite = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, (it.height - it.keel) / (float)it.height), Sprites.PPU, 0, SpriteMeshType.FullRect) });
                    }
                for (int i = 0; i < 3 && boatKinds.Count > 0; i++) boats.Add(MakeBoat(boatKinds[(i * 2) % boatKinds.Count], i));
            }
            var pt = LoadTex(Path.Combine(Dir, "puff.png")) ?? Texture2D.whiteTexture;
            puffSprite = Sprite.Create(pt, new Rect(0, 0, pt.width, pt.height), new Vector2(0.5f, 0.5f), Sprites.PPU);
            SetTheme("combat");
        }

        Transform MakePillar(Texture2D t, PillarMeta meta)
        {
            var sr = new GameObject("Pillar").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(pillars, false);
            sr.sprite = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, (meta.height - meta.baseRow) / (float)meta.height), Sprites.PPU, 0, SpriteMeshType.FullRect);
            sr.sharedMaterial = Sprites.Unlit;
            sr.sortingOrder = OrderPillar;
            if (meta.lights != null)
                foreach (var l in meta.lights)
                    AddLamp(sr.transform, l, new Vector2((l.x - meta.width / 2f) / Sprites.PPU, (meta.baseRow - l.y) / (float)Sprites.PPU), OrderPillarFx, true);
            return sr.transform;
        }

        // ---------------------------------------------------------------- 船
        [System.Serializable] class BoatLight { public int x, y; public string color; }
        [System.Serializable] class BoatDef { public string file, kind; public int keel, width, height; public BoatLight[] lights; }
        [System.Serializable] class BoatList { public BoatDef[] items; }
        class BoatKind { public BoatDef def; public Sprite sprite; }
        class Boat { public Transform tr; public SpriteRenderer sr; public float speed, wakeT, wait; public int size; }
        readonly List<BoatKind> boatKinds = new List<BoatKind>();
        readonly List<Boat> boats = new List<Boat>();

        Boat MakeBoat(BoatKind k, int i)
        {
            var sr = new GameObject("Boat·" + k.def.kind).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(far, false);
            sr.sprite = k.sprite; sr.sharedMaterial = Sprites.Unlit; sr.sortingOrder = OrderFarFx - 2;
            if (k.def.lights != null)
                foreach (var l in k.def.lights)
                {
                    bool red = l.color == "#ff3b2a";
                    var ld = new LightDef { x = l.x, y = l.y, color = l.color, size = 0, mode = red ? "blink" : "steady", period = 1.3f, phase = i * 0.4f };
                    AddLamp(sr.transform, ld, new Vector2((l.x - k.def.width / 2f) / Sprites.PPU, (k.def.keel - l.y) / (float)Sprites.PPU), OrderFarFx - 1, true);
                }
            var b = new Boat { tr = sr.transform, sr = sr, wait = i * 9f };
            sr.enabled = false;
            return b;
        }

        /// <summary>一条船从画面一边开到另一边：走哪条水道（越近越大越快）、往哪边开，都是随机的。</summary>
        void LaunchBoat(Boat b)
        {
            float depth = Random.value;                                       // 0 远（靠水平线），1 近
            b.size = depth > 0.55f ? 2 : 1;
            bool right = Random.value < 0.5f;
            b.speed = (right ? 1f : -1f) * Mathf.Lerp(0.25f, 0.7f, depth);
            b.tr.localScale = new Vector3(right ? b.size : -b.size, b.size, 1f);
            b.tr.localPosition = new Vector3(right ? -24f : 24f, -Mathf.Lerp(0.6f, 8f, depth), 0f);
            b.sr.enabled = true;
            foreach (Transform ch in b.tr) ch.gameObject.SetActive(true);
        }

        /// <summary>换主题：换远景图，重新摆这一张图上的灯、全息投影、蒸汽出口。</summary>
        void SetTheme(string name)
        {
            var th = LoadTheme(name) ?? LoadTheme("combat");
            theme = name;
            if (th == null) { farSr.sprite = null; return; }
            farSr.sprite = th.far;
            fog = Sprites.Hex((th.meta.fog ?? "#6b7470").TrimStart('#'));
            foreach (var m in mist) m.color = new Color(fog.r, fog.g, fog.b, 1f);
            var cam = Camera.main;
            if (cam != null) cam.backgroundColor = fog * 0.06f;                 // 万一露出空隙，也是夜里的暗色

            // 清掉上一张图的灯
            for (int i = lamps.Count - 1; i >= 0; i--)
                if (lamps[i].farLayer) { if (lamps[i].dot != null) Destroy(lamps[i].dot.gameObject); if (lamps[i].halo != null) Destroy(lamps[i].halo.gameObject); lamps.RemoveAt(i); }
            steamAt.Clear();
            if (holo != null) { Destroy(holo.gameObject); holo = null; }

            var meta = th.meta;
            Vector2 Local(int x, int y) => new Vector2((x - meta.width / 2f) / Sprites.PPU, (meta.horizon - y) / (float)Sprites.PPU);
            if (meta.lights != null)
                foreach (var l in meta.lights)
                {
                    if (l.mode == "steam") { steamAt.Add(Local(l.x, l.y)); continue; }
                    AddLamp(farFx, l, Local(l.x, l.y), OrderFarFx, false);
                }
            if (th.holo != null && meta.holo != null && meta.holo.w > 0)
            {
                holoPos = Local(meta.holo.x, meta.holo.y);
                holo = Sprites.Make(farFx, "Hologram", th.holo, new Color(1.6f, 1.6f, 1.6f, 0.9f), OrderFarFx + 1, holoPos);
                holo.sharedMaterial = Glow.Mat();
            }
        }

        // ---------------------------------------------------------------- 灯
        class Lamp { public SpriteRenderer dot, halo; public string mode; public float period, phase; public Color c; public bool farLayer; public float k = 1f; }

        /// <summary>
        /// 一盏会动的灯。mode：blink 一亮一灭（航标灯、警示灯）、flicker 轻微闪（串灯、灯笼）、rotate 旋转警示灯（一扫一扫地亮）、
        /// neon 霓虹招牌（大多亮着，偶尔灭一下）。size 0 只有光晕、1 一个 2×2 的灯头、2 是 3×3。
        /// </summary>
        void AddLamp(Transform parent, LightDef l, Vector2 pos, int order, bool pillar)
        {
            Color c = Sprites.Hex((l.color ?? "#ff3b2a").TrimStart('#'));
            var lp = new Lamp { mode = l.mode ?? "blink", period = Mathf.Max(0.1f, l.period), phase = l.phase, c = c, farLayer = !pillar };
            if (l.mode == "neon" && l.w > 0)
            {
                // 霓虹招牌：图上已经画了字，这里只盖一层淡淡的同色光，灭的时候整块暗下去
                lp.halo = Sprites.Make(parent, "NeonGlow", Sprites.Box(l.w + 4, l.h + 4), new Color(c.r, c.g, c.b, 0.25f), order, pos);
            }
            else
            {
                if (l.size > 0) lp.dot = Sprites.Make(parent, "Lamp", Sprites.Box(l.size >= 2 ? 2 : 1, l.size >= 2 ? 2 : 1), c, order + 1, pos);
                lp.halo = Sprites.Make(parent, "LampGlint", Glint(l.size >= 2 ? 3 : l.size == 1 ? 2 : 1), new Color(c.r, c.g, c.b, 0.55f), order, pos);
            }
            if (lp.dot != null) lp.dot.sharedMaterial = Glow.Mat();
            lp.halo.sharedMaterial = Glow.Mat();
            lamps.Add(lp);
        }

        static readonly Dictionary<int, Sprite> glintCache = new Dictionary<int, Sprite>();
        /// <summary>
        /// 像素风的灯光：中心一个亮点，上下左右伸出几格逐渐变淡的光芒，四个斜角上零星几个抖动的暗点。
        /// 不用圆盘，远看是一颗小小的十字星，和像素图一个味道。arm：光芒长几格。
        /// </summary>
        static Sprite Glint(int arm)
        {
            if (glintCache.TryGetValue(arm, out var s)) return s;
            int r = arm + 2, d = r * 2 + 1;
            var px = new Color[d * d];
            for (int y = 0; y < d; y++)
                for (int x = 0; x < d; x++)
                {
                    int dx = Mathf.Abs(x - r), dy = Mathf.Abs(y - r);
                    float a = 0f;
                    if (dx == 0 && dy == 0) a = 1f;
                    else if (dx == 0 || dy == 0) { int k = dx + dy; a = k <= arm ? 0.75f - 0.55f * (k - 1) / Mathf.Max(1, arm) : 0.12f; }
                    else if (dx == 1 && dy == 1) a = 0.3f;
                    else if (dx + dy <= arm + 1 && ((x + y) & 1) == 0) a = 0.1f;   // 一圈抖动的暗点
                    px[y * d + x] = new Color(1f, 1f, 1f, a);
                }
            var t = NewTex(d, d, px, "Glint" + arm);
            s = Sprite.Create(t, new Rect(0, 0, d, d), new Vector2(0.5f, 0.5f), Sprites.PPU, 0, SpriteMeshType.FullRect);
            glintCache[arm] = s;
            return s;
        }

        void TickLamps(float t)
        {
            foreach (var l in lamps)
            {
                float u = Mathf.Repeat(t + l.phase, l.period) / l.period, k;
                switch (l.mode)
                {
                    case "flicker": k = 0.75f + 0.25f * Mathf.PerlinNoise(t * 6f, l.phase * 13f); break;
                    case "rotate": k = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(u * Mathf.PI * 2f)), 6f); break;   // 一扫过来最亮
                    case "neon": k = Mathf.PerlinNoise(t * 3f, l.phase) < 0.18f ? 0.15f : 1f; break;
                    case "steady": k = 0.9f + 0.1f * Mathf.PerlinNoise(t * 2f, l.phase * 7f); break;
                    default: k = u < 0.5f ? 1f : 0f; break;                                                     // blink
                }
                if (l.dot != null) { l.dot.enabled = k > 0.05f; l.dot.color = new Color(l.c.r * 1.3f * k, l.c.g * 1.3f * k, l.c.b * 1.3f * k, 1f); }   // 只亮一点点：保持灯本来的颜色，不被泛光冲成白的
                if (l.halo != null) { l.halo.enabled = k > 0.05f; l.halo.color = new Color(l.c.r, l.c.g, l.c.b, (l.mode == "neon" ? 0.25f : 0.55f) * k); }
            }
        }

        class Ring { public SpriteRenderer sr; public float t; public int size; }
        class Puff { public SpriteRenderer sr; public float t, life; public Vector2 v; }
        Sprite puffSprite;

        // ---------------------------------------------------------------- 每帧
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;

            // 主题跟着当前房间
            var room = GameRoot.I != null && GameRoot.I.World != null ? GameRoot.I.World.Current : null;
            string want = room == null ? "combat" : room.Kind switch
            {
                RoomKind.Shop => "shop", RoomKind.Event => "event", RoomKind.Signal => "signal", RoomKind.Boss => "boss", _ => "combat",
            };
            if (want != theme) SetTheme(want);

            // 视差
            Vector2 c = cam.transform.position;
            var rig = CameraRig.I;
            Vector2 anchor = rig != null && rig.Bounds.width > 0f ? rig.Bounds.center : c;
            Vector2 off = c - anchor, basePos = anchor + Vector2.up * HorizonUp;
            far.position = Snap(basePos + new Vector2(off.x * (1f - FarPX), off.y * (1f - FarPY)));
            // 近处两根巨柱：贴着画面左右两边，镜头左右走时只轻微错开；竖直方向和远景一样，柱脚始终在水里
            float half = cam.orthographicSize * cam.aspect, drift = Mathf.Clamp(-off.x * PillarPX, -PillarDrift, PillarDrift);
            pillars.position = Snap(new Vector2(c.x, basePos.y + off.y * (1f - FarPY) - PillarBaseDown));
            if (pillarL != null) pillarL.localPosition = Snap(new Vector2(-half + PillarInset + drift, 0f));
            if (pillarR != null) pillarR.localPosition = Snap(new Vector2(half - PillarInset + drift, 0f));

            float t = Time.time, dt = Time.deltaTime;
            TickLamps(t);

            // 全息投影：大多时候淡淡地亮着，偶尔整块错位、闪一下
            if (holo != null)
            {
                holoGlitch -= dt;
                if (holoGlitch <= 0f && Random.value < dt * 0.6f) holoGlitch = Random.Range(0.08f, 0.22f);
                bool g = holoGlitch > 0f;
                float a = (g ? 0.5f : 0.75f + 0.15f * Mathf.Sin(t * 2.3f)) * (Mathf.PerlinNoise(t * 9f, 3f) < 0.12f ? 0.2f : 1f);
                holo.color = new Color(1.6f, 1.6f, 1.6f, a);
                holo.transform.localPosition = Snap(holoPos + (g ? new Vector2(Random.Range(-3, 4), 0f) / Sprites.PPU : Vector2.zero));
            }

            // 船：慢慢开过去，船尾拖出一串涟漪；开出画面后过一阵再从另一条水道开过来
            foreach (var b in boats)
            {
                if (!b.sr.enabled)
                {
                    b.wait -= dt;
                    if (b.wait <= 0f) LaunchBoat(b);
                    continue;
                }
                var lp = b.tr.localPosition + new Vector3(b.speed * dt, 0f, 0f);
                b.tr.localPosition = lp;
                b.wakeT -= dt;
                if (b.wakeT <= 0f)
                {
                    b.wakeT = 0.22f;
                    float w = b.sr.sprite.bounds.size.x * b.size;
                    SpawnRing(new Vector2(lp.x - Mathf.Sign(b.speed) * w * 0.45f, lp.y - 0.03f), b.size);
                }
                if (Mathf.Abs(lp.x) > 25f)
                {
                    b.sr.enabled = false; b.wait = Random.Range(6f, 16f);
                    foreach (Transform ch in b.tr) ch.gameObject.SetActive(false);
                }
            }

            // 低雾往右飘，三段首尾相接循环
            float mw = MistW / (float)Sprites.PPU;
            mistX = Mathf.Repeat(mistX + dt * 0.18f, mw);
            for (int i = 0; i < mist.Count; i++) mist[i].transform.localPosition = Snap(new Vector2(-mw * 1.5f + mistX + i * mw, 0.05f));

            // 泵站烟囱的蒸汽：一团团往上飘、变大、淡掉
            if (steamAt.Count > 0)
            {
                steamT += dt * 5f * steamAt.Count;
                while (steamT >= 1f)
                {
                    steamT -= 1f;
                    var at = steamAt[Random.Range(0, steamAt.Count)];
                    Puff p = puffs.Find(q => q.t < 0f);
                    if (p == null)
                    {
                        if (puffs.Count > 60) break;
                        var sr = Sprites.Make(farFx, "Steam", puffSprite, Color.white, OrderFarFx - 1, at);
                        p = new Puff { sr = sr }; puffs.Add(p);
                    }
                    p.t = 0f; p.life = Random.Range(1.8f, 3f);
                    p.v = new Vector2(Random.Range(0.05f, 0.25f), Random.Range(0.35f, 0.6f));
                    p.sr.transform.localPosition = at; p.sr.enabled = true;
                }
            }
            foreach (var p in puffs)
            {
                if (p.t < 0f) continue;
                p.t += dt;
                if (p.t >= p.life || steamAt.Count == 0) { p.t = -1f; p.sr.enabled = false; continue; }
                float u = p.t / p.life;
                p.sr.transform.localPosition += (Vector3)(p.v * dt);
                p.sr.transform.localScale = Vector3.one * Mathf.Round((0.35f + u * 1.1f) * 8f) / 8f;
                p.sr.color = new Color(fog.r * 1.1f, fog.g * 1.1f, fog.b * 1.1f, 0.35f * (1f - u) * Mathf.Min(1f, u * 6f));
            }

            // 雨点涟漪：水面上随机冒出来，4 帧扩开淡掉；越靠近水平线越小
            ringT += dt * 30f;
            while (ringT >= 1f)
            {
                ringT -= 1f;
                float depth = Mathf.Pow(Random.value, 1.6f);                                        // 0 水平线，1 最近
                SpawnRing(new Vector2(Random.Range(-20f, 20f), -0.15f - depth * 10f), depth < 0.25f ? 0 : depth < 0.6f ? 1 : 2);
            }
            foreach (var r in rings)
            {
                if (r.t < 0f) continue;
                r.t += dt;
                int f = Mathf.FloorToInt(r.t / 0.08f);
                if (f >= 4) { r.t = -1f; r.sr.enabled = false; continue; }
                r.sr.sprite = RingSprites(r.size)[f];
            }
        }

        void SpawnRing(Vector2 at, int size)
        {
            foreach (var r in rings)
            {
                if (r.t >= 0f) continue;
                r.size = Mathf.Clamp(size, 0, 2); r.t = 0f;
                r.sr.transform.localPosition = Snap(at);
                r.sr.color = new Color(fog.r, fog.g, fog.b, 1f);
                r.sr.enabled = true;
                return;
            }
        }

        static Vector2 Snap(Vector2 v) => new Vector2(Mathf.Round(v.x * Sprites.PPU) / Sprites.PPU, Mathf.Round(v.y * Sprites.PPU) / Sprites.PPU);

        // ================================================================ 小贴图（代码画）：低雾、涟漪
        static float H(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)s * 1442695041u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return h / 4294967296f;
            }
        }
        static float VN(float x, int s)
        {
            int i = Mathf.FloorToInt(x); float f = x - i; f = f * f * (3f - 2f * f);
            return H(i, 0, s) * (1f - f) + H(i + 1, 0, s) * f;
        }
        static readonly int[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
        static float Dith(int x, int y) => (Bayer[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f;
        static float Quant(float v, int steps, int x, int y)
        {
            float q = v * steps; int i = Mathf.FloorToInt(q);
            return (i + (q - i > Dith(x, y) ? 1 : 0)) / (float)steps;
        }

        static Texture2D NewTex(int w, int h, Color[] px, string name)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name };
            t.SetPixels(px); t.Apply(false, true);
            return t;
        }

        const int MistW = 700, MistH = 48;
        /// <summary>白色的低雾带（游戏里按主题的雾色染色）：中间浓、上下淡，一团一团的，左右首尾接得上。</summary>
        static Texture2D MistTexture()
        {
            var px = new Color[MistW * MistH];
            for (int y = 0; y < MistH; y++)
                for (int x = 0; x < MistW; x++)
                {
                    float v = Mathf.Exp(-Mathf.Pow((y - MistH * 0.62f) / (MistH * 0.28f), 2f));
                    float n0 = 0.5f * VN(x / 60f, 41) + 0.5f * VN(x / 23f + y * 0.05f, 42);
                    float n1 = 0.5f * VN((x - MistW) / 60f, 41) + 0.5f * VN((x - MistW) / 23f + y * 0.05f, 42);
                    float n = Mathf.Lerp(n0, n1, x / (float)MistW);
                    float a = Quant(Mathf.Clamp01(v * (n - 0.25f) * 1.1f), 5, x, y) * 0.35f;
                    px[y * MistW + x] = new Color(1f, 1f, 1f, a);
                }
            return NewTex(MistW, MistH, px, "Backdrop_Mist");
        }

        static readonly Dictionary<int, Sprite[]> ringCache = new Dictionary<int, Sprite[]>();
        /// <summary>雨点涟漪（白色，游戏里按雾色染色）：一个扁椭圆圈，4 帧扩开淡掉。size 0 小（远）、1 中、2 大（近）。</summary>
        static Sprite[] RingSprites(int size)
        {
            if (ringCache.TryGetValue(size, out var s)) return s;
            float rx = size == 0 ? 3f : size == 1 ? 5f : 7f, ry = rx * 0.32f;
            int w = Mathf.CeilToInt(rx * 2) + 3, h = Mathf.CeilToInt(ry * 2) + 3;
            s = new Sprite[4];
            for (int f = 0; f < 4; f++)
            {
                var px = new Color[w * h];
                float k = 0.35f + 0.22f * f, a = 0.55f - 0.12f * f;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float ex = (x + 0.5f - w / 2f) / (rx * k), ey = (y + 0.5f - h / 2f) / Mathf.Max(0.6f, ry * k);
                        float d = Mathf.Sqrt(ex * ex + ey * ey);
                        if (Mathf.Abs(d - 1f) < 0.32f / k * 0.6f) px[y * w + x] = new Color(1f, 1f, 1f, a);
                    }
                s[f] = Sprite.Create(NewTex(w, h, px, "Ripple" + size + "_" + f), new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), Sprites.PPU, 0, SpriteMeshType.FullRect);
            }
            ringCache[size] = s;
            return s;
        }
    }
}
