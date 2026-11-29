using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>零 · 近战：挥砍 / 砸地 / 突刺的判定和伤害、刀光、手上武器挥砍时的大小和颜色、近战奖励。</summary>
    public partial class PlayerController
    {
        /// <summary>砸地：撬棍一圈小冲击波；大锤冲击波 + 扬尘 + 碎石；拳套往前推出一道扇形冲击波。</summary>
        void SmashFx(WeaponDef w, Vector2 at, float ang, int rpx)
        {
            switch (w.fx)
            {
                case "punch":
                {
                    Vector2 c = (Vector2)transform.position + Vector2.up * 1.1f + AimDir * 0.5f;
                    PixelFx.Play(PixelFx.Punch(Mathf.RoundToInt(rpx * 1.2f)), c, ang, w.color, 24f);
                    PixelFx.Play(PixelFx.Impact(5), c + AimDir * 0.4f, 0f, Color.white, 30f);
                    Effects.Flash(c + AimDir, w.color, 3f, 1.4f, 0.08f);
                    break;
                }
                case "hammer":
                    PixelFx.PlayShockwave(at, Mathf.RoundToInt(rpx * 1.25f), w.color, 20f);
                    PixelFx.Play(PixelFx.Puff(8), at + Vector2.up * 0.3f, 0f, new Color(0.5f, 0.46f, 0.42f, 0.6f), 10f, 4990);
                    Effects.Sparks(at, new Color(0.55f, 0.5f, 0.45f), 8, 5f);           // 飞起的碎石
                    Effects.Flash(at, w.color, 4.5f, 2f, 0.12f);
                    Effects.Splash(at, 16, 5f);
                    break;
                default:
                    PixelFx.PlayShockwave(at, rpx, w.color, 22f);       // 立体冲击波：地面层 + 前后两半圈墙
                    Effects.Flash(at, w.color, 3.5f, 1.6f, 0.1f);
                    Effects.Splash(at, 10, 4f);
                    break;
            }
        }

        bool swingFlip;

        [Header("挥砍时手上武器的大小")]
        [Tooltip("所有近战武器挥砍时的整体倍数（1 = 按下面表里的长度）")]
        public float SlashWeaponScale = 1f;

        /// <summary>
        /// 挥砍时每把近战武器在人物手上画多长（像素，人物约 148 像素高 ≈ 1.7 米，按真实大小略收一点）。
        /// 大家伙就该大：武士刀、链锯剑、动力锤、路牌比人的半身还长；蝴蝶刀、指虎只有一拳大。表里没有的用原图大小。
        /// </summary>
        static readonly Dictionary<string, float> HeldLength = new Dictionary<string, float>
        {
            { "Nameless", 68f }, { "Daybreak Thermal Katana", 68f }, { "Headsman Chainsaw Sword", 88f }, { "Whirl Chain Blade", 60f },
            { "Pipe Machete", 44f }, { "Mantis Arm Blades", 42f }, { "Monomolecular Wire", 40f }, { "Butterfly Knife", 20f },
            { "Ironbreak Power Hammer", 76f }, { "Road Sign", 80f }, { "Crowbar", 54f }, { "Stun Baton", 38f },
            { "Demolisher Hydraulic Fists", 30f }, { "Brass Knuckles", 14f },
        };
        float HeldPx(WeaponDef w, Sprite art) => (w != null && HeldLength.TryGetValue(w.name, out var L) ? L : art.rect.width) * SlashWeaponScale;

        /// <summary>
        /// 刀光颜色：整体克制。普通的刀、钝器、长柄都是冷白，只带一丝自己金属/漆面的色温；
        /// 只有本身带能量或特殊刃口的几把（表里）才有颜色，而且压暗、去饱和，不花哨。
        /// </summary>
        static readonly Dictionary<string, string> TrailHex = new Dictionary<string, string>
        {
            { "Nameless", "b04848" },               // 无铭：暗红刃口
            { "Daybreak Thermal Katana", "c8784a" }, // 热能刀：余烬橙
            { "Mantis Arm Blades", "a8649a" },      // 螳螂臂刃：暗品红
            { "Monomolecular Wire", "a490b8" },     // 单分子线：灰紫
            { "Stun Baton", "c8c08a" },             // 电棍：淡电黄
            { "Fang Twin Daggers", "9cb060" },      // 獠牙双匕：暗绿
            { "Piercer Mag-Lance", "a47ab0" },      // 磁轨枪矛：灰紫红
        };
        static readonly Color ColdTrail = new Color(0.80f, 0.86f, 1f);     // 冷白（大多数武器）
        static Color SlashTint(WeaponDef w)
        {
            if (w == null) return ColdTrail;
            if (TrailHex.TryGetValue(w.name, out var hex) && ColorUtility.TryParseHtmlString("#" + hex, out var c))
                return Color.Lerp(ColdTrail, c, 0.7f);
            return Color.Lerp(ColdTrail, w.color, 0.12f);                     // 其余：冷白里带一丝自己的色温
        }

        /// <summary>
        /// 近战。刀：身前一道扇形刀光，扇形里的敌人受伤，敌人的子弹被劈碎；来回两刀方向相反。
        /// 钝器：往前砸地，落点一圈冲击波，圈里的敌人受重击并被击退，震屏 + 顿帧。
        /// </summary>
        void Melee(WeaponDef w)
        {
            meleeCd = 1f / RateOf(w);
            lastShotTime = Time.time;
            Vector2 chest = (Vector2)transform.position + Vector2.up * 1.1f;
            float ang = Mathf.Atan2(AimDir.y, AimDir.x) * Mathf.Rad2Deg;
            float range = w.range * Cat("tiblade", "刀", 1.3f, w) * Cat("pierce", "长柄", 1.25f, w);
            float meleeDmg = DamageOf(w) * Pow(1.3f, "e_blade");
            iaiReady = Time.time - lastMeleeTime > 1.5f;              // 「拔刀术」：歇了 1.5 秒后的第一刀
            if (Time.time - lastMeleeTime > 0.8f) swingFlip = true;  // 停手 0.8 秒后重新从竖劈起手
            lastMeleeTime = Time.time;
            Sfx.Play(w.melee == 3 ? "thrust" : w.melee == 2 ? "heavy_swing" : "swing", 0.9f);
            meleeVisW = w; meleeVisT = MeleeVisTime; meleeVisFlip = AimDir.x < 0f;
            float meleeBurn = BurnDps(w) + 1.2f * N("e_blade") * dmgMul;
            swingFlip = !swingFlip;
            visual?.PlaySlash(swingFlip, AimDir);   // 三种近战都播竖劈 / 横劈（武器拿在手上）
            MeleeArcFx(w, chest, ang, range);                                     // 刀光 = 实际判定扇形
            if (w.melee == 3)                                                     // 突刺：人往前跟一小步；电矛枪头冒电
            {
                if (w.fx == "lance") PixelFx.Play(PixelFx.Zap(6), chest + AimDir * range, 0f, w.color, 24f);
                rb.linearVelocity += AimDir * 5f;
            }
            else if (w.melee == 2)                                                // 钝器：落点砸出冲击波
                SmashFx(w, SmashPoint(range), ang, Mathf.RoundToInt(range * Sprites.PPU * 0.9f));
            int kills = MeleeHitArc(w, chest, range, meleeDmg, meleeBurn, out int hits);
            MeleeCutBullets(w, chest, range);
            Vector2 push = HitFeel.MeleeSwing(w.melee, hits, AimDir, w.shake);   // 震屏、停顿、镜头顶、命中音效
            if (dashT <= 0f) rb.linearVelocity -= push;                           // 打中后自己被反推一点（参考 Hollow Knight）
            MeleeReward(hits, kills);
        }

        /// <summary>钝器砸地的落点。</summary>
        Vector2 SmashPoint(float range) => (Vector2)transform.position + AimDir * range * 0.75f + Vector2.up * 0.1f;

        /// <summary>扇形里的敌人逐个挨打：伤害、暴击、麻痹、灼烧、协议效果、命中特效；钝器再加重击退。返回打死几个。</summary>
        int MeleeHitArc(WeaponDef w, Vector2 chest, float range, float dmg, float burn, out int hits)
        {
            hits = 0;
            int kills = 0;
            foreach (var e in Enemy.All.ToArray())
            {
                if (e == null || e.Allied) continue;
                Vector2 d = (Vector2)e.transform.position + Vector2.up * 0.7f - chest;
                if (!InMeleeArc(d, range, w.arc)) continue;
                var h = e.GetComponent<Health>();
                Vector2 away = d.sqrMagnitude > 0.001f ? d.normalized : AimDir;
                Vector2 knock = w.melee == 3 ? AimDir : w.melee == 2 ? away * 2f : d.normalized;
                if (h == null || !h.Damage(CritDamage(w, e, dmg, out bool crit), knock)) continue;
                hits++;
                Vector2 bodyAt = (Vector2)e.transform.position + Vector2.up * 0.8f;
                if (crit) OnCrit((Vector2)e.transform.position + Vector2.up * 0.9f, e);
                if (h.IsDead) kills++;
                if (w.stunHit > 0f) e.Paralyze(w.stunHit);
                if (burn > 0f) Burning.Apply(h, burn, w.color);
                if (Time.time < venomUntil) Burning.Apply(h, 1.5f, Venom);       // 技能「毒牙」：刺中附带中毒
                Protocols.OnMeleeHit(this, e);
                switch (w.melee)
                {
                    case 3:
                        if (w.fx == "lance") ShockPuddle.Conduct(e.transform.position);
                        PixelFx.Play(PixelFx.Impact(4), bodyAt, 0f, w.color, 28f);
                        break;
                    case 2:
                        PixelFx.Play(PixelFx.Impact(6), bodyAt, 0f, w.color, 22f);
                        var erb = e.GetComponent<Rigidbody2D>();
                        if (erb != null) erb.linearVelocity = away * w.knock * Cat("servo", "钝器", 1.5f, w);   // 钝器：重击退
                        break;
                    default:
                        if (w.fx == "mantis") PixelFx.Play(PixelFx.Cross(5), bodyAt, Random.Range(0f, 90f), w.color, 30f);
                        if (w.fx == "wire") PixelFx.Play(PixelFx.Cross(7), bodyAt, 0f, Color.white, 28f);
                        PixelFx.Play(PixelFx.Impact(5), bodyAt, 45f, w.color, 26f);
                        break;
                }
            }
            return kills;
        }

        // 劈子弹的限制：只劈正前方一个窄角里、离得最近的几颗。连着挥刀也挡不住侧面、背后和密集的弹幕，不能当全方位护盾用。
        const float CutCone = 70f;          // 正前方 ±35°
        const int CutMax = 2, CutMaxSignature = 3;

        /// <summary>正前方窄角里最近的几颗敌人子弹被劈碎 / 震碎（本命刀「无铭」会把子弹劈回去），劈到了闪一下白光。</summary>
        void MeleeCutBullets(WeaponDef w, Vector2 chest, float range)
        {
            int cut = Projectile.CutInArc(chest, AimDir, range + 0.5f, CutCone, Team.Player, reflect: w.melee == 1 && w.signature,
                                          max: w.signature ? CutMaxSignature : CutMax);
            if (cut <= 0) return;
            if (w.melee == 1) Effects.Flash(chest + AimDir, Color.white, 2.5f, 1.2f, 0.06f);
            else if (w.melee == 2) Effects.Flash(SmashPoint(range) + Vector2.up * 0.8f, Color.white, 2f, 1f, 0.05f);
            else Effects.Flash(chest + AimDir, Color.white, 2f, 1f, 0.05f);
        }

        /// <summary>近战统一判定：以胸口为圆心、range 为半径、arc 为张角、朝瞄准方向的扇形（各方向一样大）。</summary>
        bool InMeleeArc(Vector2 d, float range, float arc) => d.magnitude <= range + 0.3f && Vector2.Angle(AimDir, d) <= arc * 0.5f;

        /// <summary>每把近战武器的刀光形状（PixelFx.TrailStyles）。表里没有的：刀类长刀形、钝器钝头、长柄带前刺。</summary>
        static readonly Dictionary<string, string> TrailStyleByName = new Dictionary<string, string>
        {
            { "Nameless", "katana" }, { "Daybreak Thermal Katana", "katana" }, { "Pipe Machete", "heavy" }, { "Headsman Chainsaw Sword", "saw" },
            { "Mantis Arm Blades", "claw" }, { "Fang Twin Daggers", "claw" }, { "Butterfly Knife", "quick" },
            { "Monomolecular Wire", "wire" }, { "Whirl Chain Blade", "chain" },
            { "Ironbreak Power Hammer", "hammer" }, { "Demolisher Hydraulic Fists", "hammer" },
        };
        static string TrailStyleOf(WeaponDef w)
        {
            if (w != null && TrailStyleByName.TryGetValue(w.name, out var st)) return st;
            return w == null ? "katana" : w.melee == 2 ? "blunt" : w.melee == 3 ? "thrust" : "katana";
        }

        /// <summary>近战刀光：画的就是上面那个判定扇形，来回两刀方向相反，按武器颜色染色。</summary>
        void MeleeArcFx(WeaponDef w, Vector2 chest, float ang, float range)
        {
            int r = Mathf.RoundToInt((range + 0.3f) * Sprites.PPU);
            PixelFx.Play(PixelFx.CleanSlash(r, w.arc, TrailStyleOf(w)), chest, ang, SlashTint(w), 26f, 6000, swingFlip, transform, additive: false);
        }

        /// <summary>
        /// 鼓励近战：近战打倒敌人，手上的枪备弹 +1，并回 2 点电量；「贴身流」再回 1 格护甲。
        /// （子弹是稀缺资源：另外只有敌人小概率掉落、浮箱和黑市的弹药箱。）
        /// </summary>
        void MeleeReward(int hits, int kills)
        {
            var g = Weapon;
            if (kills > 0)
            {
                if (g != null && g.melee == 0) AddReserve(g, kills);
                AddEnergy(2f * kills);
                if (N("closeq") > 0 && Armor < MaxArmor) Armor++;
                Effects.Sparks((Vector2)transform.position + Vector2.up * 1.6f, Loot.AmmoCol, 4, 2f);
            }
        }
    }
}
