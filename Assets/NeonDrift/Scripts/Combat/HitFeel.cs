using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 打击手感：所有「打中了」「被打死了」的反馈都在这里，调手感只改这一个文件。
    /// 参考：Nuclear Throne（后坐、停顿、痕迹）、Hollow Knight（近战反推）、Hades（清场慢动作）、Enter the Gungeon（材质区分）。
    ///
    ///   敌人挨打    EnemyHit    身体形变、顺向火花、手柄震动；金属敌人「铛」+ 橙火花，其他溅油
    ///   敌人死亡    EnemyDied   爆开、残骸、音效、震屏、停顿；清场最后一击加慢动作
    ///   近战挥完    MeleeSwing  震屏、卡肉停顿、镜头顶、命中音效；返回零自己被反推的速度
    ///   子弹命中    BulletHit   震屏；重武器（狙击 / 磁轨 / 独头弹）加短停顿和镜头顶
    ///   开枪后坐    GunPush     重武器把零往后推的速度
    ///   技能        SkillCast / SkillHitMark / SkillLanded   技能打中一律按暴击的手感来（见下面「技能」一节）
    ///
    /// 白闪（Health）、击退和硬直（Enemy）、命中特效（PixelFx）各在自己的地方，这里不重复。
    /// </summary>
    public static class HitFeel
    {
        // ---------------------------------------------------------------- 参数表

        /// <summary>近战命中的手感，按近战类型（WeaponDef.melee：1 刀 / 2 钝器 / 3 突刺）。</summary>
        struct MeleeFeel
        {
            public float hitShake;      // 打中时震屏是武器 shake 的几倍
            public float hitStop;       // 打中时的停顿（秒）
            public float missStop;      // 没打中时的停顿（钝器砸地也要顿一下）
            public float kick;          // 打中时镜头顺着攻击方向顶多远（世界单位）
            public float pushBack;      // 打中时零自己被反推的速度（突刺本来就往前冲，不推）
            public string sound;
        }
        static readonly MeleeFeel Slash  = new MeleeFeel { hitShake = 2f, hitStop = 0.045f, missStop = 0f,     kick = 0.08f, pushBack = 2.2f, sound = "melee_hit" };
        static readonly MeleeFeel Blunt  = new MeleeFeel { hitShake = 1f, hitStop = 0.07f,  missStop = 0.025f, kick = 0.12f, pushBack = 4.5f, sound = "blunt_hit" };
        static readonly MeleeFeel Thrust = new MeleeFeel { hitShake = 2f, hitStop = 0.05f,  missStop = 0f,     kick = 0.09f, pushBack = 0f,   sound = "melee_hit" };
        static MeleeFeel MeleeOf(int kind) => kind == 2 ? Blunt : kind == 3 ? Thrust : Slash;

        const float HeavyGunShake = 0.07f;      // 武器 shake ≥ 这个值算重武器：开枪有后坐
        const float GunPushPerShake = 40f, GunPushMax = 6f;
        static readonly Color MetalSpark = new Color(1f, 0.75f, 0.38f);

        // ---------------------------------------------------------------- 敌人

        /// <summary>敌人挨了一下（子弹、近战都走这里）。feet：脚底；center：身体中心；halfWidth：身体半宽。</summary>
        public static void EnemyHit(HitPunch punch, float amount, float maxHp, Vector2 dir, Vector2 feet, Vector2 center, float halfWidth, Color body, bool metal)
        {
            Vector2 d = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.right;
            float pain = amount / Mathf.Max(1f, maxHp);
            float k = Mathf.Clamp(0.45f + pain * 2.5f, 0.45f, 1.4f);                       // 打得越疼，反应越大
            if (punch != null) punch.Kick(d, k);
            Vector2 at = center - d * halfWidth * 0.7f;                                     // 挨打的那一侧
            Effects.SparksDir(at, d, Color.Lerp(Color.white, metal ? MetalSpark : body, 0.3f), 2 + Mathf.RoundToInt(k * 2f), 4f + 3f * k, 50f);
            if (metal)                                                                      // 金属外壳：「铛」一声 + 橙色火花，听起来就硬
            {
                Effects.SparksDir(at, d, MetalSpark, 3, 6f, 70f);
                Sfx.Play("armor_block", 0.45f, center, 0.12f, 0.08f);
            }
            else Debris.Drip(feet, d, body, Mathf.Clamp01(pain * 3f));                       // 溅几滴油在地上
            Rumble(0.15f * k, 0.25f * k, 0.06f);
        }

        /// <summary>敌人被打死：爆开、留下残骸、音效、震屏、停顿。finalKill：战斗房最后一个敌人（清场慢动作）。</summary>
        public static void EnemyDied(Vector2 feet, Vector2 center, float halfWidth, Color body, bool finalKill, bool burst = true)
        {
            if (burst)
            {
                Effects.Burst(center, body);
                Debris.Wreck(feet, center, halfWidth * 2f, body);
            }
            Sfx.Play("enemy_death", 1f, center);
            CameraRig.Shake(0.12f);
            GameRoot.Hitstop(0.035f);
            if (!finalKill) return;
            Effects.Flash(center, Color.Lerp(body, Color.white, 0.7f), 7f, 2.6f, 0.35f);
            Effects.Sparks(center, Color.white, 10, 9f);
            CameraRig.Shake(0.22f);
            Rumble(0.6f, 0.4f, 0.25f);
            Music.Duck(0.5f);
            GameRoot.SlowMo(0.5f, 0.2f);                                                    // 会顶掉上面那次停顿
        }

        // ---------------------------------------------------------------- 零

        /// <summary>近战挥完一下：震屏、停顿、镜头顶、命中音效和震动。返回零自己该被反推的速度（没打中为 0）。</summary>
        public static Vector2 MeleeSwing(int kind, int hits, Vector2 aim, float weaponShake)
        {
            var f = MeleeOf(kind);
            bool hit = hits > 0;
            CameraRig.Shake(hit ? weaponShake * f.hitShake : weaponShake);
            float stop = hit ? f.hitStop : f.missStop;
            if (stop > 0f) GameRoot.Hitstop(stop);
            if (!hit) return Vector2.zero;
            CameraRig.Kick(aim, f.kick);
            Sfx.Play(f.sound, 1f, null, 0.08f);
            Rumble(0.35f, 0.5f, 0.08f);
            return aim * f.pushBack;
        }

        /// <summary>开枪后坐：重武器把零往后推的速度（轻武器为 0）。</summary>
        public static float GunPush(float weaponShake) => weaponShake >= HeavyGunShake ? Mathf.Min(GunPushMax, weaponShake * GunPushPerShake) : 0f;

        /// <summary>零的子弹打中敌人：震屏；重武器加短停顿和镜头顶。</summary>
        public static void BulletHit(string kind, Vector2 dir)
        {
            bool heavy = kind == "sniper" || kind == "rail" || kind == "slug";
            CameraRig.Shake(heavy ? 0.12f : 0.05f);
            if (!heavy) return;
            GameRoot.Hitstop(0.03f);
            CameraRig.Kick(dir, 0.07f);
        }

        // ---------------------------------------------------------------- 技能
        // 技能打中一律按暴击的手感来：每个被打中的敌人身上一个白色十字闪光 + 白红冲击，
        // 整次技能合起来再给一次「暴击级」的震屏、停顿、镜头顶、暴击音效和手柄震动。
        // 只是手感，不加伤害；真的暴击了照样另外出「暴击」字。
        // 多段、多目标的技能（连抽、二十发子弹）不会一下一下叠成卡顿：两次之间至少隔 SkillFeelGap 秒（真实时间）。

        static readonly Color CritRed = new Color(1f, 0.31f, 0.25f);
        const float SkillFeelGap = 0.08f;
        static float skillFeelAt = -9f;

        /// <summary>放技能的一瞬间：镜头往技能方向轻轻一顶 + 手柄轻震，让「按下去」有回应。</summary>
        public static void SkillCast(Vector2 aim)
        {
            CameraRig.Kick(aim, 0.06f);
            Rumble(0.2f, 0.35f, 0.06f);
        }

        /// <summary>技能打中一个敌人：在打中的地方放暴击样式的闪光（比真暴击小一号）。</summary>
        public static void SkillHitMark(Vector2 at, Color weapon)
        {
            PixelFx.Play(PixelFx.Cross(7), at, 45f, Color.white, 26f, 6002);
            PixelFx.Play(PixelFx.Impact(7), at, 0f, Color.Lerp(weapon, CritRed, 0.5f), 24f, 6001);
            Effects.Sparks(at, Color.white, 3, 5f);
        }

        /// <summary>
        /// 技能这一下打中了 hits 个敌人：暴击级的震屏、停顿、镜头顶、音效和震动。
        /// weight 0–1：子弹类 0.3 左右（一次技能会打中很多下），挥砍 0.7，钝器 / 大招 1。打中的越多稍微再重一点。
        /// </summary>
        public static void SkillLanded(Vector2 at, Vector2 dir, int hits, float weight)
        {
            if (hits <= 0 || Time.unscaledTime - skillFeelAt < SkillFeelGap) return;
            skillFeelAt = Time.unscaledTime;
            float k = Mathf.Clamp01(weight + 0.08f * (hits - 1));
            Sfx.Play("crit", Mathf.Lerp(0.6f, 1f, k), at, 0.04f, 0.06f);
            Effects.Flash(at, Color.white, Mathf.Lerp(2.5f, 4f, k), 2f, 0.08f);
            CameraRig.Shake(Mathf.Lerp(0.08f, 0.22f, k));
            if (dir.sqrMagnitude > 1e-4f) CameraRig.Kick(dir.normalized, Mathf.Lerp(0.05f, 0.15f, k));
            GameRoot.Hitstop(Mathf.Lerp(0.03f, 0.09f, k));                                  // 慢动作正在放时 Hitstop 自己会跳过
            Rumble(Mathf.Lerp(0.3f, 0.7f, k), Mathf.Lerp(0.5f, 0.8f, k), Mathf.Lerp(0.06f, 0.15f, k));
        }

        // ---------------------------------------------------------------- 手柄震动
        static float rumbleT;
        static Runner runner;
        class Runner : MonoBehaviour
        {
            void Update()
            {
                if (rumbleT <= 0f) return;
                rumbleT -= Time.unscaledDeltaTime;
                if (rumbleT <= 0f) Gamepad.current?.SetMotorSpeeds(0f, 0f);
            }
            void OnDisable() => Gamepad.current?.SetMotorSpeeds(0f, 0f);
        }

        /// <summary>手柄短震：low 低频马达（闷）、high 高频马达（脆），seconds 真实时间。设置里屏幕震动为 0 时不震。</summary>
        public static void Rumble(float low, float high, float seconds)
        {
            var gp = Gamepad.current;
            if (gp == null || GameSettings.Shake <= 0f) return;
            if (runner == null) { var go = new GameObject("[Rumble]"); Object.DontDestroyOnLoad(go); runner = go.AddComponent<Runner>(); }
            float s = GameSettings.Shake;
            gp.SetMotorSpeeds(Mathf.Clamp01(low * s), Mathf.Clamp01(high * s));
            rumbleT = Mathf.Max(rumbleT, seconds);
        }
    }
}
