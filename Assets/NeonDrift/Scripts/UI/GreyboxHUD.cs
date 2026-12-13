using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 战斗界面（IMGUI，画法在 UiKit）。布局：
    ///   左上  状态面板：生命格、护甲格、电量、闪移、RAM、信用点
    ///   右上  房间面板：区域、第几间、波次 / 剩几个；下面一排已拿到的增益
    ///   左下  武器栏：两个枪位 + 近战位；手上那把描洋红边，技能条上标出技能键；最下面一道负重
    ///   右下  常用按键提示（最近摸手柄就显示手柄键）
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
            if (p == null || Menus.OnTitle) return;                                     // 开始页面上不画 HUD
            float s = UiKit.S;
            var cam = Camera.main;

            if (cam != null) WorldLabels(p, cam, s);
            Vitals(p, s);
            RoomInfo(root, p, s);
            Dock(p, s);
            KeyHints(s);
            if (cam != null) Pops(cam, s);

            if (Fade > 0.001f) UiKit.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, Mathf.Clamp01(Fade)));
            if (msgT > 0f && !string.IsNullOrEmpty(msg)) CenterMessage(s);
            if (spkT > 0f) SpeakerPanel(s);
        }

        static string T(string t) => Loc.T(t);

        // ---------------------------------------------------------------- 左上：状态
        void Vitals(PlayerController p, float s)
        {
            int hpN = Mathf.CeilToInt(p.Hp.max);
            float cw = 13 * s, gap = 2 * s;
            float w = Mathf.Max(230 * s, 20 * s + hpN * (cw + gap) + 10 * s + p.MaxArmor * 11 * s + 16 * s);
            var r = new Rect(10 * s, 10 * s, w, 58 * s);
            UiKit.Panel(r, new Color(UiKit.Amber.r, UiKit.Amber.g, UiKit.Amber.b, 0.55f));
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
            UiKit.Text(new Rect(r.xMax - 90 * s, y - 6 * s, 80 * s, 16 * s), "₡ " + p.credits, UiKit.St(11, TextAnchor.MiddleRight, true), Loot.CreditCol);
        }

        // ---------------------------------------------------------------- 右上：房间、增益
        void RoomInfo(GameRoot root, PlayerController p, float s)
        {
            var room = root.Room;
            float right = Screen.width - 10 * s, y = 10 * s;
            if (room != null)
            {
                string kind = room.Kind == RoomKind.Shop ? "Black Market" : room.Kind == RoomKind.Event ? "Event" : room.Kind == RoomKind.Signal ? "Ghost Channel" : room.Kind == RoomKind.Boss ? "Pump Station No. 4" : "Combat";
                var r = new Rect(right - 220 * s, y, 220 * s, 38 * s);
                UiKit.Panel(r, new Color(UiKit.Amber.r, UiKit.Amber.g, UiKit.Amber.b, 0.55f));
                UiKit.Text(new Rect(r.x + 10 * s, r.y + 3 * s, r.width - 20 * s, 16 * s), T("FLOODED DISTRICT"), UiKit.St(11, TextAnchor.MiddleLeft, true), UiKit.Amber);
                UiKit.Text(new Rect(r.x + 10 * s, r.y + 3 * s, r.width - 20 * s, 16 * s), (room.Kind == RoomKind.Boss ? T("BOSS") : Loc.T("ROOM {0}/{1}", room.Index, WorldBuilder.Part1Rooms)), UiKit.St(9, TextAnchor.MiddleRight), UiKit.Ink);
                string state = room.Cleared ? T("CLEARED") : room.Kind == RoomKind.Boss ? T("DRAIN KING")
                             : Loc.T("WAVE {0}/{1}", room.Wave, room.WaveCount) + "  ·  " + Loc.T("{0} LEFT", room.Alive);
                UiKit.Text(new Rect(r.x + 10 * s, r.y + 19 * s, r.width - 20 * s, 14 * s), T(kind), UiKit.St(9), UiKit.Dim);
                UiKit.Text(new Rect(r.x + 10 * s, r.y + 19 * s, r.width - 20 * s, 14 * s), state, UiKit.St(9, TextAnchor.MiddleRight, true), room.Cleared ? UiKit.Amber : UiKit.Ink);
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
            float h = 50 * s, y = Screen.height - 16 * s - h, x = 10 * s;
            var inHand = p.InHand;
            for (int i = 0; i < 2; i++)
            {
                var w = p.Slots[i];
                float cw = i == 0 ? 180 * s : 160 * s;
                WeaponCard(p, w, new Rect(x, y, cw, h), w != null && w == inHand, false, s);
                x += cw + 8 * s;
            }
            if (p.MeleeWeapon != null) { WeaponCard(p, p.MeleeWeapon, new Rect(x, y, 160 * s, h), p.MeleeWeapon == inHand, true, s); x += 160 * s; }

            // 负重：武器栏下面一道
            var lr = new Rect(10 * s, Screen.height - 10 * s, x - 10 * s - 90 * s, 3 * s);
            float lf = p.Load / (float)p.Capacity;
            UiKit.Bar(lr, lf, lf >= 1f ? Sprites.Hex("e0703a") : new Color(0.69f, 0.63f, 0.5f), false);
            UiKit.Text(new Rect(lr.xMax + 6 * s, lr.y - 6 * s, 90 * s, 14 * s), Loc.T("LOAD {0}/{1}", p.Load, p.Capacity), UiKit.St(8), UiKit.Dim);

            // 换弹：头顶一条小进度条
            if (p.Reloading && Camera.main != null)
            {
                Vector3 sp = Camera.main.WorldToScreenPoint(p.transform.position + Vector3.up * 3.2f);
                var bar = new Rect(sp.x - 22 * s, Screen.height - sp.y, 44 * s, 4 * s);
                UiKit.Bar(bar, p.ReloadProgress, Reload, false);
                UiKit.Text(new Rect(bar.x - 20 * s, bar.y - 14 * s, bar.width + 40 * s, 12 * s), T("RELOAD"), UiKit.St(8, TextAnchor.MiddleCenter, true), Reload);
            }
        }

        /// <summary>一个武器位：手上那把描洋红边、左边一道洋红条；武器图浮在面板上方；右边是弹药；底下一条技能（手上那把标出技能键）。</summary>
        void WeaponCard(PlayerController p, WeaponDef w, Rect r, bool inHand, bool melee, float s)
        {
            if (w == null)
            {
                UiKit.Panel(r, new Color(0.4f, 0.36f, 0.36f, 0.35f), new Color(0.03f, 0.025f, 0.035f, 0.55f), false);
                UiKit.Text(r, T("(empty gun slot)"), UiKit.St(9, TextAnchor.MiddleCenter), UiKit.Dim);
                return;
            }
            Color rar = w.signature ? Weapons.SignatureCol : Weapons.RarityColor[(int)w.rarity];
            Color line = inHand ? UiKit.Pink : new Color(rar.r, rar.g, rar.b, 0.45f);
            UiKit.Panel(r, line, inHand ? new Color(0.09f, 0.04f, 0.07f, 0.9f) : new Color(0.04f, 0.03f, 0.045f, 0.75f), inHand);
            if (inHand) UiKit.Fill(new Rect(r.x + 1 * s, r.y + 6 * s, 2 * s, r.height - 12 * s), UiKit.Pink);

            // 武器图浮在上面
            var gc = GUI.color;
            GUI.color = inHand ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            WeaponArt.DrawGUI(w, new Rect(r.x + 8 * s, r.y - 22 * s, r.width - 16 * s, 20 * s));
            GUI.color = gc;

            Color ink = inHand ? Color.white : new Color(0.66f, 0.63f, 0.62f);
            float tx = r.x + 9 * s;
            UiKit.Text(new Rect(tx, r.y + 3 * s, r.width * 0.62f, 14 * s), T(w.name), UiKit.St(9.5f, TextAnchor.MiddleLeft, true), ink);
            string sub = melee ? $"{T(Weapons.Tag(w))} · {T(Weapons.ReachName(w.reach))} · {Loc.T("Wt {0}", w.weight)}"
                               : $"{T(Weapons.Tag(w))} · {(w.energy > 0f ? Loc.T("{0} pwr", w.energy.ToString("0.##")) : T("no power"))}";
            UiKit.Text(new Rect(tx, r.y + 16 * s, r.width * 0.7f, 11 * s), sub, UiKit.St(7.5f), new Color(ink.r, ink.g, ink.b, 0.65f));

            // 右上：弹药（近战位：右键键帽）
            if (melee) UiKit.Keys(r.xMax - 8 * s - KeyW(UiKit.Pad ? "B" : "RMB", s), r.y + 4 * s, UiKit.Pad ? "B" : "RMB", UiKit.Amber, 8);
            else
            {
                string big = p.Ammo(w).ToString(), small = w.thrown ? "/" + p.MagSize(w) : $"/{p.MagSize(w)}  +{p.Reserve(w)}";
                var bst = UiKit.St(15, TextAnchor.MiddleRight, true); var sst = UiKit.St(8, TextAnchor.MiddleRight);
                float sw = UiKit.Width(small, sst);
                bool empty = p.Ammo(w) <= 0;
                UiKit.Text(new Rect(r.xMax - 8 * s - sw, r.y + 6 * s, sw, 14 * s), small, sst, new Color(ink.r, ink.g, ink.b, 0.6f));
                UiKit.Text(new Rect(r.x, r.y + 1 * s, r.width - 10 * s - sw, 22 * s), big, bst, empty ? UiKit.Hp : ink);
                if (inHand && p.Reloading) UiKit.Fill(new Rect(r.x + 6 * s, r.yMax - 3 * s, (r.width - 12 * s) * p.ReloadProgress, 2 * s), Reload);
            }

            // 技能条
            var sk = WeaponSkills.Of(w);
            if (sk == null) return;
            var sr = new Rect(r.x + 8 * s, r.yMax - 17 * s, r.width - 16 * s, 12 * s);
            float k = p.SkillReady01(w);
            bool ready = k >= 1f;
            float kx = sr.x;
            if (inHand) kx += UiKit.Key(sr.x, sr.y - 1 * s, UiKit.Pad ? "RB" : "C", ready ? UiKit.Amber : UiKit.Dim, 7) + 4 * s;
            var bar = new Rect(kx, sr.yMax, sr.xMax - kx, 2 * s);
            UiKit.Fill(bar, new Color(0.2f, 0.16f, 0.18f, 0.9f));
            UiKit.Fill(new Rect(bar.x, bar.y, bar.width * k, bar.height), ready ? (inHand ? UiKit.Amber : new Color(0.7f, 0.6f, 0.45f, 0.8f)) : new Color(0.55f, 0.45f, 0.4f, 0.7f));
            string label = T(sk.name) + (ready ? "" : $"  {p.SkillLeft(w):0.0}s");
            UiKit.Text(new Rect(kx, sr.y - 1 * s, sr.xMax - kx, 11 * s), label, UiKit.St(7.5f, TextAnchor.MiddleLeft, inHand), inHand && ready ? UiKit.Amber : new Color(ink.r, ink.g, ink.b, 0.7f));
        }

        static float KeyW(string key, float s) => Mathf.Max(14 * s, UiKit.Width(key, UiKit.St(8, TextAnchor.MiddleCenter, true)) + 8 * s);

        // ---------------------------------------------------------------- 右下：常用按键
        static readonly (string kb, string pad, string label)[] HintKeys =
        {
            ("C", "RB", "Skill"), ("Space", "A", "Dash"), ("F", "LB", "Hack"), ("Q", "Y", "Swap"), ("E", "X", "Interact"), ("Esc", "Start", "Menu"),
        };
        void KeyHints(float s)
        {
            var items = new (string, string)[HintKeys.Length];
            for (int i = 0; i < HintKeys.Length; i++) items[i] = (UiKit.Pad ? HintKeys[i].pad : HintKeys[i].kb, T(HintKeys[i].label));
            var c = GUI.color; GUI.color = new Color(1f, 1f, 1f, 0.7f);
            UiKit.Hints(Screen.width - 12 * s, Screen.height - 24 * s, items, 8);
            GUI.color = c;
        }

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
