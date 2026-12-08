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

        class Anim { public Sprite[][] frames = new Sprite[8][]; }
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

        static Set Load(string id, float scale)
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
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(png))) continue;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                float px = PivotX(meta, an, d);
                var pivot = new Vector2(px, (cell - 1 - feet) / (float)cell);
                int n = tex.width / cell;
                var frames = new Sprite[n];
                for (int i = 0; i < n; i++) frames[i] = Sprite.Create(tex, new Rect(i * cell, 0, cell, cell), pivot, ppu, 0, SpriteMeshType.FullRect);
                if (!s.anims.TryGetValue(an, out var a)) s.anims[an] = a = new Anim();
                a.frames[di] = frames;
            }
            if (!s.anims.ContainsKey("idle")) { Debug.LogWarning($"[敌人美术] {id} 缺少 idle"); return null; }
            cache[key] = s;
            return s;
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
            anim = an; fps = framesPerSecond; loop = looping;
        }

        float flashAmt = 0.25f;
        /// <summary>闪一下：amount 是最亮那一刻混进去多少颜色（0.2 左右就是很淡的一层），然后在 dur 秒里淡掉。</summary>
        public void Flash(Color c, float dur, float amount = 0.2f) { flashCol = c; flashT = flashDur = dur; flashAmt = amount; }
        public void Warn(float amount) => warnAmt = amount;

        void LateUpdate()
        {
            if (set == null) return;
            t += Time.deltaTime;
            if (flashT > 0f) flashT -= Time.deltaTime;
            Apply();
        }

        void Apply()
        {
            var f = Frames(anim, dir);
            int i = Mathf.FloorToInt(t * fps);
            i = loop ? i % f.Length : Mathf.Min(i, f.Length - 1);
            sr.sprite = f[i];
            Color fc = new Color(1f, 0.82f, 0.25f, warnAmt);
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
}
