using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 零 · 武器技能：枪的技能按 C（手柄 RB），近战武器的技能按 V（手柄右摇杆按下），每把武器一个，各自冷却。
    /// 技能表（名字、说明、冷却）在 WeaponSkills.cs；这里是每个技能具体做什么，按武器名分派。
    /// 下半部分是技能共用的小工具：范围伤害、发射子弹、突进位移。
    /// </summary>
    public partial class PlayerController
    {
        readonly Dictionary<WeaponDef, float> skillReadyAt = new Dictionary<WeaponDef, float>();

        // 技能带来的临时状态
        float lungeT; Vector2 lungeVel; bool lungeInvuln;          // 突进
        bool jumping;                                              // 跳跃中（含起跳前下蹲）
        readonly List<Collider2D> jumpIgnored = new List<Collider2D>();
        float skillRateUntil, skillRateMul = 1f; WeaponDef skillRateW; // 射速加成（激流冲锋枪）
        float freeAmmoUntil;                                       // 这段时间开枪不耗子弹
        int forcedCrits; WeaponDef forcedCritW;                    // 接下来几下必定暴击（幽灵独角兽）
        float venomUntil;                                          // 近战命中附带中毒（獠牙双匕）
        static readonly Color Venom = new Color(0.55f, 0.85f, 0.25f);
        Vector2 skillAim; float skillAimUntil;                     // 技能转圈时接管身体朝向
        /// <summary>身体朝向用的方向：平时就是瞄准方向，技能转圈开枪时由技能接管。</summary>
        Vector2 LookDir => Time.time < skillAimUntil ? skillAim : AimDir;

        /// <summary>这把武器的技能还要冷却多少秒（0 = 好了）。</summary>
        public float SkillLeft(WeaponDef w) => w != null && skillReadyAt.TryGetValue(w, out var t) ? Mathf.Max(0f, t - Time.time) : 0f;
        /// <summary>冷却进度 0–1（1 = 好了），HUD 用。</summary>
        public float SkillReady01(WeaponDef w)
        {
            var s = WeaponSkills.Of(w);
            return s == null ? 0f : 1f - Mathf.Clamp01(SkillLeft(w) / s.cd);
        }

        /// <summary>按下技能键：冷却好了就放。</summary>
        void TryWeaponSkill(WeaponDef w)
        {
            var s = WeaponSkills.Of(w);
            if (s == null || IsDashing || lungeT > 0f || jumping) return;
            if (SkillLeft(w) > 0f) { Sfx.Play("dry_fire", 0.6f, null, 0.03f, 0.25f); return; }
            skillReadyAt[w] = Time.time + s.cd;
            GreyboxHUD.Popup((Vector2)transform.position + Vector2.up * 2.6f, Loc.T(s.name), w.color);
            if (w.melee == 0) { shotVisual = true; lastShotTime = Time.time; recoil = 0.25f; }   // 枪的技能：举枪开火的姿势、枪往回顶
            else { meleeVisW = w; meleeVisT = MeleeVisTime; meleeVisFlip = AimDir.x < 0f; }      // 近战技能：手上换成这把近战武器（挥砍、转圈时画在手上）
            HitFeel.SkillCast(AimDir);
            CastSkill(w);
        }

        float nextLungeGhostAt = -1f;
        Vector2 lastLungeGhostPos;

        /// <summary>每帧：突进时留残影。</summary>
        void TickSkills()
        {
            if (lungeT <= 0f || jumping) { nextLungeGhostAt = -1f; return; }
            // ghostT 还决定普通闪移何时留下电痕或火墙，保留原来的读写顺序。
            ghostT -= Time.deltaTime;
            if (ghostT > 0f) return;
            ghostT = 0.03f;

            // 非闪移时 ghostT 每帧归零。武器残影独立记录下一次绘制时间，顿帧或撞墙时不叠印。
            Vector2 pos = transform.position;
            if (nextLungeGhostAt >= 0f &&
                (Time.time < nextLungeGhostAt || (pos - lastLungeGhostPos).sqrMagnitude < 0.8f * 0.8f)) return;
            nextLungeGhostAt = Time.time + ghostT;
            lastLungeGhostPos = pos;
            var grp = GetComponent<UnityEngine.Rendering.SortingGroup>();
            LeaveLungeGhost(grp != null ? grp.sortingOrder - 60 : body.sortingOrder - 1);
        }

        // 直线突进中越新的印迹越近。只保留三帧，复用最远的一道，避免叠成一排实心人物。
        readonly (SpriteRenderer sr, float born)[] lungeGhosts = new (SpriteRenderer, float)[3];
        readonly Dictionary<Sprite, Sprite> lungeMasks = new Dictionary<Sprite, Sprite>();

        Sprite LungeMask(Sprite frame)
        {
            if (lungeMasks.TryGetValue(frame, out var mask)) return mask;
            // ZeroVisual 保留了 PNG 的 CPU 像素。解码后未必是 RGBA32，其他格式只转换动作条里的当前一格。
            var source = frame.texture;
            if (!source.isReadable) return frame;
            var rect = frame.rect;
            int w = (int)rect.width, h = (int)rect.height;
            int x0 = (int)rect.x, y0 = (int)rect.y, stride = source.width;
            Color[] pixels = source.format == TextureFormat.RGBA32 ? null : source.GetPixels(x0, y0, w, h);
            var input = pixels == null ? source.GetPixelData<Color32>(0) : default;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var output = tex.GetPixelData<Color32>(0);
            for (int y = 0; y < h; ++y)
            {
                int row = (y0 + y) * stride + x0;
                for (int x = 0; x < w; ++x)
                {
                    int i = y * w + x;
                    Color32 c = pixels == null ? input[row + x] : (Color32)pixels[i];
                    // 抬起深色衣料的亮度，保留衣褶、头发和手套的明暗差别。透明度仍取原像素。
                    byte light = (byte)(152 + Mathf.Min(99, (c.r + 2 * c.g + c.b) / 5));
                    output[i] = new Color32(light, light, light, c.a);
                }
            }
            // 只提亮剪影内一像素，勾出肩、臂和双腿，人物外不加描边也不增加透明度。
            for (int i = w + 1; i < w * (h - 1) - 1; ++i)
            {
                byte alpha = output[i].a;
                if (alpha < 64 || i % w == 0 || i % w == w - 1) continue;
                if (output[i-1].a < 64 || output[i+1].a < 64 || output[i-w].a < 64 || output[i+w].a < 64)
                    output[i] = new Color32(255, 255, 255, alpha);
            }
            tex.Apply(false, true);
            mask = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(frame.pivot.x / w, frame.pivot.y / h),
                frame.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            lungeMasks.Add(frame, mask);
            return mask;
        }

        void LeaveLungeGhost(int order)
        {
            if (!body.sprite) return;
            var sr = lungeGhosts[2].sr;
            if (!sr) sr = Sprites.Make(null, "Afterimage", null, Color.clear, order, body.transform.position);
            sr.sprite = LungeMask(body.sprite);
            sr.transform.position = body.transform.position;
            sr.transform.localScale = body.transform.lossyScale;
            sr.flipX = body.flipX;
            sr.flipY = body.flipY;
            sr.sortingOrder = order;
            sr.enabled = true;
            lungeGhosts[2] = lungeGhosts[1];
            lungeGhosts[1] = lungeGhosts[0];
            lungeGhosts[0] = (sr, Time.unscaledTime);
        }

        void LateUpdate()
        {
            // 命中停顿不延长残影。近、中、远依次从 45%、30%、15% 开始，最后 60 毫秒消隐。
            for (int i = 0; i < lungeGhosts.Length; ++i)
            {
                var (sr, born) = lungeGhosts[i];
                if (!sr || !sr.enabled) continue;
                float age = Time.unscaledTime - born;
                if (age >= 0.18f) { sr.enabled = false; continue; }
                float alpha = (0.45f - i * 0.15f) * Mathf.Clamp01((0.18f - age) / 0.06f);
                sr.color = new Color(0.06f, 0.90f, 1f, alpha);
            }
        }

        void OnDestroy()
        {
            foreach (var ghost in lungeGhosts) if (ghost.sr) Destroy(ghost.sr.gameObject);
            foreach (var mask in lungeMasks.Values) { Destroy(mask.texture); Destroy(mask); }
        }

        /// <summary>FixedUpdate 里调：突进中返回 true（这一帧的移动由突进接管）。</summary>
        bool FixedLunge()
        {
            if (lungeT <= 0f) return false;
            rb.linearVelocity = lungeVel;
            lungeT -= Time.fixedDeltaTime;
            if (lungeT <= 0f)
            {
                rb.linearVelocity = lungeVel.normalized * moveSpeed * 0.5f;
                if (lungeInvuln && dashT <= 0f && !jumping) hp.invulnerable = false;   // 跳跃的无敌等落地再解
            }
            return true;
        }

        // ================================================================ 各个技能
        void CastSkill(WeaponDef w)
        {
            Vector2 chest = ChestPos, aim = AimDir, muzzle = Muzzle();
            float ang = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
            switch (w.name)
            {
                // ---------------- 手枪
                case "Alleyway Pistol":                                     // 扇击：六发扇形
                    for (int i = 0; i < 6; i++) Fire(w, muzzle, Rot(aim, Mathf.Lerp(-15f, 15f, i / 5f)), 1f);
                    Sfx.Play(Sfx.ShotSound(w), 1f, null, 0.08f, 0f); CameraRig.Shake(0.1f);
                    break;
                case "Harmonic Smart Pistol":                               // 锁定齐射：最多 4 个目标各一发追踪弹
                {
                    var targets = Nearest(12f, 4);
                    if (targets.Count == 0) Fire(w, muzzle, aim, 1.5f).homing = 720f;
                    foreach (var e in targets)
                    {
                        Vector2 d = ((Vector2)e.transform.position + Vector2.up * 0.9f - muzzle).normalized;
                        Fire(w, muzzle, d, 1.5f).homing = 720f;
                        PixelFx.Play(PixelFx.Cross(4), (Vector2)e.transform.position + Vector2.up * 0.9f, 45f, w.color, 20f);
                    }
                    Sfx.Play(Sfx.ShotSound(w), 1f, null, 0.08f, 0f);
                    break;
                }
                case "Verdict Revolver":                                    // 终审：一枪贯穿一条线
                {
                    Vector2 end = WallHit(muzzle, aim, 20f);
                    HitArea(w, p => InLine(p, muzzle, end, 0.45f), DamageOf(w) * 3f, p => aim, 9f);
                    PixelFx.Beam(muzzle, end, w.color, 7f, 0.25f); PixelFx.Beam(muzzle, end, Color.white, 2f, 0.12f);
                    PixelFx.Play(PixelFx.Ring(12), muzzle, ang, w.color, 20f);
                    Sfx.Play("shoot_sniper", 1f); CameraRig.Shake(0.25f); GameRoot.Hitstop(0.07f);
                    rb.linearVelocity -= aim * 6f;
                    break;
                }
                // ---------------- 自动步枪
                case "Veteran Assault Rifle":                               // 枪挂榴弹：落在准星
                {
                    float dist = Mathf.Clamp(Vector2.Distance(muzzle, AimPoint), 1.5f, 9f);
                    var pr = Projectile.Spawn(muzzle, aim, Team.Player, 12f, 0f, 0, Sprites.Hex("ffb347"), "grenade", 0.15f, dist / 12f, 0f, 0, 2.2f, Mathf.Max(3f, DamageOf(w) * 5f)); pr.skill = true;
                    pr.weapon = w;
                    Sfx.Play("shoot_launcher", 1f);
                    break;
                }
                case "Torrent SMG":                                         // 泼水扫射：2.5 秒射速翻倍、不耗子弹
                    visual?.Pulse(w.color, 2.5f);
                    skillRateW = w; skillRateMul = 2f; skillRateUntil = freeAmmoUntil = Time.time + 2.5f;
                    Effects.Flash(chest, w.color, 3f, 1.4f, 0.2f); Sfx.Play("buff", 0.9f);
                    break;
                case "Hornet Seeker SMG":                                   // 放蜂：12 只追踪蜂刺
                    for (int i = 0; i < 12; i++) Fire(w, chest, Rot(Vector2.right, i * 30f), 1.5f, null, 0.7f).homing = 400f;
                    Sfx.Play("hack_fire", 0.8f); Effects.Flash(chest, w.color, 3f, 1.2f, 0.15f);
                    break;
                case "Neon Hime Arc Rifle":                                 // 霓姬之歌：电弧跳 6 个敌人
                {
                    var e = Enemy.NearestHostile(chest, 8f, null);
                    if (e == null) { PixelFx.Play(PixelFx.Zap(9), muzzle + aim, 0f, w.color, 22f); break; }
                    Vector2 c = (Vector2)e.transform.position + Vector2.up * 0.9f;
                    Projectile.ArcFx(muzzle, c, w.color);
                    if (e.Hp.Damage(DamageOf(w) * 2f, (c - muzzle).normalized, DamageKind.Shock)) e.Paralyze(1f);
                    Projectile.Chain(c, e.Hp, 5, DamageOf(w) * 2f, w.color, Team.Player);
                    Sfx.Play("shock_live", 1f); CameraRig.Shake(0.12f);
                    break;
                }
                // ---------------- 霰弹枪
                case "Skullsplitter Shotgun":                               // 破门：近距离大锥形 + 重击退，自己也被推开
                    HitArea(w, p => InCone(p, chest, aim, 3.2f, 70f), DamageOf(w) * 5f, p => (p - chest).normalized, 16f);
                    PixelFx.Play(PixelFx.Muzzle(14), muzzle, ang, w.color, 30f); PixelFx.Play(PixelFx.Puff(8), muzzle + aim, 0f, new Color(0.5f, 0.46f, 0.44f, 0.6f), 12f, 4990);
                    Sfx.Play("shoot_shotgun", 1f); CameraRig.Shake(0.25f); GameRoot.Hitstop(0.05f);
                    rb.linearVelocity -= aim * 8f;
                    break;
                case "Sawn-Off Double Barrel":                              // 回旋：一圈霰弹
                    for (int i = 0; i < 20; i++) Fire(w, chest, Rot(Vector2.right, i * 18f + UnityEngine.Random.Range(-4f, 4f)), 1f);
                    Sfx.Play("shoot_shotgun", 1f); CameraRig.Shake(0.2f);
                    break;
                case "Dragon's Breath Shotgun":                             // 龙吼：一锥火
                    HitArea(w, p => InCone(p, chest, aim, 4.2f, 60f), DamageOf(w) * 2f, p => (p - chest).normalized, 6f, (e, h) => Burning.Apply(h, 2.5f, w.color));
                    for (int i = 0; i < 14; i++) Fire(w, muzzle, Rot(aim, UnityEngine.Random.Range(-30f, 30f)), 0.6f, "ember", UnityEngine.Random.Range(0.6f, 1f)).burn = 2f;
                    Effects.Flash(muzzle + aim * 2f, w.color, 5f, 2f, 0.3f); Sfx.Play("shoot_flame", 1f); CameraRig.Shake(0.15f);
                    break;
                // ---------------- 狙击步枪
                case "Spike Bolt-Action":                                   // 跳弹：撞墙弹 4 次
                {
                    Fire(w, muzzle, aim, 1.5f, null, 1f, 2, 0f, 0f, w.life * 2f / Weapons.BulletSpeedMul, 4);
                    Sfx.Play("shoot_sniper", 1f); CameraRig.Shake(0.12f);
                    break;
                }
                case "Ghost Unicorn Railsniper":                            // 幽灵标记：接下来 3 下必暴击
                    visual?.Pulse(w.color, 1.5f);
                    forcedCritW = w; forcedCrits = 3;
                    PixelFx.Play(PixelFx.Cross(9), chest + Vector2.up * 0.6f, 45f, w.color, 18f); Effects.Flash(chest, w.color, 3f, 1.5f, 0.25f);
                    Sfx.Play("buff", 1f);
                    break;
                case "Wrath Railgun":                                       // 过载轰击：蓄力半秒，巨型光束
                    StartCoroutine(Overcharge(w));
                    break;
                // ---------------- 机枪
                case "Meatgrinder HMG":                                     // 弹幕墙：一排子弹并排往前
                {
                    Vector2 side = Vector2.Perpendicular(aim);
                    for (int i = 0; i < 15; i++) Fire(w, muzzle + side * Mathf.Lerp(-2.6f, 2.6f, i / 14f), aim, 1.2f);
                    Sfx.Play("shoot_rifle", 1f); CameraRig.Shake(0.15f);
                    break;
                }
                case "Downpour Minigun":                                    // 暴雨螺旋：转一圈泼出 40 发
                    StartCoroutine(Spiral(w));
                    break;
                // ---------------- 爆炸武器
                case "Firework Grenade Launcher":                           // 终场烟花：扇形五发，五种颜色
                {
                    string[] cols = { "ff4fa0", "ffb030", "9cff6a", "ffffff", "c070ff" };
                    float dist = Mathf.Clamp(Vector2.Distance(muzzle, AimPoint), 2f, 8f);
                    for (int i = 0; i < 5; i++)
                    {
                        var pr = Projectile.Spawn(muzzle, Rot(aim, Mathf.Lerp(-20f, 20f, i / 4f)), Team.Player, 11f, 0f, 0, Sprites.Hex(cols[i]), "grenade", 0.15f, dist / 11f, 2f, 0, 1.8f, DamageOf(w) * 3f); pr.skill = true;
                        pr.weapon = w;
                    }
                    Sfx.Play("shoot_launcher", 1f); CameraRig.Shake(0.15f);
                    break;
                }
                case "Swarm Micro-Missiles":                                // 全弹发射：10 发追踪导弹
                    for (int i = 0; i < 10; i++)
                    {
                        var pr = Fire(w, muzzle, Rot(aim, Mathf.Lerp(-60f, 60f, i / 9f)), 1.5f, null, 0.8f, 0, Mathf.Max(1f, w.explode), Mathf.Max(1.5f, w.explodeDamage * 1.5f));
                        pr.homing = 300f;
                    }
                    Sfx.Play("shoot_launcher", 1f); CameraRig.Shake(0.2f);
                    break;
                // ---------------- 投掷
                case "Iron Star Shuriken":                                  // 旋星：八方向
                    for (int i = 0; i < 8; i++) Fire(w, chest, Rot(Vector2.right, i * 45f), 1.2f);
                    visual?.PlayThrow(aim); Sfx.Play("throw", 1f);
                    break;
                case "Willow Throwing Knives":                               // 刀雨：准星处落三轮
                    visual?.PlayThrow(aim); StartCoroutine(BladeRain(w, ClampAim(8f)));
                    break;
                case "Caltrops":                                            // 地刺阵：身边一圈
                    for (int i = 0; i < 6; i++)
                    {
                        Vector2 o = Rot(Vector2.right, i * 60f) * 2.2f; o.y *= 0.6f;
                        CaltropField.Spawn((Vector2)transform.position + o, null, DamageOf(w) * 1.5f, 8f);
                    }
                    visual?.PlayThrow(aim); Sfx.Play("throw", 1f);
                    break;
                case "Armorbreak Javelin":                                  // 爆破标枪：落点爆炸
                {
                    var pr = Projectile.Spawn(muzzle, aim, Team.Player, w.speed, DamageOf(w), 0, w.color, "javelin", w.radius, w.life * 1.2f, w.trail, 0, 2.4f, DamageOf(w) * 1.5f); pr.skill = true;
                    pr.weapon = w;
                    visual?.PlayThrow(aim); Sfx.Play("throw", 1f);
                    break;
                }
                case "Moon Chakram":                                        // 三月轮：三片飞出去再飞回来
                    for (int i = -1; i <= 1; i++) Fire(w, chest, Rot(aim, i * 25f), 1.2f);
                    visual?.PlayThrow(aim); Sfx.Play("throw", 1f);
                    break;
                case "Senbon Needles":                                      // 点穴：附近所有敌人中针定身
                    HitArea(w, p => InCircle(p, chest, 6f), DamageOf(w) * 2f, p => Vector2.zero, 0f, (e, h) =>
                    {
                        e.Paralyze(1.5f);
                        PixelFx.Beam(chest, (Vector2)e.transform.position + Vector2.up * 0.9f, w.color, 1f, 0.12f);
                    });
                    visual?.PlayThrow(aim); Sfx.Play("throw", 1f);
                    break;
                // ---------------- 特殊武器
                case "Mag Nailgun":                                         // 钉墙：12 根穿透钉
                    for (int i = 0; i < 12; i++) Fire(w, muzzle, Rot(aim, UnityEngine.Random.Range(-6f, 6f)), 1f, null, UnityEngine.Random.Range(0.85f, 1.1f), 3);
                    Sfx.Play(Sfx.ShotSound(w), 1f); CameraRig.Shake(0.12f);
                    break;
                case "Furnace Flamethrower":                                // 火墙：地上一排火，4 秒
                    FireZone.Spawn((Vector2)transform.position + aim * 1.2f, (Vector2)transform.position + aim * 6f, 7, 4f, 2.5f, DamageOf(w) * 2f, w.color);
                    Sfx.Play("shoot_flame", 1f);
                    break;
                case "Tether Arc Cannon":                                   // 特斯拉线圈：5 秒
                    TeslaNode.Spawn(ClampAim(6f) - Vector2.up * 0.9f, 5f, DamageOf(w) * 0.6f, w.color);
                    break;

                // ---------------- 刀
                case "Nameless":                                            // 拔刀突进：冲出去，路上的人和子弹一刀两断
                {
                    Vector2 from = transform.position, to = from + aim * 5f;
                    Lunge(aim, 5f, 0.14f, true);
                    visual?.PlayLunge(aim, 0.14f);
                    StartCoroutine(After(0.14f, () => visual?.PlaySlash(true, aim)));
                    int hits = HitArea(w, p => InLine(p, from + Vector2.up * 0.7f, to + Vector2.up * 0.7f, 0.9f), DamageOf(w) * 2.5f, p => aim, 8f);
                    for (int i = 0; i <= 5; i++) Projectile.CutInArc(Vector2.Lerp(from, to, i / 5f) + Vector2.up * 1.1f, aim, 1.2f, 360f, Team.Player, reflect: true);
                    Vector2 mid = (from + to) * 0.5f + Vector2.up * 1.1f;                 // 沿路一道长长的直线刀光，人冲过去之后刀痕才亮起来
                    StartCoroutine(After(0.1f, () =>
                    {
                        PixelFx.Play(PixelFx.SlashLine(Mathf.RoundToInt(5.4f * Sprites.PPU), 4), mid, ang, SlashTint(w), 18f, 6000, false, null, additive: false);
                        PixelFx.Play(PixelFx.SlashLine(Mathf.RoundToInt(5.4f * Sprites.PPU), 2), mid, ang, Color.white, 18f, 6001);
                    }));
                    Sfx.Play("swing", 1f); Sfx.Play("dash", 0.8f);
                    if (hits > 0) { GameRoot.Hitstop(0.06f); CameraRig.Kick(aim, 0.12f); }
                    break;
                }
                case "Pipe Machete":                                        // 乱砍：连砍三刀
                    StartCoroutine(Repeat(3, 0.12f, i => Melee(w)));
                    break;
                case "Daybreak Thermal Katana":                             // 日出斩：一记大横斩，刀过之处地上起火
                {
                    visual?.PlaySlash(true, aim); visual?.Pulse(w.color, 0.5f);
                    HitArea(w, p => InCone(p, chest, aim, 3.2f, 270f), DamageOf(w) * 2f, p => (p - chest).normalized, 8f, (e, h) => Burning.Apply(h, 2.5f, w.color));
                    PixelFx.Play(PixelFx.CleanSlash(Mathf.RoundToInt(3.2f * Sprites.PPU), 270f, "heavy"), chest, ang, w.color, 22f, 6000, swingFlip, transform);
                    Vector2 a1 = (Vector2)transform.position + Rot(aim, 80f) * 2.4f, a2 = (Vector2)transform.position + Rot(aim, -80f) * 2.4f, tip = (Vector2)transform.position + aim * 2.6f;
                    FireZone.Spawn(a1, tip, 4, 2.5f, 2f, DamageOf(w) * 0.5f, w.color);
                    FireZone.Spawn(tip, a2, 4, 2.5f, 2f, DamageOf(w) * 0.5f, w.color);
                    Effects.Flash(chest + aim, w.color, 6f, 2f, 0.35f); Sfx.Play("heavy_swing", 1f); CameraRig.Shake(0.18f);
                    break;
                }
                case "Mantis Arm Blades":                                   // 螳螂突袭：冲到最近的敌人面前，十字斩
                {
                    var e = Enemy.NearestHostile(chest, 6f, null);
                    Vector2 dir = e != null ? ((Vector2)e.transform.position - (Vector2)transform.position) : aim * 3f;
                    float dist = Mathf.Max(0f, dir.magnitude - 0.9f);
                    Lunge(dir.normalized, dist, 0.13f, true);
                    visual?.PlayLunge(dir, 0.13f);
                    float da = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    StartCoroutine(After(0.14f, () =>
                    {
                        Vector2 c = ChestPos + dir.normalized * 0.9f;
                        HitArea(w, p => InCircle(p, c, 1.6f), DamageOf(w) * 3f, p => dir.normalized, 6f);
                        CrossCrescent(w, c, da + 45f, true);                // 第一刀：左下往右上扫
                        visual?.PlaySlash(true, dir);
                        Sfx.Play("melee_hit", 1f);
                    }));
                    StartCoroutine(After(0.24f, () =>
                    {
                        Vector2 c = ChestPos + dir.normalized * 0.9f;
                        HitArea(w, p => InCircle(p, c, 1.6f), DamageOf(w) * 1.5f, p => dir.normalized, 8f);
                        CrossCrescent(w, c, da - 45f, false);               // 第二刀：左上往右下扫，和第一刀交叉
                        visual?.PlaySlash(false, dir);
                        Sfx.Play("melee_hit", 1f); CameraRig.Shake(0.12f); GameRoot.Hitstop(0.05f);
                    }));
                    Sfx.Play("swing", 1f);
                    break;
                }
                case "Monomolecular Wire":                                  // 翻花绳：线连上周围每个敌人，定身
                    visual?.PlaySlash(true, aim);                          // 一甩手，丝线弹出去缠住周围的敌人
                    HitArea(w, p => InCircle(p, chest, 4.2f), DamageOf(w) * 1.2f, p => Vector2.zero, 0f, (e, h) =>
                    {
                        e.Paralyze(1.2f);
                        PixelFx.Beam(chest, (Vector2)e.transform.position + Vector2.up * 0.9f, Color.white, 1f, 0.3f);
                    });
                    PixelFx.Play(PixelFx.Ring(18), chest, 0f, w.color, 18f); Sfx.Play("swing", 1f);
                    break;
                case "Butterfly Knife":                                     // 背刺：闪到最近敌人身后，必暴击
                {
                    var e = Enemy.NearestHostile(chest, 5f, null);
                    if (e == null) { Lunge(aim, 2.5f, 0.1f, true); visual?.PlayLunge(aim, 0.1f); break; }
                    Vector2 ep = e.transform.position, behind = ep + (ep - (Vector2)transform.position).normalized * 0.9f;
                    if (FreeSpot(behind)) { Effects.Afterimage(body, new Color(0.62f, 0.5f, 0.55f, 0.5f)); rb.position = behind; transform.position = behind; }
                    forcedCritW = w; forcedCrits = Mathf.Max(forcedCrits, 1);
                    visual?.PlaySlash(false, (ep - (Vector2)transform.position).sqrMagnitude > 0.01f ? ep - (Vector2)transform.position : aim);
                    HitArea(w, p => InCircle(p, ep + Vector2.up * 0.7f, 0.9f), DamageOf(w) * 2.5f, p => (p - (Vector2)transform.position).normalized, 4f);
                    { Vector2 sd = ep - (Vector2)transform.position; float sa = Mathf.Atan2(sd.y, sd.x) * Mathf.Rad2Deg;
                      PixelFx.Play(PixelFx.SlashLine(Mathf.RoundToInt(1.6f * Sprites.PPU), 2), ep + Vector2.up * 0.9f, sa, Color.white, 22f, 6001); }
                    Sfx.Play("swing", 1f);
                    break;
                }
                case "Whirl Chain Blade":                                   // 链刃连抽：左右来回抽四下，每下扫 220°
                    StartCoroutine(Repeat(4, 0.18f, i =>
                    {
                        Vector2 c = ChestPos, a = AimDir; float aa = Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg;
                        visual?.PlaySlash(true, a);
                        HitArea(w, p => InCone(p, c, a, w.range + 0.4f, 220f), DamageOf(w) * 0.8f, p => (p - c).normalized, 5f);
                        PixelFx.Play(PixelFx.CleanSlash(Mathf.RoundToInt((w.range + 0.4f) * Sprites.PPU), 220f, "chain"), c, aa, SlashTint(w), 26f, 6000, i % 2 == 1, transform, additive: false);
                        Sfx.Play("swing", 0.8f);
                    }));
                    break;
                case "Headsman Chainsaw Sword":                             // 轰油门：持续锯前方
                    StartCoroutine(Repeat(8, 0.15f, i =>
                    {
                        Vector2 c = ChestPos, a = AimDir;
                        HitArea(w, p => InCone(p, c, a, w.range + 0.3f, 120f), DamageOf(w) * 0.6f, p => a, 2f);
                        Effects.Sparks(c + a * w.range * 0.8f, Sprites.Hex("ffd27a"), 3, 4f);
                        CameraRig.Shake(0.05f);
                        if (i % 2 == 0) { Sfx.Play("heavy_swing", 0.6f); visual?.PlaySlash(i % 4 == 0, a); }
                    }));
                    break;
                // ---------------- 钝器
                case "Crowbar":                                             // 当头一棒：定身 1.5 秒
                    visual?.PlaySlash(false, aim);
                    HitArea(w, p => InCone(p, chest, aim, w.range + 0.5f, 70f), DamageOf(w) * 3f, p => aim, 6f, (e, h) => e.Paralyze(1.5f));
                    PixelFx.PlayShockwave((Vector2)transform.position + aim * 1.3f, Mathf.RoundToInt(1.6f * Sprites.PPU), w.color, 20f);
                    Sfx.Play("blunt_hit", 1f); CameraRig.Shake(0.15f); GameRoot.Hitstop(0.06f);
                    break;
                case "Ironbreak Power Hammer":                              // 震地：跳到准星处砸下去，大冲击波
                    StartCoroutine(Earthshaker(w));
                    break;
                case "Demolisher Hydraulic Fists":                          // 液压连拳：往前冲，五拳
                    Lunge(aim, 3f, 0.3f, false);
                    StartCoroutine(Repeat(5, 0.06f, i =>
                    {
                        Vector2 c = ChestPos, a = AimDir;
                        HitArea(w, p => InCone(p, c, a, 1.6f, 100f), DamageOf(w) * 0.9f, p => a, i == 4 ? 16f : 5f);
                        PixelFx.Play(PixelFx.Punch(Mathf.RoundToInt(1.4f * Sprites.PPU)), c + a * 0.5f, Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg, w.color, 30f);
                        Sfx.Play("blunt_hit", 0.7f);
                        visual?.PlaySlash(i % 2 == 0, a);
                    }));
                    break;
                case "Brass Knuckles":                                      // 左右勾拳：第二拳打飞
                    StartCoroutine(Repeat(2, 0.14f, i =>
                    {
                        Vector2 c = ChestPos, a = AimDir;
                        HitArea(w, p => InCone(p, c, a, 1.6f, 90f), DamageOf(w) * (i == 0 ? 1.8f : 2.5f), p => a, i == 0 ? 4f : 15f);
                        PixelFx.Play(PixelFx.Punch(Mathf.RoundToInt(1.3f * Sprites.PPU)), c + a * 0.5f, Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg, w.color, 30f);
                        Sfx.Play("blunt_hit", 1f); CameraRig.Shake(i == 0 ? 0.06f : 0.14f);
                        visual?.PlaySlash(i == 0, a);
                    }));
                    break;
                case "Stun Baton":                                          // 电击爆发：身边一圈定身 2 秒
                    visual?.PlaySlash(false, aim); visual?.Pulse(w.color, 0.4f);   // 电棍往地上一戳，电从脚下炸开
                    PixelFx.PlayShockwave(transform.position, Mathf.RoundToInt(3f * Sprites.PPU), w.color, 22f);
                    HitArea(w, p => InCircle(p, chest, 3f), DamageOf(w), p => (p - chest).normalized, 4f, (e, h) => e.Paralyze(2f));
                    ShockPuddle.Conduct(transform.position);
                    PixelFx.Play(PixelFx.Zap(12), chest, 0f, w.color, 22f); Effects.Flash(chest, w.color, 5f, 2f, 0.25f);
                    Sfx.Play("shock_live", 1f); CameraRig.Shake(0.12f);
                    break;
                case "Road Sign":                                           // 停！：前方子弹全挡掉，敌人推开
                    visual?.PlaySlash(false, aim);
                    Projectile.CutInArc(chest, aim, 4.5f, 180f, Team.Player);
                    HitArea(w, p => InCone(p, chest, aim, 4f, 180f), DamageOf(w), p => (p - chest).normalized, 14f);
                    PixelFx.PlayShockwave((Vector2)transform.position + aim * 1.5f, Mathf.RoundToInt(3f * Sprites.PPU), Sprites.Hex("e04030"), 18f);
                    GreyboxHUD.Popup(chest + aim * 1.5f + Vector2.up, "STOP", Sprites.Hex("ff4030"));
                    Sfx.Play("brute_slam", 1f); CameraRig.Shake(0.2f); GameRoot.Hitstop(0.05f);
                    break;
                // ---------------- 长柄
                case "Ice Pick":                                            // 冰锥连刺：一瞬间六下
                    StartCoroutine(Repeat(6, 0.05f, i =>
                    {
                        Vector2 c = ChestPos, a = AimDir;
                        HitArea(w, p => InLine(p, c, c + a * (w.range + 0.4f), 0.5f), DamageOf(w) * 0.8f, p => a, 2f);
                        PixelFx.Play(PixelFx.Thrust(Mathf.RoundToInt((w.range + 0.4f) * Sprites.PPU), false, false), c, Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg + UnityEngine.Random.Range(-6f, 6f), w.color, 40f);
                        Sfx.Play("thrust", 0.5f);
                        visual?.PlayThrust(a, 0.015f);
                    }));
                    break;
                case "Bayonet":                                             // 冲锋：往前冲，一路捅穿
                {
                    Vector2 from = transform.position, to = from + aim * 4f;
                    Lunge(aim, 4f, 0.18f, true);
                    visual?.PlayLunge(aim, 0.18f);
                    StartCoroutine(After(0.18f, () => visual?.PlayThrust(aim, 0.14f)));
                    HitArea(w, p => InLine(p, from + Vector2.up * 0.7f, to + Vector2.up * 0.7f, 0.7f), DamageOf(w) * 2f, p => aim, 9f);
                    PixelFx.Play(PixelFx.Thrust(Mathf.RoundToInt(2.4f * Sprites.PPU), false, true), to + Vector2.up * 1.1f, ang, w.color, 26f);
                    Sfx.Play("thrust", 1f);
                    break;
                }
                case "Rebar Spear":                                         // 撑杆跳：长矛一撑，从敌人头上跳过去，落地震一圈
                    StartCoroutine(PoleVault(w));
                    break;
                case "Fang Twin Daggers":                                   // 毒牙：4 秒内刺中附带中毒
                    visual?.Pulse(Venom, 4f); visual?.PlayThrust(aim, 0.1f);
                    venomUntil = Time.time + 4f;
                    Effects.Flash(chest, Venom, 3f, 1.4f, 0.25f); Sfx.Play("buff", 1f);
                    break;
                case "Piercer Mag-Lance":                                   // 磁轨贯穿：蓄力，长距离贯穿 + 定身
                    StartCoroutine(RailThrust(w));
                    break;
            }
        }

        // ---------------- 需要分几步的技能
        IEnumerator Overcharge(WeaponDef w)
        {
            Sfx.Play("hack_charge", 1f);
            visual?.Pulse(w.color, 0.6f);
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) { Effects.Flash(Muzzle(), w.color, 1f + t * 6f, 1f + t * 2f, 0.05f); shotVisual = true; lastShotTime = Time.time; yield return null; }
            recoil = 0.3f;
            Vector2 m = Muzzle(), a = AimDir, end = m + a * 30f;
            HitArea(w, p => InLine(p, m, end, 1.2f), DamageOf(w) * 2f, p => a, 12f, (e, h) => ShockPuddle.Conduct(e.transform.position));
            PixelFx.Beam(m, end, w.color, 22f, 0.45f); PixelFx.Beam(m, end, Color.white, 8f, 0.25f);
            Effects.Flash(m, w.color, 8f, 3f, 0.3f);
            Sfx.Play("shoot_sniper", 1f); Sfx.Play("explosion", 0.6f);
            CameraRig.Shake(0.4f); GameRoot.Hitstop(0.1f);
            rb.linearVelocity -= a * 10f;
        }

        IEnumerator Spiral(WeaponDef w)
        {
            float a0 = Mathf.Atan2(AimDir.y, AimDir.x) * Mathf.Rad2Deg;
            for (int i = 0; i < 40; i++)
            {
                Vector2 d = Rot(Vector2.right, a0 + i * 27f);
                skillAim = d; skillAimUntil = Time.time + 0.1f; shotVisual = true; lastShotTime = Time.time;   // 身体跟着枪口转圈
                Fire(w, ChestPos, d, 1f);
                if (i % 3 == 0) Sfx.Play("shoot_rifle", 0.6f, null, 0.05f, 0f);
                yield return new WaitForSeconds(0.03f);
            }
        }

        IEnumerator BladeRain(WeaponDef w, Vector2 at)
        {
            var mark = Effects.SpawnMarker(at, new Color(1f, 0.85f, 0.6f, 0.5f));
            yield return new WaitForSeconds(0.25f);
            if (mark != null) Destroy(mark);
            for (int k = 0; k < 3; k++)
            {
                HitArea(w, p => InCircle(p, at + Vector2.up * 0.7f, 2.2f), DamageOf(w) * 1.2f, p => Vector2.down, 0f);
                for (int i = 0; i < 6; i++) PixelFx.Play(PixelFx.Cross(4), at + UnityEngine.Random.insideUnitCircle * 2f, UnityEngine.Random.Range(0f, 90f), w.color, 26f);
                Sfx.Play("melee_hit", 0.6f, at, 0.1f, 0f);
                yield return new WaitForSeconds(0.18f);
            }
        }

        IEnumerator Earthshaker(WeaponDef w)
        {
            Vector2 feet = transform.position;
            Vector2 target = ClampAim(5f) - (ChestPos - feet);                    // 落点：准星处（最远 5 格）
            Vector2 to = target - feet;
            var warn = Sprites.Make(null, "SlamWarn", PixelFx.GroundRing(), new Color(1f, 0.6f, 0.2f, 0.5f), -29960, target);   // 地上先亮出落点
            float nat = PixelFx.GroundRing().bounds.size.x;
            warn.transform.localScale = new Vector3(9f / nat, 9f / nat, 1f);
            Sfx.Play("heavy_swing", 1f);
            visual?.Pulse(w.color, 0.3f);
            yield return Jump(to.sqrMagnitude > 1e-4f ? to : AimDir, to.magnitude, 0.12f, 0.45f, 1.5f);
            if (warn != null) Destroy(warn.gameObject);
            Vector2 f = transform.position, c = ChestPos;
            HitArea(w, p => InCircle(p, c, 4.5f), DamageOf(w) * 2f, p => (p - c).normalized, 14f, (e, h) => e.Paralyze(0.8f));
            PixelFx.PlayShockwave(f, Mathf.RoundToInt(4.5f * Sprites.PPU), w.color, 18f);
            PixelFx.Play(PixelFx.Puff(10), f + Vector2.up * 0.3f, 0f, new Color(0.5f, 0.46f, 0.42f, 0.6f), 10f, 4990);
            Effects.Splash(f, 24, 6f); Effects.Sparks(f, new Color(0.55f, 0.5f, 0.45f), 12, 6f);
            Sfx.Play("brute_slam", 1f); CameraRig.Shake(0.35f); GameRoot.Hitstop(0.08f);
        }

        IEnumerator RailThrust(WeaponDef w)
        {
            Sfx.Play("hack_charge", 0.8f);
            visual?.PlaySlashCharged(false, AimDir, 0.3f); visual?.Pulse(w.color, 0.4f);   // 蓄力：长枪收在身后
            for (float t = 0f; t < 0.3f; t += Time.deltaTime) { Effects.Flash(ChestPos + AimDir * 0.8f, w.color, 1.5f + t * 5f, 1.2f, 0.05f); yield return null; }
            Vector2 c = ChestPos, a = AimDir, end = WallHit(c, a, 7f);
            visual?.PlayThrust(a, 0.2f);                                                    // 蓄满了：长枪往前一捅到底
            HitArea(w, p => InLine(p, c, end, 0.6f), DamageOf(w) * 2.5f, p => a, 10f, (e, h) => { e.Paralyze(1f); ShockPuddle.Conduct(e.transform.position); });
            PixelFx.Beam(c, end, w.color, 6f, 0.25f);
            PixelFx.Play(PixelFx.Thrust(Mathf.RoundToInt(Vector2.Distance(c, end) * Sprites.PPU), false, true), c, Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg, w.color, 24f);
            Sfx.Play("thrust", 1f); Sfx.Play("shock_live", 0.7f); CameraRig.Shake(0.2f); GameRoot.Hitstop(0.06f);
            rb.linearVelocity += a * 6f;
        }

        // ================================================================ 技能共用的小工具
        /// <summary>十字斩的一刀：弯月刀光（颜色一层 + 白色外沿一层）。两刀一个翻、一个不翻，都往敌人那边鼓。</summary>
        void CrossCrescent(WeaponDef w, Vector2 at, float angle, bool flip)
        {
            int L = Mathf.RoundToInt(2.4f * Sprites.PPU);
            PixelFx.Play(PixelFx.Crescent(L, 12, 0.14f, false), at, angle, SlashTint(w), 20f, 6000, flip, null, additive: false);
            PixelFx.Play(PixelFx.Crescent(L, 12, 0.14f, true), at, angle, Color.white, 20f, 6001, flip);
        }

        Vector2 ChestPos => (Vector2)transform.position + Vector2.up * 1.1f;
        static Vector2 Rot(Vector2 v, float deg) => (Vector2)(Quaternion.Euler(0, 0, deg) * v);
        static bool InCircle(Vector2 p, Vector2 c, float r) => (p - c).sqrMagnitude <= r * r;
        static bool InCone(Vector2 p, Vector2 c, Vector2 dir, float r, float arc) => InCircle(p, c, r) && Vector2.Angle(dir, p - c) <= arc * 0.5f;
        static bool InLine(Vector2 p, Vector2 a, Vector2 b, float halfWidth)
        {
            Vector2 ab = b - a; float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).sqrMagnitude <= halfWidth * halfWidth;
        }

        /// <summary>准星位置，但不超过 maxDist。</summary>
        Vector2 ClampAim(float maxDist)
        {
            Vector2 c = ChestPos, d = AimPoint - c;
            return c + Vector2.ClampMagnitude(d, maxDist);
        }

        /// <summary>范围里的敌人各挨一下：伤害（会暴击）、击退、命中特效，extra 做附加效果。返回打中几个；近战武器的技能照样给近战奖励。</summary>
        int HitArea(WeaponDef w, Func<Vector2, bool> inside, float dmg, Func<Vector2, Vector2> knockDir, float knock, Action<Enemy, Health> extra = null)
        {
            int hits = 0, kills = 0; Vector2 hitSum = Vector2.zero;
            var kind = w.melee > 0 ? DamageKind.Melee : DamageKind.Bullet;
            foreach (var e in Enemy.All.ToArray())
            {
                if (e == null || e.Allied) continue;
                Vector2 c = (Vector2)e.transform.position + Vector2.up * 0.7f;
                var h = e.Hp;
                if (h == null || h.IsDead || !inside(c)) continue;
                Vector2 kd = knockDir(c);
                if (!h.Damage(CritDamage(w, e, dmg, out bool crit), kd.sqrMagnitude > 1e-4f ? kd : Vector2.zero, kind)) continue;
                hits++;
                if (crit) OnCrit(c + Vector2.up * 0.2f, e);
                else HitFeel.SkillHitMark(c + Vector2.up * 0.1f, w.color);                     // 技能打中：暴击样式的闪光
                if (h.IsDead) kills++;
                if (knock > 0f && kd.sqrMagnitude > 1e-4f) { var erb = e.GetComponent<Rigidbody2D>(); if (erb != null) erb.linearVelocity = kd.normalized * knock; }
                extra?.Invoke(e, h);
                hitSum += c; 
            }
            if (hits > 0) HitFeel.SkillLanded(hitSum / hits, hitSum / hits - ChestPos, hits, w.melee == 2 ? 1f : w.melee > 0 ? 0.7f : 0.6f);
            if (w.melee > 0 && hits > 0) MeleeReward(hits, kills);
            return hits;
        }

        /// <summary>按这把武器的样子打一发子弹（不耗子弹、不会变成可以捡回来的投掷物）。</summary>
        Projectile Fire(WeaponDef w, Vector2 from, Vector2 dir, float dmgMul, string kind = null, float speedMul = 1f,
                        int pierce = 0, float explode = 0f, float explodeDmg = 0f, float life = -1f, int bounces = 0)
        {
            float sm = w.thrown ? 1f : Weapons.BulletSpeedMul;
            var pr = Projectile.Spawn(from, dir, Team.Player, w.speed * sm * speedMul, DamageOf(w) * dmgMul, bounces, w.color, kind ?? w.bullet,
                                      w.radius, life > 0f ? life : w.life / sm, w.trail, pierce + w.pierce, explode, explodeDmg);
            pr.weapon = w; pr.chain = w.chain; pr.burn = BurnDps(w); pr.skill = true;
            return pr;
        }

        /// <summary>离零最近的几个敌人。</summary>
        List<Enemy> Nearest(float range, int count)
        {
            var list = new List<Enemy>();
            Vector2 c = ChestPos;
            foreach (var e in Enemy.All) if (e != null && !e.Allied && Vector2.Distance(e.transform.position, c) <= range) list.Add(e);
            list.Sort((a, b) => Vector2.Distance(a.transform.position, c).CompareTo(Vector2.Distance(b.transform.position, c)));
            if (list.Count > count) list.RemoveRange(count, list.Count - count);
            return list;
        }

        /// <summary>从 from 往 dir 走 maxDist，碰到墙（不是人、不是触发器）就停在墙前。</summary>
        static Vector2 WallHit(Vector2 from, Vector2 dir, float maxDist)
        {
            foreach (var h in Physics2D.RaycastAll(from, dir, maxDist))
                if (!h.collider.isTrigger && h.collider.GetComponentInParent<Health>() == null) return h.point - dir * 0.1f;
            return from + dir * maxDist;
        }

        /// <summary>这个位置能站人吗（没有墙、掩体）。</summary>
        static bool FreeSpot(Vector2 feet)
        {
            foreach (var c in Physics2D.OverlapCircleAll(feet + Vector2.up * 0.25f, 0.35f))
                if (!c.isTrigger && c.GetComponentInParent<Health>() == null) return false;
            return true;
        }

        /// <summary>突进：dist 远、time 秒内冲过去（物理照常，撞墙会停）；invuln：途中无敌。</summary>
        IEnumerator PoleVault(WeaponDef w)
        {
            Sfx.Play("heavy_swing", 0.8f);
            yield return Jump(AimDir, 5f, 0.08f, 0.42f, 1.7f);
            Vector2 f = transform.position, c = ChestPos;
            HitArea(w, p => InCircle(p, c, 2.6f), DamageOf(w) * 2f, p => (p - c).normalized, 12f);
            PixelFx.PlayShockwave(f, Mathf.RoundToInt(2.6f * Sprites.PPU), w.color, 20f);
            Effects.Splash(f, 12, 4f);
            Sfx.Play("blunt_hit", 1f); CameraRig.Shake(0.18f);
        }

        // ---------------- 跳跃
        /// <summary>
        /// 跳起来：先蹲 crouch 秒，再在 air 秒内往 dir 跳 dist（碰到墙、掩体停在前面；落点站不下就往回收），最高离地 height。
        /// 空中无敌（子弹从身下飞过去，敌人打不到），而且不和敌人碰撞，能从敌人头上越过去。落地后协程结束，接着写落地效果。
        /// </summary>
        IEnumerator Jump(Vector2 dir, float dist, float crouch, float air, float height)
        {
            Vector2 d = dir.sqrMagnitude > 1e-4f ? dir.normalized : AimDir;
            jumping = true;
            visual?.PlayJump(d, crouch, air);
            if (crouch > 0f) yield return new WaitForSeconds(crouch);

            Vector2 feet = transform.position;
            Vector2 end = WallHit(feet + Vector2.up * 0.25f, d, Mathf.Max(0f, dist)) - Vector2.up * 0.25f;   // 敌人不挡，墙和掩体挡
            float len = Mathf.Max(0f, Vector2.Dot(end - feet, d));
            while (len > 0.3f && !FreeSpot(feet + d * len)) len -= 0.3f;                       // 落点站不下：往回收
            hp.invulnerable = true;
            IgnoreEnemies(true);
            Lunge(d, len, air, true);
            Sfx.Play("dash", 0.7f);
            Effects.Splash(feet + Vector2.up * 0.1f, 6, 3f);

            var lift = JumpLift.Of(transform);
            for (float t = 0f; t < air; t += Time.deltaTime)
            {
                float u = t / air;
                lift.Height = 4f * u * (1f - u) * height;                                       // 抛物线
                yield return null;
            }
            lift.Height = 0f;
            lungeT = 0f;
            IgnoreEnemies(false);
            if (dashT <= 0f) hp.invulnerable = false;
            jumping = false;
            Vector2 land = transform.position;
            PixelFx.Play(PixelFx.Puff(8), land + Vector2.up * 0.2f, 0f, new Color(0.5f, 0.46f, 0.42f, 0.55f), 12f, 4990);
            Sfx.Play("blunt_hit", 0.5f);
            HitFeel.Rumble(0.4f, 0.2f, 0.08f);
        }

        /// <summary>跳跃中不和敌人碰撞（on = false 时恢复）。</summary>
        void IgnoreEnemies(bool on)
        {
            var feetCol = GetComponent<CircleCollider2D>();
            if (feetCol == null) return;
            if (on)
            {
                foreach (var e in Enemy.All)
                {
                    if (e == null) continue;
                    foreach (var c in e.GetComponentsInChildren<Collider2D>())
                        if (!c.isTrigger) { Physics2D.IgnoreCollision(feetCol, c, true); jumpIgnored.Add(c); }
                }
            }
            else
            {
                foreach (var c in jumpIgnored) if (c != null) Physics2D.IgnoreCollision(feetCol, c, false);
                jumpIgnored.Clear();
            }
        }

        void Lunge(Vector2 dir, float dist, float time, bool invuln)
        {
            if (dir.sqrMagnitude < 1e-4f || dist <= 0.01f) return;
            lungeVel = dir.normalized * dist / time; lungeT = time; lungeInvuln = invuln;
            if (invuln) hp.invulnerable = true;
        }

        IEnumerator Repeat(int n, float interval, Action<int> act)
        {
            for (int i = 0; i < n; i++)
            {
                if (IsDead) yield break;
                act(i);
                if (i < n - 1) yield return new WaitForSeconds(interval);
            }
        }

        IEnumerator After(float t, Action act)
        {
            yield return new WaitForSeconds(t);
            if (!IsDead) act();
        }
    }
}
