using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 对话页面（AI 登场剧情用，见 AiDebut）：左边 AI 的 Live2D 式立绘（LivePortrait，透明底），右边零的立绘（StreamingAssets/Channel/zero_talk.png），
    /// 下面一个对话框，一句一句打字出来。正在说话的一方亮、往前一点，另一方压暗。
    /// 打开时游戏暂停。E / 空格 / 回车 / 鼠标左键 / 手柄 A：下一句（字没打完就先补全）；Esc / 手柄 B：跳过整段。
    /// </summary>
    public class DialogueScene : MonoBehaviour
    {
        static DialogueScene I;
        static float unblockAt;
        static Texture2D zeroTex;
        static Material maskMat;
        static Material MaskMat { get { if (maskMat == null) { var sh = Shader.Find("Hidden/NeonDrift/LiveMask"); if (sh != null) maskMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave }; } return maskMat; } }
        public static bool Blocking => (I != null && I.open) || Time.unscaledTime < unblockAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { zeroTex = null; maskMat = null; gradTex = null; dotTex = null; scanTex = null; unblockAt = 0f; }   // 项目不重载脚本域：上一局的贴图已销毁

        bool open;
        AiDebut.Debut d;
        LivePortrait live;
        Action onDone;
        int line;
        float t, lineT;

        /// <summary>播一个 AI 的登场剧情。没有对白数据就返回 false（调用的地方退回原来的一句台词）。</summary>
        public static bool PlayDebut(string id, Action done)
        {
            var d = AiDebut.Get(id);
            if (d == null || d.lines == null || d.lines.Length == 0) return false;
            if (I == null) I = new GameObject("[DialogueScene]").AddComponent<DialogueScene>();
            var m = I;
            m.d = d; m.onDone = done; m.line = 0; m.t = 0f; m.lineT = 0f; m.open = true;
            m.live = LivePortrait.Get(id); m.live?.Restart();
            if (zeroTex == null)
            {
                string p = Path.Combine(Application.streamingAssetsPath, "Channel", "zero_talk.png");
                if (File.Exists(p)) { zeroTex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; zeroTex.LoadImage(File.ReadAllBytes(p)); }
            }
            GreyboxHUD.Message("", 0f);
            Sfx.Play("swap", 0.6f, null, 0f);
            return true;
        }

        const float CharsPerSec = 42f;
        int Shown => Mathf.FloorToInt(lineT * CharsPerSec);
        string Cur => d.lines[line].Text;

        void Update()
        {
            if (!open) return;
            t += Time.unscaledDeltaTime; lineT += Time.unscaledDeltaTime;
            if (t < 0.35f) return;                                           // 刚打开：别把触发它的那下按键当成「下一句」
            var kb = Keyboard.current; var gp = Gamepad.current; var ms = Mouse.current;
            bool next = (kb != null && (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                     || (gp != null && gp.buttonSouth.wasPressedThisFrame) || (ms != null && ms.leftButton.wasPressedThisFrame);
            bool skip = (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.buttonEast.wasPressedThisFrame);
            if (skip) { Finish(); return; }
            if (!next) return;
            if (Shown < Cur.Length) { lineT = 999f; return; }               // 字没打完：先补全这一句
            line++; lineT = 0f;
            Sfx.Play("swap", 0.35f, null, 0f);
            if (line >= d.lines.Length) Finish();
        }

        void Finish()
        {
            open = false;
            unblockAt = Time.unscaledTime + 0.25f;
            Time.timeScale = 1f;
            var cb = onDone; onDone = null; cb?.Invoke();
        }

        void LateUpdate() { if (open) Time.timeScale = 0f; }

        static float Ease(float x) { x = Mathf.Clamp01(x); return 1f - Mathf.Pow(1f - x, 3f); }

        // ---------------------------------------------------------------- 背景（P5 / P3R 式的分层构图，全部程序画）
        static Texture2D gradTex, dotTex, scanTex;
        /// <summary>横向渐变（左实右透）、半调网点（一格一个点）、扫描线（一明一暗）。</summary>
        static void MakeTextures()
        {
            if (gradTex != null) return;
            gradTex = new Texture2D(256, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < 256; x++) { float u = x / 255f; gradTex.SetPixel(x, 0, new Color(1f, 1f, 1f, Mathf.Clamp01(1.15f - u * 1.1f))); }
            gradTex.Apply();
            dotTex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) { float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(8f, 8f)); dotTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(3.6f - d))); }
            dotTex.Apply();
            scanTex = new Texture2D(1, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            scanTex.SetPixel(0, 0, new Color(0, 0, 0, 0.12f)); scanTex.SetPixel(0, 1, new Color(0, 0, 0, 0f)); scanTex.SetPixel(0, 2, new Color(0, 0, 0, 0f)); scanTex.SetPixel(0, 3, new Color(0, 0, 0, 0f));
            scanTex.Apply();
        }

        /// <summary>半调网点：一块矩形里铺点，点从 from 到 to 由大变小（用整块画多次叠出由密到疏）。</summary>
        static void Dots(Rect r, Color c, float cell)
        {
            var o = GUI.color; GUI.color = c;
            GUI.DrawTextureWithTexCoords(r, dotTex, new Rect(0f, 0f, r.width / cell, r.height / cell));
            GUI.color = o;
        }

        void Background(float s, float a, Color col)
        {
            MakeTextures();
            float W = Screen.width, H = Screen.height;
            Color ink = new Color(0.025f, 0.018f, 0.035f);
            // 压暗：边缘更暗（四周叠一圈半透明黑）
            UiKit.Fill(new Rect(0, 0, W, H), new Color(ink.r, ink.g, ink.b, 0.78f * a));
            UiKit.Fill(new Rect(0, 0, W, H * 0.14f), new Color(0f, 0f, 0f, 0.7f * a));          // 顶上压得更暗：HUD 退下去，左上角的标签才干净
            UiKit.Fill(new Rect(0, H * 0.88f, W, H * 0.12f), new Color(0f, 0f, 0f, 0.35f * a));

            var m0 = GUI.matrix;
            float bandIn = Ease((t - 0.04f) / 0.35f);
            GUIUtility.RotateAroundPivot(-9f, new Vector2(W * 0.5f, H * 0.58f));
            float bx = -W * 0.2f, bw = W * 1.4f, by = H * 0.43f, bh = 150 * s;

            // 底层：一块更宽的深色带（AI 色压暗），给色带垫一层厚度
            UiKit.Fill(new Rect(bx, by - 26 * s, bw, bh + 52 * s), new Color(col.r * 0.22f, col.g * 0.18f, col.b * 0.22f, 0.9f * a));
            // 底层大字：AI 的英文名，超大号、很淡，沿着色带铺
            string big = d.name;
            var bst = UiKit.St(118, TextAnchor.MiddleLeft, true);
            float bigW = UiKit.Width(big, bst);
            float drift = Mathf.Repeat(t * 14f * s, bigW + 80 * s);
            for (float x = bx - drift; x < bx + bw; x += bigW + 80 * s)
                UiKit.Text(new Rect(x, by - 40 * s, bigW + 10 * s, bh + 80 * s), big, bst, new Color(1f, 1f, 1f, 0.13f * a), false);

            // 主色带：从 AI 这边往零那边渐隐（贴图横向渐变），长出来的动画
            var o = GUI.color;
            GUI.color = new Color(col.r, col.g, col.b, 0.92f * a);
            GUI.DrawTexture(new Rect(bx, by, bw * bandIn, bh), gradTex, ScaleMode.StretchToFill, true);
            GUI.color = o;
            // 渐隐的那一头铺半调网点，从色带的颜色过渡到暗处
            Dots(new Rect(bx + bw * 0.46f, by, bw * 0.3f * bandIn, bh), new Color(col.r, col.g, col.b, 0.55f * a), 9 * s);
            Dots(new Rect(bx + bw * 0.62f, by + 6 * s, bw * 0.22f * bandIn, bh - 12 * s), new Color(col.r, col.g, col.b, 0.3f * a), 13 * s);
            // 色带上沿的深色网点（P5 式的阴影）
            Dots(new Rect(bx, by, bw * 0.5f * bandIn, 26 * s), new Color(0f, 0f, 0f, 0.28f * a), 7 * s);
            // 一道缓慢扫过的高光
            float sw = Mathf.Repeat(t * 0.22f, 1.4f) - 0.2f;
            UiKit.Fill(new Rect(bx + bw * sw, by, 60 * s, bh), new Color(1f, 1f, 1f, 0.07f * a));
            UiKit.Fill(new Rect(bx + bw * sw + 70 * s, by, 14 * s, bh), new Color(1f, 1f, 1f, 0.05f * a));
            // 上下的细线：上面一白一黑，下面一道 AI 色、错开一点
            UiKit.Fill(new Rect(bx, by - 7 * s, bw * bandIn, 2 * s), new Color(1f, 1f, 1f, 0.85f * a));
            UiKit.Fill(new Rect(bx, by - 3 * s, bw * bandIn, 1 * s), new Color(0f, 0f, 0f, 0.9f * a));
            UiKit.Fill(new Rect(bx + 40 * s, by + bh + 5 * s, bw * bandIn, 2 * s), new Color(col.r, col.g, col.b, 0.7f * a));
            UiKit.Fill(new Rect(bx + 40 * s, by + bh + 10 * s, bw * 0.55f * bandIn, 1 * s), new Color(1f, 1f, 1f, 0.35f * a));
            // 色带边上偶尔闪的故障小块（每 0.12 秒换一组）
            var rng = new System.Random(Mathf.FloorToInt(t * 8.3f));
            for (int i = 0; i < 5; i++)
            {
                if (rng.NextDouble() < 0.45) continue;
                float gx = bx + W * 0.2f + (float)rng.NextDouble() * W * 0.9f, gy = by + (rng.NextDouble() < 0.5 ? -18 * s : bh + 14 * s) + (float)rng.NextDouble() * 10 * s;
                float gw = (12 + (float)rng.NextDouble() * 60) * s, gh = (2 + (float)rng.NextDouble() * 5) * s;
                UiKit.Fill(new Rect(gx, gy, gw, gh), i % 2 == 0 ? new Color(col.r, col.g, col.b, 0.8f * a) : new Color(1f, 1f, 1f, 0.6f * a));
            }
            GUI.matrix = m0;

            // 扫描线（很淡）
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, W, H), scanTex, new Rect(0f, 0f, 1f, H / (2f * Mathf.Max(1f, s))));
            // 左上角的小标签：频道 // 连接建立，前面一个闪的点
            float lx = 22 * s, ly = 18 * s;
            if (Mathf.Repeat(t, 1.1f) < 0.7f) UiKit.Fill(new Rect(lx, ly + 5 * s, 7 * s, 7 * s), new Color(col.r, col.g, col.b, a));
            UiKit.Text(new Rect(lx + 14 * s, ly, 400 * s, 18 * s), Loc.T("GHOST CHANNEL") + "  //  " + Loc.T("LINK ESTABLISHED"), UiKit.St(10, TextAnchor.MiddleLeft, true), new Color(1f, 1f, 1f, 0.75f * a));
            UiKit.Fill(new Rect(lx + 14 * s, ly + 20 * s, 150 * s, 1 * s), new Color(col.r, col.g, col.b, 0.8f * a));
        }

        void OnGUI()
        {
            if (!open || d == null) return;
            GUI.depth = -210;
            float s = UiKit.S, a = Ease(t / 0.25f);
            bool aiTalks = line < d.lines.Length && d.lines[line].who != "zero";
            Color col = d.Col;
            var m0 = GUI.matrix;

            Background(s, a, col);
            GUI.matrix = m0;

            // 两边的立绘：说话的一方亮、往前；另一方压暗、往下沉一点
            if (Event.current.type == EventType.Repaint)
            {
                float hgt = Screen.height * 0.92f;
                if (live != null)
                {
                    // AI 和零一样大：人物（剪影范围）占屏高 90%，底边贴着屏幕下沿，中心在左边 24%；离头最远的两侧碎片按椭圆淡掉
                    var tex = live.Render(Vector2.zero, false);            // 对话页面不要海报的标签和名字，名字在对话框上
                    Vector2 hc = live.HeadCenter, hr = live.HeadRadius;
                    var fig = live.FigureRect;
                    float k = Screen.height * 0.9f / fig.height, inX = Ease((t - 0.05f) / 0.35f);
                    float w = live.Width * k, h = live.Height * k;
                    var r = new Rect(Screen.width * 0.24f - (fig.center.x) * k - (1f - inX) * Screen.width * 0.3f, Screen.height * 1.0f - fig.yMax * k + (aiTalks ? 0f : 18 * s), w, h);
                    var mat = MaskMat;
                    Color tint = aiTalks ? new Color(1f, 1f, 1f, a) : new Color(0.42f, 0.38f, 0.45f, a);
                    if (mat != null)
                    {
                        mat.SetVector("_C", new Vector4(hc.x / live.Width, 1f - hc.y / live.Height, 0f, 0f));
                        mat.SetVector("_R", new Vector4(hr.x * 2.6f / live.Width, hr.y * 2.6f / live.Height, 9f, 0f));
                        mat.SetColor("_Tint", tint);
                        Graphics.DrawTexture(r, tex, mat);
                    }
                    else { GUI.color = tint; GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true); }
                }
                if (zeroTex != null)
                {
                    float zh = hgt * 0.98f, w = zh * zeroTex.width / zeroTex.height, inX = Ease((t - 0.1f) / 0.35f);
                    float breath = 1f + 0.006f * Mathf.Sin(t * 1.7f);
                    var r = new Rect(Screen.width * 0.98f - w + (1f - inX) * w * 0.6f, Screen.height - zh * breath + (aiTalks ? 18 * s : 0f), w, zh * breath);
                    GUI.color = !aiTalks ? new Color(1f, 1f, 1f, a) : new Color(0.42f, 0.38f, 0.45f, a);
                    GUI.DrawTexture(r, zeroTex, ScaleMode.StretchToFill, true);
                }
                GUI.color = Color.white;
            }

            // 对话框
            if (line >= d.lines.Length) return;
            float bw = Mathf.Min(760 * s, Screen.width * 0.6f), bh = 112 * s;
            var box = new Rect(Screen.width * 0.5f - bw * 0.5f, Screen.height - bh - 26 * s, bw, bh);
            Color nameCol = aiTalks ? col : UiKit.Ink;
            UiKit.Panel(box, new Color(nameCol.r, nameCol.g, nameCol.b, 0.8f * a), new Color(0.03f, 0.02f, 0.04f, 0.93f * a));
            string who = aiTalks ? d.DisplayName : Loc.T("ZERO");
            var nst = UiKit.St(13, TextAnchor.MiddleLeft, true);
            float nw = UiKit.Width(who, nst) + 24 * s;
            var plate = new Rect(aiTalks ? box.x + 14 * s : box.xMax - nw - 14 * s, box.y - 15 * s, nw, 26 * s);
            UiKit.Fill(plate, new Color(nameCol.r, nameCol.g, nameCol.b, a));
            UiKit.Text(new Rect(plate.x + 12 * s, plate.y, plate.width, plate.height), who, nst, new Color(0.03f, 0.02f, 0.04f, a), false);
            string txt = Cur; int n = Mathf.Min(txt.Length, Shown);
            UiKit.Text(new Rect(box.x + 22 * s, box.y + 22 * s, box.width - 44 * s, box.height - 40 * s), txt.Substring(0, n), UiKit.St(13, TextAnchor.UpperLeft, false, true), new Color(UiKit.Ink.r, UiKit.Ink.g, UiKit.Ink.b, a));
            if (n >= txt.Length && Mathf.Repeat(t, 0.8f) < 0.5f)               // 这一句打完：右下角一个闪的小三角
                UiKit.Fill(new Rect(box.xMax - 20 * s, box.yMax - 18 * s, 8 * s, 8 * s), new Color(nameCol.r, nameCol.g, nameCol.b, a));
            UiKit.Hints(box.xMax, box.yMax + 6 * s, new[] { (UiKit.Pad ? "A" : "E", Loc.T("Next")), (UiKit.Pad ? "B" : "Esc", Loc.T("Skip")) }, 9f);
        }
    }
}
