using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 界面共用的画法（HUD、菜单都用这一套）：切角面板、按键键帽、斜切分段条、带阴影的字、底部按键提示。
    /// 配色：暗紫黑底；琥珀色是主色；洋红只用来标「选中 / 手上正在用」；不用蓝青色。
    /// 尺寸都按 s = 屏幕高 / 540 缩放，贴图按整数倍生成，保持像素硬边。
    /// 只能在 OnGUI 里调用。
    /// </summary>
    public static class UiKit
    {
        public static readonly Color Amber = new Color(1f, 0.70f, 0.28f), Pink = new Color(1f, 0.24f, 0.55f);
        public static readonly Color Ink = new Color(0.88f, 0.85f, 0.82f), Dim = new Color(0.56f, 0.52f, 0.52f);
        public static readonly Color PanelBg = new Color(0.045f, 0.032f, 0.055f, 0.86f), Hp = new Color(0.89f, 0.23f, 0.27f);

        public static float S => Screen.height / 540f;

        // ---------------------------------------------------------------- 键盘 / 手柄：按键提示显示哪一套
        static float padAt = -1f, kbAt;
        /// <summary>最近摸的是手柄：按键提示显示手柄键。</summary>
        public static bool Pad => padAt > kbAt;
        /// <summary>每帧调一次（HUD 的 Update 里）。</summary>
        public static void TrackDevice()
        {
            var gp = Gamepad.current;
            if (gp != null && (gp.leftStick.ReadValue().sqrMagnitude > 0.1f || gp.rightStick.ReadValue().sqrMagnitude > 0.1f
                || gp.buttonSouth.isPressed || gp.buttonEast.isPressed || gp.buttonWest.isPressed || gp.buttonNorth.isPressed
                || gp.rightTrigger.ReadValue() > 0.3f || gp.leftTrigger.ReadValue() > 0.3f || gp.startButton.isPressed)) padAt = Time.unscaledTime;
            var kb = Keyboard.current; var ms = Mouse.current;
            if ((kb != null && kb.anyKey.isPressed) || (ms != null && (ms.leftButton.isPressed || ms.rightButton.isPressed || ms.delta.ReadValue().sqrMagnitude > 4f)))
                kbAt = Time.unscaledTime;
        }

        // ---------------------------------------------------------------- 字
        static GUIStyle baseLabel;
        static readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();
        /// <summary>按字号（未缩放的像素，自动乘 s）、对齐、粗细取一个字体样式。</summary>
        public static GUIStyle St(float size, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false, bool wrap = false)
        {
            int px = Mathf.Max(6, Mathf.RoundToInt(size * S));
            int key = px * 1000 + (int)align * 10 + (bold ? 1 : 0) + (wrap ? 2 : 0) * 1;
            if (styles.TryGetValue(key, out var st)) return st;
            baseLabel ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0), clipping = TextClipping.Overflow };
            st = new GUIStyle(baseLabel) { fontSize = px, alignment = align, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, wordWrap = wrap };
            styles[key] = st;
            return st;
        }

        /// <summary>带一层暗影的字（不翻译，翻译由调用的地方做）。</summary>
        public static void Text(Rect r, string t, GUIStyle st, Color c, bool shadow = true)
        {
            if (string.IsNullOrEmpty(t)) return;
            var o = st.normal.textColor;
            if (shadow)
            {
                float d = Mathf.Max(1f, Mathf.Round(S * 0.75f));
                st.normal.textColor = new Color(0f, 0f, 0f, c.a * 0.8f);
                GUI.Label(new Rect(r.x + d, r.y + d, r.width, r.height), t, st);
            }
            st.normal.textColor = c;
            GUI.Label(r, t, st);
            st.normal.textColor = o;
        }

        /// <summary>按译文实际宽度缩放标题，复用字号缓存，不修改共用样式。</summary>
        public static GUIStyle FitLine(string text, float width, float size, float min, bool bold = true)
        {
            var st = St(size, TextAnchor.MiddleLeft, bold);
            float measured = Width(text, st);
            if (measured <= width || measured <= 0f) return st;
            return St(Mathf.Max(min, size * width / measured - .5f / S), TextAnchor.MiddleLeft, bold);
        }

        public static float Width(string t, GUIStyle st) => st.CalcSize(new GUIContent(t)).x;

        // ---------------------------------------------------------------- 色块、面板
        public static void Fill(Rect r, Color c)
        {
            var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o;
        }

        public static void Outline(Rect r, Color c, float t)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c); Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c); Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        class Kit { public GUIStyle fill, line; public Texture2D slant; }
        static readonly Dictionary<int, Kit> kits = new Dictionary<int, Kit>();
        static Kit Get()
        {
            int k = Mathf.Max(1, Mathf.RoundToInt(S));
            if (kits.TryGetValue(k, out var kit)) return kit;
            int c = 4 * k, n = 2 * c + 3;
            kit = new Kit { fill = NineSlice(Chamfer(n, c, k, false), c + 1), line = NineSlice(Chamfer(n, c, k, true), c + 1), slant = Slant(k) };
            kits[k] = kit;
            return kit;
        }
        static GUIStyle NineSlice(Texture2D t, int b) => new GUIStyle { normal = { background = t }, border = new RectOffset(b, b, b, b) };

        /// <summary>
        /// 切角面板：左上、右下两个角斜切掉，边线是 line 色，顶上左边一小段加粗的亮条。bg 不给就用默认的暗底。
        /// </summary>
        public static void Panel(Rect r, Color line, Color? bg = null, bool accent = true)
        {
            if (Event.current.type != EventType.Repaint) return;
            var kit = Get(); var o = GUI.color;
            GUI.color = bg ?? PanelBg; kit.fill.Draw(r, false, false, false, false);
            GUI.color = line; kit.line.Draw(r, false, false, false, false);
            GUI.color = o;
            if (accent)
            {
                float s = S;
                Fill(new Rect(r.x + 7 * s, r.y - 1 * s, Mathf.Min(22 * s, r.width * 0.3f), 2 * s), new Color(line.r, line.g, line.b, 1f));
                Fill(new Rect(r.xMax - 12 * s, r.yMax - 1 * s, 4 * s, 2 * s), new Color(line.r, line.g, line.b, 0.8f));
            }
        }

        /// <summary>面板标题：「// 标题」，左边一小块实心色块。</summary>
        public static void Header(Rect r, string title, Color c, float size = 14f)
        {
            float s = S;
            Fill(new Rect(r.x, r.y + r.height / 2f - 4 * s, 3 * s, 8 * s), c);
            Text(new Rect(r.x + 8 * s, r.y, r.width - 8 * s, r.height), "// " + title, St(size, TextAnchor.MiddleLeft, true), c);
        }

        /// <summary>切角方块的贴图：左上、右下两个角切掉 c 像素；outline = true 只画 t 像素宽的边。</summary>
        static Texture2D Chamfer(int n, int c, int t, bool outline)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int yt = n - 1 - y;                                           // 从上往下数
                    if (!Inside(x, yt, n, c)) continue;
                    if (outline)
                    {
                        bool edge = false;
                        for (int dy = -t; dy <= t && !edge; dy++)
                            for (int dx = -t; dx <= t && !edge; dx++)
                                if (Mathf.Abs(dx) + Mathf.Abs(dy) <= t && !Inside(x + dx, yt + dy, n, c)) edge = true;
                        if (!edge) continue;
                    }
                    px[y * n + x] = new Color32(255, 255, 255, 255);
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }
        static bool Inside(int x, int y, int n, int c)
        {
            if (x < 0 || y < 0 || x >= n || y >= n) return false;
            if (x + y < c) return false;                                          // 左上角切掉
            if ((n - 1 - x) + (n - 1 - y) < c) return false;                      // 右下角切掉
            return true;
        }

        /// <summary>斜切的小格子（平行四边形）：生命、护甲、RAM 的格子都用它。</summary>
        static Texture2D Slant(int k)
        {
            int w = 12 * k, h = 8 * k, sl = 3 * k;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int x0 = Mathf.RoundToInt(sl * ((y + 0.5f) / h));                // 纹理 y 往上：越往上越靠右
                for (int x = x0; x < x0 + w - sl && x < w; x++) px[y * w + x] = new Color32(255, 255, 255, 255);
            }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        // ---------------------------------------------------------------- 条、格子
        /// <summary>一排斜切格子：value 是满了几格（最后一格可以是小数，按比例填）。返回画到哪儿（右边的 x）。</summary>
        public static float Cells(float x, float y, int n, float value, float cw, float ch, float gap, Color on, Color off)
        {
            var tex = Get().slant; var o = GUI.color;
            for (int i = 0; i < n; i++)
            {
                var r = new Rect(x + i * (cw + gap), y, cw, ch);
                GUI.color = off; GUI.DrawTexture(r, tex);
                float f = Mathf.Clamp01(value - i);
                if (f > 0f)
                {
                    GUI.color = f >= 1f ? on : new Color(on.r, on.g, on.b, on.a * 0.6f);
                    GUI.DrawTextureWithTexCoords(new Rect(r.x, r.y, r.width * f, r.height), tex, new Rect(0f, 0f, f, 1f));
                }
            }
            GUI.color = o;
            return x + n * (cw + gap) - gap;
        }

        /// <summary>细长的条（电量、负重、冷却）：每 10% 一道小缝。</summary>
        public static void Bar(Rect r, float t, Color c, bool ticks = true)
        {
            Fill(r, new Color(c.r * 0.18f, c.g * 0.16f, c.b * 0.2f, 0.92f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(t), r.height), c);
            if (!ticks || r.width < 40f) return;
            float gw = Mathf.Max(1f, S * 0.75f);
            for (int i = 1; i < 10; i++) Fill(new Rect(r.x + r.width * i / 10f, r.y, gw, r.height), new Color(0f, 0f, 0f, 0.5f));
        }

        // ---------------------------------------------------------------- 按键
        /// <summary>画一个键帽（底下一道深色像按键的厚度），返回宽度。</summary>
        public static float Key(float x, float y, string key, Color c, float size = 9f)
        {
            float s = S;
            var st = St(size, TextAnchor.MiddleCenter, true);
            float h = (size + 6f) * s, w = Mathf.Max(h, Width(key, st) + 8 * s);
            var r = new Rect(x, y, w, h);
            Fill(r, new Color(0.11f, 0.085f, 0.11f, 0.95f));
            Fill(new Rect(r.x, r.yMax - 2 * s, r.width, 2 * s), new Color(c.r * 0.45f, c.g * 0.4f, c.b * 0.4f, 1f));
            Outline(r, new Color(c.r, c.g, c.b, 0.75f), Mathf.Max(1f, Mathf.Round(s * 0.75f)));
            Text(new Rect(r.x, r.y - 1 * s, r.width, r.height), key, st, c, false);
            return w;
        }

        /// <summary>一串按键（空格分开；「/」画成分隔符），返回总宽度。</summary>
        public static float Keys(float x, float y, string keys, Color c, float size = 9f)
        {
            float s = S, x0 = x;
            foreach (var tok in keys.Split(' '))
            {
                if (tok.Length == 0) continue;
                if (tok == "/") { Text(new Rect(x, y, 10 * s, (size + 6f) * s), "/", St(size, TextAnchor.MiddleCenter), Dim, false); x += 10 * s; continue; }
                x += Key(x, y, Loc.T(tok), c, size) + 3 * s;
            }
            return x - x0;
        }

        /// <summary>屏幕底部的一排按键提示，从右往左排：每项（键, 说明），说明已经翻译好。</summary>
        public static void Hints(float right, float y, (string key, string label)[] items, float size = 9f)
        {
            float s = S, x = right;
            var st = St(size);
            for (int i = items.Length - 1; i >= 0; i--)
            {
                var (key, label) = items[i];
                float lw = Width(label, st);
                x -= lw;
                Text(new Rect(x, y, lw + 4 * s, (size + 6f) * s), label, st, Ink);
                float kw = 0f;
                foreach (var tok in key.Split(' ')) if (tok.Length > 0) kw += (tok == "/" ? 10 * s : Mathf.Max((size + 6f) * s, Width(Loc.T(tok), St(size, TextAnchor.MiddleCenter, true)) + 8 * s) + 3 * s);
                x -= kw + 2 * s;
                Keys(x, y, key, Amber, size);
                x -= 12 * s;
            }
        }
    }
}
