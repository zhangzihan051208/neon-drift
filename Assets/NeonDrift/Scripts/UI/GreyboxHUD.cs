using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 战斗界面（IMGUI，画法在 UiKit）。布局：
    ///   左上  状态面板：生命格、护甲格、电量、闪移、RAM、信用点
    ///   右上  房间面板：区域、第几间、波次 / 剩几个；下面一排已拿到的增益
    ///   左下  当前装备圆盘、弹药、技能与负重
    ///   世界里  拾取物 / 能互动的东西的名字、换弹条、骇入选框、飘字；中下方的提示消息；转场黑幕
    /// </summary>
    public class GreyboxHUD : MonoBehaviour
    {
        static string msg = "";
        static float msgT;
        /// <summary>全屏黑幕（爬梯子转场用），0–1。</summary>
        public static float Fade;

        // 飘字（暴击、+1 子弹）：在世界坐标上往上飘、淡出
        class Pop { public Vector2 pos; public string text; public Color col; public float t; }
        static readonly List<Pop> pops = new List<Pop>();
        public static void Popup(Vector2 world, string text, Color col)
        {
            if (pops.Count > 30) pops.RemoveAt(0);
            pops.Add(new Pop { pos = world + new Vector2(Random.Range(-0.2f, 0.2f), 0f), text = text, col = col });
        }

        public static void Message(string text, float seconds)
        {
            msg = text;
            msgT = seconds;
            spkT = 0f;                                                                   // 新的提示顶掉 AI 对话框
        }

        // AI 对话框（幽灵频道入侵）：左边半身像，右边名字、台词、提示
        static Texture2D spkFace; static Color spkCol; static string spkName = "", spkLine = "", spkHint = "", spkTag = "GHOST CHANNEL BREACH";
        static float spkT, spkAge;
        public static void Speaker(Texture2D face, Color color, string name, string line, string hint, float seconds, string tag = "GHOST CHANNEL BREACH")
        {
            spkTag = tag;
            spkFace = face; spkCol = color; spkName = name; spkLine = line; spkHint = hint;
            spkT = seconds; spkAge = 0f; msgT = 0f;
        }

        static readonly Color Armor = new Color(0.86f, 0.80f, 0.62f), Reload = new Color(0.85f, 0.63f, 0.25f);

        void Update()
        {
            UiKit.TrackDevice();
            if (msgT > 0f) msgT -= Time.unscaledDeltaTime;
            if (spkT > 0f) { spkT -= Time.unscaledDeltaTime; spkAge += Time.unscaledDeltaTime; }
            for (int i = pops.Count - 1; i >= 0; i--) { pops[i].t += Time.unscaledDeltaTime; if (pops[i].t > 0.8f) pops.RemoveAt(i); }
        }

        void OnGUI()
        {
            var root = GameRoot.I;
            var p = root != null ? root.Player : null;
            if (p == null || Menus.OnTitle || ChoiceMenu.Blocking || DialogueScene.Blocking) return;                                     // 开始页面上不画 HUD
            float s = UiKit.S;
            var cam = Camera.main;

            if (cam != null) WorldLabels(p, cam, s);
            Vitals(p, s);
            RoomInfo(root, p, s);
            Dock(p, s);

            if (cam != null) Pops(cam, s);

            if (Fade > 0.001f) UiKit.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, Mathf.Clamp01(Fade)));
            if (root.FadingToBoss)
            {
                const string key = "Heading to Pump Station No. 4";
                string heading = T(key);
                // 旧语言包只有地名，仍沿用其中的泵站译名。
                if (Loc.Lang == "zh" && heading == key) heading = "前往 " + T("Pump Station No. 4");
                var line = new Rect(0f, Screen.height - 140 * s, Screen.width, 40 * s);
                UiKit.Text(line, heading, UiKit.St(12, TextAnchor.MiddleCenter, true), UiKit.Ink);
                return;
            }
            if (msgT > 0f && !string.IsNullOrEmpty(msg)) CenterMessage(s);
            if (spkT > 0f) SpeakerPanel(s);
        }

        static string T(string t) => Loc.T(t);

        // ---------------------------------------------------------------- 左上：状态
        void Vitals(PlayerController p, float s)
        {
            int hpN = Mathf.CeilToInt(p.Hp.max);
            float cw = 13 * s, gap = 2 * s;
            float ramEnd = 96 + 11 * (p.Hacker != null ? p.Hacker.MaxRam : 0);
            float w = Mathf.Max((ramEnd + 88) * s, 20 * s + hpN * (cw + gap) + 10 * s + p.MaxArmor * 11 * s + 16 * s);
            var r = new Rect(10 * s, 10 * s, w, 58 * s);
            bool danger = p.Hp.hp <= Mathf.Max(1f, hpN * .3f);
            var border = danger ? UiKit.Hp : new Color(.53f,.72f,.8f,.55f);
            UiKit.Panel(r, border, new Color(.023f,.038f,.064f,.88f));
            float x = r.x + 10 * s, y = r.y + 8 * s;

            // 生命 + 护甲（护甲正在恢复的那格按进度填）
            float hx = UiKit.Cells(x, y, hpN, p.Hp.hp, cw, 10 * s, gap, UiKit.Hp, new Color(0.28f, 0.08f, 0.11f, 0.9f));
            float armorVal = p.Armor + (p.Armor < p.MaxArmor ? p.ArmorProgress : 0f);
            UiKit.Cells(hx + 10 * s, y + 1 * s, p.MaxArmor, armorVal, 9 * s, 8 * s, 2 * s, Armor, new Color(0.2f, 0.18f, 0.14f, 0.9f));

            // 电量
            var ec = Loot.EnergyCol;
            y += 17 * s;
            UiKit.Text(new Rect(x, y - 3 * s, 40 * s, 12 * s), T("PWR"), UiKit.St(8, TextAnchor.MiddleLeft, true), ec);
            UiKit.Bar(new Rect(x + 28 * s, y, 120 * s, 5 * s), p.energy / p.maxEnergy, ec);
            UiKit.Text(new Rect(x + 154 * s, y - 4 * s, 40 * s, 13 * s), Mathf.FloorToInt(p.energy).ToString(), UiKit.St(9, TextAnchor.MiddleLeft, true), ec);

            // 闪移 + RAM + 信用点
            y += 13 * s;
            UiKit.Text(new Rect(x, y - 3 * s, 40 * s, 12 * s), T("DASH"), UiKit.St(8, TextAnchor.MiddleLeft, true), UiKit.Pink);
            UiKit.Bar(new Rect(x + 28 * s, y, 34 * s, 5 * s), p.DashReady, p.DashReady >= 1f ? UiKit.Pink : new Color(0.6f, 0.2f, 0.35f), false);
            if (p.Hacker != null)
            {
                var hk = p.Hacker;
                UiKit.Text(new Rect(x + 72 * s, y - 3 * s, 30 * s, 12 * s), "RAM", UiKit.St(8, TextAnchor.MiddleLeft, true), Hacker.HackCol);
                UiKit.Cells(x + 96 * s, y - 1 * s, hk.MaxRam, hk.Ram, 9 * s, 7 * s, 2 * s, Hacker.HackCol, new Color(0.22f, 0.06f, 0.15f, 0.9f));
            }
            UiKit.Text(new Rect(r.xMax - 73 * s, y - 6 * s, 63 * s, 16 * s), "₡ " + p.credits, UiKit.St(11, TextAnchor.MiddleRight, true), Loot.CreditCol);
        }

        // ---------------------------------------------------------------- 右上：房间、增益
        void RoomInfo(GameRoot root, PlayerController p, float s)
        {
            var room = root.Room;
            float right = Screen.width - 10 * s, y = 10 * s;
            if (room != null)
            {
                string kind = room.Kind == RoomKind.Shop ? "Black Market" : room.Kind == RoomKind.Event ? "Event" : room.Kind == RoomKind.Signal ? "Ghost Channel" : room.Kind == RoomKind.Boss ? "Pump Station No. 4" : "Combat";
                var r = new Rect(right - 222 * s, y, 222 * s, 47 * s);
                var edge = room.Cleared ? new Color(.41f,.93f,.81f) : UiKit.Amber;
                UiKit.Panel(r, new Color(edge.r, edge.g, edge.b, .58f), new Color(.023f,.038f,.064f,.88f));
                UiKit.Text(new Rect(r.x + 10 * s, r.y + 3 * s, r.width - 20 * s, 16 * s), T("FLOODED DISTRICT"), UiKit.St(11, TextAnchor.MiddleLeft, true), UiKit.Amber);
                UiKit.Text(new Rect(r.x + 10 * s, r.y + 3 * s, r.width - 20 * s, 16 * s), (room.Kind == RoomKind.Boss ? T("BOSS") : Loc.T("ROOM {0}/{1}", room.Index, WorldBuilder.Part1Rooms)), UiKit.St(9, TextAnchor.MiddleRight), UiKit.Ink);
                string state = room.Cleared ? T("CLEARED") : room.Kind == RoomKind.Boss ? T("DRAIN KING")
                             : room.WaveCount <= 0 || room.Wave <= 0 ? ""
                             : Loc.T("WAVE {0}/{1}", room.Wave, room.WaveCount) + "  ·  " + Loc.T("{0} LEFT", room.Alive);
                UiKit.Text(new Rect(r.x + 10 * s, r.y + 19 * s, r.width - 20 * s, 14 * s), T(kind), UiKit.St(9), UiKit.Ink);
                UiKit.Text(new Rect(r.x + 10 * s, r.y + 19 * s, r.width - 20 * s, 14 * s), state, UiKit.St(9, TextAnchor.MiddleRight, true), room.Cleared ? edge : UiKit.Ink);
                // 右上进度代表街区路线，波次仍用文字表示。最后一格留给泵站。
                int steps = WorldBuilder.Part1Rooms + 1;
                int at = room.Kind == RoomKind.Boss ? steps : Mathf.Clamp(room.Index, 1, steps - 1);
                float unit = (r.width - 17 * s) / steps;
                for (int j = 1; j <= steps; j++)
                {
                    bool here = j == at;
                    var tint = j < at ? new Color(.45f,.68f,.70f) : here ? edge : new Color(.24f,.27f,.32f);
                    UiKit.Fill(new Rect(r.x + 10*s + (j-1)*unit, r.y + (here ? 36 : 37)*s,
                        unit - 3*s, (here ? 4 : 2)*s), tint);
                }
                y = r.yMax + 6 * s;
            }

            // 已经拿到的增益：一排小牌子，从右往左排，放不下换行
            if (p.BuffStacks.Count == 0) return;
            var st = UiKit.St(8);
            float x = right, rowH = 14 * s, minX = Screen.width - 330 * s;
            foreach (var kv in p.BuffStacks)
            {
                var b = Buffs.Get(kv.Key);
                if (b == null) continue;
                string t = T(b.name) + (kv.Value > 1 ? " ×" + kv.Value : "");
                float w = UiKit.Width(t, st) + 12 * s;
                if (x - w < minX) { x = right; y += rowH + 3 * s; }
                x -= w;
                var r = new Rect(x, y, w, rowH);
                UiKit.Fill(r, new Color(0.06f, 0.045f, 0.06f, 0.82f));
                UiKit.Fill(new Rect(r.x, r.y, 2 * s, r.height), UiKit.Amber);
                UiKit.Text(new Rect(r.x + 6 * s, r.y, r.width - 6 * s, r.height), t, st, UiKit.Ink);
                x -= 4 * s;
            }
        }

        // ---------------------------------------------------------------- 左下：武器栏
        void Dock(PlayerController p, float s)
        {
            var w=p.InHand;
            if(w==null) return;
            bool melee=w==p.MeleeWeapon;
            var color=w.signature?Weapons.SignatureCol:Weapons.RarityColor[(int)w.rarity];
            float x=16*s, y=Screen.height-97*s;
            var disk=new Rect(x,y,66*s,66*s);
            int rounds = melee ? 0 : p.Ammo(w);
            int capacity = melee ? 1 : Mathf.Max(1,p.MagSize(w));
            bool low = !melee && rounds <= Mathf.Max(1, capacity / 4);
            var loadColor = rounds <= 0 ? UiKit.Hp : low ? UiKit.Amber : color;
            UiKit.Panel(new Rect(x+32*s,y+1*s,176*s,66*s),new Color(color.r,color.g,color.b,.50f),
                new Color(.02f,.033f,.054f,.83f),false);
            var old=GUI.color;
            GUI.color=p.Reloading?Reload:melee?color:loadColor;
            GUI.DrawTexture(disk,Dial(true));
            GUI.color=Color.white;
            GUI.DrawTexture(disk,Dial(false));
            var art=WeaponArt.Tex(w);
            if(art!=null)
            {
                var matrix=GUI.matrix;
                GUIUtility.RotateAroundPivot(-22,disk.center);
                GUI.DrawTexture(new Rect(x+9*s,y+19*s,48*s,28*s),art,ScaleMode.ScaleToFit);
                GUI.matrix=matrix;
            }
            GUI.color=old;
            float tx=x+73*s;
            string weaponName=T(w.name);
            var weaponStyle=UiKit.FitLine(weaponName,125*s,10,8);
            UiKit.Text(new Rect(tx,y+5*s,125*s,15*s),weaponName,weaponStyle,Color.white);
            string count=melee?T(Weapons.ReachName(w.reach)):rounds.ToString();
            var big=UiKit.St(melee?12:19,TextAnchor.MiddleLeft,true);
            UiKit.Text(new Rect(tx,y+19*s,150*s,23*s),count,big,low?loadColor:Color.white);
            if(!melee)
            {
                // 和换弹进度共用一条轨道，低弹量时用琥珀色提示，空仓转红。
                float fraction = p.Reloading ? p.ReloadProgress : rounds/(float)capacity;
                UiKit.Bar(new Rect(tx,y+41*s,124*s,2*s), fraction, p.Reloading ? Reload : loadColor, false);
                if(rounds==0 && !p.Reloading)
                    UiKit.Fill(new Rect(tx,y+41*s,124*s,2*s),new Color(.83f,.11f,.18f,.76f));
                string reserve=w.thrown?"":$"   +{p.Reserve(w)}";
                UiKit.Text(new Rect(tx+UiKit.Width(count,big)+4*s,y+23*s,110*s,19*s),"/ "+p.MagSize(w)+reserve,UiKit.St(10),UiKit.Ink);
            }
            var skill=WeaponSkills.Of(w);
            if(skill!=null)
            {
                float ready=p.SkillReady01(w);
                var tone=ready>=1?UiKit.Amber:UiKit.Ink;
                string detail=ready>=1?"":$"  {p.SkillLeft(w):0.0}s";
                string skillText=(UiKit.Pad?"RB  ":"C  ")+T(skill.name)+detail;
                UiKit.Text(new Rect(tx,y+44*s,125*s,14*s),skillText,UiKit.FitLine(skillText,125*s,9,7,false),tone);
                UiKit.Bar(new Rect(tx,y+58*s,54*s,2*s),ready,tone,false);
            }
            string swap=UiKit.Pad?"Y":"Q";
            UiKit.Text(new Rect(x,y+70*s,180*s,14*s),swap+"  "+T("Swap")+"    /    "+Loc.T("LOAD {0}/{1}",p.Load,p.Capacity),UiKit.St(8),p.Load>=p.Capacity?UiKit.Amber:UiKit.Ink);
            // 换弹：头顶一条小进度条
            if (p.Reloading && Camera.main != null)
            {
                Vector3 sp = Camera.main.WorldToScreenPoint(p.transform.position + Vector3.up * 3.2f);
                var bar = new Rect(sp.x - 22 * s, Screen.height - sp.y, 44 * s, 4 * s);
                UiKit.Bar(bar, p.ReloadProgress, Reload, false);
                UiKit.Text(new Rect(bar.x - 20 * s, bar.y - 14 * s, bar.width + 40 * s, 12 * s), T("RELOAD"), UiKit.St(8, TextAnchor.MiddleCenter, true), Reload);
            }
        }

        static Texture2D rim,face;
        static Texture2D Dial(bool ring)
        {
            var tex=ring?rim:face;
            if(tex!=null) return tex;
            const int n=192;
            tex=new Texture2D(n,n,TextureFormat.RGBA32,false){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[n*n];
            for(int y=0;y<n;y++)
            for(int x=0;x<n;x++)
            {
                var p=new Vector2(x-95.5f,y-95.5f);
                float r=p.magnitude;
                if(ring)
                {
                    if(r>89 && r<95 && Mathf.Abs(p.x)>4 && Mathf.Abs(p.y)>4)
                        pixels[y*n+x]=Color.white;
                }
                else if(r<86)
                {
                    float v=.08f+.19f*Mathf.Clamp01(1-r/80);
                    if(r>76 && Mathf.Abs(Mathf.Sin(Mathf.Atan2(p.y,p.x)*24))<.17f) v=.5f;
                    pixels[y*n+x]=new Color(v,v,v+.035f,.92f);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            if(ring) rim=tex; else face=tex;
            return tex;
        }
        static float KeyW(string key, float s) => Mathf.Max(14 * s, UiKit.Width(key, UiKit.St(8, TextAnchor.MiddleCenter, true)) + 8 * s);

        // ---------------------------------------------------------------- 世界里的字
        void WorldLabels(PlayerController p, Camera cam, float s)
        {
            var room = GameRoot.I.World.Current;
            if (room != null && room.TryGetComponent<SignalProjector>(out var projector)) projector.Dialogue(cam);
            // 地上的奖励
            foreach (var pk in Pickup.All)
            {
                if (pk.Projected) continue;
                Vector3 sp = cam.WorldToScreenPoint(pk.transform.position + Vector3.up * 1.1f);
                var r = new Rect(sp.x - 75 * s, Screen.height - sp.y - 14 * s, 150 * s, 30 * s);
                UiKit.Fill(r, new Color(0.03f, 0.02f, 0.04f, 0.6f));
                UiKit.Fill(new Rect(r.x, r.y, r.width, 1 * s), new Color(pk.LabelColor.r, pk.LabelColor.g, pk.LabelColor.b, 0.7f));
                UiKit.Text(new Rect(r.x + 4 * s, r.y + 1 * s, r.width - 8 * s, r.height), T(pk.Label), UiKit.St(8, TextAnchor.UpperCenter, false, true), pk.LabelColor);
            }

            // 能互动的东西：名字常驻，离得最近的那个显示操作提示
            var cur = Interactable.Current;
            foreach (var it in Interactable.All)
            {
                bool on = it == cur;
                if (it.TryGetComponent<MarketDisplay>(out var tag))
                {
                    tag.DrawTag(cam,on);
                    continue;
                }
                string lb = on ? it.Prompt : it.Label;
                if (string.IsNullOrEmpty(lb)) continue;
                Vector3 sp = cam.WorldToScreenPoint(it.LabelPoint);
                Color tc = it is WeaponPickup wpk ? wpk.LabelColor : new Color(0.8f, 0.75f, 0.68f);
                var st = UiKit.St(8, TextAnchor.UpperCenter, on, true);
                var r = new Rect(sp.x - 120 * s, Screen.height - sp.y - 12 * s, 240 * s, 30 * s);
                if (on)
                {
                    float hgt = st.CalcHeight(new GUIContent(T(lb)), r.width - 12 * s) + 8 * s;
                    var bg = new Rect(r.x, r.y - 3 * s, r.width, hgt);
                    UiKit.Panel(bg, new Color(tc.r, tc.g, tc.b, 0.7f), new Color(0.03f, 0.02f, 0.04f, 0.82f), false);
                    UiKit.Text(new Rect(r.x + 6 * s, r.y + 1 * s, r.width - 12 * s, hgt), T(lb), st, Color.white);
                }
                else UiKit.Text(r, T(lb), st, tc);
            }

            if (cur != null && cur.TryGetComponent<MarketDisplay>(out _))
            {
                string text = T(cur.Prompt);
                var style = UiKit.St(10,TextAnchor.MiddleCenter,false,true);
                float height = style.CalcHeight(new GUIContent(text),308*s)+12*s;
                var detail = new Rect(Screen.width*.5f-160*s,74*s,320*s,height);
                UiKit.Panel(detail,UiKit.Amber,UiKit.PanelBg,false);
                UiKit.Text(new Rect(detail.x+6*s,detail.y,308*s,height),text,style,Color.white);
            }

            // 骇入目标：四个角的选框，蓄力时往里收；RAM 不够时变灰
            if (p.Hacker != null && p.Hacker.Target is Object tobj && tobj != null && Fade < 0.01f)
            {
                var tg = p.Hacker.Target;
                bool enough = p.Hacker.Ram >= tg.HackCost;
                Color bc = enough ? Hacker.HackCol : new Color(0.5f, 0.5f, 0.5f, 0.8f);
                Vector3 sp = cam.WorldToScreenPoint(tg.HackPoint);
                float cx = sp.x, cy = Screen.height - sp.y;
                float rr = (22f - 8f * p.Hacker.Charge + Mathf.Sin(Time.unscaledTime * 6f) * 1.5f) * s, l = 6 * s, th = 2 * s;
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        float px = cx + sx * rr, py = cy + sy * rr;
                        UiKit.Fill(new Rect(sx < 0 ? px : px - l, py - th / 2f, l, th), bc);
                        UiKit.Fill(new Rect(px - th / 2f, sy < 0 ? py : py - l, th, l), bc);
                    }
                string key = UiKit.Pad ? "LB" : "F";
                float kw = KeyW(key, s);
                string name = $"{T(tg.HackName)} ({tg.HackCost} RAM)";
                float nw = UiKit.Width(name, UiKit.St(8));
                float x0 = cx - (kw + 4 * s + nw) / 2f, y0 = cy + rr + 4 * s;
                UiKit.Keys(x0, y0, key, bc, 8);
                UiKit.Text(new Rect(x0 + kw + 4 * s, y0, nw + 4 * s, 14 * s), name, UiKit.St(8), bc);
            }
        }

        // ---------------------------------------------------------------- 飘字、提示
        void Pops(Camera cam, float s)
        {
            foreach (var pp in pops)
            {
                float k = pp.t / 0.8f;
                Vector3 sp = cam.WorldToScreenPoint(pp.pos + Vector2.up * (0.3f + k * 0.8f));
                var c = pp.col; c.a = 1f - k * k;
                bool crit = pp.text == "CRIT";
                var st = UiKit.St((crit ? 15 : 11) * (k < 0.15f ? 1.3f : 1f), TextAnchor.MiddleCenter, true);
                var r = new Rect(sp.x - 60 * s, Screen.height - sp.y - 12 * s, 120 * s, 24 * s);
                string t = T(pp.text);
                var o = st.normal.textColor;
                st.normal.textColor = new Color(0f, 0f, 0f, c.a * 0.85f);                              // 四个方向描一圈黑边
                float d = Mathf.Max(1f, Mathf.Round(s));
                GUI.Label(new Rect(r.x - d, r.y, r.width, r.height), t, st); GUI.Label(new Rect(r.x + d, r.y, r.width, r.height), t, st);
                GUI.Label(new Rect(r.x, r.y - d, r.width, r.height), t, st); GUI.Label(new Rect(r.x, r.y + d, r.width, r.height), t, st);
                st.normal.textColor = c; GUI.Label(r, t, st);
                st.normal.textColor = o;
            }
        }

        void SpeakerPanel(float s)
        {
            float a = Mathf.Clamp01(spkT / 0.3f) * Mathf.Clamp01(spkAge / 0.15f);
            string name = T(spkName), line = T(spkLine), hint = T(spkHint);
            int cut = line.IndexOf('：'); if (cut < 0) cut = line.IndexOf(": ", System.StringComparison.Ordinal);
            if (cut > 0 && cut < 20) line = line.Substring(cut + 1).TrimStart(' ', ':');          // 台词里自带的「名字：」去掉，名字另外显示
            float face = 56 * s, w = 460 * s, h = 60 * s;
            var r = new Rect(Screen.width / 2f - w / 2f, Screen.height - 100 * s - h, w, h);
            var line_ = new Color(spkCol.r, spkCol.g, spkCol.b, 0.75f * a);
            UiKit.Panel(r, line_, new Color(0.04f, 0.025f, 0.05f, 0.88f * a));
            // 半身像：比面板高一截，头探出面板上沿；刚出现的 0.3 秒横着抖
            if (spkFace != null && Event.current.type == EventType.Repaint)
            {
                float jit = spkAge < 0.3f && Random.value < 0.5f ? Random.Range(-3f, 3f) * s : 0f;
                var fr = new Rect(r.x + 8 * s + jit, r.yMax - face - 4 * s, face, face);
                var o = GUI.color; GUI.color = new Color(1f, 1f, 1f, a * (spkAge < 0.3f && Random.value < 0.3f ? 0.4f : 1f));
                GUI.DrawTexture(fr, spkFace, ScaleMode.ScaleToFit, true);
                GUI.color = o;
            }
            float x = r.x + 8 * s + face + 10 * s, tw = r.xMax - x - 14 * s;
            UiKit.Header(new Rect(x, r.y + 4 * s, tw, 16 * s), T(spkTag) + "  ·  " + name, new Color(spkCol.r, spkCol.g, spkCol.b, a), 11f);
            var st = UiKit.St(11, TextAnchor.UpperLeft, false, true);
            UiKit.Text(new Rect(x, r.y + 21 * s, tw, 24 * s), line, st, new Color(UiKit.Ink.r, UiKit.Ink.g, UiKit.Ink.b, a));
            UiKit.Text(new Rect(x, r.yMax - 15 * s, tw, 13 * s), hint, UiKit.St(9, TextAnchor.MiddleLeft), new Color(UiKit.Dim.r, UiKit.Dim.g, UiKit.Dim.b, a));
        }

        void CenterMessage(float s)
        {
            var st = UiKit.St(12, TextAnchor.MiddleCenter, true, true);
            string t = T(msg);
            float w = 520 * s, h = Mathf.Max(40 * s, st.CalcHeight(new GUIContent(t), w - 40 * s) + 18 * s);
            var r = new Rect(Screen.width / 2f - w / 2f, Screen.height - 100 * s - h, w, h);
            float a = Mathf.Clamp01(msgT / 0.3f);
            UiKit.Panel(r, new Color(UiKit.Amber.r, UiKit.Amber.g, UiKit.Amber.b, 0.6f * a), new Color(0.04f, 0.025f, 0.05f, 0.85f * a));
            UiKit.Text(new Rect(r.x + 20 * s, r.y, r.width - 40 * s, r.height), t, st, new Color(1f, 1f, 1f, a));
        }
    }
}
