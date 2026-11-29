using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>零 · 射击：开火、各武器开火时的附带效果（弹壳、冲击环、光束…）、换弹、没子弹 / 没电的提示。</summary>
    public partial class PlayerController
    {
        void Shoot()
        {
            var w = Weapon;
            fireCd = 1f / fireRate;
            energy = Mathf.Max(0f, energy - energyCost);
            if (!w.thrown && Time.time >= freeAmmoUntil) SetAmmo(w, Ammo(w) - 1);   // 技能「泼水扫射」期间不耗子弹
            lastShotTime = Time.time;
            Vector2 muzzle = Muzzle();
            float ang = Mathf.Atan2(AimDir.y, AimDir.x) * Mathf.Rad2Deg;
            // 增益改写的弹道参数
            int pellets = w.pellets + (w.category == "霰弹枪" ? 3 * N("slugs") : 0);
            float spread = w.spread * Cat("stabilizer", "自动步枪", 0.4f) * (pellets > 1 || w.thrown ? 1f : Weapons.SpreadMul);
            float speedMul = w.thrown ? 1f : Weapons.BulletSpeedMul;           // 子弹更快，飞行时间相应缩短，射程不变
            float life = w.life * Cat("slugs", "霰弹枪", 1.25f) / speedMul;
            int pierce = w.pierce + (w.category == "狙击步枪" ? 2 * N("falcon") : 0);
            float explode = w.explode * Cat("highex", "爆炸武器", 1.4f);
            float explodeDmg = w.explodeDamage * dmgMul * Cat("highex", "爆炸武器", 1.4f);
            int chain = w.chain + N("arc") + (w.category == "特殊武器" ? 2 * N("overheat") : 0);
            if (w.thrown)                                                           // 投掷：一次扔几件就少几件（「暗器」有概率不消耗）
            {
                pellets = Mathf.Min(pellets, Ammo(w));
                if (Random.value >= 0.2f * N("hidden")) SetAmmo(w, Ammo(w) - pellets);
            }
            for (int i = 0; i < pellets; i++)
            {
                float a = pellets > 1 ? Mathf.Lerp(-spread, spread, (i + Random.value * 0.6f) / pellets) : Random.Range(-spread, spread);
                Vector2 d = Quaternion.Euler(0, 0, a) * AimDir;
                float spd = w.speed * speedMul * (pellets > 1 ? Random.Range(0.85f, 1.1f) : 1f);
                var pr = Projectile.Spawn(muzzle, d, Team.Player, spd, bulletDamage, bulletBounces, w.color, w.bullet, w.radius, life, w.trail,
                                 pierce, explode, explodeDmg);
                pr.homing = w.homing + 90f * N("seeker"); pr.chain = chain; pr.burn = BurnDps(w); pr.weapon = w;
                if (w.thrown) pr.retrieve = w;
                if (w.bullet == "caltrop") pr.SetLife(Mathf.Clamp(Vector2.Distance(muzzle, AimPoint) / Mathf.Max(1f, spd), 0.08f, 0.5f));    // 铁蒺藜落在准星处
            }
            if (w.muzzle > 0)
            {
                PixelFx.Play(PixelFx.Muzzle(w.muzzle), muzzle, ang, w.color, 30f, 6000, false, transform);   // 像素枪口火光，跟着人走
                Effects.Flash(muzzle, w.color, 2f + w.muzzle * 0.2f, 1.5f, 0.06f);                          // 枪口火光照亮周围一瞬
            }
            else if (Random.value < 0.25f) Effects.Flash(muzzle, w.color, 3f, 0.8f, 0.08f);               // 火焰喷射器：持续的暖光
            ShotExtras(w, muzzle, ang);
            recoil = Mathf.Min(0.3f, 0.06f + w.shake);
            if (dashT <= 0f) rb.linearVelocity -= AimDir * HitFeel.GunPush(w.shake);   // 重武器的后坐：零被往后推一小步
            CameraRig.Shake(w.shake);
            shotVisual = true;
            string snd = Sfx.ShotSound(w);
            Sfx.Play(snd, snd == "shoot_flame" ? 0.8f : 1f, null, 0.06f, snd == "shoot_flame" ? 0.12f : snd == "shoot_rifle" ? 0.05f : 0.03f);
            if (Ammo(w) <= 0 && Reserve(w) > 0) StartReload();     // 打空自动换弹（有备弹的话）
        }

        /// <summary>各武器开火时额外的东西：弹壳、冲击环、轨道炮光束、导弹发射的烟、电炮的电花。</summary>
        void ShotExtras(WeaponDef w, Vector2 muzzle, float ang)
        {
            switch (w.bullet)
            {
                case "pistol":
                    PixelFx.Casing((Vector2)gun.position, AimDir);
                    break;
                case "sniper":
                    PixelFx.Casing((Vector2)gun.position, AimDir, 3, 1, "e0b050");
                    break;
                case "rifle": case "smg": case "mg":
                    if (w.bullet != "mg" || Random.value < 0.6f) PixelFx.Casing((Vector2)gun.position, AimDir);
                    break;
                case "pellet": case "ember":
                    PixelFx.Casing((Vector2)gun.position, AimDir, 3, 2, "a83a2a");   // 霰弹壳：红色、粗一点
                    PixelFx.Play(PixelFx.Puff(4), muzzle + AimDir * 0.3f, 0f, new Color(0.5f, 0.46f, 0.44f, 0.6f), 14f, 4990);
                    break;
                case "slug":
                    PixelFx.Play(PixelFx.Ring(9), muzzle + AimDir * 0.2f, ang, w.color, 22f);
                    Effects.Sparks(muzzle, w.color, 4, 5f);
                    break;
                case "rail":
                {
                    // 光束一直打到墙上
                    Vector2 end = muzzle + AimDir * 30f;
                    foreach (var h in Physics2D.RaycastAll(muzzle, AimDir, 30f))
                        if (!h.collider.isTrigger && h.collider.GetComponentInParent<Health>() == null) { end = h.point; break; }
                    PixelFx.Beam(muzzle, end, w.color, 6f, 0.28f);
                    PixelFx.Beam(muzzle, end, Color.white, 2f, 0.12f);
                    PixelFx.Play(PixelFx.Ring(14), muzzle, ang, w.color, 20f);
                    Effects.Flash(muzzle, w.color, 5f, 2.5f, 0.12f);
                    GameRoot.Hitstop(0.03f);
                    break;
                }
                case "missile":
                    PixelFx.Play(PixelFx.Puff(5), muzzle - AimDir * 0.2f, 0f, new Color(0.55f, 0.5f, 0.48f, 0.7f), 12f, 4990);
                    break;
                case "orb": case "bolt":
                    PixelFx.Play(PixelFx.Zap(w.bullet == "orb" ? 7 : 4), muzzle, 0f, w.color, 26f);
                    break;
                case "nail":
                    Effects.Sparks(muzzle, w.color, 2, 3f);
                    break;
            }
        }

        void NoAmmo()
        {
            fireCd = 0.3f;
            Sfx.Play("dry_fire", 0.9f, null, 0.03f, 0.25f);
            Effects.Sparks((Vector2)gun.position + AimDir * 0.6f, new Color(0.5f, 0.5f, 0.5f), 2, 1f);      // 空膛咔哒一下
            if (Time.time - lastNoAmmo < 1.5f) return;
            lastNoAmmo = Time.time;
            GreyboxHUD.Message(Weapon != null && Weapon.thrown ? $"All your {Weapon.name} are out there. Pick them up, or use melee (RMB)" : "Out of ammo. Melee (RMB) — melee kills give bullets back", 1.6f);
        }

        void StartReload()
        {
            var w = Weapon;
            if (w == null || w.melee > 0 || Reloading || Ammo(w) >= MagSize(w)) return;
            if (w.thrown) { if (Ammo(w) == 0) NoAmmo(); return; }                     // 投掷物不换弹
            if (Reserve(w) <= 0) { if (Ammo(w) == 0) NoAmmo(); else GreyboxHUD.Message("No spare ammo", 1f); return; }
            reloadW = w;
            reloadTotal = reloadT = w.reload * Pow(0.65f, "fastload");
            Sfx.Play("reload_start");
            // 空弹匣掉在地上
            var mag = Sprites.Make(null, "Mag", Sprites.Box(3, 5), Sprites.Hex("3a3a40"), 4990, (Vector2)gun.position);
            var cf = mag.gameObject.AddComponent<CasingFly>();
            cf.vel = new Vector2(Random.Range(-0.8f, 0.8f), 1.5f); cf.groundY = transform.position.y + 0.05f;
        }

        void TickReload()
        {
            if (reloadT <= 0f) return;
            if (Weapon != reloadW) { reloadT = 0f; return; }               // 换枪打断换弹
            reloadT -= Time.deltaTime;
            if (reloadT <= 0f)
            {
                int take = Mathf.Min(MagSize(reloadW) - Ammo(reloadW), Reserve(reloadW));
                SetAmmo(reloadW, Ammo(reloadW) + take);
                reserve[reloadW] = Reserve(reloadW) - take;
                Sfx.Play("reload_end");
                Effects.Sparks((Vector2)gun.position, Sprites.Hex("d8a040"), 2, 1.5f);
            }
        }

        void NoEnergy()
        {
            fireCd = 0.25f;
            if (Time.time - lastNoEnergy < 1.5f) return;
            lastNoEnergy = Time.time;
            Effects.Sparks((Vector2)gun.position + AimDir * 0.8f, new Color(0.6f, 0.6f, 0.6f), 3, 1.5f);
            GreyboxHUD.Message("Low power. Melee (RMB) to recharge, or Q to swap to a gun that needs none", 1.6f);
        }
    }
}
