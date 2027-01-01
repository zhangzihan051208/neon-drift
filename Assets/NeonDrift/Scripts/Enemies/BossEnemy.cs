using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 第一章 Boss「排水王」老汉克的旧军用机甲（StreamingAssets/Enemies/boss，零的 2 倍高）。
    /// 四招：踩踏（脚下红圈）、扫射（扇形弹幕，躲柱子后面）、冲撞（撞到柱子晕 2 秒，柱子撞 3 次倒）、甩管（高压水流，地上留积水）。
    /// 生命掉到一半进第二阶段：开闸放水，中场全是积水，踩踏会让附近的积水带电；两个变电箱可以骇入，反过来电他（他站在水里）。
    /// 晕住的时候受到的伤害翻倍。场地、积水、柱子、泵、变电箱和战后流程在 BossArena 里。
    /// </summary>
    public class BossEnemy : Enemy
    {
        public BossArena arena;

        enum St { Intro, Walk, StompWind, StompRecover, GunWind, Gun, ChargeWind, Charge, Stunned, HoseWind, Hose, Recover, PhaseChange }
        St st = St.Intro;
        float t, walkT;
        string last = "";
        Vector2 aim, chargeDir;
        float sweepFrom, sweepTo, fireT, poolT, sweepDur;
        bool chargeHit;
        Vector2 lastPos, detour;
        float stuckT, detourT;
        float shockCd;
        SpriteRenderer warn;

        public bool Phase2 { get; private set; }
        public bool IsStunned => st == St.Stunned;
        // 水面提示只跟已起手的二阶段踩踏同步，打断或转招就撤掉。
        internal bool WarningWater => Phase2 && st == St.StompWind;
        // 直接读踩踏物理帧的进度。停顿、减速与中断时水面和声音不会各走各的时钟。
        internal float WaterWindAge => WarningWater ? Mathf.Max(0f, .9f * Slow - t) : -1f;
        public float HpFrac => hp != null ? Mathf.Clamp01(hp.hp / hp.max) : 0f;

        public const float StompRadius = 3.2f;

        protected override float MaxHp => 90f;
        protected override int CreditDrop => 25;
        protected override float EnergyChance => 1f;
        protected override float AmmoChance => 1f;
        protected override Color BodyColor => Sprites.Hex("4a4636");
        protected override Vector2Int BodyPixels => new Vector2Int(64, 92);      // 受击框约 3.6 × 5.2 单位
        protected override string ArtId => "boss";
        protected override float ArtScale => 2f;
        protected override float KnockbackTaken => 0f;
        protected override float HitStunTaken => 0f;
        protected override bool Metal => true;
        // 身体比脚宽得多：离主楼、护栏都要留出半个机甲宽
        protected override float MarginBack => 3.4f;
        protected override float MarginFront => 3.0f;
        public override bool CanHack => false;                                   // 机甲本身骇不动，要去骇变电箱

        float Slow => Phase2 ? 0.8f : 1f;                                        // 第二阶段出招更快

        protected override void OnBuilt()
        {
            rb.mass = 400f;                                                      // 零推不动它
            var feet = GetComponent<CircleCollider2D>();
            feet.radius = 1.15f;                                                 // 脚下占地约 2.4 个零宽
            feet.offset = new Vector2(0f, 0.35f);
            warn = Sprites.Make(transform, "StompWarn", PixelFx.GroundRing(), new Color(1f, 0.25f, 0.2f, 0f), -3, new Vector2(0f, 0.1f));
            warn.sharedMaterial = Glow.Mat();
            hp.Modify = (amt, kind) => st == St.Stunned ? amt * 2f : amt;       // 晕住时伤害翻倍
            hp.Damaged += (amt, dir) => { if (!Phase2 && !hp.IsDead && hp.hp <= hp.max * 0.5f) EnterPhase2(); };
            t = 1.6f;
        }

        protected override void OnDeath()
        {
            Telegraph(false);
            if (arena != null) arena.OnBossDead(transform.position, faceDir);
        }

        // ---------------------------------------------------------------- 动画
        protected override void AnimateArt()
        {
            switch (st)
            {
                case St.StompWind: art.Face(faceDir); art.Play("stomp_windup", 6f / (0.9f * Slow), false); return;
                case St.StompRecover: art.Face(faceDir); art.Play("stomp", 10f, false); return;
                case St.GunWind: art.Face(aim); art.Play("gun_windup", 4f / (0.6f * Slow), false); return;
                case St.Gun: art.Face(aim); art.Play("gun_fire", 14f, true); return;
                case St.ChargeWind: art.Face(chargeDir); art.Play("charge_windup", 4f / (0.8f * Slow), false); return;
                case St.Charge: art.Face(chargeDir); art.Play("charge", 14f, true); return;
                case St.Stunned: art.Play("stunned", 8f, true); return;
                case St.HoseWind: art.Face(aim); art.Play("hose_windup", 4f / (0.6f * Slow), false); return;
                case St.Hose: art.Face(aim); art.Play("hose_spray", 12f, true); return;
                case St.PhaseChange: art.Play("phase2", 6f, false); return;
            }
            Vector2 v = rb.linearVelocity;
            if (v.sqrMagnitude > 0.2f) { art.Face(v); art.Play("walk", 7f, true); }
            else { art.Face(faceDir); art.Play("idle", 4f, true); }
        }

        void SetWarn(float a, float k, float radius)
        {
            var c = warn.color; c.a = a; warn.color = c;
            float nat = PixelFx.GroundRing().bounds.size.x;
            float d = radius * 2f * Mathf.Lerp(0.3f, 1f, k) / nat;
            warn.transform.localScale = new Vector3(d, d, 1f);
        }

        Vector2 Muzzle => (Vector2)transform.position + Vector2.up * 2.6f + aim.normalized * 1.6f;
        Vector2 HoseMouth => (Vector2)transform.position + Vector2.up * 1.6f + aim.normalized * 1.8f;

        // ---------------------------------------------------------------- 外部调用
        /// <summary>站在带电的积水里被变电箱电到：掉血并晕 3 秒（4 秒内只电一次）。</summary>
        public void Shocked(float damage, float seconds)
        {
            if (hp.IsDead || shockCd > 0f || st == St.PhaseChange) return;
            shockCd = 4f;
            Stun(seconds);
            hp.Damage(damage, Vector2.zero, DamageKind.Shock);
            Effects.Sparks(Center, Sprites.Hex("bff6ff"), 16, 6f);
            PixelFx.Play(PixelFx.Zap(7), Center, 0f, Sprites.Hex("9ff4ff"), 20f);
        }

        /// <summary>愣住 / 晕住 seconds 秒（撞柱子、泵被打坏、被电）。</summary>
        public void Stun(float seconds)
        {
            if (hp.IsDead) return;
            Telegraph(false); SetWarn(0f, 0f, StompRadius);
            st = St.Stunned; t = seconds;
            rb.linearVelocity = Vector2.zero;
            art?.Play("stunned", 8f, true, true);
        }

        void EnterPhase2()
        {
            Phase2 = true;
            Telegraph(false); SetWarn(0f, 0f, StompRadius);
            st = St.PhaseChange; t = 1.8f;
            hp.invulnerable = true;
            rb.linearVelocity = Vector2.zero;
            art?.Play("phase2", 6f, false, true);
            CameraRig.Shake(0.3f);
            arena?.BeginPhase2();
        }

        // ---------------------------------------------------------------- 行为
        protected override void FixedUpdate()
        {
            if (shockCd > 0f) shockCd -= Time.fixedDeltaTime;
            base.FixedUpdate();
        }

        protected override void Think(Vector2 target, Health targetHp)
        {
            Vector2 to = target - Pos;
            float dist = to.magnitude;
            float dt = Time.fixedDeltaTime;
            t -= dt;
            switch (st)
            {
                case St.Intro:
                    rb.linearVelocity = Vector2.zero; faceDir = to;
                    if (t <= 0f) { st = St.Walk; walkT = 0.6f; }
                    break;

                case St.Walk:
                    faceDir = to;
                    walkT -= dt;
                    {
                        // 被柱子、泵挡住走不动：往侧面绕一下
                        float spd = Phase2 ? 2.4f : 2.0f;
                        bool want = dist > 3.2f;
                        float moved = (Pos - lastPos).magnitude / dt; lastPos = Pos;
                        if (want && detourT <= 0f && moved < spd * 0.3f) { stuckT += dt; if (stuckT > 0.35f) { detourT = 0.9f; detour = Vector2.Perpendicular(to.normalized) * (Random.value < 0.5f ? 1f : -1f); stuckT = 0f; } }
                        else stuckT = 0f;
                        if (detourT > 0f) { detourT -= dt; rb.linearVelocity = (detour + to.normalized * 0.3f).normalized * spd; }
                        else rb.linearVelocity = want ? to.normalized * spd : Vector2.zero;
                    }
                    if (walkT <= 0f) PickAttack(to, dist);
                    break;

                case St.StompWind:
                {
                    rb.linearVelocity = Vector2.zero;
                    float w = 0.9f * Slow;
                    SetWarn(0.35f + 0.45f * (1f - t / w), 1f - t / w, StompRadius);
                    if (t <= 0f) Stomp(to, targetHp);
                    break;
                }
                case St.StompRecover:
                case St.Recover:
                    rb.linearVelocity = Vector2.zero;
                    if (t <= 0f) { st = St.Walk; walkT = Random.Range(0.9f, 1.6f) * Slow; }
                    break;

                case St.GunWind:
                    rb.linearVelocity = Vector2.zero;
                    if (Random.value < 0.3f) Effects.Flash(Muzzle, EnemyFx.Core, 1.5f, 1.2f, 0.06f);   // 枪口发光
                    if (t <= 0f)
                    {
                        Telegraph(false);
                        st = St.Gun; sweepDur = 2f; t = sweepDur; fireT = 0f;
                        float baseAng = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
                        float side = Random.value < 0.5f ? 1f : -1f;
                        sweepFrom = baseAng - 55f * side; sweepTo = baseAng + 55f * side;
                    }
                    break;

                case St.Gun:
                {
                    rb.linearVelocity = Vector2.zero;
                    float k = 1f - t / sweepDur;
                    float ang = Mathf.LerpAngle(sweepFrom, sweepTo, Mathf.SmoothStep(0f, 1f, k));
                    aim = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                    faceDir = aim;
                    fireT -= dt;
                    if (fireT <= 0f)
                    {
                        fireT = Phase2 ? 0.075f : 0.09f;
                        Projectile.Spawn(Muzzle, aim, MyTeam, 9.5f, 1f, 0, Sprites.Hex("ff3b6b"), 0.14f, 3.5f);
                        Sfx.Play("enemy_shoot", 0.55f, Muzzle, 0.1f, 0.05f);
                    }
                    if (t <= 0f) { st = St.Recover; t = 0.7f * Slow; }
                    break;
                }

                case St.ChargeWind:
                    rb.linearVelocity = -chargeDir * 0.6f;                         // 后退半步
                    if (t > 0.25f) chargeDir = Vector2.Lerp(chargeDir, to.normalized, 0.15f).normalized;   // 最后 0.25 秒锁定方向
                    faceDir = chargeDir;
                    if (Random.value < 0.25f) Effects.SparksDir((Vector2)transform.position + Vector2.up * 2.2f, Vector2.up, new Color(0.85f, 0.88f, 0.9f, 0.7f), 2, 3f, 60f);   // 喷蒸汽
                    if (t <= 0f)
                    {
                        Telegraph(false);
                        st = St.Charge; t = 1.3f; chargeHit = false; lastPos = Pos;
                        Sfx.Play("enemy_lunge", 1f, Pos, 0.05f, 0.1f);
                        CameraRig.Shake(0.1f);
                    }
                    break;

                case St.Charge:
                {
                    // 被柱子、墙、泵挡住（实际速度掉下来）就停
                    float moved = (Pos - lastPos).magnitude / dt;
                    lastPos = Pos;
                    if (t < 1.15f && moved < 4f) { EndCharge(null); break; }
                    rb.linearVelocity = chargeDir * 15f;
                    if (!chargeHit && dist < 2.1f)
                    {
                        chargeHit = true;
                        bool hit = targetHp.Damage(2f, chargeDir, DamageKind.Melee);
                        var pl = Player;
                        if (!hit && pl != null && targetHp == pl.Hp && pl.IsDashing) pl.PerfectDodge();
                        if (hit) CameraRig.Shake(0.2f);
                    }
                    if (Random.value < 0.5f) Effects.Splash(Pos, 2, 3f);
                    if (t <= 0f) { st = St.Recover; t = 0.6f; rb.linearVelocity = Vector2.zero; }
                    break;
                }

                case St.Stunned:
                    rb.linearVelocity = Vector2.zero;
                    if (Random.value < 0.15f) Effects.Sparks(Center + Vector2.up * 1.5f + Random.insideUnitCircle, Sprites.Hex("fff0b0"), 1, 2f);
                    if (t <= 0f) { st = St.Recover; t = 0.4f; }
                    break;

                case St.HoseWind:
                    rb.linearVelocity = Vector2.zero;
                    aim = Vector3.Slerp(aim, to.normalized, 0.1f);
                    faceDir = aim;
                    if (t <= 0f) { Telegraph(false); st = St.Hose; t = 1.6f; fireT = 0f; poolT = 0.15f; }
                    break;

                case St.Hose:
                {
                    rb.linearVelocity = Vector2.zero;
                    // 水管慢慢跟着零转（每秒 55°），躲开它要横着跑
                    float cur = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg, want = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
                    cur = Mathf.MoveTowardsAngle(cur, want, 55f * dt);
                    aim = new Vector2(Mathf.Cos(cur * Mathf.Deg2Rad), Mathf.Sin(cur * Mathf.Deg2Rad));
                    faceDir = aim;
                    fireT -= dt;
                    if (fireT <= 0f)
                    {
                        fireT = 0.045f;
                        Vector2 d = Quaternion.Euler(0, 0, Random.Range(-7f, 7f)) * aim;
                        Projectile.Spawn(HoseMouth, d, MyTeam, Random.Range(10f, 12.5f), 1f, 0, Sprites.Hex("8fe6f2"), 0.15f, 0.65f);
                    }
                    poolT -= dt;
                    if (poolT <= 0f && arena != null)
                    {
                        poolT = 0.3f;
                        Vector2 at = HoseMouth + aim * Random.Range(3f, 6.5f);
                        arena.AddPool(Iso.Tile(at), Random.Range(1.4f, 2f), Random.Range(1.1f, 1.5f), 16f, 0.5f);   // 地上留一条积水
                    }
                    if (Random.value < 0.4f) Effects.SparksDir(HoseMouth, aim, new Color(0.6f, 0.9f, 0.95f, 0.8f), 2, 7f, 15f);
                    if (t <= 0f) { st = St.Recover; t = 0.6f * Slow; }
                    break;
                }

                case St.PhaseChange:
                    rb.linearVelocity = Vector2.zero;
                    if (t <= 0f) { hp.invulnerable = false; st = St.Walk; walkT = 0.5f; }
                    break;
            }
        }

        void PickAttack(Vector2 to, float dist)
        {
            string pick;
            float r = Random.value;
            if (dist < 4.5f) pick = r < 0.65f ? "stomp" : r < 0.85f ? "gun" : "hose";
            else if (dist > 8f) pick = r < 0.45f ? "charge" : r < 0.8f ? "gun" : "hose";
            else pick = r < 0.35f ? "hose" : r < 0.7f ? "gun" : r < 0.9f ? "charge" : "stomp";
            if (pick == last) pick = pick == "gun" ? "charge" : "gun";             // 不连续出同一招
            last = pick;
            aim = to.normalized; faceDir = to;
            switch (pick)
            {
                case "stomp":
                    st = St.StompWind; t = 0.9f * Slow; Telegraph(true);
                    art?.Play("stomp_windup", 6f / (0.9f * Slow), false, true);
                    break;
                case "gun":
                    st = St.GunWind; t = 0.6f * Slow; Telegraph(true);
                    art?.Play("gun_windup", 4f / (0.6f * Slow), false, true);
                    break;
                case "charge":
                    st = St.ChargeWind; t = 0.8f * Slow; chargeDir = to.normalized; Telegraph(true);
                    art?.Play("charge_windup", 4f / (0.8f * Slow), false, true);
                    break;
                default:
                    st = St.HoseWind; t = 0.6f * Slow; Telegraph(true);
                    art?.Play("hose_windup", 4f / (0.6f * Slow), false, true);
                    break;
            }
        }

        void Stomp(Vector2 to, Health targetHp)
        {
            Telegraph(false); SetWarn(0f, 0f, StompRadius);
            Vector2 at = Pos + Vector2.up * 0.1f;
            EnemyFx.Shockwave(at, StompRadius, false);
            Effects.Flash(at, EnemyFx.Core, 5f, 1.8f, 0.12f);
            Effects.Splash(at, 18, 5f);
            CameraRig.Shake(0.25f);
            Sfx.Play("brute_slam", 1f, at);
            if (to.magnitude < StompRadius)
            {
                bool hit = targetHp.Damage(1f, to.normalized, DamageKind.Melee);
                var pl = Player;
                if (!hit && pl != null && targetHp == pl.Hp && pl.IsDashing) pl.PerfectDodge();
            }
            if (Phase2 && arena != null) arena.Electrify(at, 7f, 1.1f);           // 第二阶段：踩踏让附近的积水带电
            st = St.StompRecover; t = 0.8f * Slow;
            art?.Play("stomp", 10f, false, true);
        }

        void EndCharge(Collider2D with)
        {
            if (st != St.Charge) return;
            rb.linearVelocity = Vector2.zero;
            var pillar = with != null ? with.GetComponentInParent<BossPillar>() : null;
            if (pillar != null)
            {
                pillar.Hit(chargeDir);
                Stun(2f);                                                          // 撞柱子：晕 2 秒
                Sfx.Play("blunt_hit", 1f, Pos);
                CameraRig.Shake(0.35f);
                Effects.Sparks((Vector2)pillar.transform.position + Vector2.up * 1.2f, Sprites.Hex("c9c2b0"), 14, 5f);
                return;
            }
            var pump = with != null ? with.GetComponentInParent<BossPump>() : null;
            if (pump != null) pump.Bump();
            CameraRig.Shake(0.2f);
            st = St.Recover; t = 0.7f;
        }

        void OnCollisionEnter2D(Collision2D c)
        {
            if (st != St.Charge) return;
            if (c.collider.GetComponentInParent<PlayerController>() != null) return;   // 撞到零：零被撞开，冲撞继续
            EndCharge(c.collider);
        }
    }
}
