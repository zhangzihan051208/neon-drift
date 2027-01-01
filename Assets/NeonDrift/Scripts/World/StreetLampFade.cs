using UnityEngine;
using UnityEngine.Rendering;

namespace NeonDrift
{
    /// <summary>
    /// 等 YSort、IsoBlock 决定谁在前，再只让灯具压到身体的部分透过去。
    /// 保留同一渲染器、支点和边界，炮台选点仍能看到整盏灯。
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class StreetLampFade : MonoBehaviour
    {
        SpriteRenderer art;
        SortingGroup group;
        Sprite original, masked;
        Texture2D texture;
        Color32[] pixels;
        byte[] opacity, fade;
        Vector2 pivot;
        int w, h;
        float density;

        internal void Bind(SpriteRenderer sr)
        {
            art = sr;
            group = GetComponent<SortingGroup>();
            original = sr.sprite;
            pivot = original.pivot;
            w = original.texture.width;
            h = original.texture.height;
            // Props.Place 的整张路灯图按同一比例缩放，flipX 绕原支点镜像。
            density = original.pixelsPerUnit / sr.transform.lossyScale.x;
        }

        void LateUpdate()
        {
            if (!art || !group || !art.enabled) { Restore(); return; }
            var game = GameRoot.I;
            var player = game != null ? game.Player : null;
            int order = group.sortingOrder;
            bool covered = false;
            if (player && player.isActiveAndEnabled && !player.IsDead)
            {
                Vector3 p = player.transform.position;
                if (order > Iso.Order(p.y))
                {
                    if (player.TryGetComponent<JumpLift>(out var lift)) p.y += lift.Height;
                    covered = Cover(p, 2.71f, 0.39f, 234);
                }
            }

            var room = transform.parent;
            foreach (var e in Enemy.All)
            {
                if (!e || !e.isActiveAndEnabled || !e.Hp || e.Hp.IsDead || e.transform.parent != room) continue;
                Vector3 p = e.transform.position;
                if (order <= Iso.Order(p.y)) continue;
                // 只保护躯干和头，动作图的透明留白、伸出的武器与脚下光圈不触发淡化。
                if (e is BruteEnemy) covered |= Cover(p, 3.28f, 0.83f, 211);
                else if (e is TurretEnemy) covered |= Cover(p, 1.76f, 0.56f, 211);
                else covered |= Cover(p, 2.68f, 0.46f, 211);
            }
            if (!covered) { Restore(); return; }

            bool changed = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (opacity[i] == 0) continue;
                byte alpha = (byte)((opacity[i] * (255 - fade[i]) + 127) / 255);
                fade[i] = 0;
                if (pixels[i].a == alpha) continue;
                pixels[i].a = alpha;
                changed = true;
            }
            if (changed || !masked)
            {
                if (!texture) texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
                    { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                texture.SetPixels32(pixels);
                texture.Apply(false);
                if (!masked) masked = Sprite.Create(texture, new Rect(0, 0, w, h),
                    new Vector2(pivot.x / w, pivot.y / h), original.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            }
            if (art.sprite != masked) art.sprite = masked;
        }

        // 圆头遮罩的软过渡跟着身体走。两个人同时经过时取较强的一次，不能叠到灯杆消失。
        bool Cover(Vector3 feet, float height, float radius, int strength)
        {
            Vector3 p = feet - art.transform.position;
            float x = pivot.x + (art.flipX ? -p.x : p.x) * density;
            float low = pivot.y + (p.y + radius * 0.78f) * density;
            float high = pivot.y + (p.y + height - radius * 0.78f) * density;
            float inner = radius * density, outer = inner + 0.34f * density;
            if (x + outer <= 0 || x - outer >= w || high + outer <= 0 || low - outer >= h) return false;
            if (pixels == null)
            {
                pixels = original.texture.GetPixels32();
                opacity = new byte[pixels.Length];
                fade = new byte[pixels.Length];
                for (int i = 0; i < pixels.Length; i++) opacity[i] = pixels[i].a;
            }
            int left = Mathf.Max(0, Mathf.FloorToInt(x - outer)), right = Mathf.Min(w, Mathf.CeilToInt(x + outer));
            int bottom = Mathf.Max(0, Mathf.FloorToInt(low - outer)), top = Mathf.Min(h, Mathf.CeilToInt(high + outer));
            float span = 1f / (outer * outer - inner * inner);
            bool hit = false;
            for (int y = bottom; y < top; y++)
            {
                float dy = y + 0.5f - Mathf.Clamp(y + 0.5f, low, high);
                for (int u = left; u < right; u++)
                {
                    int i = y * w + u;
                    if (opacity[i] == 0) continue;
                    float dx = u + 0.5f - x;
                    float t = Mathf.Clamp01((outer * outer - dx * dx - dy * dy) * span);
                    int amount = Mathf.RoundToInt(strength * t * t * (3f - 2f * t));
                    if (amount <= fade[i]) continue;
                    fade[i] = (byte)amount;
                    hit = true;
                }
            }
            return hit;
        }

        void Restore()
        {
            if (art && masked && art.sprite == masked) art.sprite = original;
        }

        void OnDisable() => Restore();

        void OnDestroy()
        {
            if (masked) Destroy(masked);
            if (texture) Destroy(texture);
        }
    }
}
