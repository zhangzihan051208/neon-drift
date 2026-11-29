using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>零 · 数值：暴击、增益、受伤减免、反应装甲、护甲的挡伤和恢复、进房 / 清房的回复。</summary>
    public partial class PlayerController
    {
        // ---------------------------------------------------------------- 暴击
        /// <summary>暴击伤害倍率：基础 ×2，「致命」每层 +0.5。</summary>
        public float CritMul => 2f + 0.5f * N("critdmg");
        /// <summary>对这个敌人的暴击倍率：熔心「熔点」对着火的敌人再 ×1.5。</summary>
        public float CritMulFor(Enemy e) => CritMul * (N("e_crit") > 0 && e != null && e.GetComponent<Burning>() != null ? 1.5f : 1f);

        /// <summary>判定这一下打 e 是不是暴击：武器基础暴击率 + 增益 + 各种条件。</summary>
        public bool RollCrit(WeaponDef w, Enemy e)
        {
            if (forcedCrits > 0 && w != null && w == forcedCritW) { forcedCrits--; return true; }   // 技能：接下来几下必暴击
            float c = (w != null ? w.crit : 0f) + CritChance;
            if (e != null)
            {
                bool weak = e.Paralyzed || e.Allied || e.GetComponent<Burning>() != null;
                if (weak) c += 0.25f * N("weak");
                if (N("m_crit") > 0 && e.Paralyzed) c = 1f;                   // 门客「漏洞利用」
            }
            if (w != null && w.melee > 0 && w.category == "刀" && N("iai") > 0 && iaiReady) c = 1f;     // 「拔刀术」
            return Random.value < c;
        }

        float CritDamage(WeaponDef w, Enemy e, float baseDmg, out bool crit)
        {
            crit = RollCrit(w, e);
            return crit ? baseDmg * CritMulFor(e) : baseDmg;
        }

        /// <summary>暴击的手感：白红色的十字大闪光、额外顿帧和震屏、飘一个“暴击”字。</summary>
        public void OnCrit(Vector2 at, Enemy e)
        {
            Sfx.Play("crit", 1f, at, 0.04f, 0.06f);
            PixelFx.Play(PixelFx.Cross(9), at, 45f, Color.white, 26f, 6002);
            PixelFx.Play(PixelFx.Impact(8), at, 0f, Sprites.Hex("ff5040"), 24f, 6001);
            Effects.Flash(at, Color.white, 3f, 2f, 0.08f);
            Effects.Sparks(at, Color.white, 5, 5f);
            CameraRig.Shake(0.12f);
            GameRoot.Hitstop(0.05f);
            GreyboxHUD.Popup(at + Vector2.up * 0.4f, "CRIT", Sprites.Hex("ff5040"));
            if (N("afterglow") > 0) critBoostUntil = Time.time + 1f;
            Protocols.OnCrit(this, e, at);
        }

        // ---------------------------------------------------------------- 增益
        public void ApplyBuff(BuffDef b)
        {
            buffs[b.id] = N(b.id) + 1;
            switch (b.id)
            {
                case "redundant": maxHp += 1; hp.max = maxHp; hp.Heal(1f); break;
                case "aftershock": hp.hurtIFrames += 0.5f; break;
                case "doubledash": dashCooldown *= 0.65f; break;
                case "springleg": moveSpeed *= 1.12f; sprintSpeed *= 1.12f; break;
                case "shield": shieldReady = true; break;
                case "plates": Armor++; break;
            }
        }

        /// <summary>护甲和抗性：先看应急护盾，再按“全部伤害”和“这一种伤害”的减免连乘。</summary>
        float ModifyDamage(float a, DamageKind k)
        {
            if (shieldReady && N("shield") > 0)
            {
                shieldReady = false;
                Vector2 c = (Vector2)transform.position + Vector2.up * 1.2f;
                PixelFx.Play(PixelFx.Ring(20), c, 90f, Buffs.GroupColor[(int)BuffGroup.Defense], 18f);
                Effects.Flash(c, Color.white, 3f, 1.5f, 0.1f);
                GreyboxHUD.Message("Emergency shield absorbed the hit", 1.2f);
                return 0f;
            }
            if (Armor > 0) { BlockWithArmor(); return 0f; }
            a *= Pow(0.8f, "plating");
            switch (k)
            {
                case DamageKind.Bullet: a *= Pow(0.65f, "deflect"); break;
                case DamageKind.Melee: a *= Pow(0.6f, "parry"); break;
                case DamageKind.Fire: a *= Pow(0.4f, "fireproof"); break;
                case DamageKind.Shock: a *= Pow(0.4f, "insulate"); break;
                case DamageKind.Explosion: a *= Pow(0.5f, "blastpad"); break;
            }
            return a;
        }

        /// <summary>反应装甲：受伤时以自己为中心炸开一圈，击退并伤害 2.2 格内的敌人。</summary>
        void ReactiveBurst()
        {
            if (N("reactive") == 0 || Time.time < reactiveCd) return;
            reactiveCd = Time.time + 1f;
            Vector2 at = (Vector2)transform.position + Vector2.up * 0.1f;
            PixelFx.PlayShockwave(at, Mathf.RoundToInt(2.2f * Sprites.PPU), Buffs.GroupColor[(int)BuffGroup.Defense], 22f);
            Effects.Flash(at, Buffs.GroupColor[(int)BuffGroup.Defense], 4f, 1.8f, 0.12f);
            foreach (var e in Enemy.All.ToArray())
            {
                if (e == null || e.Allied) continue;
                Vector2 d = (Vector2)e.transform.position - at;
                if (d.magnitude > 2.2f) continue;
                var eh = e.GetComponent<Health>();
                if (eh != null) eh.Damage(2f * N("reactive"), d.normalized, DamageKind.Explosion);
                var erb = e.GetComponent<Rigidbody2D>();
                if (erb != null) erb.linearVelocity = (d.sqrMagnitude > 0.001f ? d.normalized : Vector2.up) * 12f;
            }
        }

        /// <summary>进入一间房：应急护盾充好，护甲回满。</summary>
        public void OnRoomStart() { if (N("shield") > 0) shieldReady = true; Armor = MaxArmor; armorT = 0f; }

        /// <summary>护甲挡下一次攻击：不掉血、不硬直，扣一格，给 0.5 秒无敌。</summary>
        void BlockWithArmor()
        {
            Armor--;
            lastHitTime = Time.time; armorT = 0f;
            Sfx.Play("armor_block");
            hp.SetIFrames(0.5f);
            Vector2 c = (Vector2)transform.position + Vector2.up * 1.2f;
            PixelFx.Play(PixelFx.Ring(18), c, 90f, ArmorCol, 22f);
            PixelFx.Play(PixelFx.Impact(6), c, 45f, Color.white, 30f);
            Effects.Sparks(c, ArmorCol, 6, 4f);
            CameraRig.Shake(0.1f);
            GameRoot.Hitstop(0.03f);
            if (Armor == 0) GreyboxHUD.Message("Armor broken", 1f);
            Protocols.OnArmorBroken(this);
            if (N("overcharge") > 0)
            {
                foreach (var e in Enemy.All.ToArray())
                {
                    if (e == null || e.Allied) continue;
                    Vector2 ec = (Vector2)e.transform.position + Vector2.up * 0.9f;
                    if (Vector2.Distance(ec, c) > 2.5f) continue;
                    var eh = e.GetComponent<Health>();
                    if (eh == null || eh.IsDead) continue;
                    Projectile.ArcFx(c, ec, Sprites.Hex("fff0b0"));
                    eh.Damage(3f * N("overcharge"), (ec - c).normalized, DamageKind.Shock);
                }
            }
        }

        /// <summary>一段时间没挨打后，护甲一格一格恢复。</summary>
        void RegenArmor()
        {
            if (Armor >= MaxArmor) { armorT = 0f; return; }
            if (Time.time - lastHitTime < ArmorDelay) return;
            armorT += Time.deltaTime;
            if (armorT < ArmorRegen) return;
            armorT = 0f;
            Armor++;
            Sfx.Play("armor_regen", 0.8f);
            Effects.Sparks((Vector2)transform.position + Vector2.up * 1.4f, ArmorCol, 3, 1.5f);
        }

        /// <summary>清完一间房：止血纳米回血。</summary>
        public void OnRoomCleared() { if (N("nano") > 0 && !IsDead) hp.Heal(N("nano")); }
    }
}
