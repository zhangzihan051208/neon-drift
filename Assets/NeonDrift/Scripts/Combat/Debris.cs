using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 战斗痕迹（参考 Nuclear Throne / Katana Zero：打完回头看，地上留着这一仗的痕迹）：
    ///   敌人被打中时溅几滴油在地上；被打死时留一滩油渍 + 几块飞出去落地的碎零件。
    /// 敌人是机械和改造人，所以用暗色机油而不是血。痕迹挂在房间下面，一直留着；
    /// 总数有上限，超了就把最早的慢慢淡掉。用受光材质：和地面一起被灯照亮、一起暗下去。
    /// </summary>
    public static class Debris
    {
        public const int GroundOrder = -29983;          // 比地板、地面贴花高，比积水低一点点之上
        const int MaxMarks = 180;
        static readonly Queue<GameObject> marks = new Queue<GameObject>();
        static readonly Dictionary<int, Sprite> stains = new Dictionary<int, Sprite>();
        static readonly Color Oil = new Color(0.035f, 0.035f, 0.05f, 0.9f);

        static Transform RoomT => GameRoot.I != null && GameRoot.I.Room != null ? GameRoot.I.Room.transform : null;
        static Color OilOf(Color body) => Color.Lerp(Oil, new Color(body.r * 0.35f, body.g * 0.35f, body.b * 0.35f, Oil.a), 0.25f);

        /// <summary>挨打时溅出来的几滴油：落在受击方向前方一点。</summary>
        public static void Drip(Vector2 feet, Vector2 dir, Color body, float strength)
        {
            int n = Random.value < 0.35f + 0.3f * strength ? 1 + (Random.value < 0.4f * strength ? 1 : 0) : 0;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = feet + dir * Random.Range(0.3f, 0.9f) + new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(-0.15f, 0.15f));
                Mark(p, Stain(Random.Range(0, 6), Random.Range(4, 8)), OilOf(body));
            }
        }

        /// <summary>被打死：一滩油渍 + 几块碎零件飞出去、落地弹一下、留在地上。</summary>
        public static void Wreck(Vector2 feet, Vector2 center, float bodyWidth, Color body)
        {
            int size = Mathf.Clamp(Mathf.RoundToInt(bodyWidth * Sprites.PPU * 1.4f), 18, 44);
            Mark(feet, Stain(Random.Range(0, 6), size), OilOf(body));
            Color dark = Color.Lerp(body, Color.black, 0.35f);
            int pieces = 4 + Random.Range(0, 3);
            for (int i = 0; i < pieces; i++)
            {
                var sr = Sprites.Make(null, "Scrap", Sprites.Box(Random.Range(2, 5), Random.Range(1, 3)), i % 3 == 0 ? Color.Lerp(dark, Color.white, 0.2f) : dark, 0, center);
                sr.sharedMaterial = Sprites.Lit;
                var t = sr.gameObject.AddComponent<Toss>();
                Vector2 v = Random.insideUnitCircle.normalized * Random.Range(1.2f, 3.2f);
                t.Launch(feet + Random.insideUnitCircle * 0.2f, center.y - feet.y, new Vector2(v.x, v.y * 0.5f), Random.Range(3f, 6f));
            }
        }

        /// <summary>落在地上的东西都走这里：挂到房间下面、计数、超过上限就淡掉最早的。</summary>
        public static void Keep(GameObject go)
        {
            var room = RoomT;
            if (room != null) go.transform.SetParent(room, true);
            marks.Enqueue(go);
            while (marks.Count > MaxMarks)
            {
                var old = marks.Dequeue();
                if (old != null && old.GetComponent<FadeOut>() == null) old.AddComponent<FadeOut>();
            }
        }

        static void Mark(Vector2 pos, Sprite s, Color c)
        {
            var sr = Sprites.Make(null, "OilStain", s, c, GroundOrder, pos);
            sr.sharedMaterial = Sprites.Lit;
            sr.flipX = Random.value < 0.5f;
            Keep(sr.gameObject);
        }

        /// <summary>不规则的油渍（像素团，压扁成地面透视），几种变体 × 几种大小缓存起来。</summary>
        static Sprite Stain(int variant, int w)
        {
            int key = variant * 100 + w;
            if (stains.TryGetValue(key, out var s)) return s;
            int h = Mathf.Max(2, w / 2);
            var rng = new System.Random(key * 7919);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            int blobs = 3 + rng.Next(4);
            var bx = new float[blobs]; var by = new float[blobs]; var br = new float[blobs];
            for (int i = 0; i < blobs; i++)
            {
                bx[i] = w * (0.5f + (float)(rng.NextDouble() - 0.5) * 0.5f);
                by[i] = h * (0.5f + (float)(rng.NextDouble() - 0.5) * 0.5f);
                br[i] = w * (0.16f + (float)rng.NextDouble() * 0.2f);
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float best = 9f;
                    for (int i = 0; i < blobs; i++)
                    {
                        float dx = (x + 0.5f - bx[i]) / br[i], dy = (y + 0.5f - by[i]) * 2f / br[i];
                        best = Mathf.Min(best, dx * dx + dy * dy);
                    }
                    byte a = best < 0.55f ? (byte)255 : best < 1f ? (byte)170 : (byte)0;   // 中间实、边上半透明一圈
                    if (a > 0 && rng.NextDouble() < 0.04) a = 0;                            // 零星的缺口，不要太圆
                    px[y * w + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), Sprites.PPU, 0, SpriteMeshType.FullRect);
            stains[key] = s;
            return s;
        }
    }

    /// <summary>飞出去的碎块：有个假的「高度」，抛起来、落地弹一下、躺下贴地。</summary>
    public class Toss : MonoBehaviour
    {
        Vector2 ground, vel; float height, vz, spin; int bounces; bool done;
        SpriteRenderer sr;

        public void Launch(Vector2 groundPos, float h, Vector2 v, float up)
        {
            sr = GetComponent<SpriteRenderer>();
            ground = groundPos; height = h; vel = v; vz = up; spin = Random.Range(-720f, 720f);
            Place();
        }

        void Update()
        {
            if (done) return;
            float dt = Time.deltaTime;
            vz -= 18f * dt; height += vz * dt; ground += vel * dt;
            if (height <= 0f)
            {
                height = 0f;
                if (bounces++ < 1 && vz < -2f) { vz = -vz * 0.3f; vel *= 0.45f; spin *= 0.4f; }
                else { done = true; sr.sortingOrder = Debris.GroundOrder + 1; transform.rotation = Quaternion.Euler(0, 0, Mathf.Round(transform.eulerAngles.z / 90f) * 90f); Place(); Debris.Keep(gameObject); return; }
            }
            transform.Rotate(0f, 0f, spin * dt);
            Place();
        }

        void Place()
        {
            float u = 1f / Sprites.PPU;
            var p = ground + Vector2.up * height;
            transform.position = new Vector3(Mathf.Round(p.x / u) * u, Mathf.Round(p.y / u) * u, 0f);
            if (!done) sr.sortingOrder = 1001 - Mathf.RoundToInt(ground.y * 20f);    // 在空中时和人物一起排前后
        }
    }

    /// <summary>慢慢淡掉然后删掉（痕迹太多时最早的那些）。</summary>
    public class FadeOut : MonoBehaviour
    {
        public float time = 1.5f;
        float t; SpriteRenderer sr; Color c0;
        void Start() { sr = GetComponent<SpriteRenderer>(); if (sr != null) c0 = sr.color; }
        void Update()
        {
            t += Time.deltaTime;
            if (sr != null) { var c = c0; c.a *= 1f - Mathf.Clamp01(t / time); sr.color = c; }
            if (t >= time) Destroy(gameObject);
        }
    }
}
