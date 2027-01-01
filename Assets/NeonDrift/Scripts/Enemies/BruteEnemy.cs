using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 锅炉工（钝器型近战）：又慢又壮，6 点生命，挨打几乎不退。走到 2 格内举起铁锤，脚下的红圈慢慢扩大（预警 0.7 秒），
    /// 然后砸地，红圈里的人受伤并被击飞。打完要缓 1 秒，是绕后输出的时机。
    /// </summary>
    /// 外观：StreamingAssets/Enemies/brute/（idle 用基准图、walk、windup 举扳手 = 预警、attack 砸地、recover 喘气拔扳手、hurt、death）。
    public class BruteEnemy : Enemy
    {
        public float speed = 2.2f, windup = 0.7f, recover = 1.0f, slamRadius = 1.9f, triggerRange = 2.0f, damage = 1f;

        enum State { Chase, Windup, Recover }
        State state; float t;
        SpriteRenderer warn;

        protected override float MaxHp => 6f;
        protected override int CreditDrop => 6;
        protected override float EnergyChance => 1f;
        protected override float AmmoChance => 0.2f;
        protected override Color BodyColor => Sprites.Hex("5a3a28");
        protected override Vector2Int BodyPixels => new Vector2Int(40, 56);    // 受击框约 2.3 × 3.2 单位，和图差不多大
        protected override string ArtId => "brute";
        protected override float ArtScale => 1.2f;
        float slamAnimT;

        protected override void AnimateArt()
        {
            if (slamAnimT > 0f) slamAnimT -= Time.deltaTime;
            if (state == State.Windup)
            {
                art.Face(faceDir);
                if (GameRoot.I && GameRoot.I.RoomIndex == 3)
                {
                    // 短路先缩肩，随即回到红圈指示的蓄力阶段。也覆盖普通命中造成的短暂停顿。
                    if (Paralyzed && stun > 0f && hurtT > 0f)
                        art.Play("hurt", 16f, false);
                    else
                        art.SamplePose("windup", windup - t, 6f / windup);
                }
                else art.Play("windup", 6f / windup, false);
                return;
            }
            if (slamAnimT > 0f) { art.Face(faceDir); art.Play("attack", 15f, false); return; }        // 砸下去 0.4 秒
            if (state == State.Recover) { art.Face(faceDir); art.Play("recover", 4f / Mathf.Max(0.2f, recover - 0.4f), false); return; }   // 剩下的时间喘气、把扳手拔起来
            if (hurtT > 0f) { art.Play("hurt", 16f, false); return; }
            base.AnimateArt();
        }
        protected override float KnockbackTaken => 1.5f;
        protected override float HitStunTaken => 0.04f;
        protected override bool Metal => true;

        protected override void OnBuilt()
        {
            warn = Sprites.Make(transform, "SlamWarn", PixelFx.GroundRing(), new Color(1f, 0.25f, 0.2f, 0f), -3, new Vector2(0f, 0.1f));
            warn.sharedMaterial = Glow.Mat();
        }

        protected override void OnAllegianceChanged() { state = State.Chase; Telegraph(false); SetWarn(0f, 0f); }

        void SetWarn(float a, float k)
        {
            var c = warn.color; c.a = a; warn.color = c;
            float nat = PixelFx.GroundRing().bounds.size.x;
            float d = slamRadius * 2f * Mathf.Lerp(0.3f, 1f, k) / nat;
            warn.transform.localScale = new Vector3(d, d, 1f);
        }

        protected override void Think(Vector2 target, Health targetHp)
        {
            Vector2 to = target - Pos;
            if (state == State.Chase) faceDir = to;
            switch (state)
            {
                case State.Chase:
                    rb.linearVelocity = to.normalized * speed;
                    if (to.magnitude < triggerRange) { state = State.Windup; t = windup; Telegraph(true); art?.Play("windup", 6f / windup, false, true); }
                    break;
                case State.Windup:
                    rb.linearVelocity = Vector2.zero;
                    t -= Time.fixedDeltaTime;
                    SetWarn(0.35f + 0.4f * (1f - t / windup), 1f - t / windup);
                    if (t <= 0f)
                    {
                        Telegraph(false); SetWarn(0f, 0f);
                        Vector2 at = Pos + Vector2.up * 0.1f;
                        Color col = Allied ? EnemyFx.AllyCore : EnemyFx.Core;
                        EnemyFx.Shockwave(at, slamRadius, Allied);
                        Effects.Flash(at, col, 4f, 1.6f, 0.1f);
                        Effects.Splash(at, 12, 4.5f);
                        CameraRig.Shake(0.15f);
                        Sfx.Play("brute_slam", 1f, at);
                        if (to.magnitude < slamRadius)
                        {
                            bool hit = targetHp.Damage(damage, to.normalized, DamageKind.Melee);
                            var pl = Player;
                            if (!hit && pl != null && targetHp == pl.Hp && pl.IsDashing) pl.PerfectDodge();
                        }
                        state = State.Recover; t = recover;
                        slamAnimT = 0.4f; art?.Play("attack", 15f, false, true);
                    }
                    break;
                case State.Recover:
                    rb.linearVelocity = Vector2.zero;
                    t -= Time.fixedDeltaTime;
                    if (t <= 0f) state = State.Chase;
                    break;
            }
        }
    }
}
