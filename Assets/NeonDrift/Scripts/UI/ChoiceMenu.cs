using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 协议写在角色场景内的三块显示屏上。义体诊所保留分层立绘和卡片布局。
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
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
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
            if (HasScene)
            {
                var r=Display(i);
                r.xMin-=20*SceneScale;
                r.xMax+=20*SceneScale;
                r.yMin-=12*SceneScale;
                r.yMax+=12*SceneScale;
                return r;
            }
            float x=CardsX(s);
            float width=Mathf.Min(Screen.width-x-34*s,520*s);
            return new Rect(x+(sel==i?0:9*s),(154+i*98)*s,width,86*s);
        }

        void OnGUI()
        {
            if (!open || opts == null) return;
            GUI.depth=-200;
            if (HasScene) { DrawScene(); return; }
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
            string optionName=Loc.T(Short(b.name));
            UiKit.Text(new Rect(left,r.y+22*s,width,24*s),optionName,UiKit.FitLine(optionName,width,16,11),ink,false);
            string desc=Loc.T(b.desc);
            var style=UiKit.St(10.5f,TextAnchor.UpperLeft,false,true);
            if(style.CalcHeight(new GUIContent(desc),width)>33*s) style=UiKit.St(9,TextAnchor.UpperLeft,false,true);
            UiKit.Text(new Rect(left,r.y+49*s,width,34*s),desc,style,on?new Color(.16f,.14f,.2f):new Color(.8f,.78f,.84f),false);
        }
        // 每张 1672×941 原画中灯管的内沿。文字和点击范围共用同一投影。
        static readonly Rect[,] screens = {
            {new Rect(798,254,782,119),new Rect(798,427,782,119),new Rect(798,601,782,119)},
            {new Rect(826,271,737,110),new Rect(826,447,737,109),new Rect(826,620,737,110)},
            {new Rect(811,282,760,116),new Rect(811,448,760,115),new Rect(811,615,760,115)}
        };
        bool HasScene => ai>=0 && ai<screens.GetLength(0) && poster!=null && poster.width>poster.height;
        // 稍窄的窗口从角色外侧裁切，保留整组交互区。
        float SceneScale => Mathf.Min(Screen.height/941f,Screen.width/1370f);
        Rect CanvasRect
        {
            get
            {
                float k=SceneScale, dx=Screen.width-1672*k;
                return new Rect(dx<0?dx*.91f:dx*.5f,(Screen.height-941*k)/2,1672*k,941*k);
            }
        }
        Rect Display(int i)
        {
            var d=screens[ai,i];
            var frame=CanvasRect;
            return new Rect(frame.position+d.position*SceneScale,d.size*SceneScale);
        }

        static Texture2D shade, light, headerShade;
        static Texture2D HeaderShade()
        {
            if(headerShade!=null) return headerShade;
            headerShade=new Texture2D(128,64,TextureFormat.RGBA32,false)
                { wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear };
            for(int y=0;y<64;y++)
            for(int x=0;x<128;x++)
            {
                float a=Mathf.SmoothStep(0,1,x/20f)*Mathf.SmoothStep(0,1,(127-x)/37f)
                    *Mathf.SmoothStep(0,1,y/16f);
                headerShade.SetPixel(x,y,new Color(.012f,.008f,.026f,.76f*a));
            }
            headerShade.Apply(false,true);
            return headerShade;
        }
        static Texture2D Gradient(bool vertical)
        {
            Texture2D tex=vertical?shade:light;
            if(tex!=null) return tex;
            tex=new Texture2D(vertical?1:128,vertical?128:1,TextureFormat.RGBA32,false)
                { wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear };
            for(int i=0;i<128;i++)
            {
                float u=i/127f;
                float a=vertical?Mathf.SmoothStep(0,1,u):Mathf.Pow(1-u,1.8f);
                tex.SetPixel(vertical?0:i,vertical?i:0,new Color(1,1,1,a));
            }
            tex.Apply(false,true);
            if(vertical) shade=tex; else light=tex;
            return tex;
        }
        static void Wash(Rect r,Color color,bool vertical=false,bool reverse=false)
        {
            var old=GUI.color;
            GUI.color=color;
            GUI.DrawTextureWithTexCoords(r,Gradient(vertical),reverse?new Rect(0,1,1,-1):new Rect(0,0,1,1));
            GUI.color=old;
        }
        void DrawScene()
        {
            var frame=CanvasRect;
            float k=SceneScale, f=k/UiKit.S;
            var first=Display(0);
            float x=first.x, w=first.width;
            UiKit.Fill(new Rect(0,0,Screen.width,Screen.height),InkC);
            GUI.DrawTexture(frame,poster,ScaleMode.StretchToFill,false);
            var ink=new Color(.009f,.008f,.025f,.94f);
            Wash(new Rect(frame.x,frame.y,frame.width,246*k),ink,true);
            Wash(new Rect(frame.x,frame.yMax-188*k,frame.width,188*k),ink,true,true);
            GUI.DrawTexture(new Rect(x-161*k,frame.y,1010*k,228*k),HeaderShade());
            float y=frame.y+36*k;
            UiKit.Fill(new Rect(x,y+5*k,6*k,22*k),col);
            UiKit.Text(new Rect(x+20*k,y,w-20*k,32*k),kicker,UiKit.St(20*f,TextAnchor.MiddleLeft,true),Color.Lerp(col,Color.white,.4f));
            UiKit.Text(new Rect(x,y+31*k,w,76*k),title,UiKit.St(54*f,TextAnchor.MiddleLeft,true),Color.white);
            UiKit.Text(new Rect(x,y+111*k,w,64*k),quote,UiKit.St(22*f,TextAnchor.UpperLeft,false,true),Color.white);
            for(int i=0;i<opts.Count;i++) DrawDisplay(i,k,f);
            float bottom=frame.yMax-76*k;
            UiKit.Text(new Rect(x,bottom,125*k,34*k),$"{sel+1:00}  /  {opts.Count:00}",UiKit.St(19*f,TextAnchor.MiddleLeft,true),Color.white);
            for(int i=0;i<opts.Count;i++)
                UiKit.Fill(new Rect(x+(123+i*35)*k,bottom+15*k,28*k,5*k),sel==i?col:new Color(1,1,1,.4f));
            UiKit.Hints(x+w,bottom+4*k,UiKit.Pad ? new[] { ("D-Pad↑ D-Pad↓",Loc.T("Select")),("A",Loc.T("Confirm")) }
                : new[] { ("W S",Loc.T("Select")),("E",Loc.T("Confirm")) },17*f);
            if(t<.22f) UiKit.Fill(frame,new Color(0,0,0,1-Ease(t/.22f)));
        }

        void DrawDisplay(int i,float k,float f)
        {
            Rect r=Display(i);
            var b=opts[i];
            bool on=i==sel;
            var accent=Color.Lerp(col,Color.white,.27f);
            if(on)
            {
                float pulse=.43f+.045f*Mathf.Sin(t*3);
                // 聚焦时用角标再强调一次，按下确认后沿灯管底边走完一个短脉冲。
                float cut=14*k, thick=3*k;
                for(int pair=0;pair<2;pair++)
                {
                    float yy=pair==0?r.y+4*k:r.yMax-4*k-thick;
                    UiKit.Fill(new Rect(r.xMax-cut-5*k,yy,cut,thick),Color.white);
                    UiKit.Fill(new Rect(r.xMax-5*k-thick,pair==0?yy:yy-cut+thick,thick,cut),Color.white);
                }
                if(picking) UiKit.Fill(new Rect(r.x,r.yMax-3*k,r.width*Ease(pickT/.28f),3*k),Color.white);
                Wash(r,new Color(col.r,col.g,col.b,picking ? .62f : pulse));
                float scan=Mathf.Repeat(t*.39f,1);
                UiKit.Fill(new Rect(r.x+5*k,r.y+scan*(r.height-3*k),r.width-10*k,2*k),new Color(1,1,1,.105f));
                UiKit.Fill(new Rect(r.x+6*k,r.y+14*k,6*k,r.height-28*k),Color.white);
            }
            else UiKit.Fill(r,new Color(.01f,.01f,.024f,.28f));
            var fg=on?Color.white:new Color(.89f,.90f,.94f);
            UiKit.Text(new Rect(r.x+10*k,r.y,94*k,r.height),(i+1).ToString("00"),UiKit.St(37*f,TextAnchor.MiddleCenter,true),on?Color.white:accent);
            UiKit.Fill(new Rect(r.x+105*k,r.y+20*k,2*k,r.height-40*k),new Color(1,1,1,on ? .78f : .25f));
            float x=r.x+128*k,w=r.xMax-x-22*k;
            int n=GameRoot.I?.Player!=null?GameRoot.I.Player.N(b.id):0;
            string status=n>0?$"Lv {n} → {n+1}":Loc.T("NEW");
            string tag=Loc.T(b.ai>=0?b.slot:Buffs.GroupName[(int)b.group]);
            var row=new Rect(x,r.y+7*k,w,43*k);
            var label=UiKit.St(17*f,TextAnchor.MiddleRight,true);
            string meta=tag+"    /    "+status;
            string name=Loc.T(Short(b.name));
            float max=w-UiKit.Width(meta,label)-12*k;
            var heading=UiKit.FitLine(name,max,31*f,18*f);
            if(UiKit.Width(name,heading)>max)
            {
                // 很长的译名只保留等级标记，给名称让出类别占用的宽度。
                meta=status;
                max=w-UiKit.Width(meta,label)-12*k;
                heading=UiKit.FitLine(name,max,26*f,15*f);
            }
            UiKit.Text(row,meta,label,on?Color.white:accent,false);
            UiKit.Text(row,name,heading,fg,false);
            var desc=Loc.T(b.desc);
            var st=UiKit.St(21*f,TextAnchor.UpperLeft,false,true);
            if(st.CalcHeight(new GUIContent(desc),w)>54*k) st=UiKit.St(17*f,TextAnchor.UpperLeft,false,true);
            UiKit.Text(new Rect(x,r.y+52*k,w,r.height-54*k),desc,st,fg,false);
        }

        static string Short(string name)
        {
            int c = name.IndexOf(": ", StringComparison.Ordinal);
            return c > 0 && c < 20 ? name.Substring(c + 2) : name;
        }
    }
}
