using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 像素风格的战斗特效，全部用代码逐像素画（硬边、点采样、32 像素/单位，和场景同一个像素尺度）。
    /// 图都是白色和灰色，亮度就是强度；播放时用发光材质染成武器的颜色，所以同一个形状可以给不同武器用。
    /// 子弹：pistol 手枪 / rifle 步枪 / pellet 霰弹 / sniper 狙击 / mg 机枪 / grenade 榴弹 / flame 火焰 / bolt 电弧
    /// 动画：Muzzle 枪口火光、Impact 命中、Explosion 爆炸、CleanSlash 刀光、Shockwave 砸地冲击波
    /// </summary>
    public static class PixelFx
    {
        const int PPU = Sprites.PPU;
        static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();

        // ---------------------------------------------------------------- 画布
        class Canvas
        {
            public readonly int w, h; public readonly Color32[] px;
            public Canvas(int w, int h) { this.w = w; this.h = h; px = new Color32[w * h]; }
            public void Set(int x, int y, float v)
            {
                if (x < 0 || y < 0 || x >= w || y >= h || v <= 0f) return;
                byte b = (byte)(Mathf.Clamp01(v) * 255f);
                var o = px[y * w + x]; if (o.a >= b) return;
                byte g = (byte)(v > 0.8f ? 255 : 210);                         // 最亮的地方是纯白芯，其余偏灰
                px[y * w + x] = new Color32(g, g, g, b);
            }
            public Sprite ToSprite(string name, Vector2 pivot)
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name };
                tex.SetPixels32(px); tex.Apply();
                return Sprite.Create(tex, new Rect(0, 0, w, h), pivot, PPU, 0, SpriteMeshType.FullRect);
            }
        }

        static Sprite[] Cached(string key, System.Func<Sprite[]> make)
        {
            if (!cache.TryGetValue(key, out var s) || s == null || s.Length == 0 || s[0] == null) cache[key] = s = make();
            return s;
        }

        // ---------------------------------------------------------------- 子弹
        /// <summary>街区来弹。支点落在热芯，暗红外缘在霓虹牌前仍有轮廓。右为弹头。</summary>
        internal static Sprite[] StreetShot() => Cached("street_shot", () =>
        {
            var c = new Canvas(7, 5);
            Color32 edge = EnemyFx.Edge, red = EnemyFx.Core;
            Color32 hot = new Color32(255, 227, 163, 255);
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
            {
                int d = x * x + y * y;
                if (d <= 5) c.px[(2 + y) * 7 + 4 + x] = d == 0 ? hot : d <= 2 ? red : edge;
            }
            // 尾端只拖两点，逆光时也能看出弹头朝向。
            c.px[2 * 7] = new Color32(159, 28, 54, 220);
            c.px[2 * 7 + 1] = c.px[2 * 7 + 2] = red;
            return new[] { c.ToSprite("street_shot", new Vector2(4.5f / 7f, 0.5f)) };
        });

        /// <summary>子弹的帧（大多只有 1 帧；火焰、电弧有几帧，飞行时循环）。朝右画，支点在弹头稍后。</summary>
        public static Sprite[] Bullet(string kind) => Cached("b_" + kind, () =>
        {
            switch (kind)
            {
                case "rifle": return new[] { Line(9, 2, 0.55f, 1f, true, "rifle") };
                case "sniper": return new[] { Line(18, 3, 0.45f, 1f, true, "sniper") };
                case "mg": return new[] { Line(7, 2, 0.5f, 1f, true, "mg") };
                case "pellet":
                {
                    var c = new Canvas(3, 3); c.Set(1, 1, 1f); c.Set(0, 1, 0.6f); c.Set(2, 1, 0.8f); c.Set(1, 0, 0.5f); c.Set(1, 2, 0.5f);
                    return new[] { c.ToSprite("pellet", new Vector2(0.5f, 0.5f)) };
                }
                case "grenade":
                {
                    var c = new Canvas(5, 5);
                    for (int y = 0; y < 5; y++) for (int x = 0; x < 5; x++)
                    {
                        float d = new Vector2(x - 2, y - 2).magnitude;
                        if (d <= 2.3f) c.Set(x, y, d < 1f ? 1f : 0.55f);
                    }
                    c.Set(3, 3, 1f);                                                // 高光
                    return new[] { c.ToSprite("grenade", new Vector2(0.5f, 0.5f)) };
                }
                case "flame":
                {
                    var fr = new Sprite[4];
                    var rng = new System.Random(7);
                    for (int f = 0; f < 4; f++)
                    {
                        int s = 5 + f * 2; var c = new Canvas(s, s); float r = s / 2f;
                        for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
                        {
                            float d = new Vector2(x - r + 0.5f, y - r + 0.5f).magnitude / r;
                            if (d > 1f) continue;
                            if (f >= 2 && ((x + y + f) % 2 == 0) && d > 0.5f) continue;      // 越往后越稀，抖动出像素颗粒
                            c.Set(x, y, d < 0.35f && f < 2 ? 1f : 0.7f - d * 0.3f + (float)rng.NextDouble() * 0.1f);
                        }
                        fr[f] = c.ToSprite("flame" + f, new Vector2(0.5f, 0.5f));
                    }
                    return fr;
                }
                case "bolt":
                {
                    var fr = new Sprite[3];
                    var rng = new System.Random(3);
                    for (int f = 0; f < 3; f++)
                    {
                        var c = new Canvas(12, 7); int y = 3;
                        for (int x = 0; x < 12; x++)
                        {
                            c.Set(x, y, 1f);
                            if (x % 2 == 1) { int ny = Mathf.Clamp(y + rng.Next(-2, 3), 1, 5); for (int yy = Mathf.Min(y, ny); yy <= Mathf.Max(y, ny); yy++) c.Set(x, yy, 0.85f); y = ny; }
                        }
                        c.Set(11, 3, 1f); c.Set(10, 2, 0.6f); c.Set(10, 4, 0.6f);
                        fr[f] = c.ToSprite("bolt" + f, new Vector2(0.75f, 0.5f));
                    }
                    return fr;
                }
                case "smg": return new[] { Line(5, 2, 0.6f, 1f, true, "smg") };
                case "shuriken":                                                    // 手里剑：四角星，两帧转 45°
                {
                    var fr = new Sprite[2];
                    for (int f = 0; f < 2; f++)
                    {
                        var c = new Canvas(9, 9);
                        c.Set(4, 4, 0.5f);
                        for (int k = 1; k <= 4; k++)
                        {
                            float v = 1f - k * 0.1f;
                            if (f == 0) { c.Set(4 + k, 4, v); c.Set(4 - k, 4, v); c.Set(4, 4 + k, v); c.Set(4, 4 - k, v); }
                            else if (k <= 3) { c.Set(4 + k, 4 + k, v); c.Set(4 - k, 4 - k, v); c.Set(4 + k, 4 - k, v); c.Set(4 - k, 4 + k, v); }
                        }
                        if (f == 0) { c.Set(5, 5, 0.6f); c.Set(3, 3, 0.6f); c.Set(5, 3, 0.6f); c.Set(3, 5, 0.6f); }
                        else { c.Set(5, 4, 0.6f); c.Set(3, 4, 0.6f); c.Set(4, 5, 0.6f); c.Set(4, 3, 0.6f); }
                        fr[f] = c.ToSprite("shuriken" + f, new Vector2(0.5f, 0.5f));
                    }
                    return fr;
                }
                case "knife":                                                       // 飞刀：刀身 + 深色刀柄
                {
                    var c = new Canvas(9, 3);
                    for (int x = 3; x < 9; x++) c.Set(x, 1, x == 8 ? 1f : 0.85f);
                    for (int x = 4; x < 8; x++) c.Set(x, 2, 0.55f);
                    for (int x = 0; x < 3; x++) c.Set(x, 1, 0.35f);
                    return new[] { c.ToSprite("knife", new Vector2(0.6f, 0.5f)) };
                }
                case "javelin":                                                     // 标枪：长杆 + 尖头
                {
                    var c = new Canvas(22, 5);
                    for (int x = 0; x < 17; x++) c.Set(x, 2, 0.5f + x * 0.01f);
                    for (int x = 17; x < 22; x++) { c.Set(x, 2, 1f); if (x < 20) { c.Set(x, 1, 0.75f); c.Set(x, 3, 0.75f); } }
                    c.Set(0, 1, 0.45f); c.Set(0, 3, 0.45f);
                    return new[] { c.ToSprite("javelin", new Vector2(0.8f, 0.5f)) };
                }
                case "chakram":                                                     // 飞轮：一圈环带四个刃尖，转起来
                {
                    var fr = new Sprite[2];
                    for (int f = 0; f < 2; f++)
                    {
                        var c = new Canvas(11, 11);
                        for (int a = 0; a < 360; a += 15)
                        {
                            float r = a * Mathf.Deg2Rad;
                            c.Set(5 + Mathf.RoundToInt(Mathf.Cos(r) * 3.5f), 5 + Mathf.RoundToInt(Mathf.Sin(r) * 3.5f), 0.85f);
                        }
                        for (int k = 0; k < 4; k++)
                        {
                            float r = (k * 90 + (f == 0 ? 20 : 65)) * Mathf.Deg2Rad;
                            c.Set(5 + Mathf.RoundToInt(Mathf.Cos(r) * 5f), 5 + Mathf.RoundToInt(Mathf.Sin(r) * 5f), 1f);
                        }
                        fr[f] = c.ToSprite("chakram" + f, new Vector2(0.5f, 0.5f));
                    }
                    return fr;
                }
                case "caltrop":                                                     // 铁蒺藜：一小团带刺的铁
                {
                    var fr = new Sprite[2];
                    for (int f = 0; f < 2; f++)
                    {
                        var c = new Canvas(5, 5);
                        c.Set(2, 2, 0.8f);
                        if (f == 0) { c.Set(0, 0, 0.7f); c.Set(4, 0, 0.7f); c.Set(2, 4, 0.7f); c.Set(1, 1, 0.6f); c.Set(3, 1, 0.6f); c.Set(2, 3, 0.6f); }
                        else { c.Set(0, 4, 0.7f); c.Set(4, 4, 0.7f); c.Set(2, 0, 0.7f); c.Set(1, 3, 0.6f); c.Set(3, 3, 0.6f); c.Set(2, 1, 0.6f); }
                        fr[f] = c.ToSprite("caltrop" + f, new Vector2(0.5f, 0.5f));
                    }
                    return fr;
                }
                case "needle": return new[] { Line(6, 1, 0.5f, 1f, false, "needle") };
                case "slug":                                                        // 左轮：粗短的大口径弹头
                {
                    var c = new Canvas(8, 4);
                    for (int x = 0; x < 8; x++)
                    {
                        float v = x >= 5 ? 1f : 0.45f + x * 0.1f;
                        c.Set(x, 1, v); c.Set(x, 2, v);
                        if (x >= 2 && x <= 6) { c.Set(x, 0, v * 0.5f); c.Set(x, 3, v * 0.5f); }
                    }
                    return new[] { c.ToSprite("slug", new Vector2(0.75f, 0.5f)) };
                }
                case "smart":                                                       // 智能手枪：菱形弹芯，外面一圈锁定点在闪
                {
                    var fr = new Sprite[2];
                    for (int f = 0; f < 2; f++)
                    {
                        var c = new Canvas(9, 9);
                        for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++)
                            if (Mathf.Abs(x) + Mathf.Abs(y) <= 2) c.Set(4 + x, 4 + y, Mathf.Abs(x) + Mathf.Abs(y) == 0 ? 1f : 0.7f);
                        int r = f == 0 ? 4 : 3;
                        c.Set(4 + r, 4 + r, 0.6f); c.Set(4 - r, 4 + r, 0.6f); c.Set(4 + r, 4 - r, 0.6f); c.Set(4 - r, 4 - r, 0.6f);
                        fr[f] = c.ToSprite("smart" + f, new Vector2(0.5f, 0.5f));
                    }
                    return fr;
                }
                case "stinger":                                                     // 黄蜂：尖刺弹，两侧小翅膀扇动
                {
                    var fr = new Sprite[2];
                    for (int f = 0; f < 2; f++)
                    {
                        var c = new Canvas(8, 5);
                        for (int x = 0; x < 8; x++) c.Set(x, 2, 0.5f + x * 0.07f);
                        for (int x = 2; x < 7; x++) { c.Set(x, 1, 0.5f); c.Set(x, 3, 0.5f); }
                        c.Set(7, 2, 1f);
                        int wx = f == 0 ? 3 : 4;
                        c.Set(wx, 0, 0.8f); c.Set(wx, 4, 0.8f); c.Set(wx - 1, f == 0 ? 0 : 4, 0.5f);
                        fr[f] = c.ToSprite("stinger" + f, new Vector2(0.75f, 0.5f));
                    }
                    return fr;
                }
                case "nail":                                                        // 钉枪：钉身 + 钉帽
                {
                    var c = new Canvas(9, 3);
                    for (int x = 1; x < 8; x++) c.Set(x, 1, 0.75f);
                    c.Set(8, 1, 1f); c.Set(0, 0, 0.9f); c.Set(0, 1, 0.9f); c.Set(0, 2, 0.9f);
                    return new[] { c.ToSprite("nail", new Vector2(0.75f, 0.5f)) };
                }
                case "rail":                                                        // 轨道炮：又长又亮的弹芯
                {
                    var c = new Canvas(28, 5);
                    for (int x = 0; x < 28; x++)
                    {
                        float u = x / 27f;
                        c.Set(x, 2, Mathf.Lerp(0.6f, 1f, u)); c.Set(x, 1, Mathf.Lerp(0.4f, 0.95f, u)); c.Set(x, 3, Mathf.Lerp(0.4f, 0.95f, u));
                        if (x > 14) { c.Set(x, 0, 0.45f); c.Set(x, 4, 0.45f); }
                    }
                    return new[] { c.ToSprite("rail", new Vector2(0.8f, 0.5f)) };
                }
                case "missile":                                                     // 微型导弹：弹体、尾翼、闪烁的尾焰
                {
                    var fr = new Sprite[2];
                    for (int f = 0; f < 2; f++)
                    {
                        var c = new Canvas(10, 5);
                        for (int x = 3; x < 9; x++) for (int y = 1; y <= 3; y++) c.Set(x, y, y == 2 ? 0.8f : 0.6f);
                        c.Set(9, 2, 1f);
                        c.Set(3, 0, 0.6f); c.Set(3, 4, 0.6f); c.Set(4, 0, 0.5f); c.Set(4, 4, 0.5f);
                        c.Set(2, 2, 1f); c.Set(1, 2, f == 0 ? 1f : 0.7f); if (f == 0) c.Set(0, 2, 0.8f);
                        fr[f] = c.ToSprite("missile" + f, new Vector2(0.7f, 0.5f));
                    }
                    return fr;
                }
                case "orb":                                                         // 电炮：一团噼啪作响的电球
                {
                    var fr = new Sprite[3];
                    var rng = new System.Random(11);
                    for (int f = 0; f < 3; f++)
                    {
                        var c = new Canvas(13, 13); int m = 6;
                        for (int y = 0; y < 13; y++) for (int x = 0; x < 13; x++)
                        {
                            float d = new Vector2(x - m, y - m).magnitude;
                            if (d <= 2.2f) c.Set(x, y, 1f); else if (d <= 3.2f && (x + y + f) % 2 == 0) c.Set(x, y, 0.65f);
                        }
                        for (int k = 0; k < 4; k++)                                    // 往外乱窜的电丝
                        {
                            float a = (float)rng.NextDouble() * Mathf.PI * 2f; float px = m, py = m;
                            for (int st = 0; st < 6; st++)
                            {
                                a += (float)(rng.NextDouble() - 0.5) * 1.2f; px += Mathf.Cos(a); py += Mathf.Sin(a);
                                c.Set(Mathf.RoundToInt(px), Mathf.RoundToInt(py), 0.85f - st * 0.08f);
                            }
                        }
                        fr[f] = c.ToSprite("orb" + f, new Vector2(0.5f, 0.5f));
                    }
                    return fr;
                }
                case "ember":                                                       // 龙息：一颗颗燃烧的弹丸
                {
                    var fr = new Sprite[2];
                    for (int f = 0; f < 2; f++)
                    {
                        var c = new Canvas(5, 5);
                        c.Set(2, 2, 1f); c.Set(1, 2, 0.8f); c.Set(3, 2, 0.9f); c.Set(2, 1, 0.7f); c.Set(2, 3, 0.7f);
                        if (f == 0) { c.Set(0, 2, 0.5f); c.Set(1, 3, 0.5f); } else { c.Set(1, 1, 0.5f); c.Set(0, 3, 0.4f); }
                        fr[f] = c.ToSprite("ember" + f, new Vector2(0.5f, 0.5f));
                    }
                    return fr;
                }
                default: return new[] { Line(6, 3, 0.6f, 1f, false, "pistol") };
            }
        });

        /// <summary>细长的曳光弹：中间一行亮芯从尾到头由暗变亮，上下各一行外圈（rim=false 时外圈只在中段）。</summary>
        static Sprite Line(int len, int thick, float tail, float head, bool fullRim, string name)
        {
            var c = new Canvas(len, thick); int mid = thick / 2;
            for (int x = 0; x < len; x++)
            {
                float u = len == 1 ? 1f : x / (float)(len - 1);
                c.Set(x, mid, Mathf.Lerp(tail, head, u));
                bool rim = fullRim ? x >= len / 3 : x >= 1 && x <= len - 2;
                if (rim) for (int y = 0; y < thick; y++) if (y != mid) c.Set(x, y, Mathf.Lerp(tail, head, u) * 0.5f);
            }
            return c.ToSprite(name, new Vector2(0.75f, 0.5f));
        }

        // ---------------------------------------------------------------- 动画特效
        /// <summary>枪口火光：朝右喷出的一小簇，3 帧由大变小。size 是长度（像素）。</summary>
        public static Sprite[] Muzzle(int size) => Cached("m_" + size, () =>
        {
            var fr = new Sprite[3];
            for (int f = 0; f < 3; f++)
            {
                int L = Mathf.Max(2, Mathf.RoundToInt(size * (1f - f * 0.3f))); int H = L + 2;
                var c = new Canvas(L + 2, H); int my = H / 2;
                for (int x = 0; x <= L; x++)
                {
                    int half = Mathf.RoundToInt((L - x) * 0.45f * (f == 2 ? 0.5f : 1f));
                    for (int y = -half; y <= half; y++) c.Set(x, my + y, x < 2 && Mathf.Abs(y) <= 1 ? 1f : 0.85f - Mathf.Abs(y) * 0.12f - f * 0.2f);
                }
                if (f == 0) { c.Set(1, my + Mathf.Max(2, L / 3), 0.8f); c.Set(1, my - Mathf.Max(2, L / 3), 0.8f); }   // 两侧散出的火星
                fr[f] = c.ToSprite("muzzle" + f, new Vector2(0f, (my + 0.5f) / H));
            }
            return fr;
        });

        /// <summary>命中：亮芯加四道短刺 → 点状小环 → 更大更稀的环。</summary>
        public static Sprite[] Impact(int r) => Cached("i_" + r, () =>
        {
            int s = r * 2 + 3; var fr = new Sprite[3]; int m = s / 2;
            var c0 = new Canvas(s, s);
            for (int k = -1; k <= 1; k++) for (int j = -1; j <= 1; j++) c0.Set(m + k, m + j, 1f);
            for (int i = 2; i <= r; i++) { float v = 1f - i / (float)(r + 1); c0.Set(m + i, m, v); c0.Set(m - i, m, v); c0.Set(m, m + i, v); c0.Set(m, m - i, v); }
            fr[0] = c0.ToSprite("imp0", new Vector2(0.5f, 0.5f));
            for (int f = 1; f < 3; f++)
            {
                var c = new Canvas(s, s); float rr = r * (f == 1 ? 0.6f : 1f);
                for (int a = 0; a < 360; a += f == 1 ? 30 : 45)
                {
                    float rad = a * Mathf.Deg2Rad;
                    c.Set(m + Mathf.RoundToInt(Mathf.Cos(rad) * rr), m + Mathf.RoundToInt(Mathf.Sin(rad) * rr), f == 1 ? 0.9f : 0.5f);
                }
                if (f == 1) c.Set(m, m, 0.7f);
                fr[f] = c.ToSprite("imp" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>爆炸：白色实心球 → 带亮边的火球 → 抖动网点的火团 → 粗环 → 稀疏的环 → 零星火星。斜视角下压扁一点。</summary>
        public static Sprite[] Explosion(int r) => Cached("e_" + r, () =>
        {
            int s = r * 2 + 5, m = s / 2; var fr = new Sprite[6];
            var rng = new System.Random(r);
            for (int f = 0; f < 6; f++)
            {
                var c = new Canvas(s, s);
                for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
                {
                    float dx = x - m, dy = (y - m) / 0.8f, d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                    switch (f)
                    {
                        case 0: if (d <= 0.45f) c.Set(x, y, 1f); break;
                        case 1: if (d <= 0.75f) c.Set(x, y, d > 0.6f ? 1f : 0.85f); break;
                        case 2: if (d <= 1f && ((x + y) % 2 == 0 || d > 0.8f)) c.Set(x, y, d > 0.8f ? 0.95f : 0.7f); break;
                        case 3: if (d > 0.8f && d <= 1.05f) c.Set(x, y, 0.8f); else if (d <= 0.8f && (x + 2 * y) % 5 == 0) c.Set(x, y, 0.45f); break;
                        case 4: if (d > 0.95f && d <= 1.1f && (x + y) % 2 == 0) c.Set(x, y, 0.6f); break;
                        case 5: if (d <= 1.15f && rng.NextDouble() < 0.025) c.Set(x, y, 0.7f); break;
                    }
                }
                fr[f] = c.ToSprite("exp" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>
        /// 近战刀光的形状参数。每类武器一种：刀光的外沿就是这一刀的判定扇形边，但形状各不相同、也不对称。
        /// spiral 螺旋（起刀靠里、收刀到最远）、thick 粗细、head 最粗处的位置（0 尾 → 1 刀头）、tail 尾巴拖多长、
        /// jag 里侧参差程度、seg 参差分段的角度、serr 外沿锯齿、wave / wavef 波浪幅度和频率、gap 断成一节节、
        /// hook 刀头往里勾、blunt 刀头平切不收尖、spike 正前方加一根前刺。
        /// </summary>
        public struct TrailStyle
        {
            public float spiral, thick, head, tail, jag, seg, serr, wave, wavef, gap, hook, blunt, spike;
            public TrailStyle(float spiral, float thick, float head, float tail, float jag, float seg, float serr, float wave, float wavef, float gap, float hook, float blunt, float spike)
            { this.spiral = spiral; this.thick = thick; this.head = head; this.tail = tail; this.jag = jag; this.seg = seg; this.serr = serr; this.wave = wave; this.wavef = wavef; this.gap = gap; this.hook = hook; this.blunt = blunt; this.spike = spike; }
        }
        public static readonly Dictionary<string, TrailStyle> TrailStyles = new Dictionary<string, TrailStyle>
        {
            { "katana", new TrailStyle(0.24f, 0.17f, 0.84f, 2.0f, 0.25f, 9f, 0f,   0f,    0f, 0f,    0.10f, 0f,   0f) },   // 长刀：细长、尾巴拖得很长
            { "heavy",  new TrailStyle(0.10f, 0.36f, 0.62f, 0.8f, 0.45f, 6f, 0f,   0f,    0f, 0f,    0f,    0.5f, 0f) },   // 宽刃砍刀：厚、刀头半平切
            { "saw",    new TrailStyle(0.10f, 0.34f, 0.60f, 0.8f, 0.35f, 6f, 0.5f, 0f,    0f, 0f,    0f,    0.6f, 0f) },   // 链锯：外沿一排锯齿
            { "claw",   new TrailStyle(0.40f, 0.26f, 0.70f, 1.0f, 0.30f, 8f, 0f,   0f,    0f, 0f,    0.40f, 0f,   0f) },   // 爪刃：弯得厉害、刀头内勾
            { "quick",  new TrailStyle(0.30f, 0.20f, 0.85f, 1.8f, 0.20f, 10f, 0f,  0f,    0f, 0f,    0.05f, 0f,   0f) },   // 小刀：快、细
            { "wire",   new TrailStyle(0.12f, 0.07f, 0.70f, 1.0f, 0f,    10f, 0f,  0.07f, 5f, 0f,    0f,    0f,   0f) },   // 单分子线：一根波浪细线
            { "chain",  new TrailStyle(0.15f, 0.20f, 0.65f, 1.0f, 0.20f, 8f, 0f,   0.05f, 4f, 0.28f, 0f,    0f,   0f) },   // 链刃：一节一节
            { "blunt",  new TrailStyle(0.06f, 0.40f, 0.55f, 0.6f, 0.50f, 5f, 0f,   0f,    0f, 0f,    0f,    0.8f, 0f) },   // 钝器：粗、钝头
            { "hammer", new TrailStyle(0.04f, 0.52f, 0.50f, 0.5f, 0.55f, 5f, 0f,   0f,    0f, 0f,    0f,    1f,   0f) },   // 重锤：最厚最钝
            { "thrust", new TrailStyle(0.12f, 0.14f, 0.70f, 1.2f, 0.25f, 9f, 0f,   0f,    0f, 0f,    0f,    0f,   1f) },   // 长柄：细弧 + 正前方一根前刺
        };

        /// <summary>
        /// 近战刀光：外沿就是这一刀的判定扇形边（半径 radius 像素、张角 arc），形状按 style 来，不是规整圆弧。
        /// 硬边、三道实色色带（外沿白、中间浅灰、里侧深灰），不发光，播放时按武器染色。
        /// 5 帧：起刀（扫过前 45%）→ 整道 → 变细 → 只剩收刀那一头 → 收尾。
        /// </summary>
        public static Sprite[] CleanSlash(int radius, float arc, string style = "katana") => Cached("cs3_" + radius + "_" + arc + "_" + style, () =>
        {
            var p = TrailStyles.TryGetValue(style, out var st) ? st : TrailStyles["katana"];
            int s = radius * 2 + 6, m = s / 2; var fr = new Sprite[5];
            float half = arc * 0.5f, T = Mathf.Max(3f, radius * p.thick);
            float[] us = { 0f, 0f, 0.15f, 0.45f, 0.75f }, ue = { 0.45f, 1f, 1f, 1f, 1f }, tk = { 0.9f, 1f, 0.7f, 0.45f, 0.25f };
            var white = new Color32(255, 255, 255, 255); var mid = new Color32(205, 205, 205, 240); var dark = new Color32(150, 150, 150, 215);
            for (int f = 0; f < 5; f++)
            {
                var px = new Color32[s * s];
                for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
                {
                    float dx = x - m + 0.5f, dy = y - m + 0.5f, d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > radius + 1f) continue;
                    float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg, u = (ang + half) / Mathf.Max(1f, arc);   // 0 起刀 → 1 收刀
                    float e;
                    bool spk = false;
                    if (p.spike > 0f && (f == 1 || f == 2) && d > radius * 0.35f && d <= radius)              // 长柄：正前方一根尖刺
                    {
                        float side = Mathf.Abs(ang * Mathf.Deg2Rad) * d;
                        spk = side <= (radius - d) / (radius * 0.65f) * radius * 0.09f * p.spike + 0.5f;
                    }
                    if (spk) e = Mathf.Abs(ang * Mathf.Deg2Rad) * d > 1.2f ? 0.5f : 0.9f;
                    else
                    {
                        if (u < us[f] || u > ue[f]) continue;
                        float k = (u - us[f]) / Mathf.Max(0.001f, ue[f] - us[f]);
                        float R = radius * (1f - p.spiral + p.spiral * u);
                        if (p.hook > 0f && u > 0.9f) R -= radius * p.hook * Mathf.Pow((u - 0.9f) / 0.1f, 2f);     // 刀头往里勾
                        if (p.wave > 0f) R += radius * p.wave * Mathf.Sin(u * Mathf.PI * 2f * p.wavef) * (0.3f + 0.7f * u);
                        R = Mathf.Min(R, radius);
                        if (d > R) continue;
                        if (p.gap > 0f) { float g = u * arc / 12f; if (g - Mathf.Floor(g) < p.gap) continue; }   // 一节一节
                        float kk = k < p.head ? k / p.head : 1f + (k - p.head) / (1f - p.head);
                        float prof = kk <= 1f ? Mathf.Pow(kk, p.tail) : 1f - (kk - 1f) * (1f - p.blunt);
                        float t = T * tk[f] * Mathf.Max(0f, prof);
                        float b = Mathf.Floor(u * arc / p.seg);
                        float n = Mathf.Sin(b * 12.9898f + radius) * 43758.5453f; n -= Mathf.Floor(n);
                        t *= 1f - p.jag * 0.5f + p.jag * n;                                                   // 里侧参差
                        if (p.serr > 0f) { float g = u * arc / 9f; if (g - Mathf.Floor(g) < 0.45f) R -= T * 0.35f * p.serr; }   // 外沿锯齿
                        if (d > R || t < 1f || d < R - t) continue;
                        e = 1f - (R - d) / t;                                                                 // 外沿 1，里侧 0
                    }
                    px[y * s + x] = e > 0.66f ? white : e > 0.33f ? mid : dark;
                }
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "meleetrail" + f };
                tex.SetPixels32(px); tex.Apply();
                fr[f] = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), PPU, 0, SpriteMeshType.FullRect);
            }
            return fr;
        });

        /// <summary>冲击波的形状：环按角度的起伏、最后几帧断开的位置。地面层和立起来的墙用同一份，才对得上。</summary>
        class ShockShape
        {
            readonly float[] hp = new float[3], ha = new float[3], g0 = new float[5], gw = new float[5];
            static readonly int[] hk = { 3, 5, 7 };
            public ShockShape(int r)
            {
                var rng = new System.Random(r * 7);
                for (int i = 0; i < 3; i++) { hp[i] = (float)rng.NextDouble() * 6.28f; ha[i] = 0.012f + (float)rng.NextDouble() * 0.016f; }
                for (int i = 0; i < 5; i++) { g0[i] = (float)rng.NextDouble() * 6.28f; gw[i] = 0.25f + (float)rng.NextDouble() * 0.25f; }
            }
            public float Wob(float ang) { float v = 1f; for (int i = 0; i < 3; i++) v += ha[i] * Mathf.Sin(hk[i] * ang + hp[i]); return v; }
            public bool InGap(float ang, float u)
            {
                for (int i = 0; i < 5; i++) if (Mathf.Repeat(ang - g0[i], 6.2832f) < gw[i] * (u - 0.45f) * 2.2f) return true;
                return false;
            }
            /// <summary>第 f 帧（共 frames 帧）环的半径：先快后慢。</summary>
            public static float Radius(int r, float u) => r * (0.16f + 0.84f * (1f - Mathf.Pow(1f - u, 2.2f)));
        }

        /// <summary>
        /// 砸地冲击波的地面层（斜视角，竖向压一半），7 帧，r 是最终半径（像素）：
        /// 第 0 帧中心一团白光 + 地面裂纹；之后一道厚的前沿往外推（先快后慢，外缘亮、里层灰），后面跟一道细的余波环；
        /// 碎块沿地面抛出去再落下；最后前沿变薄、断成几截，环外一团团扬尘散掉。环不是正圆，按角度有一点起伏。
        /// </summary>
        public static Sprite[] Shockwave(int r) => Cached("sw_" + r, () =>
        {
            const int frames = 7;
            int w = r * 2 + 12, h = r + 12, mx = w / 2, my = h / 2;
            var shape = new ShockShape(r);
            float Wob(float ang) => shape.Wob(ang);
            bool InGap(float ang, float u) => shape.InGap(ang, u);
            var rng = new System.Random(r * 7 + 1);
            float Rnd(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            // 裂纹：7 道，从中心往外折几下
            var cracks = new Vector2[7][];
            for (int k = 0; k < 7; k++)
            {
                float a = k * 6.2832f / 7f + Rnd(-0.3f, 0.3f), len = r * Rnd(0.3f, 0.5f);
                cracks[k] = new Vector2[5];
                for (int j = 0; j < 5; j++) { float aa = a + Rnd(-0.3f, 0.3f); cracks[k][j] = j == 0 ? Vector2.zero : new Vector2(Mathf.Cos(aa) * len * j / 4f, Mathf.Sin(aa) * len * j / 4f * 0.5f); }
            }
            // 碎块：方向、距离、抛起的高度、大小
            const int nDeb = 18; var da = new float[nDeb]; var dd = new float[nDeb]; var du = new float[nDeb]; var ds = new int[nDeb];
            for (int i = 0; i < nDeb; i++) { da[i] = Rnd(0f, 6.28f); dd[i] = Rnd(0.5f, 1.2f); du[i] = Rnd(0.5f, 1.4f); ds[i] = rng.Next(3) == 0 ? 3 : 2; }
            // 扬尘
            const int nDust = 60; var sa = new float[nDust]; var so = new float[nDust];
            for (int i = 0; i < nDust; i++) { sa[i] = Rnd(0f, 6.28f); so[i] = Rnd(-0.06f, 0.08f); }

            var fr = new Sprite[frames];
            for (int f = 0; f < frames; f++)
            {
                var c = new Canvas(w, h);
                void Blk(int x, int y, int n, float v) { for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) c.Set(x + i, y + j, v); }
                float u = f / (frames - 1f);
                float rr = ShockShape.Radius(r, u);                                     // 先快后慢
                float th = Mathf.Max(1.2f, 4f * (1f - u) + 0.8f);                       // 前沿越往外越薄
                float echo = rr * 0.72f;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float dx = x - mx, dy = (y - my) * 2f, d = Mathf.Sqrt(dx * dx + dy * dy), ang = Mathf.Atan2(dy, dx);
                        if (f == 0 && d < r * 0.24f) { c.Set(x, y, d < r * 0.13f ? 1f : 0.85f); continue; }
                        float e = d - rr * Wob(ang);
                        if (e >= -th && e <= th * 0.35f)
                        {
                            if (f >= 4 && InGap(ang, u)) continue;
                            c.Set(x, y, e > -th * 0.45f && f < 4 ? 1f : 0.72f - 0.3f * u);
                        }
                        else if (f >= 1 && f <= 3 && Mathf.Abs(d - echo * Wob(ang + 1.3f)) <= 1f) c.Set(x, y, 0.6f);
                    }
                if (f <= 4)                                                              // 裂纹：中间两段粗，后面变暗
                    foreach (var pts in cracks)
                        for (int s2 = 0; s2 < pts.Length - 1; s2++)
                        {
                            Vector2 p0 = pts[s2], p1 = pts[s2 + 1];
                            int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(p1.x - p0.x), Mathf.Abs(p1.y - p0.y))) + 1;
                            for (int i = 0; i <= n; i++)
                            {
                                Vector2 p = Vector2.Lerp(p0, p1, i / (float)n);
                                Blk(mx + Mathf.RoundToInt(p.x), my + Mathf.RoundToInt(p.y), s2 < 2 ? 2 : 1, f < 2 ? 0.95f : 0.68f - 0.08f * f);
                            }
                        }
                if (f >= 1 && f <= 5)                                                    // 碎块：沿地面抛出去，有高度弧线
                    for (int i = 0; i < nDeb; i++)
                    {
                        float t = (f - 1) / 4f, d = r * dd[i] * (0.3f + 0.7f * t), hgt = r * 0.3f * du[i] * 4f * t * (1f - t);
                        Blk(mx + Mathf.RoundToInt(Mathf.Cos(da[i]) * d), my + Mathf.RoundToInt(Mathf.Sin(da[i]) * d * 0.5f - hgt), ds[i], f < 3 ? 0.9f : 0.7f);
                    }
                if (f >= 3)                                                              // 扬尘：环外缘一团团 2×2 网点
                    for (int i = 0; i < nDust; i++)
                    {
                        float d = rr * Wob(sa[i]) * (1f + so[i]) + 2f;
                        int px = mx + Mathf.RoundToInt(Mathf.Cos(sa[i]) * d), py = my + Mathf.RoundToInt(Mathf.Sin(sa[i]) * d * 0.5f);
                        if ((px / 2 + py / 2 + f) % 2 == 0) Blk(px, py, 2, 0.55f - 0.08f * (f - 3));
                    }
                fr[f] = c.ToSprite("shock" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>
        /// 冲击波立起来的那一圈墙（7 帧，和地面层同一个形状）。front = true 画靠镜头的半圈，false 画远处的半圈：
        /// 远处那半圈矮一点、暗一点（透视），近处的高、亮。墙是一圈竖直的「圆筒」：底边贴着地面的环，墙顶一道亮边，
        /// 墙身半透明，左右两侧（切线方向）淡一点显得是圆的。刚砸下去墙最高，往外推的过程中矮下去、变成网点、断开。
        /// 支点在地面环的中心。
        /// </summary>
        public static Sprite[] ShockWall(int r, bool front) => Cached((front ? "swf_" : "swb_") + r, () =>
        {
            const int frames = 7;
            var shape = new ShockShape(r);
            int hMax = Mathf.Max(5, Mathf.RoundToInt(r * 0.22f));
            int w = r * 2 + 12, cy = r / 2 + 6, h = r + 12 + hMax + 4, mx = w / 2;
            float hMul = front ? 1f : 0.75f, vMul = front ? 1f : 0.6f;
            var fr = new Sprite[frames];
            for (int f = 0; f < frames; f++)
            {
                var c = new Canvas(w, h);
                float u = f / (frames - 1f);
                if (f > 0)                                                               // 第 0 帧还没立起来
                {
                    float rr = ShockShape.Radius(r, u);
                    int hh = Mathf.Max(1, Mathf.RoundToInt((hMax * Mathf.Pow(1f - u, 1.3f) + 1f) * hMul));
                    int crest = f < 3 ? 2 : 1;
                    for (int x = 0; x < w; x++)
                    {
                        float dx = x - mx;
                        if (Mathf.Abs(dx) > rr * 1.06f) continue;
                        float yo0 = Mathf.Sqrt(Mathf.Max(0f, rr * rr - dx * dx));
                        float ang = Mathf.Atan2(front ? -yo0 : yo0, dx);
                        float R = rr * shape.Wob(ang);
                        if (Mathf.Abs(dx) > R) continue;
                        if (f >= 4 && shape.InGap(ang, u)) continue;
                        float yo = Mathf.Sqrt(R * R - dx * dx) * 0.5f;
                        int baseY = Mathf.RoundToInt(front ? cy - yo : cy + yo);             // 纹理坐标 y 往上：远处的半圈在上面
                        float edge = Mathf.Min(1f, (1f - Mathf.Abs(dx) / R) * 4f);
                        for (int z = 0; z <= hh; z++)
                        {
                            float v;
                            if (z >= hh - crest + 1) v = f < 4 ? 1f : 0.75f - 0.2f * u;       // 墙顶亮边
                            else if (z == 0) v = 0.8f;                                       // 贴地的底边
                            else
                            {
                                if (f >= 3 && (x / 2 + z / 2 + f) % 2 == 0) continue;        // 后几帧墙身变成 2×2 网点
                                v = (0.42f - 0.18f * z / hh) * (0.75f + 0.25f * edge);
                            }
                            c.Set(x, baseY + z, v * vMul);
                        }
                    }
                }
                fr[f] = c.ToSprite("shockwall" + f, new Vector2(0.5f, cy / (float)h));
            }
            return fr;
        });

        /// <summary>
        /// 放一个立体冲击波：地面层（裂纹、地上的环、碎块、扬尘）贴地画在最下面；远处半圈的墙也在人物后面；
        /// 近处半圈的墙画在人物前面。rpx：最终半径（像素，PPU 32）。
        /// </summary>
        public static void PlayShockwave(Vector2 at, int rpx, Color color, float fps = 20f)
        {
            Play(Shockwave(rpx), at, 0f, color, fps, -29950);
            Play(ShockWall(rpx, false), at, 0f, color, fps, -29940);
            Play(ShockWall(rpx, true), at, 0f, color, fps, 5000);
        }

        /// <summary>
        /// 直线刀光（拔刀突进、背刺）：一道两头尖、中间粗的细长刀痕，朝右画，支点在中间，4 帧：
        /// 一下子划出来（亮白芯）→ 整道最亮 → 变细 → 碎成网点。len 长度、thick 最粗处的厚度（像素）。
        /// </summary>
        public static Sprite[] SlashLine(int len, int thick) => Cached("sl_" + len + "_" + thick, () =>
        {
            int w = len + 4, h = thick * 2 + 6, my = h / 2; var fr = new Sprite[4];
            for (int f = 0; f < 4; f++)
            {
                var c = new Canvas(w, h);
                float reach = f == 0 ? 0.7f : 1f;                                        // 第 0 帧还没划到头
                float tk = thick * (f == 0 ? 0.8f : f == 1 ? 1f : f == 2 ? 0.55f : 0.4f);
                for (int x = 0; x < w; x++)
                {
                    float t = (x - 2f) / len; if (t < 0f || t > reach) continue;
                    float prof = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)) * (0.35f + 0.65f * t);   // 两头尖，偏向刀尖那头粗
                    float half = tk * prof;
                    float bend = Mathf.Sin(Mathf.PI * t) * thick * 0.6f;                       // 一点点弧度，不是死直线
                    for (int y = 0; y < h; y++)
                    {
                        float e = Mathf.Abs(y - my - bend);
                        if (e > half + 0.5f) continue;
                        if (f == 3 && (x + y) % 2 == 0) continue;
                        float v = e <= half * 0.4f ? 1f : 0.75f;
                        if (f >= 2) v *= 0.85f;
                        c.Set(x, y, v);
                    }
                }
                fr[f] = c.ToSprite("slashline" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>
        /// 弯月刀光（十字斩）：两头尖的月牙，朝右画、往上鼓，支点在月牙中间。外沿一道亮边，里面是颜色，靠内弧那一半是网点。
        /// 5 帧：从左端扫出来（扫出来的那头是尖的）→ 整道 → 尾巴往刀尖收走、变细 → 只剩刀尖一点网点。
        /// edge = true 只画外沿那道亮边（另外叠一层白色用）。len 弦长、thick 最厚处（像素）、sag 鼓出来多少（占弦长的比例）。
        /// </summary>
        public static Sprite[] Crescent(int len, int thick, float sag, bool edge) =>
            Cached("cr_" + len + "_" + thick + "_" + Mathf.RoundToInt(sag * 100) + (edge ? "e" : ""), () =>
        {
            const int frames = 5;
            float[] from = { 0f, 0f, 0f, 0.35f, 0.7f }, to = { 0.45f, 0.85f, 1f, 1f, 1f };
            float s1 = sag * len, s2 = s1 - thick;
            int pad = 3, w = len + pad * 2, h = Mathf.CeilToInt(s1) + pad * 2 + 2;
            var fr = new Sprite[frames];
            for (int f = 0; f < frames; f++)
            {
                var c = new Canvas(w, h);
                for (int x = 0; x < w; x++)
                {
                    float t = (x - pad) / (float)len;
                    if (t < 0f || t > 1f || t < from[f] || t > to[f]) continue;
                    float k = 4f * t * (1f - t) * (1f + 0.35f * (t - 0.5f));                  // 刀尖那头略厚
                    float yo = s1 * k, yi = s2 * k;
                    if (f >= 3) yi += (yo - yi) * 0.4f;                                      // 收尾变细
                    if (to[f] < 1f) yi = yo - (yo - yi) * Mathf.Clamp01((to[f] - t) / 0.12f);  // 正在扫出来的那头是尖的
                    for (int y = 0; y < h; y++)
                    {
                        float yy = y - pad;
                        if (yy < yi - 0.3f || yy > yo + 0.5f) continue;
                        float d = yo - yy, v;                                                 // d：离外沿多远
                        if (edge) { if (d >= 1.2f || f >= 3) continue; v = 1f; }
                        else if (d < 1.2f) v = 1f;
                        else if (d < (yo - yi) * 0.55f) v = 0.75f;
                        else { if ((x + y) % 2 == 0) continue; v = 0.55f; }
                        if (f == 4 && (x + y) % 2 == 1) continue;
                        c.Set(x, y, v);
                    }
                }
                fr[f] = c.ToSprite("crescent" + f, new Vector2(0.5f, (pad + s1 * 0.5f) / h));
            }
            return fr;
        });

        // ---------------------------------------------------------------- 新加的特效
        /// <summary>烟团：导弹尾烟、砸地扬尘。实心圆 → 抖动网点 → 稀疏几点。</summary>
        public static Sprite[] Puff(int r) => Cached("pf_" + r, () =>
        {
            int s = r * 2 + 3, m = s / 2; var fr = new Sprite[4];
            for (int f = 0; f < 4; f++)
            {
                var c = new Canvas(s, s); float rr = r * (0.6f + f * 0.15f);
                for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
                {
                    float d = new Vector2(x - m, y - m).magnitude;
                    if (d > rr) continue;
                    if (f == 1 && (x + y) % 3 == 0) continue;
                    if (f == 2 && (x + y) % 2 == 0) continue;
                    if (f == 3 && (x + 2 * y) % 4 != 0) continue;
                    c.Set(x, y, 0.6f - f * 0.1f);
                }
                fr[f] = c.ToSprite("puff" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>追踪弹拖出的光点：2×2 → 1 像素 → 暗点。</summary>
        public static Sprite[] Dot() => Cached("dot", () =>
        {
            var a = new Canvas(2, 2); a.Set(0, 0, 0.9f); a.Set(1, 0, 0.9f); a.Set(0, 1, 0.9f); a.Set(1, 1, 0.9f);
            var b = new Canvas(2, 2); b.Set(0, 0, 0.8f);
            var c = new Canvas(2, 2); c.Set(0, 0, 0.4f);
            return new[] { a.ToSprite("dot0", new Vector2(0.5f, 0.5f)), b.ToSprite("dot1", new Vector2(0.5f, 0.5f)), c.ToSprite("dot2", new Vector2(0.5f, 0.5f)) };
        });

        /// <summary>冲击环（左轮、轨道炮开火）：扁椭圆一圈圈扩大变稀。</summary>
        public static Sprite[] Ring(int r) => Cached("rg_" + r, () =>
        {
            int s = r * 2 + 3, m = s / 2; var fr = new Sprite[3];
            for (int f = 0; f < 3; f++)
            {
                var c = new Canvas(s, s); float rr = r * (0.45f + f * 0.27f);
                for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
                {
                    float dx = (x - m) * 0.6f, dy = y - m, d = Mathf.Sqrt(dx * dx + dy * dy);   // 朝右开火：环沿竖向拉长
                    if (Mathf.Abs(d - rr * 0.8f) <= 0.8f && (f == 0 || (x + y) % 2 == 0)) c.Set(x, y, 0.9f - f * 0.2f);
                }
                fr[f] = c.ToSprite("ring" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>挂在着火敌人身上的小火苗，4 帧循环，支点在底边。</summary>
        public static Sprite[] BurnFlame() => Cached("burn", () =>
        {
            var fr = new Sprite[4];
            int[][] shapes =
            {
                new[] { 1, 2, 3, 3, 2, 2, 1, 1, 0, 0 },
                new[] { 1, 2, 3, 3, 3, 2, 1, 1, 1, 0 },
                new[] { 1, 2, 2, 3, 2, 2, 2, 1, 0, 0 },
                new[] { 1, 2, 3, 2, 2, 1, 1, 1, 1, 0 },
            };
            for (int f = 0; f < 4; f++)
            {
                var c = new Canvas(9, 12); int sway = f == 1 ? 1 : f == 3 ? -1 : 0;
                for (int y = 0; y < 10; y++)
                {
                    int half = shapes[f][y]; int cx = 4 + (y > 5 ? sway : 0);
                    for (int x = -half; x <= half; x++) c.Set(cx + x, y, Mathf.Abs(x) <= half - 2 || y < 3 ? 1f : 0.65f);
                }
                c.Set(4 + sway, 11, 0.5f);                                             // 跳起来的一粒火星
                fr[f] = c.ToSprite("burn" + f, new Vector2(0.5f, 0f));
            }
            return fr;
        });

        /// <summary>
        /// 突刺：朝右刺出去的一道细长尖光。第 1 帧刺出一半，第 2 帧到头、枪尖最亮，第 3 帧变暗，第 4 帧碎成虚线。
        /// twin = 上下两道（双刺），thick = 粗一号（长枪）。
        /// </summary>
        public static Sprite[] Thrust(int len, bool twin, bool thick) => Cached("t_" + len + twin + thick, () =>
        {
            int h = twin ? 11 : thick ? 9 : 7, m = h / 2; var fr = new Sprite[4];
            for (int f = 0; f < 4; f++)
            {
                var c = new Canvas(len + 4, h);
                int reach = f == 0 ? len / 2 : len;
                foreach (int cy in twin ? new[] { m - 3, m + 3 } : new[] { m })
                {
                    for (int x = 0; x < reach; x++)
                    {
                        if (f == 3 && x % 2 == 1) continue;
                        float u = x / (float)Mathf.Max(1, reach - 1);
                        float v = (f == 2 ? 0.55f : f == 3 ? 0.45f : 0.6f) + u * 0.4f;
                        c.Set(x, cy, v);
                        if (thick && x > reach / 4) { c.Set(x, cy - 1, v * 0.7f); c.Set(x, cy + 1, v * 0.7f); }
                    }
                    if (f < 3)                                                     // 枪尖：一个小菱形
                    {
                        int tx = reach;
                        c.Set(tx, cy, 1f); c.Set(tx + 1, cy, 0.9f); c.Set(tx - 1, cy - 1, 0.8f); c.Set(tx - 1, cy + 1, 0.8f);
                        if (thick) { c.Set(tx + 2, cy, 0.8f); c.Set(tx - 2, cy - 2, 0.6f); c.Set(tx - 2, cy + 2, 0.6f); }
                        if (f == 1) { c.Set(tx, cy - 2, 0.6f); c.Set(tx, cy + 2, 0.6f); }
                    }
                }
                fr[f] = c.ToSprite("thrust" + f, new Vector2(0f, 0.5f));
            }
            return fr;
        });

        /// <summary>拳套：往前推出去的扇形冲击波，三道弧一层层往外。</summary>
        public static Sprite[] Punch(int r) => Cached("pu_" + r, () =>
        {
            int s = r * 2 + 4, m = s / 2; var fr = new Sprite[4];
            for (int f = 0; f < 4; f++)
            {
                var c = new Canvas(s, s);
                for (int k = 0; k < 3; k++)
                {
                    float rr = r * (0.25f + f * 0.22f + k * 0.15f);
                    if (rr > r) continue;
                    float spread = 28f + k * 8f;
                    for (float a = -spread; a <= spread; a += 1f)
                    {
                        float rad = a * Mathf.Deg2Rad;
                        int x = m + Mathf.RoundToInt(Mathf.Cos(rad) * rr), y = m + Mathf.RoundToInt(Mathf.Sin(rad) * rr);
                        if (f >= 2 && (x + y) % 2 == 0) continue;
                        c.Set(x, y, (k == 0 ? 1f : 0.7f) - f * 0.12f);
                        if (k == 0 && f < 2) c.Set(x - 1, y, 0.6f);
                    }
                }
                fr[f] = c.ToSprite("punch" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>X 形交叉命中（螳螂臂刃）。</summary>
        public static Sprite[] Cross(int r) => Cached("x_" + r, () =>
        {
            int s = r * 2 + 3, m = s / 2; var fr = new Sprite[3];
            for (int f = 0; f < 3; f++)
            {
                var c = new Canvas(s, s); int len = f == 0 ? r : f == 1 ? r : r / 2;
                for (int i = -len; i <= len; i++)
                {
                    if (f == 2 && i % 2 != 0) continue;
                    float v = 1f - Mathf.Abs(i) / (float)(len + 1) * 0.5f - f * 0.15f;
                    c.Set(m + i, m + i, v); c.Set(m + i, m - i, v);
                }
                fr[f] = c.ToSprite("cross" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>电爆：亮芯 + 往外乱窜的折线电丝，3 帧。</summary>
        public static Sprite[] Zap(int r) => Cached("z_" + r, () =>
        {
            int s = r * 2 + 3, m = s / 2; var fr = new Sprite[3];
            var rng = new System.Random(r * 7);
            for (int f = 0; f < 3; f++)
            {
                var c = new Canvas(s, s);
                if (f == 0) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) c.Set(m + x, m + y, 1f);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f + (float)rng.NextDouble(); float px = m, py = m;
                    int steps = Mathf.RoundToInt(r * (f == 0 ? 0.6f : 1f));
                    for (int st = 0; st < steps; st++)
                    {
                        a += (float)(rng.NextDouble() - 0.5) * 1.4f; px += Mathf.Cos(a); py += Mathf.Sin(a);
                        if (f == 2 && st % 2 == 0) continue;
                        c.Set(Mathf.RoundToInt(px), Mathf.RoundToInt(py), 0.95f - f * 0.2f);
                    }
                }
                fr[f] = c.ToSprite("zap" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>轨道炮的光束：从枪口一直到撞墙的地方，一条粗亮线迅速变细消失。</summary>
        public static void Beam(Vector2 a, Vector2 b, Color color, float widthPx, float life)
        {
            var go = new GameObject("Beam");
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, a); lr.SetPosition(1, b);
            lr.sharedMaterial = Glow.MeshMat();
            lr.startColor = lr.endColor = color;
            lr.sortingOrder = 5002;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var bf = go.AddComponent<BeamFade>();
            bf.width = widthPx / PPU; bf.life = life; bf.color = color;
        }

        /// <summary>弹壳：一颗黄铜色的小像素从枪身侧面弹出去，落地弹一下，在地上躺 8 秒再淡掉（地上会积一片弹壳）。</summary>
        public static void Casing(Vector2 pos, Vector2 aim, int w = 2, int h = 1, string hex = "d8a040")
        {
            var go = new GameObject("Casing");
            go.transform.position = pos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Sprites.Box(w, h);
            sr.color = Sprites.Hex(hex);
            sr.sortingOrder = 4990;
            var c = go.AddComponent<CasingFly>();
            Vector2 side = Vector2.Perpendicular(aim) * (aim.x >= 0f ? 1f : -1f);           // 往枪身上方那一侧抛
            c.vel = (side * 2.2f - aim * 0.8f) + Random.insideUnitCircle * 0.6f;
            c.groundY = pos.y - 1.6f;
        }

        /// <summary>敌我光圈：贴地的扁椭圆细环，隔一个像素亮一点。</summary>
        public static Sprite GroundRing() => Cached("gring", () =>
        {
            int w = 40, h = 16; var c = new Canvas(w, h);
            float cx = (w - 1) / 2f, cy = (h - 1) / 2f;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float dx = (x - cx) / cx, dy = (y - cy) / cy, d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 1f || d < 0.78f) continue;
                c.Set(x, y, d > 0.9f ? ((x + y) % 2 == 0 ? 1f : 0.7f) : 0.35f);
            }
            return new[] { c.ToSprite("gring", new Vector2(0.5f, 0.5f)) };
        })[0];

        /// <summary>骇入的故障效果：一堆错位的横条和小方块，4 帧越来越稀。</summary>
        public static Sprite[] Glitch(int r) => Cached("gl_" + r, () =>
        {
            int s = r * 2 + 2; var fr = new Sprite[4];
            var rng = new System.Random(r * 17);
            for (int f = 0; f < 4; f++)
            {
                var c = new Canvas(s, s);
                int bars = 7 - f * 2;
                for (int k = 0; k < bars; k++)
                {
                    int y = rng.Next(s), x0 = rng.Next(s / 2), len = 3 + rng.Next(s / 2);
                    for (int x = x0; x < Mathf.Min(s, x0 + len); x++) if (f < 2 || x % 2 == 0) c.Set(x, y, 0.95f - f * 0.15f);
                }
                for (int k = 0; k < 4 - f; k++)
                {
                    int bx = rng.Next(s - 2), by = rng.Next(s - 2);
                    c.Set(bx, by, 0.8f); c.Set(bx + 1, by, 0.8f); c.Set(bx, by + 1, 0.8f); c.Set(bx + 1, by + 1, 0.8f);
                }
                fr[f] = c.ToSprite("glitch" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        /// <summary>水面上的小电弧：一道横着的细折线（6 种形状），第 2 帧碎成断续的点。</summary>
        public static Sprite[] PuddleArc(int v) => Cached("pa_" + v, () =>
        {
            int w = 12 + v * 2, h = 7; var fr = new Sprite[2];
            var rng = new System.Random(v * 13 + 5);
            var ys = new int[w]; int y = 3;
            for (int x = 0; x < w; x++) { if (x % 2 == 0) y = Mathf.Clamp(y + rng.Next(-2, 3), 0, h - 1); ys[x] = y; }
            int bx = 3 + rng.Next(w - 6);                                           // 一根分叉
            for (int f = 0; f < 2; f++)
            {
                var c = new Canvas(w, h);
                for (int x = 0; x < w; x++)
                {
                    if (f == 1 && x % 2 == 1) continue;
                    float v0 = f == 0 ? (x == 0 || x == w - 1 ? 0.6f : 1f) : 0.55f;
                    c.Set(x, ys[x], v0);
                    if (x > 0 && Mathf.Abs(ys[x] - ys[x - 1]) > 1) c.Set(x, (ys[x] + ys[x - 1]) / 2, v0 * 0.9f);
                }
                if (f == 0) { c.Set(bx, Mathf.Clamp(ys[bx] + 1, 0, h - 1), 0.7f); c.Set(bx + 1, Mathf.Clamp(ys[bx] + 2, 0, h - 1), 0.5f); }
                fr[f] = c.ToSprite("parc" + f, new Vector2(0.5f, 0.5f));
            }
            return fr;
        });

        // ---------------------------------------------------------------- 播放
        /// <summary>在 pos 播一段帧动画：angle 是朝向（度），flipY 用来让来回两刀方向相反。播完自己销毁。</summary>
        public static SpriteRenderer Play(Sprite[] frames, Vector2 pos, float angle, Color color, float fps, int order = 6000, bool flipY = false, Transform follow = null, bool additive = true)
        {
            if (frames == null || frames.Length == 0) return null;
            var go = new GameObject("Fx");
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = frames[0];
            sr.sharedMaterial = additive ? Glow.Mat() : Sprites.Unlit;          // 不发光的特效（无铭的黑色刀刃）用普通材质
            sr.color = color;
            sr.sortingOrder = order;
            sr.flipY = flipY;
            var a = go.AddComponent<FxAnim>();
            a.frames = frames; a.fps = fps; a.follow = follow; a.offset = follow != null ? pos - (Vector2)follow.position : Vector2.zero;
            return sr;
        }
    }

    /// <summary>按帧播放、播完销毁；follow 不为空时跟着目标走（刀光跟着人）。</summary>
    public class FxAnim : MonoBehaviour
    {
        public Sprite[] frames; public float fps = 20f; public Transform follow; public Vector2 offset;
        public bool loop; public float life = -1f;
        SpriteRenderer sr; float t;
        void Awake() { sr = GetComponent<SpriteRenderer>(); }
        void LateUpdate()
        {
            t += Time.deltaTime;
            if (follow != null) transform.position = (Vector2)follow.position + offset;
            int i = Mathf.FloorToInt(t * fps);
            if (loop) { sr.sprite = frames[i % frames.Length]; if (life > 0f && t >= life) Destroy(gameObject); return; }
            if (i >= frames.Length) { Destroy(gameObject); return; }
            sr.sprite = frames[i];
        }
    }

    /// <summary>光束：宽度和亮度一起掉下去。</summary>
    public class BeamFade : MonoBehaviour
    {
        public float width, life; public Color color;
        LineRenderer lr; float t;
        void Awake() { lr = GetComponent<LineRenderer>(); }
        void Update()
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / life);
            lr.startWidth = lr.endWidth = Mathf.Max(1f / Sprites.PPU, width * (1f - u));
            var c = color; c.a = 1f - u * u;
            lr.startColor = lr.endColor = c;
            if (t >= life) Destroy(gameObject);
        }
    }

    /// <summary>弹壳：抛物线落到脚边，弹一下，贴地躺 8 秒后淡掉。</summary>
    public class CasingFly : MonoBehaviour
    {
        public Vector2 vel; public float groundY;
        float t; int bounces; bool landed;
        void Update()
        {
            t += Time.deltaTime;
            if (landed)
            {
                if (t > 8f && GetComponent<FadeOut>() == null) gameObject.AddComponent<FadeOut>();
                return;
            }
            vel.y -= 14f * Time.deltaTime;
            var p = (Vector2)transform.position + vel * Time.deltaTime;
            if (p.y < groundY && vel.y < 0f)
            {
                p.y = groundY;
                if (bounces++ < 1) { vel = new Vector2(vel.x * 0.4f, -vel.y * 0.35f); }
                else vel = Vector2.zero;
            }
            transform.position = p;
            transform.rotation = Quaternion.Euler(0, 0, vel.sqrMagnitude > 0.01f ? t * 900f : 0f);
            if (vel == Vector2.zero)
            {
                landed = true; t = 0f;
                var sr = GetComponent<SpriteRenderer>();
                sr.sortingOrder = Debris.GroundOrder + 1; sr.sharedMaterial = Sprites.Lit;      // 贴地、跟地面一起受光
                Debris.Keep(gameObject);
            }
        }
    }
}
