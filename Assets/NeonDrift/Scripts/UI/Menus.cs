using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 开始页面、暂停菜单、设置、操作说明（IMGUI，画法在 UiKit，和 HUD 一套）。
    /// 菜单打开时游戏时间停住（timeScale = 0），玩家输入被挡掉。
    /// 键盘：↑↓/WS 选择，←→/AD 调数值，Enter/空格/E 确认，Esc 返回；手柄：十字键/左摇杆、A 确认、B 返回、Start 暂停。鼠标可以直接点、拖滑块。
    /// </summary>
    public class Menus : MonoBehaviour
    {
        public enum Page { Title, Pause, Settings, Controls }
        public static Menus I { get; private set; }
        readonly List<Page> stack = new List<Page>();
        static float unblockAt;
        /// <summary>菜单开着（或刚关上那一下）：玩家不响应输入。</summary>
        public static bool Blocking => ChoiceMenu.Blocking || DialogueScene.Blocking || (I != null && (I.stack.Count > 0 || Time.unscaledTime < unblockAt));
        public static bool OnTitle => I != null && I.stack.Count > 0 && I.stack[0] == Page.Title;
        Page Top => stack[stack.Count - 1];

        int sel;
        float titleT;                 // 开始页面出现了多久（淡入用）
        bool wasBlocking;

        class Item
        {
            public Func<string> label; public Func<string> value;
            public Action ok; public Action<int> lr; public Func<float> slider; public Action<float> setSlider;
        }

        void Awake() { I = this; }

        public void ShowTitle() { stack.Clear(); stack.Add(Page.Title); sel = 0; titleT = 0f; }
        void Push(Page p) { stack.Add(p); sel = 0; }
        void Pop() { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); sel = 0; if (stack.Count == 0) Close(); }
        public void Close() { stack.Clear(); unblockAt = Time.unscaledTime + 0.15f; Time.timeScale = 1f; }

        // ---------------------------------------------------------------- 菜单内容
        List<Item> Items()
        {
            var g = GameRoot.I;
            var list = new List<Item>();
            void Btn(string text, Action ok) => list.Add(new Item { label = () => text, ok = ok });
            void Slider(string text, Func<float> get, Action<float> set) => list.Add(new Item
            {
                label = () => text, slider = get, value = () => Mathf.RoundToInt(get() * 100f) + "%",
                setSlider = v => { set(Mathf.Clamp01(v)); Changed(); },
                lr = d => { set(Mathf.Clamp01(Mathf.Round((get() + d * 0.1f) * 10f) / 10f)); Changed(); },
            });
            void Toggle(string text, Func<bool> get, Action<bool> set) => list.Add(new Item
            {
                label = () => text, value = () => get() ? "On" : "Off",
                ok = () => { set(!get()); Changed(); }, lr = d => { set(!get()); Changed(); },
            });
            switch (Top)
            {
                case Page.Title:
                    Btn("Start Run", () => { Close(); g.ShowIntro(); });
                    Btn("Settings", () => Push(Page.Settings));
                    Btn("Controls", () => Push(Page.Controls));
                    Btn("Quit", Quit);
                    break;
                case Page.Pause:
                    Btn("Resume", Close);
                    Btn("Settings", () => Push(Page.Settings));
                    Btn("Controls", () => Push(Page.Controls));
                    Btn("Restart Run", () => { Close(); g.StartRun(); });
                    Btn("Quit to Title", () => { g.StartRun(); ShowTitle(); });
                    Btn("Quit Game", Quit);
                    break;
                case Page.Settings:
                    list.Add(new Item
                    {
                        label = () => "Language",
                        value = () => Loc.LangNames[Mathf.Max(0, Array.IndexOf(Loc.Langs, GameSettings.Language))],
                        ok = () => CycleLang(1), lr = CycleLang,
                    });
                    Slider("Master Volume", () => GameSettings.Master, v => GameSettings.Master = v);
                    Slider("Weapon Volume", () => GameSettings.Weapons, v => GameSettings.Weapons = v);
                    Slider("Effects Volume", () => GameSettings.Effects, v => GameSettings.Effects = v);
                    Slider("Music Volume", () => GameSettings.MusicVol, v => GameSettings.MusicVol = v);
                    Slider("Ambience (Rain)", () => GameSettings.Ambience, v => GameSettings.Ambience = v);
                    Slider("Screen Shake", () => GameSettings.Shake, v => GameSettings.Shake = v);
                    Toggle("Fullscreen", () => GameSettings.Fullscreen, v => GameSettings.Fullscreen = v);
                    Toggle("VSync", () => GameSettings.VSync, v => GameSettings.VSync = v);
                    Btn("Back", Pop);
                    break;
                case Page.Controls:
                    Btn("Back", Pop);
                    break;
            }
            return list;
        }

        void CycleLang(int d)
        {
            int i = Array.IndexOf(Loc.Langs, GameSettings.Language);
            GameSettings.Language = Loc.Langs[((i + d) % Loc.Langs.Length + Loc.Langs.Length) % Loc.Langs.Length];
            Changed();
        }

        static void Changed() { GameSettings.Apply(); GameSettings.Save(); }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>操作说明：{ 动作, 键鼠, 手柄 }；只有一项的是分组标题。键之间用空格分开，「/」是「或」。</summary>
        static readonly string[][] ControlRows =
        {
            new[] { "Movement" },
            new[] { "Move", "W A S D", "LS" },
            new[] { "Sprint (hold)", "Shift", "LB" },
            new[] { "Aim", "Mouse", "RS" },
            new[] { "Dash (invulnerable)", "Space", "A" },
            new[] { "Combat" },
            new[] { "Shoot", "LMB", "RT" },
            new[] { "Melee (blade stays in hand)", "RMB", "B" },
            new[] { "Weapon Skill (weapon in hand)", "C", "RB" },
            new[] { "Reload", "R", "LT" },
            new[] { "Hack", "F", "LB" },
            new[] { "Weapons" },
            new[] { "Swap Gun", "Q / Wheel", "Y" },
            new[] { "Interact / Pick up", "E", "X" },
            new[] { "Drop Gun", "G", "D-Pad↓" },
            new[] { "Drop Melee", "X", "D-Pad←" },
            new[] { "System" },
            new[] { "Pause / Menu", "Esc", "Start" },
            new[] { "Debug: switch weapon", "1-9 / 0 / -", "" },
        };

        // ---------------------------------------------------------------- 输入
        bool stickUp, stickDown, stickLeft, stickRight;

        void Update()
        {
            if (LoadingScreen.Active) return;                    // 加载画面挡着：不响应输入
            if ((ChoiceMenu.Blocking || DialogueScene.Blocking) && stack.Count == 0) return;  // 三选一页面开着：Esc 不暂停（必须先选一个）
            var kb = Keyboard.current; var gp = Gamepad.current;
            bool esc = (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.startButton.wasPressedThisFrame);
            var g = GameRoot.I;
            if (stack.Count == 0)
            {
                // 暂停：活着、没在爬梯子、这一局没结束
                bool canPause = g != null && g.Player != null && !g.Player.IsDead && !g.RunComplete && !g.Climbing;
                if (esc && canPause) Push(Page.Pause);
                return;
            }
            titleT += Time.unscaledDeltaTime;
            bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.buttonEast.wasPressedThisFrame);
            if (gp != null && gp.startButton.wasPressedThisFrame && Top == Page.Pause) { Close(); return; }
            if (back && Top != Page.Title) { Pop(); return; }

            var items = Items();
            Vector2 st = gp != null ? gp.leftStick.ReadValue() : Vector2.zero;
            bool sU = st.y > 0.6f, sD = st.y < -0.6f, sL = st.x < -0.6f, sR = st.x > 0.6f;
            bool up = (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)) || (gp != null && gp.dpad.up.wasPressedThisFrame) || (sU && !stickUp);
            bool down = (kb != null && (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)) || (gp != null && gp.dpad.down.wasPressedThisFrame) || (sD && !stickDown);
            bool left = (kb != null && (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame)) || (gp != null && gp.dpad.left.wasPressedThisFrame) || (sL && !stickLeft);
            bool right = (kb != null && (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)) || (gp != null && gp.dpad.right.wasPressedThisFrame) || (sR && !stickRight);
            stickUp = sU; stickDown = sD; stickLeft = sL; stickRight = sR;
            bool ok = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                   || (gp != null && gp.buttonSouth.wasPressedThisFrame);
            if (items.Count == 0) return;
            if (up) { sel = (sel + items.Count - 1) % items.Count; Sfx.Play("swap", 0.5f); }
            if (down) { sel = (sel + 1) % items.Count; Sfx.Play("swap", 0.5f); }
            sel = Mathf.Clamp(sel, 0, items.Count - 1);
            var it = items[sel];
            if ((left || right) && it.lr != null) { it.lr(right ? 1 : -1); Sfx.Play("swap", 0.5f); }
            if (ok && it.ok != null) { Sfx.Play("armor_regen", 0.8f); it.ok(); }
        }

        void LateUpdate()
        {
            bool b = stack.Count > 0;
            if (b) Time.timeScale = 0f;                     // 顿帧、慢动作的协程结束时会把时间调回 1，这里每帧压回去
            wasBlocking = b;
        }

        // ---------------------------------------------------------------- 画面（画法在 UiKit，和 HUD 一套）
        GUIStyle head;
        Texture2D logoNeon, logoDrift;

        // ---------------------------------------------------------------- 开始页面封面
        // StreamingAssets/Title/cover_00..15.png：960×540 的像素画，16 帧一圈（雨在下、三条瀑布在流、水面倒影在晃），12 帧/秒循环。
        // 找不到图就退回原来的画法（压暗的街区 + 代码画的雨）。
        static Texture2D[] cover;
        static bool coverTried;
        const float CoverFps = 12f;

        static Texture2D[] Cover()
        {
            if (coverTried) return cover;
            coverTried = true;
            var list = new List<Texture2D>();
            string dir = System.IO.Path.Combine(Application.streamingAssetsPath, "Title");
            for (int i = 0; ; i++)
            {
                string png = System.IO.Path.Combine(dir, $"cover_{i:00}.png");
                if (!System.IO.File.Exists(png)) break;
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(t, System.IO.File.ReadAllBytes(png))) break;
                t.filterMode = FilterMode.Point; t.wrapMode = TextureWrapMode.Clamp;
                list.Add(t);
            }
            cover = list.Count > 0 ? list.ToArray() : null;
            if (cover == null) Debug.LogWarning("[开始页面] 没找到 StreamingAssets/Title/cover_XX.png，用原来的背景");
            return cover;
        }
        static readonly Color Pink = UiKit.Pink, Amber = UiKit.Amber, Ink = UiKit.Ink, Dim = UiKit.Dim;

        void OnGUI()
        {
            if (stack.Count == 0) return;
            GUI.depth = -100;
            float s = UiKit.S;
            head = UiKit.St(20, TextAnchor.MiddleCenter, true);

            if (OnTitle) DrawTitleBackdrop(s);
            else
            {
                Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.01f, 0.03f, 0.68f));
                for (float y = 0; y < Screen.height; y += 3 * s) Fill(new Rect(0, y, Screen.width, 1), new Color(0, 0, 0, 0.1f));   // 扫描线
            }

            var items = Items();
            switch (Top)
            {
                case Page.Title: DrawList(items, Screen.width * 0.5f - 110 * s, Screen.height * 0.58f, 220 * s, s, centered: true); break;
                case Page.Pause: DrawPanel("PAUSED", items, 250 * s, s); break;
                case Page.Settings: DrawPanel("SETTINGS", items, 390 * s, s); break;
                case Page.Controls: DrawControls(items, s); break;
            }
            // 底部操作提示（最近摸的是手柄就显示手柄键）
            var hints = UiKit.Pad
                ? new[] { ("D-Pad", Loc.T("Select")), ("A", Loc.T("Confirm")), ("B", Loc.T("Back")) }
                : new[] { ("↑ ↓", Loc.T("Select")), ("← →", Loc.T("Adjust")), ("Enter", Loc.T("Confirm")), ("Esc", Loc.T("Back")) };
            UiKit.Hints(Screen.width - 14 * s, Screen.height - 26 * s, hints, 8);
        }

        void DrawPanel(string title, List<Item> items, float w, float s)
        {
            float rowH = 26 * s, h = 62 * s + items.Count * rowH + 12 * s;
            var r = new Rect(Screen.width / 2f - w / 2f, Screen.height / 2f - h / 2f, w, h);
            UiKit.Panel(r, new Color(Amber.r, Amber.g, Amber.b, 0.7f));
            UiKit.Header(new Rect(r.x + 18 * s, r.y + 12 * s, r.width - 36 * s, 26 * s), Loc.T(title), Amber, 16);
            Fill(new Rect(r.x + 18 * s, r.y + 44 * s, r.width - 36 * s, 1 * s), new Color(Amber.r, Amber.g, Amber.b, 0.3f));
            DrawList(items, r.x + 18 * s, r.y + 52 * s, r.width - 36 * s, s, centered: false);
        }

        void DrawList(List<Item> items, float x, float y, float w, float s, bool centered)
        {
            float rowH = 26 * s;
            var e = Event.current;
            var txt = UiKit.St(13, centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, true);
            var val = UiKit.St(12, TextAnchor.MiddleRight, true);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var row = new Rect(x, y + i * rowH, w, rowH - 4 * s);
                bool hot = i == sel;
                if (row.Contains(e.mousePosition) && (e.type == EventType.MouseMove || e.type == EventType.MouseDown)) { if (sel != i) sel = i; hot = true; }
                if (hot)
                {
                    Fill(row, new Color(Pink.r, Pink.g, Pink.b, 0.14f));
                    Fill(new Rect(row.x, row.y, 3 * s, row.height), Pink);
                    Fill(new Rect(row.xMax - 3 * s, row.y, 3 * s, row.height), new Color(Pink.r, Pink.g, Pink.b, 0.5f));
                }
                string label = Loc.T(it.label());
                UiKit.Text(new Rect(row.x + 12 * s, row.y, row.width - 24 * s, row.height), hot && centered ? $"›  {label}  ‹" : label, txt, hot ? Color.white : Ink);
                if (it.slider != null)
                {
                    // 数值条：10 小格，像电量格
                    var bar = new Rect(row.x + row.width * 0.5f, row.y + row.height / 2f - 4 * s, row.width * 0.34f, 8 * s);
                    float v = it.slider(), cw = (bar.width - 9 * 2 * s) / 10f;
                    for (int k = 0; k < 10; k++)
                    {
                        var c = new Rect(bar.x + k * (cw + 2 * s), bar.y, cw, bar.height);
                        float f = Mathf.Clamp01(v * 10f - k);
                        Fill(c, new Color(0.18f, 0.14f, 0.17f));
                        if (f > 0f) Fill(new Rect(c.x, c.y, c.width * f, c.height), hot ? Pink : Amber);
                    }
                    UiKit.Text(new Rect(bar.xMax, row.y, row.xMax - bar.xMax - 8 * s, row.height), it.value(), val, Ink);
                    var hit = new Rect(bar.x - 6 * s, row.y, bar.width + 12 * s, row.height);
                    if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && hit.Contains(e.mousePosition))
                    { it.setSlider((e.mousePosition.x - bar.x) / bar.width); e.Use(); }
                }
                else if (it.value != null)
                    UiKit.Text(new Rect(row.x, row.y, row.width - 10 * s, row.height), "‹ " + Loc.T(it.value()) + " ›", val, hot ? Pink : Amber);
                if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
                {
                    sel = i;
                    if (it.ok != null) { Sfx.Play("armor_regen", 0.8f); it.ok(); }
                    else if (it.lr != null) it.lr(1);
                    e.Use();
                    return;                                  // 菜单可能已经换了一页
                }
            }
        }

        void DrawControls(List<Item> items, float s)
        {
            float rowH = 17 * s, w = 560 * s;
            float h = 64 * s + ControlRows.Length * rowH + 44 * s;
            var r = new Rect(Screen.width / 2f - w / 2f, Screen.height / 2f - h / 2f, w, h);
            UiKit.Panel(r, new Color(Amber.r, Amber.g, Amber.b, 0.7f));
            UiKit.Header(new Rect(r.x + 18 * s, r.y + 12 * s, 260 * s, 26 * s), Loc.T("CONTROLS"), Amber, 16);
            float cAct = r.x + 30 * s, cKb = r.x + 250 * s, cPad = r.x + 420 * s;
            var colSt = UiKit.St(8, TextAnchor.MiddleLeft, true);
            UiKit.Text(new Rect(cKb, r.y + 18 * s, 160 * s, 16 * s), Loc.T("Keyboard & Mouse"), colSt, Dim);
            UiKit.Text(new Rect(cPad, r.y + 18 * s, 120 * s, 16 * s), Loc.T("Gamepad"), colSt, Dim);
            Fill(new Rect(r.x + 18 * s, r.y + 44 * s, r.width - 36 * s, 1 * s), new Color(Amber.r, Amber.g, Amber.b, 0.3f));

            float y = r.y + 52 * s;
            GUIStyle act = UiKit.St(9.5f), sec = UiKit.St(8, TextAnchor.MiddleLeft, true);
            foreach (var row in ControlRows)
            {
                if (row.Length == 1)                                   // 分组标题
                {
                    Fill(new Rect(r.x + 18 * s, y + rowH / 2f - 1 * s, 6 * s, 2 * s), Pink);
                    UiKit.Text(new Rect(r.x + 28 * s, y, 200 * s, rowH), Loc.T(row[0]).ToUpperInvariant(), sec, Pink);
                }
                else
                {
                    bool skill = row[1] == "C";                          // 技能这一行亮一点
                    UiKit.Text(new Rect(cAct, y, 215 * s, rowH), Loc.T(row[0]), act, skill ? Color.white : Ink);
                    UiKit.Keys(cKb, y + 1 * s, row[1], Amber, 8);
                    if (row[2].Length > 0) UiKit.Keys(cPad, y + 1 * s, row[2], Amber, 8);
                }
                y += rowH;
            }
            DrawList(items, r.x + 18 * s, r.yMax - 36 * s, r.width - 36 * s, s, centered: true);
        }

        // ---------------------------------------------------------------- 开始页面
        void DrawTitleBackdrop(float s)
        {
            float a = Mathf.Clamp01(titleT / 0.8f);
            float W = Screen.width, H = Screen.height;
            float t = Time.unscaledTime;
            var cv = Cover();
            if (cv != null)
            {
                // 封面：整张放进屏幕（不裁），比例不一样时两边或上下留黑；像素点采样；雨和瀑布已经画在帧里
                var tex = cv[Mathf.FloorToInt(t * CoverFps) % cv.Length];
                Fill(new Rect(0, 0, W, H), new Color(0.01f, 0.015f, 0.02f, 1f));
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(0, 0, W, H), tex, ScaleMode.ScaleToFit);
                // 标题字压在雾上：上半部分稍微压暗一点，下半部分保持原样
                for (int i = 0; i < 60; i++)                       // 分很多条画，过渡平滑，看不出一条条的色带
                    Fill(new Rect(0, H * 0.5f * i / 60f, W, H * 0.5f / 60f + 1), new Color(0.02f, 0.01f, 0.04f, 0.5f * (1f - i / 60f) * (1f - i / 60f)));
                // 菜单那一块再压暗一点，字看得清
                Fill(new Rect(W * 0.3f, H * 0.52f, W * 0.4f, H * 0.3f), new Color(0.02f, 0.01f, 0.04f, 0.35f));
            }
            else
            // 压暗后面冻住的街区：上面更黑，下面透一点霓虹
            for (int i = 0; i < 16; i++)
            {
                float k = i / 15f;
                Fill(new Rect(0, H * i / 16f, W, H / 16f + 1), new Color(0.03f, 0.015f, 0.05f, Mathf.Lerp(0.94f, 0.66f, k)));
            }
            // 雨：斜着落的细线（有封面时封面里已经有雨了）
            var rr = new System.Random(7);
            for (int i = 0; cv == null && i < 140; i++)
            {
                float sx = (float)rr.NextDouble(), sp = 0.6f + (float)rr.NextDouble() * 0.6f, ph = (float)rr.NextDouble();
                float yy = ((ph + t * sp * 0.9f) % 1f) * (H + 60 * s) - 30 * s;
                float xx = (sx * (W + 80 * s) - yy * 0.18f) % (W + 80 * s) - 40 * s;
                float len = (10 + (float)rr.NextDouble() * 16) * s;
                Fill(new Rect(xx, yy, Mathf.Max(1f, 1 * s), len), new Color(0.75f, 0.68f, 0.82f, 0.10f + 0.08f * (float)rr.NextDouble()));
            }
            // 扫描线
            for (float y = 0; y < H; y += 3 * s) Fill(new Rect(0, y, W, 1), new Color(0, 0, 0, cv != null ? 0.06f : 0.12f));

            // 标题：NEON（洋红）DRIFT（琥珀），5×7 像素字，像霓虹灯管；NEON 偶尔闪一下
            if (logoNeon == null) { logoNeon = Logo("NEON"); logoDrift = Logo("DRIFT"); }
            float px = Mathf.Round(9 * s);
            float wN = logoNeon.width * px, wD = logoDrift.width * px, gap = 4 * px;
            float lx = W / 2f - (wN + gap + wD) / 2f, ly = H * 0.2f;
            float flick = Mathf.PerlinNoise(t * 7f, 0.3f) > 0.78f && Mathf.Repeat(t, 5.3f) < 1.2f ? 0.35f : 1f;
            Neon(logoNeon, new Rect(lx, ly, wN, logoNeon.height * px), Pink, a * flick, px);
            Neon(logoDrift, new Rect(lx + wN + gap, ly, wD, logoDrift.height * px), Amber, a, px);
            // 中文名 + 副标题
            var cn = new GUIStyle(head) { fontSize = Mathf.RoundToInt(22 * s) };
            Text(new Rect(0, ly + logoNeon.height * px + 14 * s, W, 30 * s), "霓  虹  漂  流", cn, new Color(1f, 0.86f, 0.9f, 0.85f * a));
            Text(new Rect(0, ly + logoNeon.height * px + 44 * s, W, 20 * s), Loc.T("A cyberpunk roguelike. It never stops raining in the Flooded District."), UiKit.St(10, TextAnchor.MiddleCenter, false, true), new Color(0.8f, 0.74f, 0.78f, 0.8f * a));
            Text(new Rect(14 * s, H - 22 * s, 300 * s, 18 * s), "Demo build · v0.1", UiKit.St(8), Dim);
        }

        /// <summary>把一个词画成 5×7 像素字的贴图（每个笔画格 1 像素，用 Point 采样放大）。</summary>
        static Texture2D Logo(string word)
        {
            int w = word.Length * 6 - 1, h = 7;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int i = 0; i < word.Length; i++)
                if (LadderArt.Glyphs.TryGetValue(word[i], out var g))
                    for (int r = 0; r < 7; r++)
                        for (int c = 0; c < 5; c++)
                            if (g[r][c] == '#') px[(6 - r) * w + i * 6 + c] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        void Neon(Texture2D tex, Rect r, Color col, float a, float px)
        {
            var old = GUI.color;
            // 光晕：往四周错开画几层淡的
            for (int k = 3; k >= 1; k--)
            {
                GUI.color = new Color(col.r, col.g, col.b, 0.07f * a);
                float o = k * px * 0.45f;
                GUI.DrawTexture(new Rect(r.x - o, r.y, r.width, r.height), tex); GUI.DrawTexture(new Rect(r.x + o, r.y, r.width, r.height), tex);
                GUI.DrawTexture(new Rect(r.x, r.y - o, r.width, r.height), tex); GUI.DrawTexture(new Rect(r.x, r.y + o, r.width, r.height), tex);
            }
            GUI.color = new Color(col.r * 0.35f, col.g * 0.3f, col.b * 0.35f, a);       // 灯管背后的暗影
            GUI.DrawTexture(new Rect(r.x + px * 0.5f, r.y + px * 0.5f, r.width, r.height), tex);
            GUI.color = new Color(col.r, col.g, col.b, a);
            GUI.DrawTexture(r, tex);
            GUI.color = new Color(1f, 1f, 1f, 0.35f * a);                                // 灯管中心发白
            GUI.DrawTexture(new Rect(r.x + px * 0.3f, r.y + px * 0.3f, r.width - px * 0.6f, r.height - px * 0.6f), tex);
            GUI.color = old;
        }

        // ---------------------------------------------------------------- 小工具
        static void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o; }
        static void Text(Rect r, string text, GUIStyle st, Color c)
        {
            var o = st.normal.textColor; st.normal.textColor = c; GUI.Label(r, text, st); st.normal.textColor = o;
        }
    }
}
