using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 敌人的刀光、突刺、震荡波。用的是和零同一套像素特效（PixelFx），但一眼能分出是敌人打的：
    /// - 零的刀光是冷白色（按武器带一点色温），不描边；
    /// - 敌人的是猩红色，外面再垫一层大一圈的暗红描边，播放也稍慢一点，看得清是从哪儿砍过来的；
    /// - 倒戈（替玩家打）的敌人换成金色 + 暗金描边，和脚下的金色光圈一致。
    /// </summary>
    public static class EnemyFx
    {
        public static readonly Color Core = Sprites.Hex("ff2f45"), Edge = Sprites.Hex("3a0610");
        public static readonly Color AllyCore = Sprites.Hex("ffcf3a"), AllyEdge = Sprites.Hex("4a3208");
        static Color C(bool ally) => ally ? AllyCore : Core;
        static Color E(bool ally) => ally ? AllyEdge : Edge;

        /// <summary>挥砍刀光：at 胸口位置，ang 朝向（度），range 刀够到多远（单位），arc 张角，style 见 PixelFx.TrailStyles。</summary>
        public static void Slash(Vector2 at, float ang, float range, float arc, string style, bool flip, Transform follow, bool ally)
        {
            int r = Mathf.RoundToInt((range + 0.3f) * Sprites.PPU);
            PixelFx.Play(PixelFx.CleanSlash(Mathf.RoundToInt(r * 1.12f), arc + 14f, style), at, ang, E(ally), 22f, 5999, flip, follow, additive: false);   // 暗红描边垫在后面
            PixelFx.Play(PixelFx.CleanSlash(r, arc, style), at, ang, C(ally), 22f, 6000, flip, follow, additive: false);
        }

        /// <summary>突刺：从 at 朝 ang 方向刺出 length 单位。</summary>
        public static void Thrust(Vector2 at, float ang, float length, Transform follow, bool ally)
        {
            int len = Mathf.RoundToInt(length * Sprites.PPU);
            var edge = PixelFx.Play(PixelFx.Thrust(Mathf.RoundToInt(len * 1.08f), false, true), at, ang, E(ally), 22f, 5999, false, follow, additive: false);
            if (edge != null) edge.transform.localScale = new Vector3(1f, 1.9f, 1f);         // 描边比芯粗一圈
            var core = PixelFx.Play(PixelFx.Thrust(len, false, true), at, ang, C(ally), 22f, 6000, false, follow, additive: false);   // 不用发光材质：发光会把红色冲成白色
            if (core != null) core.transform.localScale = new Vector3(1f, 1.3f, 1f);
        }

        /// <summary>砸地震荡波：贴地的一圈 + 前后两半圈墙，外面再垫一圈大一点的暗红。</summary>
        public static void Shockwave(Vector2 at, float radius, bool ally)
        {
            int rpx = Mathf.RoundToInt(radius * Sprites.PPU);
            PixelFx.Play(PixelFx.Shockwave(Mathf.RoundToInt(rpx * 1.1f)), at, 0f, E(ally), 18f, -29955, false, null, additive: false);
            PixelFx.Play(PixelFx.ShockWall(Mathf.RoundToInt(rpx * 1.1f), true), at, 0f, E(ally), 18f, 4999, false, null, additive: false);
            // 不用 PixelFx.PlayShockwave（发光材质会把红色冲成白色，和零的震荡波分不开）
            PixelFx.Play(PixelFx.Shockwave(rpx), at, 0f, C(ally), 18f, -29950, false, null, additive: false);
            PixelFx.Play(PixelFx.ShockWall(rpx, false), at, 0f, C(ally), 18f, -29940, false, null, additive: false);
            PixelFx.Play(PixelFx.ShockWall(rpx, true), at, 0f, C(ally), 18f, 5000, false, null, additive: false);
        }
    }
}
