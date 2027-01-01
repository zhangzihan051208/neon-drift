using System.IO;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 炮台：固定在地上不动，炮头转向目标，对准后预警、打一发。骇入（2 RAM）会被策反，一直替玩家打到房间清完，脚下光圈从红变金、炮口子弹变金色。
    /// 外观：StreamingAssets/Enemies/turret/ 下八个方向各一张（s se e ne n nw w sw，168×168，PixelLab 出图）。
    /// 炮头按角度平滑转动，转到哪个八分之一就显示哪张；开枪时整台往后坐一下；预警时图偏黄；挨打时闪亮。
    /// </summary>
    public class TurretEnemy : Enemy
    {
        public float fireInterval = 1.5f, telegraph = 0.35f, bulletSpeed = 9f, damage = 1f, range = 12f;
        /// <summary>炮头每秒最多转多少度；转到离目标 AimTolerance 度以内才开始预警。</summary>
        public float turnSpeed = 220f;
        const float AimTolerance = 22f;
        /// <summary>和零比的大小（零 151 像素高 = 2.6 单位，PPU 56），炮台 0.65 倍。</summary>
        const float Scale = 0.65f;
        const float RecoilDist = 0.14f, RecoilTime = 0.16f;

        float cd, tele, facing, recoilT;
        Vector2 recoilDir;
        int shown = -1;
        bool warn;
        float flashT;
        SpriteRenderer gun;
        Transform gunT;

        protected override float MaxHp => 6f;
        protected override int CreditDrop => 4;
        protected override float EnergyChance => 1f;
        protected override float AmmoChance => 0.3f;
        protected override Color BodyColor => Sprites.Hex("4a4a50");          // 碎片和火花的颜色
        protected override Vector2Int BodyPixels => new Vector2Int(20, 28);   // 受击框约 1.1 × 1.6 单位，和图一样大
        protected override bool HasEyes => false;

        public override int HackCost => 2;
        public override bool IsMelee => false;
        public override string HackName => "Turn";

        // ---------------------------------------------------------------- 图
        static readonly string[] Dirs = { "e", "ne", "n", "nw", "w", "sw", "s", "se" };   // 角度 0°、45°……逆时针
        class Frame { public Sprite normal, warn, flash; public Vector2 head; }
        static Frame[] frames;

        static Frame[] Load()
        {
            if (frames != null && frames[0] != null && frames[0].normal != null) return frames;
            frames = new Frame[8];
            string dir = Path.Combine(Application.streamingAssetsPath, "Enemies", "turret");
            float ppu = 56f / Scale;
            for (int i = 0; i < 8; i++)
            {
                string png = Path.Combine(dir, Dirs[i] + ".png");
                if (!File.Exists(png)) { frames = null; return null; }
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(src, File.ReadAllBytes(png))) { frames = null; return null; }
                int w = src.width, h = src.height;
                var px = src.GetPixels32();

                // 脚底：最低一行不透明像素；左右以底部 24 行的重心为准（三脚架落地的位置），转身时炮台不会左右挪
                int bottom = h, top = -1;
                for (int y = 0; y < h && bottom == h; y++) for (int x = 0; x < w; x++) if (px[y * w + x].a > 0) { bottom = y; break; }
                for (int y = h - 1; y >= 0 && top < 0; y--) for (int x = 0; x < w; x++) if (px[y * w + x].a > 0) { top = y; break; }
                double sx = 0; int n = 0;
                for (int y = bottom; y < Mathf.Min(h, bottom + 24); y++) for (int x = 0; x < w; x++) if (px[y * w + x].a > 0) { sx += x; n++; }
                float cx = n > 0 ? (float)(sx / n) : w * 0.5f;
                var pivot = new Vector2(cx / w, bottom / (float)h);

                // 炮头中心：上面 45% 的不透明像素的重心（子弹从这里沿瞄准方向射出）
                int headFrom = top - Mathf.RoundToInt((top - bottom) * 0.45f);
                double hx = 0, hy = 0; int hn = 0;
                for (int y = headFrom; y <= top; y++) for (int x = 0; x < w; x++) if (px[y * w + x].a > 0) { hx += x; hy += y; hn++; }
                var head = hn > 0 ? new Vector2((float)(hx / hn) - cx, (float)(hy / hn) - bottom) / ppu : new Vector2(0f, 1f);

                // 普通帧与闪白沿用原图。预警帧从同一份未染色像素生成，不叠加两次边光。
                var cue = new Texture2D(w, h, TextureFormat.RGBA32, false);
                cue.SetPixels32(px);
                EnemySprite.StreetRim(cue, w, gold: true);
                EnemySprite.StreetRim(src, w, px);
                frames[i] = new Frame
                {
                    normal = Make(src, pivot, ppu),
                    warn = Make(cue, pivot, ppu),
                    flash = Make(Tint(px, w, h, new Color32(255, 255, 255, 255), 0.2f), pivot, ppu),     // 挨打：很淡地闪一下白
                    head = head,
                };
            }
            return frames;
        }

        static Texture2D Tint(Color32[] px, int w, int h, Color32 to, float k)
        {
            var o = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (c.a == 0) { o[i] = c; continue; }
                o[i] = new Color32((byte)(c.r + (to.r - c.r) * k), (byte)(c.g + (to.g - c.g) * k), (byte)(c.b + (to.b - c.b) * k), c.a);
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(o); t.Apply();
            return t;
        }

        static Sprite Make(Texture2D t, Vector2 pivot, float ppu)
        {
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(t, new Rect(0, 0, t.width, t.height), pivot, ppu, 0, SpriteMeshType.FullRect);
        }

        // ---------------------------------------------------------------- 生成
        protected override void OnBuilt()
        {
            rb.constraints = RigidbodyConstraints2D.FreezeAll;        // 钉死在地上：挨打也不会被击退
            cd = Random.Range(0.6f, fireInterval);
            facing = Random.Range(0, 8) * 45f;

            if (Load() == null)
            {
                Debug.LogWarning("[炮台] 没找到 StreamingAssets/Enemies/turret/ 下的八张图，用灰盒方块代替");
                return;
            }
            body.enabled = false;                                     // 基类的灰盒方块不要了

            // 名字叫 Body：挨打时 HitPunch 会让它压扁一下；里面的 Gun 是真正的图，开枪后坐只动 Gun
            var holder = new GameObject("Body").transform;
            holder.SetParent(transform, false);
            gunT = new GameObject("Gun").transform;
            gunT.SetParent(holder, false);
            gun = gunT.gameObject.AddComponent<SpriteRenderer>();
            gun.sharedMaterial = body.sharedMaterial;
            gun.sortingOrder = 0;
            hp.Damaged += (a, d) => flashT = 0.08f;
            Show(true);
        }

        int Index => ((Mathf.RoundToInt(Mathf.Repeat(facing, 360f) / 45f) % 8) + 8) % 8;

        void Show(bool force = false)
        {
            if (gun == null) return;
            int i = Index;
            var f = frames[i];
            var s = flashT > 0f ? f.flash : warn ? f.warn : f.normal;
            if (force || gun.sprite != s) gun.sprite = s;
            shown = i;
            gun.color = Allied ? new Color(1f, 0.93f, 0.78f) : Color.white;    // 策反后整台带一点金
        }

        Vector2 HeadWorld => gun != null ? (Vector2)transform.position + frames[shown < 0 ? Index : shown].head : (Vector2)transform.position + Vector2.up * 0.95f;

        protected override void Telegraph(bool on)
        {
            warn = on;
            if (gun == null) { base.Telegraph(on); return; }
            if (on) Sfx.Play("enemy_telegraph", 0.8f, Center, 0.06f, 0.08f);
            Show();
        }

        protected override void OnAllegianceChanged() { tele = 0f; cd = 0.4f; Telegraph(false); }

        void LateUpdate()
        {
            if (gun == null) return;
            if (flashT > 0f) flashT -= Time.deltaTime;
            Show();
            // 后坐：开枪那一下往后退，再慢慢回到原位；位移对齐到像素格
            if (recoilT > 0f) recoilT -= Time.deltaTime;
            float e = recoilT > 0f ? recoilT / RecoilTime : 0f;
            float u = Scale / 56f;
            Vector2 off = -recoilDir * (RecoilDist * e * e);
            gunT.localPosition = new Vector3(Mathf.Round(off.x / u) * u, Mathf.Round(off.y / u) * u, 0f);
        }

        // ---------------------------------------------------------------- 行为
        protected override void Think(Vector2 target, Health targetHp)
        {
            rb.linearVelocity = Vector2.zero;
            Vector2 from = HeadWorld;
            Vector2 aim = target + Vector2.up * 1.2f - from;
            float d = aim.magnitude;
            aim /= Mathf.Max(d, 0.001f);

            // 炮头转向目标
            float want = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
            facing = Mathf.MoveTowardsAngle(facing, want, turnSpeed * Time.fixedDeltaTime);
            bool onTarget = Mathf.Abs(Mathf.DeltaAngle(facing, want)) < AimTolerance;

            if (tele > 0f)
            {
                tele -= Time.fixedDeltaTime;
                if (tele <= 0f)
                {
                    Telegraph(false);
                    // 按炮头现在指的方向打（预警期间炮头一直在跟，基本就是目标方向）
                    float rad = facing * Mathf.Deg2Rad;
                    Vector2 shot = Vector2.Lerp(new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)), aim, 0.7f).normalized;
                    Vector2 muzzle = from + shot * 0.55f;
                    Color c = Allied ? Sprites.Hex("ffcf3a") : Sprites.Hex("ff3b6b");
                    Sfx.Play("turret_shoot", 1f, muzzle);
                    Projectile.Spawn(muzzle, shot, MyTeam, bulletSpeed, damage, 0, c, 0.13f, 4f);
                    PixelFx.Play(PixelFx.Muzzle(6), muzzle, Mathf.Atan2(shot.y, shot.x) * Mathf.Rad2Deg, c, 30f);
                    recoilDir = shot; recoilT = RecoilTime;
                    cd = Allied ? fireInterval * 0.7f : fireInterval;
                }
                return;
            }
            cd -= Time.fixedDeltaTime;
            if (cd <= 0f && d < range && onTarget) { tele = telegraph; Telegraph(true); }
        }

        /// <summary>骇入炮台 = 策反到房间结束。</summary>
        public override void OnHacked(PlayerController p)
        {
            Convert(0f);
            GreyboxHUD.Message("Turret turned", 1.2f);
            Protocols.OnHackEnemy(p, this);
        }
    }
}
