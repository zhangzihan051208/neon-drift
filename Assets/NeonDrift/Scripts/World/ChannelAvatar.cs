using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace NeonDrift
{
    /// <summary>
    /// 幽灵频道 AI 的全息像（图由 Tools/ai_gen.py 生成，放在 StreamingAssets/Channel：本体、发光层、半身像）。
    /// 入侵时浮在三个协议后面：像老显像管开机一样竖着拉开，悬浮、偶尔闪断；这组协议被拿走后收成一条线消失。
    /// 对话框里的半身像也从这里取（Face）。
    /// </summary>
    public class ChannelAvatar : MonoBehaviour
    {
        [System.Serializable] class Item { public string id, zh, en, color; public int frames, w, h; public float pivotX; }
        [System.Serializable] class Meta { public Item[] items; }
        class Art { public Item item; public Sprite[] frames, glow; public Texture2D face; }

        static Dictionary<string, Art> arts;
        static string Dir => Path.Combine(Application.streamingAssetsPath, "Channel");

        const float Fps = 8f, Hover = 0.45f, Alpha = 0.9f;

        static Texture2D LoadTex(string path, bool smooth = false)
        {
            if (!File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = smooth ? FilterMode.Bilinear : FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            return t.LoadImage(File.ReadAllBytes(path)) ? t : null;
        }

        static void Load()
        {
            if (arts != null) return;
            arts = new Dictionary<string, Art>();
            string mp = Path.Combine(Dir, "channel.json");
            if (!File.Exists(mp)) { Debug.LogWarning("[状态] 没找到 StreamingAssets/Channel/channel.json，AI 全息像不显示"); return; }
            var meta = JsonUtility.FromJson<Meta>(File.ReadAllText(mp));
            foreach (var it in meta.items)
            {
                var tex = LoadTex(Path.Combine(Dir, it.id + ".png"));
                if (tex == null) continue;
                var gtex = LoadTex(Path.Combine(Dir, it.id + "_glow.png"));        // 只有发光像素的那一层（霓虹边、灯、眼睛）
                var a = new Art { item = it, frames = new Sprite[it.frames], glow = gtex != null ? new Sprite[it.frames] : null, face = LoadTex(Path.Combine(Dir, it.id + "_face.png"), true) };   // 头像是 224×224 的矢量风插画，平滑缩放
                for (int i = 0; i < it.frames; i++)
                {
                    var rect = new Rect(i * it.w, 0, it.w, it.h); var pv = new Vector2(it.pivotX, 0f);
                    a.frames[i] = Sprite.Create(tex, rect, pv, Sprites.PPU, 0, SpriteMeshType.FullRect);
                    if (gtex != null) a.glow[i] = Sprite.Create(gtex, rect, pv, Sprites.PPU, 0, SpriteMeshType.FullRect);
                }
                arts[it.id] = a;
            }
        }

        /// <summary>对话框用的半身像，没有就返回 null。</summary>
        public static Texture2D Face(string id) { Load(); return arts.TryGetValue(id, out var a) ? a.face : null; }

        /// <summary>在 at（脚下那一点）放一个全息像；group 是它这组协议的组号，组里的协议都没了它就走。</summary>
        public static ChannelAvatar Show(Transform parent, string id, Vector2 at, int group, Color color)
        {
            Load();
            if (!arts.TryGetValue(id, out var art)) return null;
            var go = new GameObject("ChannelAvatar_" + id);
            go.transform.SetParent(parent, true);
            go.transform.position = at;
            var av = go.AddComponent<ChannelAvatar>();
            av.art = art; av.group = group; av.color = color; av.basePos = at;
            int order = Iso.Order(at.y);
            av.body = Sprites.Make(go.transform, "Body", art.frames[0], new Color(1f, 1f, 1f, 0f), order, new Vector2(0f, Hover));
            av.glow = Sprites.Make(go.transform, "Glow", art.frames[0], new Color(1f, 1f, 1f, 0f), order + 1, new Vector2(0f, Hover));
            av.glow.sharedMaterial = Glow.Mat();
            av.pad = Sprites.Make(go.transform, "Pad", Sprites.Circle(18), new Color(color.r, color.g, color.b, 0f), order - 1, Vector2.zero);
            av.pad.transform.localScale = new Vector3(1.6f, 0.8f, 1f);           // 脚下一圈投影光斑（压扁的圆）
            av.pad.sharedMaterial = Glow.Mat();
            av.lamp = Atmosphere.Lamp(go.transform, at + Vector2.up * 1.2f, color, 3.2f, 0f, false);
            PixelFx.Play(PixelFx.Glitch(20), at + Vector2.up * (Hover + 1.4f), 0f, color, 14f);
            return av;
        }

        Art art; int group; Color color; Vector2 basePos;
        SpriteRenderer body, glow, pad; Light2D lamp;
        float t, leaveT = -1f, glitchT, nextGlitch = 1.2f;

        void Update()
        {
            float dt = Time.deltaTime; t += dt;
            int f = (int)(t * Fps) % art.frames.Length;
            body.sprite = art.frames[f];
            glow.sprite = art.glow != null ? art.glow[f] : art.frames[f];

            // 开机：0.25 秒从一条横线竖着拉开
            float open = Mathf.Clamp01(t / 0.25f);
            float sy = Mathf.SmoothStep(0.04f, 1f, open), sx = Mathf.Lerp(1.35f, 1f, open);
            float a = Alpha * Mathf.Clamp01(t / 0.15f);

            // 这组协议都被拿走了 → 收成一条线、闪一下
            if (leaveT < 0f && t > 0.5f && !AnyLeft()) { leaveT = 0f; PixelFx.Play(PixelFx.Glitch(16), basePos + Vector2.up * (Hover + 1.4f), 0f, color, 16f); }
            if (leaveT >= 0f)
            {
                leaveT += dt; float u = Mathf.Clamp01(leaveT / 0.3f);
                sy *= 1f - u * 0.97f; sx *= 1f + u * 0.4f; a *= 1f - u * u;
                if (u >= 1f) { Destroy(gameObject); return; }
            }

            // 偶尔闪断：横着错开一两个像素、变暗一下
            float dx = 0f;
            if (t > nextGlitch) { glitchT = Random.Range(0.05f, 0.12f); nextGlitch = t + Random.Range(1.2f, 3.5f); }
            if (glitchT > 0f) { glitchT -= dt; dx = (Random.value < 0.5f ? -2f : 2f) / Sprites.PPU; a *= 0.45f; }
            else a *= 0.92f + 0.08f * Mathf.PerlinNoise(t * 6f, 0.3f);

            float bob = Mathf.Sin(t * 1.7f) * 0.06f;
            foreach (var r in new[] { body, glow })
            {
                r.transform.localPosition = new Vector2(dx, Hover + bob);
                r.transform.localScale = new Vector3(sx, sy, 1f);
            }
            body.color = new Color(1f, 1f, 1f, a);
            glow.color = new Color(1f, 1f, 1f, a * (art.glow != null ? 0.8f : 0.22f));   // 有发光层就让霓虹部分亮起来，没有就整体淡淡晕一层
            pad.color = new Color(color.r, color.g, color.b, a * 0.35f * (0.85f + 0.15f * Mathf.Sin(t * 5f)));
            if (lamp != null) lamp.intensity = a * 0.9f;
        }

        bool AnyLeft()
        {
            foreach (var p in Pickup.All) if (p != null && p.Group == group) return true;
            return false;
        }
    }
}
