using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>零 · 武器槽和负重：切枪、捡武器、丢武器、回电回血的小接口。</summary>
    public partial class PlayerController
    {
        // ---------------------------------------------------------------- 武器槽、电量、补给
        void SwapWeapon()
        {
            if (Slots[0] == null || Slots[1] == null) return;
            ActiveSlot = 1 - ActiveSlot;
            fireCd = Mathf.Max(fireCd, 0.15f);
            GreyboxHUD.Message($"{Weapons.Tag(Weapon)} · {Weapon.name} ({Weapons.CostText(Weapon)})", 1.2f);
            Protocols.OnSwap(this);
            Sfx.Play("swap");
        }

        // ---------------------------------------------------------------- 负重
        public int Capacity => Weapons.Capacity + 3 * N("exo");
        public int Load => Wt(Slots[0]) + Wt(Slots[1]) + Wt(MeleeWeapon);
        static int Wt(WeaponDef w) => w == null ? 0 : w.weight;

        /// <summary>捡这把要放哪：-1 近战位，0 / 1 枪槽，-2 超重放不下。先放空枪槽，放不下再试换掉手上那把。</summary>
        int PlanPickUp(WeaponDef w, out int newLoad)
        {
            if (w.melee > 0) { newLoad = Load - Wt(MeleeWeapon) + w.weight; return newLoad <= Capacity ? -1 : -2; }
            for (int i = 0; i < 2; i++)
                if (Slots[i] == null) { newLoad = Load + w.weight; if (newLoad <= Capacity) return i; }
            int act = Slots[ActiveSlot] != null ? ActiveSlot : 1 - ActiveSlot;
            newLoad = Load - Wt(Slots[act]) + w.weight;
            return newLoad <= Capacity ? act : -2;
        }

        public bool CanPickUp(WeaponDef w, out int newLoad) => PlanPickUp(w, out newLoad) != -2;

        /// <summary>捡起一把武器，返回被换下来的（丢在地上）。先用 CanPickUp 检查负重。</summary>
        public WeaponDef PickUp(WeaponDef w)
        {
            int plan = PlanPickUp(w, out _);
            if (plan == -2) return null;
            Sfx.Play("weapon_pickup");
            if (plan == -1)
            {
                var oldm = MeleeWeapon; MeleeWeapon = w; meleeCd = 0.2f;
                return oldm.signature ? null : oldm;                    // 无铭不会丢在地上，收回背上
            }
            fireCd = Mathf.Max(fireCd, 0.2f);
            reloadT = 0f;
            var old = Slots[plan];
            Slots[plan] = w;
            ActiveSlot = plan;
            return old;
        }

        Transform DropParent => GameRoot.I != null && GameRoot.I.World != null && GameRoot.I.World.Current != null ? GameRoot.I.World.Current.transform : null;

        /// <summary>G：丢下手上的枪（至少留一把）。</summary>
        void DropGun()
        {
            if (Slots[0] == null || Slots[1] == null) { GreyboxHUD.Message("You have to keep at least one gun", 1.2f); return; }
            var w = Slots[ActiveSlot];
            Slots[ActiveSlot] = null;
            ActiveSlot = 1 - ActiveSlot;
            reloadT = 0f;
            WeaponPickup.Spawn(DropParent, (Vector2)transform.position + AimDir * 0.6f, w);
            GreyboxHUD.Message($"Dropped {w.name} (load {Load}/{Capacity})", 1.2f);
        }

        /// <summary>X：丢下近战武器，换成徒手。</summary>
        void DropMelee()
        {
            if (MeleeWeapon == null || MeleeWeapon.signature) { GreyboxHUD.Message("Nameless is Zero's own blade. She won't drop it", 1.2f); return; }
            var w = MeleeWeapon;
            MeleeWeapon = Weapons.Signature;
            WeaponPickup.Spawn(DropParent, (Vector2)transform.position + AimDir * 0.6f, w);
            GreyboxHUD.Message($"Dropped {w.name}, back to Nameless (load {Load}/{Capacity})", 1.2f);
        }

        public void AddEnergy(float v) => energy = Mathf.Min(maxEnergy, energy + v);
        public void Heal(float v) => hp.Heal(v);
    }
}
