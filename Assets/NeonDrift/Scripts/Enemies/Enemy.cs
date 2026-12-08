using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 敌人基类：生成外观、受击击退、死亡、通知房间。
    /// 脚下一圈淡淡的红光表示敌对；被骇入倒戈（门客的协议、策反的炮台）后变成金色，替玩家打其他敌人。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public abstract class Enemy : MonoBehaviour, IHackable
    {
        public static readonly List<Enemy> All = new List<Enemy>();

        public static readonly Color HostileRing = new Color(1f, 0.23f, 0.23f, 0.55f);
        public static readonly Color AllyRing = new Color(1f, 0.81f, 0.23f, 0.7f);

        protected Rigidbody2D rb;
        protected Health hp;
        protected SpriteRenderer body;
        protected float stun;
        protected Color baseColor;
        SpriteRenderer ring;
        float paralyzeT, sparkT, allyT, phase;

        /// <summary>倒戈中：替玩家打其他敌人，不算在房间剩余敌人里。</summary>
        public bool Allied { get; private set; }
        public Health Hp => hp;
        protected Team MyTeam => Allied ? Team.Player : Team.Enemy;

        protected PlayerController Player => GameRoot.I != null ? GameRoot.I.Player : null;
        protected Vector2 Pos => transform.position;
        protected Vector2 Center => (Vector2)transform.position + Vector2.up * (BodyPixels.y * Size / Sprites.PPU * 0.5f);

        /// <summary>灰盒敌人整体放大的倍数（主角放大以后，原来的敌人只到她腰）。</summary>
        public const float Size = 1.8f;

        public static T Spawn<T>(Vector2 pos) where T : Enemy
        {
            var go = new GameObject(typeof(T).Name);
            go.transform.position = pos;
            go.AddComponent<Rigidbody2D>();
            var e = go.AddComponent<T>();
            e.Build();
            return e;
        }

        protected abstract float MaxHp { get; }
        /// <summary>打倒后掉几枚信用芯片（每枚 1 信用点）。</summary>
        protected virtual int CreditDrop => 3;
        /// <summary>打倒后掉一格残电（+1 电量）的概率。</summary>
        protected virtual float EnergyChance => 0.6f;
        /// <summary>打倒后掉一发子弹的概率（子弹是稀缺资源）。</summary>
        protected virtual float AmmoChance => 0.12f;
        public bool Paralyzed => paralyzeT > 0f;
        protected abstract Color BodyColor { get; }
        protected virtual Vector2Int BodyPixels => new Vector2Int(24, 44);
        /// <summary>挨打时被击退的速度、硬直（壮汉几乎不退）。</summary>
        protected virtual float KnockbackTaken => 6.5f;
        protected virtual float HitStunTaken => 0.12f;
        /// <summary>金属外壳（锅炉工）：挨打时是「铛」的一声和橙色火花，告诉玩家这家伙很硬。</summary>
        protected virtual bool Metal => false;
        float halfW;                 // 身体半宽（世界单位），受击火花和残骸大小用
        /// <summary>灰盒敌人头上的红眼睛；换成像素美术的敌人不要。</summary>
        protected virtual bool HasEyes => ArtId == null;

        // ---------------------------------------------------------------- 像素动画（PixelLab 出图，见 EnemySprite）
        /// <summary>StreamingAssets/Enemies/ 下的文件夹名；null = 还是灰盒方块。</summary>
        protected virtual string ArtId => null;
        /// <summary>和零比的大小（零 151 像素高 = 2.6 单位）。</summary>
        protected virtual float ArtScale => 1f;
        protected EnemySprite art;
        /// <summary>图朝哪边（子类在 Think 里设：走路方向或目标方向）。</summary>
        protected Vector2 faceDir = Vector2.down;
        /// <summary>挨打后播受击动作的剩余时间。</summary>
        protected float hurtT;

        /// <summary>每帧选动作：默认 受击 → 走路 / 站立；有攻击动作的子类重写。</summary>
        protected virtual void AnimateArt()
        {
            if (hurtT > 0f) { art.Play("hurt", 16f, false); return; }
            Vector2 v = rb.linearVelocity;
            if (v.sqrMagnitude > 0.2f) { art.Face(v); art.Play("walk", 8f, true); }
            else { art.Face(faceDir); art.Play("idle", 5f, true); }
        }
        /// <summary>近战敌人（拾荒刀手、穿刺手、锅炉工）；远程的枪手和炮台会躲在近战后面。</summary>
        public virtual bool IsMelee => true;

        void Build()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.linearDamping = 0f;

            var feet = gameObject.AddComponent<CircleCollider2D>();
            feet.radius = 0.44f;
            feet.offset = new Vector2(0f, 0.25f);
            var hurt = gameObject.AddComponent<BoxCollider2D>();
            hurt.isTrigger = true;
            int bw = Mathf.RoundToInt(BodyPixels.x * Size), bh = Mathf.RoundToInt(BodyPixels.y * Size);
            float h = bh / (float)Sprites.PPU;
            hurt.size = new Vector2(bw / (float)Sprites.PPU, h);
            hurt.offset = new Vector2(0f, h / 2f);

            baseColor = BodyColor;
            body = Sprites.Make(transform, "Body", Sprites.Box(bw, bh, feet: true), baseColor, 0, Vector2.zero);
            if (HasEyes)
            {
                var eyes = Sprites.Make(transform, "Eyes", Sprites.Box(22, 5), Sprites.Hex("ff3b3b"), 1, new Vector2(0f, h - 0.5f));
                eyes.sharedMaterial = Glow.Mat();                 // 红眼睛在暗处发光，远远就能看见敌人
            }
            gameObject.AddComponent<YSort>();
            GroundShadow.Attach(transform, bw / (float)Sprites.PPU * 1.6f);

            // 脚下的敌我光圈：敌人红、倒戈的金
            float rw = Mathf.Max(1.3f, bw / (float)Sprites.PPU * 1.5f);
            ring = Sprites.Make(transform, "Ring", PixelFx.GroundRing(), HostileRing, -2, new Vector2(0f, 0.08f));
            ring.sharedMaterial = Glow.Mat();
            float nat = PixelFx.GroundRing().bounds.size.x;
            ring.transform.localScale = new Vector3(rw / nat, rw / nat, 1f);
            phase = Random.value * 6.28f;

            hp = gameObject.AddComponent<Health>();
            hp.Init(Team.Enemy, MaxHp);
            var punch = gameObject.AddComponent<HitPunch>();
            halfW = bw / (float)Sprites.PPU * 0.5f;
            hp.Damaged += (amt, dir) =>
            {
                stun = Mathf.Max(stun, HitStunTaken); rb.linearVelocity = dir.normalized * KnockbackTaken;
                HitFeel.EnemyHit(punch, amt, hp.max, dir, transform.position, Center, halfW, baseColor, Metal);   // 打击手感见 HitFeel
            };
            hp.Died += Die;
            if (ArtId != null)
            {
                art = EnemySprite.Attach(transform, ArtId, ArtScale);
                if (art != null)
                {
                    body.enabled = false;                             // 灰盒方块不要了（还留着：预警、闪白的旧代码会碰它）
                    hp.Damaged += (amt, dir) => { art.Flash(Color.white, 0.1f, 0.2f); if (!hp.IsDead) hurtT = 0.25f; };     // 挨打：很淡地闪一下白
                }
            }
            OnBuilt();
        }

        protected virtual void OnBuilt() { }
        /// <summary>死的那一刻（对象马上会被销毁）：有死亡动作的敌人在这里留下尸体。</summary>
        protected virtual void OnDeath()
        {
            if (art != null) EnemySprite.Corpse(transform.parent, transform.position, ArtId, ArtScale, faceDir);
        }
        /// <summary>灰盒敌人死时炸成碎片；有死亡动作的敌人不炸，只留尸体。</summary>
        protected virtual bool BurstOnDeath => art == null;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Die()
        {
            HitFeel.EnemyDied(transform.position, Center, halfW, baseColor, IsFinalKill(), BurstOnDeath);   // 爆开、残骸、音效、停顿；清场最后一击慢动作
            OnDeath();
            Protocols.OnEnemyDied(this);
            if (!Allied) Loot.KillDrop(transform.parent, Center, CreditDrop, EnergyChance, AmmoChance);
            Player?.Hacker?.OnKill();
            GameRoot.I?.Room?.OnEnemyKilled(this);
            Destroy(gameObject);
        }

        /// <summary>这是战斗房最后一波的最后一个敌人吗？（这时它还在 Enemy.All 里，所以「还剩 1 个」就是它自己）</summary>
        bool IsFinalKill()
        {
            if (Allied) return false;
            var room = GameRoot.I != null ? GameRoot.I.Room : null;
            return room != null && room.Kind == RoomKind.Combat && room.Started && !room.Cleared
                && room.Wave == room.WaveCount && transform.parent == room.transform && room.Alive == 1;
        }

        /// <summary>房间清完时，还在帮忙的倒戈单位断电下线（不掉东西）。</summary>
        public void Dismiss()
        {
            PixelFx.Play(PixelFx.Glitch(10), Center, 0f, Hacker.HackCol, 18f);
            Effects.Sparks(Center, AllyRing, 6, 3f);
            Destroy(gameObject);
        }

        void Update()
        {
            if (art != null)
            {
                if (hurtT > 0f) hurtT -= Time.deltaTime;
                art.sr.color = Allied ? new Color(1f, 0.93f, 0.78f) : Color.white;     // 倒戈时带一点金
                AnimateArt();
            }
            // 光圈慢慢呼吸
            float a = (Allied ? AllyRing.a : HostileRing.a) * (0.75f + 0.25f * Mathf.Sin(Time.time * 3f + phase));
            var c = Allied ? AllyRing : HostileRing; c.a = a; ring.color = c;
            // 麻痹：冒电火花
            if (paralyzeT > 0f)
            {
                paralyzeT -= Time.deltaTime;
                sparkT -= Time.deltaTime;
                if (sparkT <= 0f) { sparkT = 0.12f; Effects.Sparks(Center + Random.insideUnitCircle * 0.5f, Sprites.Hex("fff0b0"), 1, 2f); }
            }
            // 临时倒戈到时间就变回来
            if (Allied && allyT > 0f)
            {
                allyT -= Time.deltaTime;
                if (allyT <= 0f) Revert();
            }
        }

        protected virtual void FixedUpdate()
        {
            Act();
            KeepInside();
        }

        void Act()
        {
            if (stun > 0f)
            {
                stun -= Time.fixedDeltaTime;
                rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, Vector2.zero, 40f * Time.fixedDeltaTime);
                return;
            }
            if (Allied)
            {
                // 倒戈：打离自己最近的敌人；没有敌人就原地待命
                var target = NearestHostile(Pos, 14f, this);
                if (target == null) { rb.linearVelocity = Vector2.zero; return; }
                Think(target.transform.position, target.hp);
                return;
            }
            var p = Player;
            if (p == null || p.IsDead) { rb.linearVelocity = Vector2.zero; return; }
            Think(p.transform.position, p.Hp);
        }

        /// <summary>离后墙（房子）至少几格、离前沿护栏至少几格。</summary>
        public const float BackMargin = 1.5f, FrontMargin = 2.0f;
        /// <summary>这个敌人实际用的边距（Boss 身体大，要离得更远）。</summary>
        protected virtual float MarginBack => BackMargin;
        protected virtual float MarginFront => FrontMargin;

        /// <summary>
        /// 不贴着房子和护栏走：碰撞只挡住脚，人比脚高得多，贴墙站时身体画在房子上、贴护栏站时像站在栏杆上。
        /// 所以在可走区域里再往里收一圈：进了这一圈就不让继续往外走（只能沿边滑），并且慢慢推回来；被打飞进去也会自己走回来。
        /// 按格子坐标算（房间是 x0..x1、y0..y1 的菱形，x0 / y0 两条是后墙，x1 / y1 两条是前沿护栏）。
        /// </summary>
        void KeepInside()
        {
            if (rb.constraints == RigidbodyConstraints2D.FreezeAll) return;   // 炮台不动
            var room = GameRoot.I != null ? GameRoot.I.Room : null;
            if (room == null || transform.parent != room.transform) return;
            Vector2 t = Iso.Tile(transform.position);
            float x0 = room.bx + MarginBack, y0 = room.by + MarginBack, x1 = room.bx + room.gx - MarginFront, y1 = room.by + room.gy - MarginFront;
            if (t.x >= x0 && t.x <= x1 && t.y >= y0 && t.y <= y1) return;
            Vector2 tv = Iso.Tile(rb.linearVelocity);                           // Iso.W / Iso.Tile 都是线性的，速度也能直接换算
            const float Push = 5f;                                              // 每深入 1 格，往回推 5 格/秒
            if (t.x < x0) { if (tv.x < 0f) tv.x = 0f; tv.x += (x0 - t.x) * Push; }
            if (t.x > x1) { if (tv.x > 0f) tv.x = 0f; tv.x -= (t.x - x1) * Push; }
            if (t.y < y0) { if (tv.y < 0f) tv.y = 0f; tv.y += (y0 - t.y) * Push; }
            if (t.y > y1) { if (tv.y > 0f) tv.y = 0f; tv.y -= (t.y - y1) * Push; }
            rb.linearVelocity = Iso.W(tv.x, tv.y);
        }

        /// <summary>每个物理帧的行为：target 是要打的对象（玩家，或倒戈后的敌人）。子弹用 MyTeam。</summary>
        protected abstract void Think(Vector2 target, Health targetHp);
        protected virtual void OnAllegianceChanged() { }

        /// <summary>出招前的预警色（教玩家读招）。</summary>
        protected virtual void Telegraph(bool on)
        {
            if (art != null)
            {
                art.Warn(on ? 0.38f : 0f);                            // 预警：整个人混黄
                if (on) Sfx.Play("enemy_telegraph", 0.8f, Center, 0.06f, 0.08f);
                return;
            }
            hp.SetBase(body, on ? Sprites.Hex("ffd23f") : baseColor);
            if (on) Sfx.Play("enemy_telegraph", 0.8f, Center, 0.06f, 0.08f);
        }

        // ---------------------------------------------------------------- 骇入
        public void Paralyze(float t)
        {
            stun = Mathf.Max(stun, t);
            paralyzeT = Mathf.Max(paralyzeT, t);
            rb.linearVelocity = Vector2.zero;
        }

        /// <summary>倒戈：seconds ≤ 0 表示一直倒戈到房间结束。</summary>
        public void Convert(float seconds)
        {
            Allied = true;
            allyT = seconds;
            hp.team = Team.Player;
            Telegraph(false);
            PixelFx.Play(PixelFx.Glitch(10), Center, 0f, Hacker.HackCol, 18f);
            OnAllegianceChanged();
        }

        void Revert()
        {
            Allied = false;
            hp.team = Team.Enemy;
            PixelFx.Play(PixelFx.Glitch(10), Center, 0f, HostileRing, 18f);
            OnAllegianceChanged();
        }

        public virtual Vector2 HackPoint => Center;
        public virtual int HackCost => 1;
        public virtual bool CanHack => !Allied && !hp.IsDead;
        public virtual string HackName => "Short Circuit";

        /// <summary>默认骇入「短路」：麻痹 1.5 秒 + 2 点电击。门客「倒戈」改为让它倒戈 4 秒。</summary>
        public virtual void OnHacked(PlayerController p)
        {
            if (p.N("m_turn") > 0) Convert(4f);
            else
            {
                Paralyze(1.5f);
                hp.Damage(2f, Vector2.zero, DamageKind.Shock);
            }
            Protocols.OnHackEnemy(p, this);
        }

        public static Enemy Nearest(Vector2 from, float maxDist) => NearestHostile(from, maxDist, null);

        /// <summary>最近的敌对单位（不算倒戈的）。</summary>
        public static Enemy NearestHostile(Vector2 from, float maxDist, Enemy except)
        {
            Enemy best = null;
            float bd = maxDist * maxDist;
            foreach (var e in All)
            {
                if (e == null || e == except || e.Allied) continue;
                float d = ((Vector2)e.transform.position - from).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }
    }
}
