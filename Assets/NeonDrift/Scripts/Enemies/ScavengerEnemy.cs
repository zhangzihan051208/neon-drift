using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 拾荒刀手：冲向玩家，近身后停顿预警，再向前扑砍。
    /// 外观：StreamingAssets/Enemies/scavenger/（idle、walk、windup 拉刀 = 预警、attack 扑砍、hurt、death）。
    /// </summary>
    public class ScavengerEnemy : Enemy
    {
        public float speed = 3.4f;
        public float windup = 0.4f;
        public float lungeSpeed = 13f;
        public float lungeTime = 0.16f;
        public float recover = 0.7f;
        public float attackRange = 1.9f;
        public float damage = 1f;

        enum State { Chase, Windup, Lunge, Recover }
        State state;
        float t;
        Vector2 lungeDir;
        bool hitThisLunge;

        protected override float MaxHp => 3f;
        protected override void OnAllegianceChanged() { state = State.Chase; Telegraph(false); }
        protected override Color BodyColor => Sprites.Hex("4a5a3a");
        protected override string ArtId => "scavenger";
        protected override float ArtScale => 1f;
        float attackAnimT;
        bool inShock;
        float shockEcho;

        protected override void AnimateArt()
        {
            if (attackAnimT > 0f) attackAnimT -= Time.deltaTime;
            if (state == State.Windup) { art.Face(faceDir); art.Play("windup", 4f / windup, false); return; }
            if (attackAnimT > 0f) { art.Face(lungeDir); art.Play("attack", 12f, false); return; }   // 扑出去 + 收刀，一共 0.5 秒
            // 蓄力与扑砍优先。第二间短路时，肩膀先缩起，再垂刀；约半秒后再短促地回抽一次。
            // 只读麻痹状态。解除时让原来的追击、待机和受击动作立即接管。
            if (Paralyzed && !Allied && GameRoot.I && GameRoot.I.RoomIndex == 2)
            {
                if (!inShock)
                {
                    inShock = true;
                    shockEcho = 0.60f;
                    art.PlayFrom("hurt", 1, 10f);
                }
                else if (shockEcho > 0f && (shockEcho -= Time.deltaTime) <= 0f)
                    art.PlayFrom("hurt", 1, 15f);
                return;
            }
            inShock = false;
            base.AnimateArt();
        }

        protected override void Think(Vector2 target, Health targetHp)
        {
            Vector2 to = target - Pos;
            if (state != State.Lunge) faceDir = to;
            switch (state)
            {
                case State.Chase:
                    rb.linearVelocity = to.normalized * speed;
                    if (to.magnitude < attackRange) { state = State.Windup; t = windup; Telegraph(true); art?.Play("windup", 4f / windup, false, true); }
                    break;
                case State.Windup:
                    rb.linearVelocity = Vector2.zero;
                    t -= Time.fixedDeltaTime;
                    if (t <= 0f) { state = State.Lunge; t = lungeTime; lungeDir = to.normalized; hitThisLunge = false; Telegraph(false); Sfx.Play("enemy_lunge", 0.9f, Pos); attackAnimT = 0.5f; art?.Play("attack", 12f, false, true);
                        EnemyFx.Slash(Center, Mathf.Atan2(lungeDir.y, lungeDir.x) * Mathf.Rad2Deg, 1.3f, 140f, "heavy", Random.value < 0.5f, transform, Allied); }
                    break;
                case State.Lunge:
                    rb.linearVelocity = lungeDir * lungeSpeed;
                    t -= Time.fixedDeltaTime;
                    if (!hitThisLunge && to.magnitude < 0.9f)
                    {
                        hitThisLunge = true;
                        bool hit = targetHp.Damage(damage, lungeDir, DamageKind.Melee);
                        var pl = Player;
                        if (!hit && pl != null && targetHp == pl.Hp && pl.IsDashing) pl.PerfectDodge();    // 扑砍被闪移躲开
                    }
                    if (t <= 0f) { state = State.Recover; t = recover; }
                    break;
                case State.Recover:
                    rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, Vector2.zero, 30f * Time.fixedDeltaTime);
                    t -= Time.fixedDeltaTime;
                    if (t <= 0f) state = State.Chase;
                    break;
            }
        }
    }
}
