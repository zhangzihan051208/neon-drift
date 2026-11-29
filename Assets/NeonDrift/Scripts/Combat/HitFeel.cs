using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 打击手感：敌人挨打时的统一反馈，子弹和近战都走这里（挂在 Enemy 的受伤事件上）。
    ///   1. 身体「挨一下」：顺着受击方向被压扁一点、往后让一两个像素，0.14 秒弹回来（卡肉停顿时会停在压扁的那一帧）；
    ///   2. 顺着受击方向喷出几颗火花，颜色是白色混一点敌人的颜色；
    ///   3. 手柄短震一下（有手柄才震）。
    /// 白闪、击退、硬直、受击音效原来就有，这里不重复。
    /// </summary>
    public static class HitFeel
    {
        public static void EnemyHit(Enemy e, HitPunch punch, float amount, float maxHp, Vector2 dir, Vector2 center, float halfWidth, Color body)
        {
            Vector2 d = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.right;
            float k = Mathf.Clamp(0.45f + amount / Mathf.Max(1f, maxHp) * 2.5f, 0.45f, 1.4f);   // 打得越疼，反应越大
            if (punch != null) punch.Kick(d, k);
            Vector2 at = center - d * halfWidth * 0.7f;                                                  // 挨打的那一侧
            Effects.SparksDir(at, d, Color.Lerp(Color.white, body, 0.3f), 2 + Mathf.RoundToInt(k * 2f), 4f + 3f * k, 50f);
            Rumble(0.15f * k, 0.25f * k, 0.06f);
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

        /// <summary>手柄短震：low 低频马达（闷）、high 高频马达（脆），seconds 真实时间。</summary>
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

    /// <summary>
    /// 挨打时身体的形变：只动 Body 和 Eyes 两个部件（光圈、影子、预警线不动）。
    /// 以脚底为原点缩放：横着挨打就横向压扁、竖向拉高一点；竖着挨打反过来。位移对齐到像素格，不会糊。
    /// </summary>
    public class HitPunch : MonoBehaviour
    {
        const float Dur = 0.14f;
        Transform[] parts;
        Vector3[] basePos, baseScale;
        Vector2 dir;
        float t, k;

        void Init()
        {
            if (parts != null) return;
            var list = new System.Collections.Generic.List<Transform>();
            foreach (Transform c in transform) if (c.name == "Body" || c.name == "Eyes") list.Add(c);
            parts = list.ToArray();
            basePos = new Vector3[parts.Length]; baseScale = new Vector3[parts.Length];
            for (int i = 0; i < parts.Length; i++) { basePos[i] = parts[i].localPosition; baseScale[i] = parts[i].localScale; }
        }

        public void Kick(Vector2 d, float strength)
        {
            Init();
            dir = d; k = strength; t = Dur;
        }

        void LateUpdate()
        {
            if (parts == null || t <= 0f) return;
            t -= Time.deltaTime;                                    // 卡肉停顿（timeScale=0）时停住，正好定格在压扁的样子
            float e = t > 0f ? (t / Dur) * (t / Dur) : 0f;
            float a = 0.2f * k * e, ax = Mathf.Abs(dir.x), ay = Mathf.Abs(dir.y);
            float sx = 1f - a * ax + a * 0.5f * ay, sy = 1f - a * ay + a * 0.6f * ax;
            float u = 1f / Sprites.PPU;
            Vector2 off = dir * (0.09f * k * e);
            off = new Vector2(Mathf.Round(off.x / u) * u, Mathf.Round(off.y / u) * u);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                if (e <= 0f) { parts[i].localPosition = basePos[i]; parts[i].localScale = baseScale[i]; continue; }
                var p = basePos[i];
                parts[i].localPosition = new Vector3(p.x * sx + off.x, p.y * sy + off.y, p.z);
                parts[i].localScale = new Vector3(baseScale[i].x * sx, baseScale[i].y * sy, baseScale[i].z);
            }
        }
    }
}
