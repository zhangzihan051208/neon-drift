using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 挨打时身体的形变（HitFeel.EnemyHit 调用）：只动 Body 和 Eyes 两个部件（光圈、影子、预警线不动）。
    /// 以脚底为原点缩放：横着挨打就横向压扁、竖向拉高一点；竖着挨打反过来。位移对齐到像素格，不会糊。
    /// 停顿（timeScale 很小）时几乎不动，正好定格在压扁的那一帧。
    /// </summary>
    public class HitPunch : MonoBehaviour
    {
        Transform[] parts;
        Vector3[] basePos, baseScale;
        Vector2 dir;
        float started, k, squash;
        bool active;

        void Init()
        {
            if (parts != null) return;
            var list = new List<Transform>();
            foreach (Transform c in transform) if (c.name == "Body" || c.name == "Eyes") list.Add(c);
            parts = list.ToArray();
            basePos = new Vector3[parts.Length]; baseScale = new Vector3[parts.Length];
            for (int i = 0; i < parts.Length; i++) { basePos[i] = parts[i].localPosition; baseScale[i] = parts[i].localScale; }
        }

        public void Kick(Vector2 d, float strength) => TryKick(d, strength, false);

        // 霰弹和连锁伤害共用同一段回弹。只合并美术反馈，不碰受伤事件。
        internal bool TryKick(Vector2 d, float strength, bool metal)
        {
            if (active && Time.time - started < HitFeel.PunchGap) return false;
            Init();
            started = Time.time;
            active = true;
            dir = d;
            k = strength;
            squash = metal ? HitFeel.ArmorSquash : HitFeel.SoftSquash;
            return true;
        }

        void LateUpdate()
        {
            if (!active) return;
            float age = Mathf.Clamp01((Time.time - started) / HitFeel.PunchDuration);
            // 先压缩，越过原位一点再落稳。按游戏时间取样，暂停不动，首帧不先扣一帧。
            float e = Mathf.Cos(age * Mathf.PI * 1.2f) * (1f - age) * (1f - age);
            active = age < 1f;
            float a = squash * k * e, ax = Mathf.Abs(dir.x), ay = Mathf.Abs(dir.y);
            float sx = 1f - a * ax + a * 0.5f * ay, sy = 1f - a * ay + a * 0.6f * ax;
            float u = 1f / Sprites.PPU;
            Vector2 off = dir * (HitFeel.Shove * k * e);
            off = new Vector2(Mathf.Round(off.x / u) * u, Mathf.Round(off.y / u) * u);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                if (!active) { parts[i].localPosition = basePos[i]; parts[i].localScale = baseScale[i]; continue; }
                var p = basePos[i];
                parts[i].localPosition = new Vector3(p.x * sx + off.x, p.y * sy + off.y, p.z);
                parts[i].localScale = new Vector3(baseScale[i].x * sx, baseScale[i].y * sy, baseScale[i].z);
            }
        }
    }
}
