using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 管道枪手：和玩家保持距离，预警后三连发。
    /// 外观：StreamingAssets/Enemies/gunner/ 的八方向动画（idle 站、walk 走、aim 举枪 = 预警、shoot 开枪、hurt 受击、death 倒地留尸体）。
    /// 走动时朝走的方向，举枪和开枪时朝目标；预警时整个人混黄。找不到图就退回灰盒方块。
    /// </summary>
    public class GunnerEnemy : Enemy
    {
        public float speed = 2.6f;
        public float preferredMin = 4.5f, preferredMax = 7.5f;
        public float fireInterval = 1.9f;
        public float telegraph = 0.4f;
        public int burst = 3;
        public float spread = 12f;
        public float bulletSpeed = 8.5f;
        public float damage = 1f;

        float cd, tele, shootT, decideT;
        Vector2 moveDir;
        /// <summary>加速度（单位/秒²）：从全速往前到全速掉头大约要 0.5 秒。</summary>
        const float Accel = 10f;
        Vector2 strafe, lastAim = Vector2.down;

        protected override float MaxHp => 2.5f;
        public override bool IsMelee => false;
        protected override int CreditDrop => 5;          // 枪手难打，掉得多
        protected override float EnergyChance => 1f;
        protected override float AmmoChance => 0.3f;           // 枪手身上有子弹
        protected override Color BodyColor => Sprites.Hex("6a2238");
        protected override string ArtId => "gunner";
        protected override float ArtScale => 0.95f;

        protected override void OnAllegianceChanged() { tele = 0f; cd = 0.6f; Telegraph(false); }

        protected override void AnimateArt()
        {
            if (shootT > 0f) shootT -= Time.deltaTime;
            faceDir = lastAim;
            Vector2 v = rb.linearVelocity;
            if (hurtT > 0f && tele <= 0f) art.Play("hurt", 16f, false);
            else if (tele > 0f) { art.Face(lastAim); art.Play("aim", 4f / Mathf.Max(0.1f, telegraph), false); }
            else if (shootT > 0f) { art.Face(lastAim); art.Play("shoot", 10f, false); }
            else if (v.sqrMagnitude > 0.2f)
            {
                // 往后撤（离开目标）时还是面朝目标倒着退，不转过身去：不然每次撤完一转身举枪，就是一次 180° 的急转
                art.Face(Vector2.Dot(v.normalized, lastAim) < -0.3f ? lastAim : v);
                art.Play("walk", 8f, true);
            }
            else { art.Face(lastAim); art.Play("idle", 5f, true); }
        }

        Enemy NearestFriendlyMelee(Vector2 target)
        {
            Enemy best = null; float bd = float.MaxValue;
            foreach (var e in All)
            {
                if (e == null || e == this || e.Allied || !e.IsMelee) continue;
                float dd = ((Vector2)e.transform.position - target).sqrMagnitude;
                if (dd < bd) { bd = dd; best = e; }
            }
            return best;
        }

        protected override void OnBuilt()
        {
            cd = Random.Range(0.8f, fireInterval);
            strafe = Random.value < 0.5f ? Vector2.left : Vector2.right;
        }

        protected override void Think(Vector2 target, Health targetHp)
        {
            Vector2 to = target - Pos;
            float d = to.magnitude;
            Vector2 n = to / Mathf.Max(d, 0.001f);

            Vector2 v = Vector2.zero;
            // 配合近战：有自己人的近战在前面时，站到“目标 → 最近那个近战”这条线的后方 7 格左右，让近战顶在前面
            Enemy front = Allied ? null : NearestFriendlyMelee(target);
            if (front != null)
            {
                Vector2 fdir = (Vector2)front.transform.position - target;
                if (fdir.sqrMagnitude < 0.01f) fdir = -n;
                Vector2 want = target + fdir.normalized * Mathf.Max(7f, fdir.magnitude + 2.5f);
                Vector2 go = want - Pos;
                if (go.magnitude > 0.8f) v = go.normalized;
            }
            else
            {
                if (d < preferredMin + 1f) v = -n;                 // 身边没有近战了：拉得更远
                else if (d > preferredMax) v = n;
            }
            v += new Vector2(-n.y, n.x) * strafe.x * 0.5f;
            lastAim = n;
            // 不要每帧都改方向：想走的方向每 0.7–1.0 秒才重新决定一次（距离阈值附近来回跳、近战换人都不会让他抽搐），
            // 中途只有快撞到目标（太近）时才提前改；速度再按加速度慢慢转过去，不会瞬间掉头
            decideT -= Time.fixedDeltaTime;
            bool tooClose = d < preferredMin - 0.5f && Vector2.Dot(moveDir, n) > 0f;
            if (decideT <= 0f || tooClose)
            {
                moveDir = v.sqrMagnitude > 0.01f ? v.normalized : Vector2.zero;
                decideT = Random.Range(0.7f, 1.0f);
            }
            Vector2 wantVel = tele > 0f || shootT > 0f ? Vector2.zero : moveDir * speed;     // 举枪和开枪时站定
            rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, wantVel, Accel * Time.fixedDeltaTime);

            if (tele > 0f)
            {
                tele -= Time.fixedDeltaTime;
                if (tele <= 0f)
                {
                    Telegraph(false);
                    Vector2 aim = (target + Vector2.up * 1.2f - Center).normalized;
                    Sfx.Play("enemy_shoot", 1f, Center);
                    for (int i = 0; i < burst; i++)
                    {
                        float a = (i - (burst - 1) / 2f) * spread;
                        Projectile.Spawn(Center, Quaternion.Euler(0, 0, a) * aim, MyTeam, bulletSpeed, damage, 0, Allied ? Sprites.Hex("ffcf3a") : Sprites.Hex("ff3b6b"), 0.13f, 4f);
                    }
                    cd = fireInterval;
                    shootT = 0.6f;
                    art?.Play("shoot", 10f, false, true);
                    if (Random.value < 0.3f) strafe = -strafe;
                }
                return;
            }
            cd -= Time.fixedDeltaTime;
            if (cd <= 0f && d < 13f) { tele = telegraph; Telegraph(true); art?.Play("aim", 4f / Mathf.Max(0.1f, telegraph), false, true); }
        }
    }
}
