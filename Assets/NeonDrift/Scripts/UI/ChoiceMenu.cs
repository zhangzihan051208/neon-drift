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
            string p = Path.Combine(Application.streamingAssetsPath, "Channel", "action_" + id + ".png");
            if (!File.Exists(p)) p = Path.Combine(Application.streamingAssetsPath, "Channel", "poster_" + id + ".png");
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
            m.live = ai < 0 ? LivePortrait.Get("clinic") : null;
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

        // 卡片绘制和鼠标命中共用布局，窄屏优先给文字留宽。
        float CardsX(float s) => Mathf.Min(424*s,Screen.width*.475f);
        Rect CardRect(int i,float s)
        {
            float x=CardsX(s);
            float width=Mathf.Min(Screen.width-x-34*s,520*s);
            return new Rect(x+(sel==i?0:9*s),(154+i*98)*s,width,86*s);
        }

        void OnGUI()
        {
            if (!open || opts == null) return;
            GUI.depth=-200;
            float s=UiKit.S, x=CardsX(s), h=Screen.height;
            var old=GUI.matrix;
            var back=new Color(.047f,.045f,.074f);
            UiKit.Fill(new Rect(0,0,Screen.width,h),back);
            float split=x-42*s;
            float shift=(1-Ease(t/.28f))*split;
            Texture art=live!=null?live.Render(Vector2.zero):poster;
            if(art!=null)
            {
                float width=split+32*s;
                GUI.DrawTexture(new Rect(-shift,0,width,h),art,live==null?ScaleMode.ScaleAndCrop:ScaleMode.ScaleToFit,true);
            }
            // 切边顺着海报动作线，色条在文字区外。
            GUIUtility.RotateAroundPivot(5f,new Vector2(split,h*.5f));
            UiKit.Fill(new Rect(split,-h*.1f,Screen.width,h*1.2f),back);
            UiKit.Fill(new Rect(split-6*s,-h*.1f,6*s,h*1.2f),col);
            UiKit.Fill(new Rect(split+3*s,-h*.1f,s,h*1.2f),PaperC);
            GUI.matrix=old;
            var first=CardRect(0,s);
            float w=first.width;
            UiKit.Fill(new Rect(x,37*s,21*s,3*s),col);
            UiKit.Text(new Rect(x+28*s,30*s,w,16*s),kicker,UiKit.St(10,TextAnchor.MiddleLeft,true),col,false);
            UiKit.Text(new Rect(x,49*s,w,44*s),title,UiKit.St(29,TextAnchor.MiddleLeft,true),PaperC,false);
            UiKit.Text(new Rect(x,99*s,w,39*s),quote,UiKit.St(12,TextAnchor.UpperLeft,false,true),new Color(.81f,.79f,.84f),false);
            for(int i=0;i<opts.Count;i++) Card(i,s,GameRoot.I?.Player);
            UiKit.Fill(new Rect(x,467*s,w,s),new Color(1,1,1,.17f));
            UiKit.Text(new Rect(x,483*s,100*s,18*s),$"{sel+1:00}  /  {opts.Count:00}",UiKit.St(10,TextAnchor.MiddleLeft,true),col,false);
            UiKit.Hints(x+w,485*s,UiKit.Pad ? new[] { ("D-Pad↑ D-Pad↓", Loc.T("Select")), ("A", Loc.T("Confirm")) }
                : new[] { ("W S", Loc.T("Select")), ("E", Loc.T("Confirm")) });
        }

        void Card(int i,float s,PlayerController p)
        {
            var b=opts[i];
            bool on=i==sel;
            var r=CardRect(i,s);
            r.x+=(1-Ease((t-i*.045f)/.21f))*Screen.width;
            var highlight=b.ai>=0?col:Buffs.GroupColor[(int)b.group];
            Color ink=on?InkC:PaperC;
            if(on) UiKit.Fill(new Rect(r.x+4*s,r.y+4*s,r.width,r.height),highlight);
            UiKit.Fill(r,on?Color.Lerp(PaperC,highlight,picking ? .28f : 0):new Color(.104f,.1f,.14f));
            float rail=Mathf.Min(58*s,r.width*.16f);
            UiKit.Text(new Rect(r.x,r.y,rail,r.height), (i+1).ToString("00"),UiKit.St(20,TextAnchor.MiddleCenter,true),on?InkC:highlight,false);
            UiKit.Fill(new Rect(r.x+rail,r.y+14*s,s,58*s),new Color(ink.r,ink.g,ink.b,.21f));
            float left=r.x+rail+14*s, width=r.xMax-left-12*s;
            var tag=Loc.T(b.ai>=0?b.slot:Buffs.GroupName[(int)b.group]);
            UiKit.Text(new Rect(left,r.y+8*s,width,14*s),tag,UiKit.St(9,TextAnchor.MiddleLeft,true),on?InkC:highlight,false);
            int n=p!=null?p.N(b.id):0;
            UiKit.Text(new Rect(left,r.y+8*s,width,14*s),n==0?Loc.T("NEW"):$"Lv {n} → {n+1}",UiKit.St(9,TextAnchor.MiddleRight,true),ink,false);
            UiKit.Text(new Rect(left,r.y+22*s,width,24*s),Loc.T(Short(b.name)),UiKit.St(16,TextAnchor.MiddleLeft,true),ink,false);
            string desc=Loc.T(b.desc);
            var style=UiKit.St(10.5f,TextAnchor.UpperLeft,false,true);
            if(style.CalcHeight(new GUIContent(desc),width)>33*s) style=UiKit.St(9,TextAnchor.UpperLeft,false,true);
            UiKit.Text(new Rect(left,r.y+49*s,width,34*s),desc,style,on?new Color(.16f,.14f,.2f):new Color(.8f,.78f,.84f),false);
        }
        static string Short(string name)
        {
            int c = name.IndexOf(": ", StringComparison.Ordinal);
            return c > 0 && c < 20 ? name.Substring(c + 2) : name;
        }
    }
}
