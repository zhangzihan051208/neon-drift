using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>零 · 手上的武器：单独一层精灵，跟着瞄准转；挥砍时贴在动作帧的手上；枪口位置。</summary>
    public partial class PlayerController
    {
        // ---------------------------------------------------------------- 手上的武器（单独一层，跟着瞄准转）
        const float MeleeVisTime = 0.22f;
        const float HandHeight = 1.55f, HandReach = 0.30f;           // 握持点：腰胸之间，离身体中线 0.3 个单位
        WeaponDef meleeVisW; float meleeVisT; bool meleeVisFlip;
        Sprite fallbackGun;
        float muzzleDist = 0.8f;

        /// <summary>枪口位置：用人物图里画死的那把手枪时在伸直的手臂末端，否则在手上那把武器图的最前端。</summary>
        Vector2 Muzzle()
        {
            if (visual != null && visual.BakedPistol)
                return (Vector2)transform.position + new Vector2(0f, 2.15f) + AimDir * 1.25f;
            return (Vector2)transform.position + new Vector2(0f, HandHeight) + AimDir * (HandReach + muzzleDist);
        }

        void UpdateHeldWeapon()
        {
            if (gunSr == null) return;
            if (fallbackGun == null) fallbackGun = gunSr.sprite;
            if (meleeVisT > 0f) meleeVisT -= Time.deltaTime;
            bool swinging = (meleeVisT > 0f || (visual != null && visual.Slashing)) && meleeVisW != null;   // 挥砍动作播完之前一直拿着近战武器
            bool meleeing = swinging || (handMelee && MeleeWeapon != null);                                  // 挥完了刀也留在手上，直到开枪 / 换枪
            if (meleeing && !swinging) meleeVisW = MeleeWeapon;
            var w = meleeing ? meleeVisW : Weapon;
            var art = WeaponArt.GetSprite(w);
            bool show = art != null && !IsDashing && !IsDead
                     && (meleeing || visual == null || visual.LayerVisible)
                     && !(w != null && w.thrown && Ammo(w) <= 0);
            if (art == null && (visual == null || !visual.Ready)) { gunSr.sprite = fallbackGun; return; }   // 没有动作图也没有武器图：老的灰色方块
            if (!show || (visual != null && visual.HideHeld)) { gun.localScale = Vector3.zero; return; }
            gunSr.sprite = art;
            gunSr.color = Color.white;
            float k = WeaponArt.PPU / 56f;                               // 和人物同一像素密度
            muzzleDist = (art.rect.width - art.pivot.x) / WeaponArt.PPU * k;
            float aimAng = Mathf.Atan2(AimDir.y, AimDir.x) * Mathf.Rad2Deg;
            float ang = aimAng, reach = HandReach - recoil;
            if (meleeing)
            {
                float u = 1f - meleeVisT / MeleeVisTime, e = 1f - (1f - u) * (1f - u);          // 先快后慢
                float side = meleeVisFlip ? -1f : 1f;
                switch (meleeVisW.melee)
                {
                    case 3: reach = HandReach - 0.15f + Mathf.Sin(u * Mathf.PI) * 0.75f; break;    // 突刺：往前捅出去再收回
                    case 2: ang = aimAng + side * Mathf.Lerp(120f, -45f, e); break;                // 钝器：从头顶砸下来
                    default: ang = aimAng + side * Mathf.Lerp(85f, -85f, e); break;                // 挥砍：从上往下划一道弧
                }
            }
            if (visual != null && visual.SlashHand(out var handPos, out float handAng, out bool behind))
            {
                // 挥砍动作里：武器握在人物图里那只手上，跟着每一帧手的位置和角度走
                gun.position = handPos;
                gun.rotation = Quaternion.Euler(0, 0, handAng);
                var heldArt = WeaponArt.GetHeldSprite(w);                   // 有手持版就用手持版（细节更多、和人物同一像素密度）
                float ws;
                if (heldArt != null) { gunSr.sprite = heldArt; ws = SlashWeaponScale / k; }
                else ws = HeldPx(w, art) / art.rect.width;                  // 没有的话把普通武器图按真实大小缩放
                gun.localScale = new Vector3(k * ws, k * ws, 1f);
                gunSr.flipY = Mathf.Cos(handAng * Mathf.Deg2Rad) < 0f;
                gunSr.sortingOrder = behind ? -2 : 2;
                return;
            }
            gun.localRotation = Quaternion.Euler(0, 0, ang);
            gun.localPosition = new Vector2(0f, HandHeight) + (Vector2)(Quaternion.Euler(0, 0, ang) * Vector3.right) * reach;
            gun.localScale = new Vector3(k, k, 1f);
            gunSr.flipY = Mathf.Cos(ang * Mathf.Deg2Rad) < 0f;          // 往左时上下翻过来，握把一直朝下
            gunSr.sortingOrder = Facing == Dir.Up ? -2 : 2;              // 朝上时画在身体后面
        }
    }
}
