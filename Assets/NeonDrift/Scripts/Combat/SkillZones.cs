using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 火墙（熔炉喷火器的技能）：地上一排火，敌人走进去就被点着。挂在房间下面，到时间自己熄灭。
    /// </summary>
    public class FireZone : MonoBehaviour
    {
        readonly List<Vector2> spots = new List<Vector2>();
        float life, tick, dps, hitDmg;
        Color color;
        const float SpotRadius = 0.75f;

        public static void Spawn(Vector2 a, Vector2 b, int count, float life, float dps, float hitDmg, Color color)
        {
            var go = new GameObject("FireWall");
            var room = GameRoot.I != null && GameRoot.I.Room != null ? GameRoot.I.Room.transform : null;
            go.transform.SetParent(room, true);
            var z = go.AddComponent<FireZone>();
            z.life = life; z.dps = dps; z.hitDmg = hitDmg; z.color = color;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, count == 1 ? 0.5f : i / (count - 1f));
                z.spots.Add(p);
                Effects.Flash(p, color, 2.2f, 1.2f, life);                                     // 火光照亮地面，持续到熄灭
            }
        }

        void Update()
        {
            life -= Time.deltaTime;
            if (life <= 0f) { Destroy(gameObject); return; }
            tick -= Time.deltaTime;
            if (tick > 0f) return;
            tick = 0.25f;
            foreach (var p in spots)
            {
                PixelFx.Play(PixelFx.BurnFlame(), p + Random.insideUnitCircle * 0.2f, 0f, color, 14f, 4990);
                foreach (var e in Enemy.All.ToArray())
                {
                    if (e == null || e.Allied || e.Hp == null || e.Hp.IsDead) continue;
                    if (Vector2.Distance(e.transform.position, p) > SpotRadius) continue;
                    e.Hp.Damage(hitDmg, Vector2.zero, DamageKind.Fire);
                    Burning.Apply(e.Hp, dps, color);
                }
            }
        }
    }

    /// <summary>
    /// 特斯拉线圈（系链电炮的技能）：插在地上，每隔一会儿电一下附近最近的敌人，电弧再往旁边跳两个。
    /// </summary>
    public class TeslaNode : MonoBehaviour
    {
        float life, tick, dmg;
        Color color;
        const float Range = 4.5f, Interval = 0.45f;

        public static void Spawn(Vector2 at, float life, float dmg, Color color)
        {
            var go = new GameObject("TeslaNode");
            var room = GameRoot.I != null && GameRoot.I.Room != null ? GameRoot.I.Room.transform : null;
            go.transform.SetParent(room, true);
            go.transform.position = at;
            var n = go.AddComponent<TeslaNode>();
            n.life = life; n.dmg = dmg; n.color = color;
            var pole = Sprites.Make(go.transform, "Coil", Sprites.Box(4, 22, feet: true), new Color(0.35f, 0.32f, 0.36f), 0, Vector2.zero);
            pole.gameObject.AddComponent<YSort>();
            var cap = Sprites.Make(go.transform, "Cap", Sprites.Box(8, 4), color, 1, new Vector2(0f, 22f / Sprites.PPU));
            cap.sharedMaterial = Glow.Mat();
            Effects.Flash(at + Vector2.up * 0.7f, color, 3f, 1.2f, life);
            Sfx.Play("shock_live", 0.8f, at);
        }

        void Update()
        {
            life -= Time.deltaTime;
            if (life <= 0f) { PixelFx.Play(PixelFx.Glitch(8), (Vector2)transform.position + Vector2.up * 0.7f, 0f, color, 18f); Destroy(gameObject); return; }
            tick -= Time.deltaTime;
            if (tick > 0f) return;
            Vector2 top = (Vector2)transform.position + Vector2.up * (22f / Sprites.PPU);
            var e = Enemy.NearestHostile(top, Range, null);
            if (e == null) { tick = 0.1f; return; }
            tick = Interval;
            Vector2 c = (Vector2)e.transform.position + Vector2.up * 0.9f;
            Projectile.ArcFx(top, c, color);
            if (e.Hp != null && e.Hp.Damage(dmg, (c - top).normalized, DamageKind.Shock))
            {
                PixelFx.Play(PixelFx.Zap(6), c, 0f, color, 26f);
                Projectile.Chain(c, e.Hp, 2, dmg * 0.6f, color, Team.Player);
                Sfx.Play("shock_warn", 0.5f, c, 0.1f, 0.1f);
            }
        }
    }
}
