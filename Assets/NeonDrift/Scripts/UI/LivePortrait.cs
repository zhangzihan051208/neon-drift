using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// Live2D 式的分层立绘（不是 Cubism 模型，是把海报拆成几层、按层动起来）：
    /// 图在 StreamingAssets/Channel/live/&lt;id&gt;/（Tools/poster_gen.py 生成）：每层一张 png + live.json（位置、动法、脖子和头心的转轴）。
    /// 动法：bg 背景（反向视差）、back 头后面的头发/火焰（跟着头、自己再飘）、body 身体（呼吸）、head 头（歪头、上下浮）、
    /// eyes 眼睛（跟着头 + 隔几秒眨一下）、mouth 嘴（只跟着头，不单独动）、front 刘海/帽子（跟着头、再多飘一点）、
    /// arm 手臂/蛇/怀表（绕底部轻摆）、fx 漂浮物（上下浮）、static 不动（噪点、海报外框和名字）。
    /// 每帧把各层画进一张 540×800 的 RenderTexture，界面再把这张图画出来（可以整体旋转，也不会有层露出画框）。
    /// 动法的公式和 Tools/live_preview.py 一致，改一边要同步改另一边。
    /// </summary>
    public class LivePortrait
    {
        [Serializable] class LJ
        {
            public string name, kind; public float x, y, w, h;
            // kind = "anim"：逐帧小动画，frames 帧横排在一张图里；period > 0 时每 period 秒播一遍（其余时间不画），否则循环播。
            // follow：head 跟头动，body 跟身体呼吸，空 = 浮在最前面只做视差
            public int frames = 1; public float fps = 12f, period, delay; public string follow = "";
        }
        [Serializable] class MJ { public int w, h; public float[] neck, headc, headr; public float amp = 1f; public LJ[] layers; }   // amp：摆动幅度倍数（整张图切出来的层用 0.6，摆太大边缘会错位）
        class Layer { public LJ j; public Texture2D tex; public int index; }

        static Material layerMat;
        /// <summary>叠层用的材质：alpha 通道按覆盖累积（Resources/LiveLayer.shader），立绘才能透明底叠在界面上。</summary>
        static Material LayerMat
        {
            get
            {
                if (layerMat == null) { var sh = Shader.Find("Hidden/NeonDrift/LiveLayer"); if (sh != null) layerMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave }; }
                return layerMat;
            }
        }

        /// <summary>如果在某些平台上画出来是上下颠倒的，把这个改成 true。</summary>
        public static bool FlipY = false;

        static readonly Dictionary<string, LivePortrait> cache = new Dictionary<string, LivePortrait>();
        // 项目关了「进 Play 时重载脚本域」：静态缓存会跨 Play 留下，但上一局读进来的贴图退出时已销毁，每次进 Play 先清空
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cache.Clear(); layerMat = null; }
        static string Dir(string id) => Path.Combine(Application.streamingAssetsPath, "Channel", "live", id);

        /// <summary>读一个 AI 的分层立绘；没有就返回 null（界面退回静态海报）。</summary>
        public static LivePortrait Get(string id)
        {
            if (cache.TryGetValue(id, out var lp)) return lp;
            lp = null;
            string mp = Path.Combine(Dir(id), "live.json");
            if (File.Exists(mp))
            {
                var m = JsonUtility.FromJson<MJ>(File.ReadAllText(mp));
                lp = new LivePortrait { meta = m };
                for (int i = 0; i < m.layers.Length; i++)
                {
                    string p = Path.Combine(Dir(id), m.layers[i].name + ".png");
                    if (!File.Exists(p)) continue;
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                    if (t.LoadImage(File.ReadAllBytes(p))) lp.layers.Add(new Layer { j = m.layers[i], tex = t, index = i });
                }
            }
            cache[id] = lp;
            return lp;
        }

        MJ meta;
        readonly List<Layer> layers = new List<Layer>();
        RenderTexture rt;
        float t, lastFrame = -1f, blink = 1f, blinkAt = 2f;
        Vector2 par;

        public int Width => meta.w;
        /// <summary>人物在画布上占的范围（背景层的范围，背景层已经按剪影抠过）。</summary>
        public Rect FigureRect
        {
            get { foreach (var l in meta.layers) if (l.kind == "bg") return new Rect(l.x, l.y, l.w, l.h); return new Rect(0, 0, meta.w, meta.h); }
        }
        /// <summary>头心（画布像素，y 朝下）。</summary>
        public Vector2 HeadCenter => new Vector2(meta.headc[0], meta.headc[1]);
        /// <summary>头部椭圆半径（画布像素；连头发 / 帽子）。没有就按画布估一个。</summary>
        public Vector2 HeadRadius => meta.headr != null && meta.headr.Length == 2 ? new Vector2(meta.headr[0], meta.headr[1]) : new Vector2(meta.w * 0.2f, meta.h * 0.15f);
        public int Height => meta.h;
        /// <summary>从头开始（打开页面时调用）。</summary>
        public void Restart() { t = 0f; blinkAt = UnityEngine.Random.Range(1.2f, 2.5f); }

        /// <summary>推进动画并把这一帧画进贴图。parallax：-1..1（鼠标在屏幕上的位置），层按远近错开。只在 Repaint 时真正画。</summary>
        public Texture Render(Vector2 parallax, bool frame = true)
        {
            if (rt == null)
            {
                rt = new RenderTexture(meta.w, meta.h, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                rt.Create();
            }
            if (Event.current == null || Event.current.type != EventType.Repaint) return rt;
            float now = Time.unscaledTime;
            float dt = lastFrame < 0f ? 0f : Mathf.Min(0.1f, now - lastFrame); lastFrame = now;
            t += dt;
            par = Vector2.Lerp(par, parallax, 1f - Mathf.Exp(-dt * 4f));
            // 眨眼：每 2.5–5 秒一次，0.14 秒，偶尔连眨两下
            if (t >= blinkAt)
            {
                float u = (t - blinkAt) / 0.14f;
                blink = u < 1f ? Mathf.Lerp(1f, 0.1f, 1f - Mathf.Abs(u * 2f - 1f)) : 1f;
                if (u >= 1f) blinkAt = t + (UnityEngine.Random.value < 0.2f ? 0.18f : UnityEngine.Random.Range(2.5f, 5f));
            }
            Draw(frame);
            return rt;
        }

        static Matrix4x4 T(float x, float y) => Matrix4x4.Translate(new Vector3(x, y, 0f));
        static Matrix4x4 R(float deg, float px, float py) => T(px, py) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, deg)) * T(-px, -py);
        static Matrix4x4 S(float sx, float sy, float px, float py) => T(px, py) * Matrix4x4.Scale(new Vector3(sx, sy, 1f)) * T(-px, -py);

        /// <param name="frame">false：不画海报的标签和名字（static 层），对话页面用。</param>
        void Draw(bool frame = true)
        {
            float W = meta.w, H = meta.h, nx = meta.neck[0], ny = meta.neck[1], hx = meta.headc[0], hy = meta.headc[1];
            float b = Mathf.Sin(2f * Mathf.PI * t / 3.6f), a = meta.amp, th = 1.8f * a * Mathf.Sin(0.9f * t), px = par.x, py = par.y;
            var head = T(px * 6f, py * 4f - 1.5f * b) * R(th, nx, ny);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.PushMatrix();
            if (FlipY) GL.LoadPixelMatrix(0, W, 0, H); else GL.LoadPixelMatrix(0, W, H, 0);
            GL.Clear(true, true, new Color(0, 0, 0, 0));
            foreach (var L in layers)
            {
                var j = L.j; int i = L.index;
                if (!frame && j.kind == "static") continue;
                Matrix4x4 M;
                var src = new Rect(0f, 0f, 1f, 1f);
                if (j.kind == "anim")
                {
                    int n = Mathf.Max(1, j.frames); float tt = t + j.delay;
                    int f = j.period > 0f ? Mathf.FloorToInt((tt % j.period) * j.fps) : Mathf.FloorToInt(tt * j.fps) % n;
                    if (f >= n) continue;
                    src = new Rect(f / (float)n, 0f, 1f / n, 1f);
                }
                switch (j.kind)
                {
                    case "bg": M = T(-px * 4f, -py * 3f) * S(1.03f, 1.03f, W / 2f, H / 2f); break;
                    case "back": M = T(px * 3f, py * 2f - b) * R(th * 0.7f + 2.2f * a * Mathf.Sin(1.3f * t + 0.5f), hx, hy); break;
                    case "body": M = T(px * 4f, py * 3f) * S(1.02f, 1.02f + 0.012f * b, j.x + j.w / 2f, j.y + j.h); break;
                    case "head": M = head; break;
                    case "eyes": M = head * S(1f, blink, j.x + j.w / 2f, j.y + j.h / 2f); break;
                    case "mouth": M = head; break;
                    case "front": M = head * R(1.6f * a * Mathf.Sin(1.7f * t + 1f), hx, hy); break;
                    case "arm": M = T(px * 5f, py * 4f) * R(2.2f * a * Mathf.Sin(1.1f * t + i), j.x + j.w / 2f, j.y + j.h); break;
                    case "fx": M = T(px * 8f, py * 6f + 7f * Mathf.Sin(1.4f * t + i * 1.7f)); break;
                    case "anim": M = j.follow == "head" ? head : j.follow == "body" ? T(px * 4f, py * 3f) * S(1.02f, 1.02f + 0.012f * b, W / 2f, H) : T(px * 8f, py * 6f); break;
                    default: M = Matrix4x4.identity; break;
                }
                GL.PushMatrix();
                GL.MultMatrix(M * T(j.x, j.y));
                Graphics.DrawTexture(new Rect(0f, 0f, j.w, j.h), L.tex, src, 0, 0, 0, 0, LayerMat);
                GL.PopMatrix();
            }
            GL.PopMatrix();
            RenderTexture.active = prev;
        }
    }
}
