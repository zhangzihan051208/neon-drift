using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 三选一的选择页面（参考《哈迪斯》的恩赐界面，画风参考《女神异闻录 5》）：
    ///   左边  这个 AI 的 Live2D 式分层立绘（LivePortrait：呼吸、歪头、头发飘、眨眼、视差），没有就用静态海报（StreamingAssets/Channel/poster_&lt;id&gt;.png，Tools/poster_gen.py 生成）；义体三选一用诊所的海报
    ///   背后  一条斜着切过屏幕的 AI 色带，压暗的画面
    ///   右边  标题、AI 的一句台词，三张斜着的选项卡：动作槽 / 分类、名字、效果、已有几级；选中的那张翻成白底黑字、往外顶出来，后面垫一块 AI 色
    /// 打开时游戏暂停；必须选一个才能关。键盘 ↑↓/WS + E/Enter/空格，1–3 直接选；手柄十字键/摇杆 + A；鼠标悬停 + 点击。
    /// </summary>
    public class ChoiceMenu : MonoBehaviour
    {
        static ChoiceMenu I;
        static float unblockAt;
        /// <summary>选择页面开着（或刚关上那一下）：玩家不响应输入、不能暂停。</summary>
        public static bool Blocking => (I != null && I.open) || Time.unscaledTime < unblockAt;

        bool open, picking;
        List<BuffDef> opts;
        Action<BuffDef> onPick;
        Texture2D poster;
        LivePortrait live;                                                    // Live2D 式分层立绘（有就用它，没有退回静态海报）
        Color col;
        string kicker, title, quote;
        int sel, ai;
        float t, pickT;
        Vector2 lastMouse;
        bool stickUp, stickDown;

        static readonly Dictionary<string, Texture2D> posters = new Dictionary<string, Texture2D>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { posters.Clear(); unblockAt = 0f; }      // 项目不重载脚本域：上一局的贴图已销毁
        static Texture2D Poster(string id)
        {
            if (posters.TryGetValue(id, out var tex)) return tex;
            string p = Path.Combine(Application.streamingAssetsPath, "Channel", "poster_" + id + ".png");
            tex = null;
            if (File.Exists(p))
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };   // 海报是 540×800 的插画，按比例缩放
                if (!tex.LoadImage(File.ReadAllBytes(p))) tex = null;
            }
            posters[id] = tex;
            return tex;
        }

        /// <summary>打开选择页面。ai ≥ 0：幽灵频道协议（用这个 AI 的海报和颜色）；ai = -1：义体三选一。</summary>
        public static void Show(List<BuffDef> options, int ai, Action<BuffDef> onPick)
        {
            if (options == null || options.Count == 0) return;
            if (I == null) I = new GameObject("[ChoiceMenu]").AddComponent<ChoiceMenu>();
            var m = I;
            m.opts = options; m.onPick = onPick; m.ai = ai; m.sel = 0; m.t = 0f; m.picking = false; m.open = true;
            m.lastMouse = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
            if (ai >= 0)
            {
                m.poster = Poster(Protocols.AiId[ai]); m.col = Protocols.AiColor[ai];
                m.kicker = Loc.T("GHOST CHANNEL BREACH") + "  //  " + Loc.T(Protocols.AiName[ai]);
                m.title = Loc.T("Choose a protocol");
                string line = Loc.T(Protocols.AiLine[ai]);
                int cut = line.IndexOf('：'); if (cut < 0) cut = line.IndexOf(": ", StringComparison.Ordinal);
                m.quote = cut > 0 && cut < 20 ? line.Substring(cut + 1).TrimStart(' ', ':') : line;
            }
            else
            {
                m.poster = Poster("clinic"); m.col = Sprites.Hex("ffb347");
                m.kicker = Loc.T("Ripperdoc") + "  //  " + Loc.T("CYBERWARE");
                m.title = Loc.T("Choose an implant");
                m.quote = Loc.T("\"Pick one. Anesthetic is extra. Kidding.\"");
            }
            m.live = LivePortrait.Get(ai >= 0 ? Protocols.AiId[ai] : "clinic");
            m.live?.Restart();
            GreyboxHUD.Message("", 0f);                                     // 底下的提示 / AI 对话框收起来
            Sfx.Play("swap", 0.6f, null, 0f);
        }

        // ---------------------------------------------------------------- 输入
        void Update()
        {
            if (!open) return;
            t += Time.unscaledDeltaTime;
            if (picking)
            {
                pickT += Time.unscaledDeltaTime;
                if (pickT > 0.28f) Finish();
                return;
            }
            if (t < 0.3f) return;                                           // 刚打开：等卡片滑进来，免得碰到面板的那一下按键直接选了
            var kb = Keyboard.current; var gp = Gamepad.current;
            Vector2 st = gp != null ? gp.leftStick.ReadValue() : Vector2.zero;
            bool sU = st.y > 0.6f, sD = st.y < -0.6f;
            bool up = (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)) || (gp != null && gp.dpad.up.wasPressedThisFrame) || (sU && !stickUp);
            bool down = (kb != null && (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)) || (gp != null && gp.dpad.down.wasPressedThisFrame) || (sD && !stickDown);
            stickUp = sU; stickDown = sD;
            if (up) { sel = (sel + opts.Count - 1) % opts.Count; Sfx.Play("swap", 0.45f, null, 0f); }
            if (down) { sel = (sel + 1) % opts.Count; Sfx.Play("swap", 0.45f, null, 0f); }
            bool ok = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                   || (gp != null && gp.buttonSouth.wasPressedThisFrame);
            if (kb != null)
                for (int i = 0; i < opts.Count && i < 3; i++)
                    if ((i == 0 && kb.digit1Key.wasPressedThisFrame) || (i == 1 && kb.digit2Key.wasPressedThisFrame) || (i == 2 && kb.digit3Key.wasPressedThisFrame)) { sel = i; ok = true; }
            // 鼠标：动了才接管选中，点一下就选
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                Vector2 gui = new Vector2(mp.x, Screen.height - mp.y);
                int hit = -1;
                for (int i = 0; i < opts.Count; i++) if (CardRect(i, UiKit.S).Contains(gui)) hit = i;
                if ((mp - lastMouse).sqrMagnitude > 4f && hit >= 0 && hit != sel) { sel = hit; Sfx.Play("swap", 0.35f, null, 0f); }
                lastMouse = mp;
                if (mouse.leftButton.wasPressedThisFrame && hit >= 0) { sel = hit; ok = true; }
            }
            if (ok) { picking = true; pickT = 0f; Sfx.Play("buff", 1f, null, 0f); }
        }

        void Finish()
        {
            open = false; picking = false;
            unblockAt = Time.unscaledTime + 0.2f;
            Time.timeScale = 1f;
            var b = opts[sel]; opts = null;
            onPick?.Invoke(b);
        }

        /// <summary>自动截图用（AutoShot）：不选、直接关掉，不触发 onPick。</summary>
        public static void Dismiss()
        {
            if (I == null || !I.open) return;
            I.open = false; I.picking = false; I.opts = null;
            unblockAt = Time.unscaledTime + 0.2f;
            Time.timeScale = 1f;
        }

        void LateUpdate() { if (open) Time.timeScale = 0f; }             // 顿帧、慢动作结束时会把时间调回 1，这里每帧压回去

        // ---------------------------------------------------------------- 画面
        static float Ease(float x) { x = Mathf.Clamp01(x); return 1f - Mathf.Pow(1f - x, 3f); }
        static readonly Color InkC = new Color(0.047f, 0.04f, 0.055f), PaperC = new Color(0.965f, 0.94f, 0.91f);

        /// <summary>海报显示倍数（以 270×400 为一倍；图本身是 540×800，1080p 下正好一比一）：屏幕高度的 0.78，太宽再缩。</summary>
        const float FigureScale = 1.3f;                                 // 动态立绘相对原海报尺寸的放大倍数
        static float PosterPs(float s)
        {
            float ps = Screen.height * 0.78f / 400f;
            if (270 * ps > Screen.width * 0.42f) ps = Screen.width * 0.42f / 270f;
            return ps;
        }
        float CardsX(float s) => 46 * s + 270 * PosterPs(s) + 50 * s;

        Rect CardRect(int i, float s)
        {
            float x = CardsX(s), w = Mathf.Min(500 * s, Screen.width - x - 40 * s), h = 76 * s, gap = 16 * s;
            float total = opts.Count * h + (opts.Count - 1) * gap;
            float y0 = Screen.height * 0.5f - total * 0.5f + 34 * s;
            return new Rect(x + i * 10 * s, y0 + i * (h + gap), w, h);          // 一张比一张往右错一点，像台阶
        }

        void OnGUI()
        {
            if (!open || opts == null) return;
            GUI.depth = -200;
            float s = UiKit.S;
            float a = Ease(t / 0.2f);
            var m0 = GUI.matrix;

            // 压暗 + 斜切过屏幕的色带（上下各一道黑白细线）
            UiKit.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.015f, 0.03f, 0.74f * a));
            float bandIn = Ease((t - 0.02f) / 0.25f);
            var c0 = new Vector2(Screen.width * 0.55f, Screen.height * 0.56f);
            GUIUtility.RotateAroundPivot(-11f, c0);
            float bw = Screen.width * 1.8f, bh = 210 * s;
            float bx = c0.x - bw / 2 + (1f - bandIn) * Screen.width;
            UiKit.Fill(new Rect(bx, c0.y - bh / 2 - 14 * s, bw, 6 * s), new Color(PaperC.r, PaperC.g, PaperC.b, 0.9f * a));
            UiKit.Fill(new Rect(bx, c0.y - bh / 2, bw, bh), new Color(col.r, col.g, col.b, 0.9f * a));
            UiKit.Fill(new Rect(bx, c0.y + bh / 2, bw, 22 * s), new Color(InkC.r, InkC.g, InkC.b, 0.95f * a));
            // 色带上的网点（一排排小方块，越往右越密）
            for (int r = 0; r < 5; r++)
                for (int k = 0; k < 60; k++)
                {
                    float q = k / 60f, sz = (1.5f + 3.5f * q) * s;
                    UiKit.Fill(new Rect(bx + bw * 0.5f + k * 12 * s, c0.y - bh / 2 + 14 * s + r * 12 * s, sz, sz), new Color(InkC.r, InkC.g, InkC.b, 0.35f * a));
                }
            GUI.matrix = m0;

            // 海报：从左边滑进来，歪一点，后面一块黑影。有分层立绘就画动起来的那张（跟着鼠标有一点视差）
            if (poster != null || live != null)
            {
                Texture tex = poster;
                if (live != null)
                {
                    Vector2 par = Vector2.zero;
                    if (Mouse.current != null && !UiKit.Pad)
                    {
                        var mp = Mouse.current.position.ReadValue();
                        par = new Vector2(Mathf.Clamp(mp.x / Screen.width * 2f - 1f, -1f, 1f), Mathf.Clamp(1f - mp.y / Screen.height * 2f, -1f, 1f));
                    }
                    tex = live.Render(par);
                }
                // 动态立绘是透明底的形象，画大一点（1.3 倍），中心对着原来海报的位置；卡片的位置不变，叠一点没关系（卡片画在上面）
                float ps0 = PosterPs(s), ps = ps0 * (live != null ? FigureScale : 1f);
                float pw = 270 * ps, ph = 400 * ps;
                float slide = Ease((t - 0.05f) / 0.3f);
                float px0 = Mathf.Max(8 * s, 46 * s + 270 * ps0 * 0.5f - pw * 0.5f), py0 = Screen.height * 0.5f - ph * (live != null ? 0.47f : 0.5f);
                var pr = new Rect(px0 - (1f - slide) * (pw + 80 * s), py0, pw, ph);
                GUIUtility.RotateAroundPivot(-4f, pr.center);
                // 静态海报是一张方图，后面垫一块黑影；动态立绘是透明底的形象，不加框不垫底
                if (live == null) UiKit.Fill(new Rect(pr.x + 10 * s, pr.y + 10 * s, pr.width, pr.height), new Color(InkC.r, InkC.g, InkC.b, 0.9f * a));
                if (Event.current.type == EventType.Repaint) GUI.DrawTexture(pr, tex, ScaleMode.StretchToFill, live != null);
                GUI.matrix = m0;
            }

            // 标题区：一行小字（频道 // AI 名）、大标题（白字黑底斜块）、一句台词
            float cx = CardsX(s);
            float hy = CardRect(0, s).y - 104 * s;
            float tin = Ease((t - 0.08f) / 0.25f);
            GUIUtility.RotateAroundPivot(-4f, new Vector2(cx, hy + 40 * s));
            var ks = UiKit.St(10, TextAnchor.MiddleLeft, true);
            UiKit.Fill(new Rect(cx - 6 * s + (1 - tin) * 300 * s, hy, UiKit.Width(kicker, ks) + 20 * s, 18 * s), new Color(col.r, col.g, col.b, a));
            UiKit.Text(new Rect(cx + 4 * s + (1 - tin) * 300 * s, hy, 600 * s, 18 * s), kicker, ks, InkC, false);
            var ts = UiKit.St(26, TextAnchor.MiddleLeft, true);
            float tw = UiKit.Width(title, ts) + 30 * s;
            UiKit.Fill(new Rect(cx + 6 * s + (1 - tin) * 400 * s, hy + 26 * s, tw, 42 * s), new Color(col.r, col.g, col.b, a));
            UiKit.Fill(new Rect(cx + (1 - tin) * 400 * s, hy + 20 * s, tw, 42 * s), new Color(InkC.r, InkC.g, InkC.b, a));
            UiKit.Text(new Rect(cx + 14 * s + (1 - tin) * 400 * s, hy + 20 * s, tw, 42 * s), title, ts, PaperC, false);
            GUI.matrix = m0;
            var qs = UiKit.St(10, TextAnchor.UpperLeft, false, true);
            UiKit.Text(new Rect(cx + 8 * s, hy + 68 * s, Mathf.Min(520 * s, Screen.width - cx - 40 * s), 30 * s), quote, qs, new Color(PaperC.r, PaperC.g, PaperC.b, 0.85f * tin));

            // 三张选项卡
            var p = GameRoot.I != null ? GameRoot.I.Player : null;
            for (int i = 0; i < opts.Count; i++) Card(i, s, p, m0);

            // 底部按键提示
            UiKit.Hints(Screen.width - 16 * s, Screen.height - 24 * s,
                UiKit.Pad ? new[] { ("D-Pad↑ D-Pad↓", Loc.T("Select")), ("A", Loc.T("Confirm")) }
                          : new[] { ("W S", Loc.T("Select")), ("E", Loc.T("Confirm")) });
        }

        void Card(int i, float s, PlayerController p, Matrix4x4 m0)
        {
            var b = opts[i];
            bool on = i == sel;
            float slide = Ease((t - 0.12f - i * 0.06f) / 0.28f);
            var r = CardRect(i, s);
            r.x += (1f - slide) * (Screen.width - r.x + 40 * s);
            if (on) r.x -= 14 * s;
            float flash = picking && on ? Mathf.PingPong(pickT * 14f, 1f) : 0f;
            float fade = picking && !on ? Mathf.Clamp01(1f - pickT / 0.2f) : 1f;
            GUIUtility.RotateAroundPivot(-3f, r.center);
            Color chipCol = b.ai >= 0 ? col : Buffs.GroupColor[(int)b.group];
            if (on)
            {
                UiKit.Fill(new Rect(r.x + 12 * s, r.y + 9 * s, r.width, r.height), new Color(col.r, col.g, col.b, fade));           // 后面垫一块 AI 色
                UiKit.Fill(r, Color.Lerp(PaperC, Color.white, flash));
                UiKit.Fill(new Rect(r.x - 18 * s, r.center.y - 8 * s, 12 * s, 16 * s), InkC);                                         // 左边一个黑色指针
                UiKit.Fill(new Rect(r.x - 26 * s, r.center.y - 4 * s, 8 * s, 8 * s), col);
            }
            else
            {
                UiKit.Fill(r, new Color(InkC.r, InkC.g, InkC.b, 0.92f * fade));
                UiKit.Fill(new Rect(r.x, r.y, 6 * s, r.height), new Color(chipCol.r, chipCol.g, chipCol.b, fade));
                UiKit.Outline(r, new Color(PaperC.r, PaperC.g, PaperC.b, 0.25f * fade), Mathf.Max(1f, s));
            }
            Color txt = on ? InkC : new Color(PaperC.r, PaperC.g, PaperC.b, fade), sub = on ? new Color(0.22f, 0.2f, 0.24f) : new Color(UiKit.Ink.r, UiKit.Ink.g, UiKit.Ink.b, 0.8f * fade);
            // 左上：动作槽 / 分类的小标签
            string tag = Loc.T(b.ai >= 0 ? b.slot : Buffs.GroupName[(int)b.group]);
            var cs = UiKit.St(8, TextAnchor.MiddleCenter, true);
            float cw = UiKit.Width(tag, cs) + 12 * s;
            UiKit.Fill(new Rect(r.x + 16 * s, r.y + 9 * s, cw, 14 * s), on ? InkC : new Color(chipCol.r, chipCol.g, chipCol.b, fade));
            UiKit.Text(new Rect(r.x + 16 * s, r.y + 9 * s, cw, 14 * s), tag, cs, on ? chipCol : InkC, false);
            // 右上：等级（新的 / Lv n → n+1）
            int n = p != null ? p.N(b.id) : 0;
            string lv = n == 0 ? Loc.T("NEW") : $"Lv {n} → {n + 1}";
            var ls = UiKit.St(9, TextAnchor.MiddleRight, true);
            UiKit.Text(new Rect(r.xMax - 140 * s, r.y + 8 * s, 128 * s, 16 * s), lv, ls, n == 0 ? (on ? InkC : chipCol) : txt, false);
            // 名字（协议名去掉「AI 名：」前缀）+ 效果
            string name = Loc.T(Short(b.name));
            UiKit.Text(new Rect(r.x + 16 * s, r.y + 25 * s, r.width - 32 * s, 22 * s), name, UiKit.St(15, TextAnchor.MiddleLeft, true), txt, !on);
            UiKit.Text(new Rect(r.x + 16 * s, r.y + 48 * s, r.width - 32 * s, 26 * s), Loc.T(b.desc), UiKit.St(9, TextAnchor.UpperLeft, false, true), sub, false);
            // 1/2/3 小角标
            UiKit.Text(new Rect(r.xMax - 22 * s, r.yMax - 18 * s, 14 * s, 14 * s), (i + 1).ToString(), UiKit.St(8, TextAnchor.MiddleCenter, true), on ? new Color(0.4f, 0.38f, 0.42f) : new Color(1f, 1f, 1f, 0.3f * fade), false);
            GUI.matrix = m0;
        }

        static string Short(string name)
        {
            int c = name.IndexOf(": ", StringComparison.Ordinal);
            return c > 0 && c < 20 ? name.Substring(c + 2) : name;
        }
    }
}
