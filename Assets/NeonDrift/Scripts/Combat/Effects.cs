using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace NeonDrift
{
    /// <summary>灰盒用的简易特效：火花、残影、刷怪预警。</summary>
    public static class Effects
    {
        public static void Sparks(Vector2 pos, Color color, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                var sr = Sprites.Make(null, "Spark", Sprites.Box(3, 3), color, 6000, pos);
                sr.sharedMaterial = Glow.Mat();                       // 火花自己发光，会被泛光晕开
                var f = sr.gameObject.AddComponent<Fader>();
                f.velocity = Random.insideUnitCircle.normalized * Random.Range(speed * 0.4f, speed);
                f.life = f.maxLife = Random.Range(0.12f, 0.25f);
            }
        }

        /// <summary>顺着一个方向喷的火花（命中时往受击方向飞），spread：左右散开的角度。</summary>
        public static void SparksDir(Vector2 pos, Vector2 dir, Color color, int count, float speed, float spread)
        {
            float a0 = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            for (int i = 0; i < count; i++)
            {
                var sr = Sprites.Make(null, "Spark", Sprites.Box(2, 2), color, 6000, pos);
                sr.sharedMaterial = Glow.Mat();
                var f = sr.gameObject.AddComponent<Fader>();
                float a = (a0 + Random.Range(-spread, spread) * 0.5f) * Mathf.Deg2Rad;
                f.velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(speed * 0.5f, speed);
                f.life = f.maxLife = Random.Range(0.08f, 0.16f);
            }
        }

        public static void Burst(Vector2 pos, Color color)
        {
            Sparks(pos, color, 14, 7f);
            Sparks(pos, Color.white, 5, 4f);
            Flash(pos, Color.Lerp(color, Color.white, 0.5f), 3.5f, 1.6f, 0.12f);
        }

        /// <summary>一闪而过的光：枪口火光、命中、爆开。夜里的场景全靠它把动作“打亮”。</summary>
        public static void Flash(Vector2 pos, Color color, float radius, float intensity, float life)
        {
            var l = Atmosphere.Lamp(null, pos, color, radius, intensity);
            var f = l.gameObject.AddComponent<LightFade>();
            f.life = f.maxLife = life; f.start = intensity;
        }

        /// <summary>脚下溅起的水：湿地上走路、闪移、落地时用。不发光，颜色很淡。</summary>
        public static void Splash(Vector2 pos, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                var sr = Sprites.Make(null, "Splash", Sprites.Box(2, 2), new Color(0.62f, 0.72f, 0.78f, 0.55f), 0, pos + Random.insideUnitCircle * 0.12f);
                sr.sortingOrder = -29960;                               // 贴着地面，在角色和物件下面
                var f = sr.gameObject.AddComponent<Fader>();
                var v = Random.insideUnitCircle; v.y = Mathf.Abs(v.y) * 0.6f + 0.2f;
                f.velocity = v * Random.Range(speed * 0.5f, speed);
                f.life = f.maxLife = Random.Range(0.14f, 0.26f);
            }
        }

        /// <summary>闪移残影：复制角色身体的剪影并淡出。</summary>
        static Material ghostMat;
        static bool ghostTried;

        /// <summary>
        /// 闪移残影：复制角色这一刻的样子，颜色往冷灰色混（深色大衣在暗处也看得见），然后淡出。
        /// order：排在角色身后（传角色排序组当前的值减 1），不会被路过的物件盖住。
        /// </summary>
        public static void Afterimage(SpriteRenderer src, Color color, int order = int.MinValue, float life = 0.22f)
        {
            var sr = Sprites.Make(null, "Afterimage", src.sprite, color, order == int.MinValue ? src.sortingOrder - 1 : order, src.transform.position);
            sr.transform.localScale = src.transform.lossyScale;
            sr.flipX = src.flipX;
            sr.flipY = src.flipY;
            if (!ghostTried)
            {
                ghostTried = true;
                var sh = Shader.Find("NeonDrift/Ghost");
                if (sh != null) ghostMat = new Material(sh);
            }
            if (ghostMat != null) sr.sharedMaterial = ghostMat;
            var f = sr.gameObject.AddComponent<Fader>();
            f.life = f.maxLife = life;
        }

        public static GameObject SpawnMarker(Vector2 pos, Color color)
        {
            var sr = Sprites.Make(null, "SpawnMarker", Sprites.Circle(24), color, 1, pos);
            sr.gameObject.AddComponent<Pulse>();
            return sr.gameObject;
        }
    }

    /// <summary>
    /// 加持光焰（技能蓄力、加持时用）：人物身边往上飘的小火苗 + 脚下一圈淡淡的光，持续 duration 秒。
    /// 不改人物本身的颜色；颜色往暖灰里压一点，不花哨。火苗一半在人物后面、一半在前面，看起来是包着人烧的。
    /// </summary>
    public class AuraEmitter : MonoBehaviour
    {
        Color col; float left, tick, glowT;
        static readonly Color Muted = new Color(0.86f, 0.84f, 0.80f);

        public static void Attach(Transform t, Color c, float duration)
        {
            var a = t.gameObject.AddComponent<AuraEmitter>();
            a.col = Color.Lerp(c, Muted, 0.35f); a.left = duration;
        }

        void Update()
        {
            left -= Time.deltaTime;
            if (left <= 0f) { Destroy(this); return; }
            glowT -= Time.deltaTime;
            if (glowT <= 0f) { glowT = 0.25f; Effects.Flash((Vector2)transform.position + Vector2.up * 0.3f, col, 1.8f, 0.7f, 0.3f); }
            tick -= Time.deltaTime;
            if (tick > 0f) return;
            tick = 0.035f;
            var fl = PixelFx.BurnFlame();
            bool behind = Random.value < 0.5f;
            float x = Random.Range(-0.5f, 0.5f);
            var sr = Sprites.Make(transform, "Wisp", fl[Random.Range(0, fl.Length)], new Color(col.r, col.g, col.b, 0.85f), behind ? -6 : 6,
                                  new Vector2(x, Random.Range(0.1f, 0.5f) + (1f - Mathf.Abs(x) * 2f) * Random.Range(0f, 1.2f)));
            sr.sharedMaterial = Glow.Mat();
            sr.transform.localScale = Vector3.one * Random.Range(0.6f, 1f);
            var r = sr.gameObject.AddComponent<Rise>();
            r.speed = Random.Range(1.6f, 2.6f); r.life = r.maxLife = Random.Range(0.25f, 0.45f);
        }
    }

    /// <summary>往上飘、慢慢变小变淡的小东西（加持火苗）。</summary>
    public class Rise : MonoBehaviour
    {
        public float speed = 2f, life = 0.3f, maxLife = 0.3f;
        SpriteRenderer sr; Color c0; Vector3 s0;
        void Start() { sr = GetComponent<SpriteRenderer>(); c0 = sr.color; s0 = transform.localScale; }
        void Update()
        {
            life -= Time.deltaTime;
            if (life <= 0f) { Destroy(gameObject); return; }
            float k = life / maxLife;
            transform.position += Vector3.up * speed * Time.deltaTime;
            transform.localScale = s0 * (0.5f + 0.5f * k);
            var c = c0; c.a *= k; sr.color = c;
        }
    }

    public class Fader : MonoBehaviour
    {
        public Vector2 velocity;
        public float life = 0.2f, maxLife = 0.2f;
        SpriteRenderer sr;
        Color c0;

        void Start() { sr = GetComponent<SpriteRenderer>(); c0 = sr.color; }

        void Update()
        {
            life -= Time.deltaTime;
            if (life <= 0f) { Destroy(gameObject); return; }
            transform.position += (Vector3)(velocity * Time.deltaTime);
            velocity *= 1f - 6f * Time.deltaTime;
            var c = c0; c.a *= life / maxLife; sr.color = c;
        }
    }

    public class LightFade : MonoBehaviour
    {
        public float life = 0.08f, maxLife = 0.08f, start = 1f;
        Light2D l;
        void Start() { l = GetComponent<Light2D>(); }
        void Update()
        {
            life -= Time.unscaledDeltaTime;
            if (life <= 0f) { Destroy(gameObject); return; }
            if (l != null) l.intensity = start * (life / maxLife);
        }
    }

    /// <summary>
    /// 角色脚下的接地阴影：一团柔和的扁椭圆，贴在地面上跟着走。没有它，角色像贴在画面上的纸片。
    /// 不挂在角色下面（角色有排序组，会把阴影带到物件前面去）。
    /// </summary>
    public class GroundShadow : MonoBehaviour
    {
        static Sprite sprite;
        Transform target;
        SpriteRenderer sr;
        Vector3 baseScale; float baseAlpha;

        // 暗街里让零的黑靴有个参照。只在接地影后半留一小块斜向冷光，脚心仍贴地。
        static Sprite streetFoot;
        PlayerController hero;
        Enemy enemy;
        SpriteRenderer roadShade;
        static Sprite StreetFoot()
        {
            if (streetFoot) return streetFoot;
            var tex = new Texture2D(64, 32, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = sprite.texture.GetPixels32();
            for (int y = 16; y < 32; y++)
            for (int x = 0; x < 64; x++)
            {
                float dx = (x - 26f) / 25f, dy = (y - 23f + dx * 3f) / 5.5f;
                float k = Mathf.Clamp01(1f - dx * dx - dy * dy);
                if (k > 0) px[y * 64 + x] = Color32.Lerp(px[y * 64 + x],
                    new Color32(81, 117, 144, 164), k * k * (3f - 2f * k));
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return streetFoot = Sprite.Create(tex, new Rect(0, 0, 64, 32), new Vector2(0.5f, 0.5f), Sprites.PPU, 0, SpriteMeshType.FullRect);
        }

        public static void Attach(Transform target, float width, float alpha = 0.55f)
        {
            if (sprite == null)
            {
                const int W = 64, H = 32;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f) / W * 2f - 1f, v = (y + 0.5f) / H * 2f - 1f;
                        float a = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                        px[y * W + x] = new Color32(0, 0, 0, (byte)(255 * a * a * (3f - 2f * a)));
                    }
                tex.SetPixels32(px); tex.Apply();
                sprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), Sprites.PPU, 0, SpriteMeshType.FullRect);
            }
            var go = new GameObject("GroundShadow");
            var gs = go.AddComponent<GroundShadow>();
            gs.target = target;
            target.TryGetComponent<PlayerController>(out gs.hero);
            gs.sr = go.AddComponent<SpriteRenderer>();
            gs.sr.sprite = sprite;
            gs.sr.sharedMaterial = Sprites.Unlit;
            gs.sr.color = new Color(0f, 0f, 0f, alpha);
            gs.sr.sortingOrder = -29974;
            go.transform.localScale = gs.baseScale = new Vector3(width / 2f, width / 2f, 1f);
            gs.baseAlpha = alpha;
            go.transform.position = target.position;

            // 街区敌人脚后的一小片路面。与脚影共用柔边图，位于湿灯光和倒影下方。
            if (target.TryGetComponent<Enemy>(out var e) && !(e is BossEnemy))
            {
                var game = GameRoot.I;
                var room = game && game.World ? game.World.Current : null;
                if (!room || room.Kind != RoomKind.Combat) return;
                gs.enemy = e;
                // 抵消体型，宽 1.92、高 0.88，中心在脚后 0.34。换回格坐标，最远处仍在一格内。
                float inv = 1f / gs.baseScale.x;
                gs.roadShade = Sprites.Make(go.transform, "EnemyRoadShade", sprite,
                    new Color(0f, 0f, 0f, .62f), -29975, Vector2.up * (.26f * inv));
                gs.roadShade.transform.localScale = new Vector3(.96f * inv, .88f * inv, 1f);
            }
        }

        void LateUpdate()
        {
            if (target == null) { Destroy(gameObject); return; }
            transform.position = target.position + Vector3.up * 0.08f;
            // 像素角色会隐藏旧的 Body 方块，不能靠它决定这片路面是否可见。
            if (roadShade) roadShade.enabled = enemy && enemy.isActiveAndEnabled && !enemy.Allied && enemy.Hp && !enemy.Hp.IsDead;
            var body = target.GetComponentInChildren<SpriteRenderer>();
            sr.enabled = target.gameObject.activeInHierarchy && body != null && body.enabled;
            var lift = target.GetComponent<JumpLift>();                                     // 跳起来：影子留在地上，越高越小越淡
            float k = lift != null ? Mathf.Clamp01(lift.Height / 1.6f) : 0f;
            transform.localScale = baseScale * (1f - 0.35f * k);
            float tint = 0f;
            if (hero)
            {
                var game = GameRoot.I;
                var room = game && game.World ? game.World.Current : null;
                bool street = room && room.Kind == RoomKind.Combat && !hero.IsDead;
                var contact = street ? StreetFoot() : sprite;
                if (sr.sprite != contact) sr.sprite = contact;
                if (street) tint = 1f;
            }
            sr.color = new Color(tint, tint, tint, baseAlpha * (1f - 0.4f * k));
        }
    }

    public class Pulse : MonoBehaviour
    {
        void Update()
        {
            float s = 0.8f + Mathf.PingPong(Time.time * 4f, 0.4f);
            transform.localScale = Vector3.one * s;
        }
    }
}
