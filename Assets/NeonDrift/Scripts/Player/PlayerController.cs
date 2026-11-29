using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 零：四方向移动、鼠标/右摇杆瞄准、射击（动能枪·反弹）、闪移。
    /// 动作图加载成功时用像素身体；失败时退回红方块。
    /// 手感参数都是公开字段，Play 模式下可以在 Inspector 里直接调。
    /// 代码按职责拆成几个文件（partial class）：本文件是字段、移动、输入、闪移、朝向；
    /// PlayerController.Shooting / .Melee / .HeldWeapon / .Inventory / .Stats 各管一块。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public partial class PlayerController : MonoBehaviour
    {
        public enum Dir { Down, Right, Up, Left }

        [Header("移动")]
        public float moveSpeed = 7.2f;
        public float sprintSpeed = 10.2f;
        public float acceleration = 70f;
        [Tooltip("斜 45° 视角下，上下方向在屏幕上显得更短。1 = 不缩短")]
        public float verticalScale = 0.7f;

        [Header("闪移")]
        public float dashSpeed = 23f;
        public float dashTime = 0.14f;
        public float dashCooldown = 1.1f;                 // 闪移冷却：0.45 太短，闪移几乎可以连着用

        // 两个枪械槽（元气骑士式）：Q / 滚轮 / 手柄 Y 切换，地上的枪按 E 换手里这把
        // 另有一个近战位：右键 / 手柄 B 随时挥，地上的刀和钝器按 E 换掉它。主流鼓励近战：近战命中回子弹，近战打倒敌人装满弹夹并回电
        public readonly WeaponDef[] Slots = { Weapons.Get("Alleyway"), null };              // 开局：「巷战」手枪 + 一个空枪槽
        public WeaponDef MeleeWeapon { get; private set; } = Weapons.Signature;          // 开局近战：零的本命武器「无铭」黑刀
        float meleeCd;
        // 弹夹：每把枪各记各的剩余子弹；打空自动换弹，R / 手柄 LT 手动换弹，换枪会打断换弹
        readonly System.Collections.Generic.Dictionary<WeaponDef, int> ammo = new System.Collections.Generic.Dictionary<WeaponDef, int>();
        float reloadT, reloadTotal; WeaponDef reloadW;
        public bool Reloading => reloadT > 0f;
        public float ReloadProgress => reloadTotal > 0f ? 1f - reloadT / reloadTotal : 0f;
        public int MagSize(WeaponDef w) => w == null || w.melee > 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(w.mag * Pow(1.3f, "bigmag")));
        public int Ammo(WeaponDef w)
        {
            if (w == null || w.melee > 0) return 0;
            if (!ammo.TryGetValue(w, out var a)) { a = MagSize(w); ammo[w] = a; }
            return Mathf.Min(a, MagSize(w));
        }
        void SetAmmo(WeaponDef w, int a) { if (w != null) ammo[w] = Mathf.Clamp(a, 0, MagSize(w)); }
        // 备弹：子弹是有限的。弹夹打空后从备弹里换，备弹也没了就换不了。捡到的枪带一个备用弹夹；开局的手枪没有备弹（只有 7 发）
        readonly System.Collections.Generic.Dictionary<WeaponDef, int> reserve = new System.Collections.Generic.Dictionary<WeaponDef, int>();
        public int Reserve(WeaponDef w)
        {
            if (w == null || w.melee > 0 || w.thrown) return 0;                 // 投掷物没有备弹，靠捡回来
            if (!reserve.TryGetValue(w, out var r)) { r = MagSize(w); reserve[w] = r; }
            return r;
        }
        public void AddReserve(WeaponDef w, int n)
        {
            if (w == null || w.melee > 0 || n <= 0) return;
            if (w.thrown) { SetAmmo(w, Ammo(w) + n); return; }                  // 捡到子弹 / 弹药箱：投掷物直接补数量
            reserve[w] = Reserve(w) + n;
            if (Ammo(w) == 0 && !Reloading) StartReload();
        }
        float lastNoAmmo = -9f, lastMeleeTime = -9f, critBoostUntil;

        /// <summary>捡回扔出去的投掷物。</summary>
        public void ReturnThrown(WeaponDef w, int n)
        {
            if (w == null || n <= 0) return;
            SetAmmo(w, Ammo(w) + n);
            Sfx.Play("pickup_ammo", 0.8f);
            GreyboxHUD.Popup((Vector2)transform.position + Vector2.up * 2.2f, $"+{n} {w.name}", new Color(0.85f, 0.82f, 0.76f));
        }
        bool iaiReady;
        public int ActiveSlot { get; private set; }
        public WeaponDef Weapon => Slots[ActiveSlot] ?? Slots[1 - ActiveSlot];
        /// <summary>近战武器现在拿在手上：右键挥过之后刀一直留在手上，开枪、换枪时才换回枪。</summary>
        bool handMelee;
        /// <summary>手上这把武器（技能键放的就是它的技能）。</summary>
        public WeaponDef InHand => handMelee && MeleeWeapon != null ? MeleeWeapon : Weapon;
        public int credits;                              // 信用点
        // 爬梯子转场时由 GameRoot 接管：不读输入，只按 ClimbMove 播走路动画
        [System.NonSerialized] public bool Frozen;
        [System.NonSerialized] public Vector2 ClimbMove;
        float lastNoEnergy = -9f;
        // 受击硬直：这段时间里不能移动、开火、闪移，只会被击退往后滑
        public const float HitStun = 0.3f;
        float stunT;
        public bool Stunned => stunT > 0f;
        // 增益：每个 id 拿了几层。倍率按层数连乘，换武器后仍然有效；武器专精只对对应那一类生效
        readonly System.Collections.Generic.Dictionary<string, int> buffs = new System.Collections.Generic.Dictionary<string, int>();
        public System.Collections.Generic.IReadOnlyDictionary<string, int> BuffStacks => buffs;
        public int N(string id) => buffs.TryGetValue(id, out var n) ? n : 0;
        float Pow(float b, string id) => Mathf.Pow(b, N(id));
        float Cat(string id, string cat, float per, WeaponDef w = null) => (w ?? Weapon).category == cat ? Mathf.Pow(per, N(id)) : 1f;
        float fireMul => Pow(1.2f, "overclock");
        float dmgMul => Pow(1.25f, "breach");
        public float RateOf(WeaponDef w) => Weapons.BaseRate(w) * fireMul * (Time.time < pdUntil ? 1.25f : 1f) * (Time.time < critBoostUntil ? 1f + 0.3f * N("afterglow") : 1f)
                                            * Cat("quickdraw", "手枪", 1.4f, w) * Cat("beltfeed", "机枪", 1.15f, w) * Cat("servo", "钝器", 1.2f, w)
                                            * (w == skillRateW && Time.time < skillRateUntil ? skillRateMul : 1f);
        public float DamageOf(WeaponDef w) => w.damage * dmgMul * Cat("quickdraw", "手枪", 1.2f, w) * Cat("stabilizer", "自动步枪", 1.2f, w)
                                              * Cat("falcon", "狙击步枪", 1.5f, w) * Cat("tiblade", "刀", 1.3f, w) * Cat("servo", "钝器", 1.4f, w)
                                              * (Armor >= MaxArmor ? Pow(1.2f, "bulwark") : 1f) * (w.melee > 0 ? Pow(1.25f, "closeq") : 1f) * Cat("pierce", "长柄", 1.3f, w)
                                              * Cat("hidden", "投掷", 1.3f, w);
        public float fireRate => RateOf(Weapon);
        public float bulletDamage => DamageOf(Weapon);
        public int bulletBounces => Weapon.bounces + (Weapon.melee == 0 ? N("refract") : 0);
        public float energyCost => Weapon.melee > 0 ? 0f : Weapon.energy * Pow(0.7f, "eco") * Cat("beltfeed", "机枪", 0.6f);
        float CritChance => 0.15f * N("crit") + (Time.time < pdUntil ? 0.2f : 0f) + (Time.time < swapCritUntil ? 0.3f : 0f);
        // 完美闪避、换武器后的短暂加成窗口
        [System.NonSerialized] public float pdUntil, swapBurnUntil, swapCritUntil;
        public float LastDashEnd { get; private set; } = -99f;
        bool dodgedThisDash;
        float trailT;
        public Hacker Hacker { get; private set; }
        float BurnDps(WeaponDef w) => (w.burn * Cat("overheat", "特殊武器", 2f) + 0.6f * N("ember") + (Time.time < swapBurnUntil ? 1.5f : 0f)) * dmgMul;
        bool shieldReady;
        float reactiveCd;

        [Header("能量（电量）")]
        public float maxEnergy = 100f;
        public float energy = 100f;                      // 不会自己回复：靠残电、浮箱和黑市电芯

        [Header("生命")]
        public float maxHp = 6f;

        [Header("护甲：每格挡下一次攻击，一段时间没挨打后一格一格恢复")]
        public int maxArmor = 2;
        public float armorDelay = 2.5f;      // 最后一次挨打后多久开始恢复
        public float armorRegen = 2f;        // 之后每格恢复要多久
        public int Armor { get; private set; }
        public int MaxArmor => maxArmor + N("plates");
        float ArmorDelay => armorDelay * Pow(0.67f, "repair");
        float ArmorRegen => armorRegen * Pow(0.67f, "repair");
        /// <summary>正在恢复的那一格进度（0–1），HUD 用。</summary>
        public float ArmorProgress => Armor >= MaxArmor || Time.time - lastHitTime < ArmorDelay ? 0f : Mathf.Clamp01(armorT / ArmorRegen);
        float lastHitTime = -99f, armorT;
        static readonly Color ArmorCol = new Color(0.86f, 0.80f, 0.62f);

        public Dir Facing { get; private set; } = Dir.Down;
        public Vector2 AimDir { get; private set; } = Vector2.right;
        public Vector2 AimPoint { get; private set; }
        public bool IsDead => hp != null && hp.IsDead;
        public bool IsDashing => dashT > 0f;
        public float DashReady => dashCooldown <= 0f ? 1f : 1f - Mathf.Clamp01(dashCd / dashCooldown);
        public Health Hp => hp;

        Rigidbody2D rb;
        Health hp;
        SpriteRenderer body, visor, gunSr;
        Transform gun;
        ZeroVisual visual;
        Vector2 move, dashDir;
        float dashT, dashCd, fireCd, lastShotTime = -9f, lastMouseMove = -9f, dashBuf, recoil, stepT, ghostT;
        Vector2 lastMousePos;
        bool sprintHeld, shotVisual;

        static readonly Color CoatRed = Sprites.Hex("b0202c");

        public static PlayerController Spawn(Vector2 pos)
        {
            var go = new GameObject("Player · 零");
            go.transform.position = pos;
            go.AddComponent<Rigidbody2D>();
            var pc = go.AddComponent<PlayerController>();
            pc.Build();
            return pc;
        }

        void Build()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            // 脚下的移动碰撞体 + 身体的受击判定框
            var feet = gameObject.AddComponent<CircleCollider2D>();
            feet.radius = 0.38f;          // 角色放大加宽了，脚下的碰撞也跟着大一点
            feet.offset = new Vector2(0f, 0.25f);
            var hurt = gameObject.AddComponent<BoxCollider2D>();
            hurt.isTrigger = true;
            hurt.size = new Vector2(0.7f, 2.2f);          // 新的零约 2.6 个单位高，受击框比图略小一圈
            hurt.offset = new Vector2(0f, 1.15f);

            // 红方块是动作图加载失败时的退路。加载成功后换成 64 像素高的零，脚底仍在原点。
            body = Sprites.Make(transform, "Body", Sprites.Box(22, 60, feet: true), CoatRed, 0, Vector2.zero);
            visor = Sprites.Make(transform, "Facing", Sprites.Box(10, 4), Sprites.Hex("3ff2ff"), 1, new Vector2(0f, 1.95f));
            gunSr = Sprites.Make(transform, "Gun", Sprites.Box(16, 5), Sprites.Hex("8a8f96"), 2, new Vector2(0f, 2.15f));
            gun = gunSr.transform;
            gameObject.AddComponent<YSort>();
            GroundShadow.Attach(transform, 1.1f);

            hp = gameObject.AddComponent<Health>();
            hp.Init(Team.Player, maxHp, hurtIFrames: 0.9f);
            hp.Modify = ModifyDamage;
            reserve[Slots[0]] = 0;                                     // 开局手枪：只有弹夹里的 7 发
            Hacker = gameObject.AddComponent<Hacker>();
            Armor = MaxArmor;
            visual = ZeroVisual.Attach(body, visor, gunSr, hp);
            hp.Damaged += (amt, dir) =>
            {
                CameraRig.Shake(0.25f);
                GameRoot.Hitstop(0.06f);
                rb.linearVelocity = (dir.sqrMagnitude > 0.001f ? dir.normalized : -AimDir) * 7.5f;     // 击退：往受击方向滑一小段
                stunT = HitStun;
                Sfx.Play("hurt");
                lastHitTime = Time.time; armorT = 0f;
                move = Vector2.zero; sprintHeld = false; dashBuf = 0f;
                fireCd = Mathf.Max(fireCd, HitStun);
                visual?.PlayHit(Facing);
                ReactiveBurst();
            };
            hp.Died += () =>
            {
                Sfx.Play("death");
                rb.linearVelocity = Vector2.zero;
                if (visual != null && visual.Ready)
                {
                    visual.PlayDeath(Facing);                         // 播倒地动作，停在最后一帧躺着
                    CameraRig.Shake(0.3f);
                }
                else
                {
                    Effects.Burst(transform.position + Vector3.up * 0.8f, CoatRed);
                    foreach (var r in GetComponentsInChildren<SpriteRenderer>()) r.enabled = false;
                }
                GameRoot.I?.OnPlayerDied();
            };
        }

        void Update()
        {
            if (IsDead || Menus.Blocking) return;
            if (Frozen) { move = ClimbMove; UpdateFacingVisuals(); return; }
            RegenArmor();
            if (stunT > 0f) { stunT -= Time.deltaTime; move = Vector2.zero; sprintHeld = false; }
            else ReadInput();
            UpdateFacingVisuals();

            dashCd -= Time.deltaTime;
            fireCd -= Time.deltaTime;
            meleeCd -= Time.deltaTime;
            TickReload();
            dashBuf -= Time.deltaTime;
            // 闪移残影：每 0.035 秒在当前位置留一个，冷灰色，0.22 秒淡出
            if (IsDashing)
            {
                ghostT -= Time.deltaTime;
                if (ghostT <= 0f)
                {
                    ghostT = 0.035f;
                    trailT -= 1f;
                    if (trailT <= 0f) { trailT = 2f; Protocols.DashTrail(this, (Vector2)transform.position + Vector2.up * 0.1f); }     // 每隔一个残影留一段电痕 / 火墙
                    var grp = GetComponent<UnityEngine.Rendering.SortingGroup>();
                    Effects.Afterimage(body, new Color(0.46f, 0.50f, 0.62f, 0.45f), grp != null ? grp.sortingOrder - 60 : int.MinValue);      // 往上冲时人在画面里越来越靠后，残影要排得足够靠后才不会盖住人
                }
            }
            else ghostT = 0f;
            TickSkills();
            recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime * 1.8f);
            // 湿地上走路溅起一点水
            if (move.sqrMagnitude > 0.01f && !IsDashing)
            {
                stepT -= Time.deltaTime;
                if (stepT <= 0f) { stepT = sprintHeld ? 0.2f : 0.3f; Effects.Splash((Vector2)transform.position + Vector2.up * 0.1f, sprintHeld ? 3 : 2, 1.6f); }
            }
            else stepT = 0.1f;
        }

        void ReadInput()
        {
            var kb = Keyboard.current;
            var gp = Gamepad.current;
            var ms = Mouse.current;

            // 移动
            Vector2 m = Vector2.zero;
            if (kb != null)
            {
                if (kb.aKey.isPressed) m.x -= 1; if (kb.dKey.isPressed) m.x += 1;
                if (kb.sKey.isPressed) m.y -= 1; if (kb.wKey.isPressed) m.y += 1;
            }
            if (gp != null && gp.leftStick.ReadValue().sqrMagnitude > 0.04f) m = gp.leftStick.ReadValue();
            move = m.sqrMagnitude > 1f ? m.normalized : m;
            sprintHeld = (kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed))
                || (gp != null && gp.leftShoulder.isPressed);

            // 瞄准：鼠标 > 右摇杆 > 自动瞄准最近敌人
            Vector2 origin = (Vector2)transform.position + Vector2.up * 2.15f;      // 和枪口同高，子弹才会真的打向准星
            Vector2 aim = AimDir;
            if (ms != null)
            {
                Vector2 mp = ms.position.ReadValue();
                if ((mp - lastMousePos).sqrMagnitude > 1f) { lastMouseMove = Time.time; lastMousePos = mp; }
            }
            Vector2 rs = gp != null ? gp.rightStick.ReadValue() : Vector2.zero;
            if (rs.sqrMagnitude > 0.1f)
            {
                aim = rs.normalized;
                AimPoint = origin + aim * 4f;
            }
            else if (ms != null && Time.time - lastMouseMove < 3f)
            {
                AimPoint = CameraRig.I.MouseWorld();
                var d = AimPoint - origin;
                if (d.sqrMagnitude > 0.01f) aim = d.normalized;
            }
            else
            {
                var e = Enemy.Nearest(origin, 12f);
                if (e != null) aim = ((Vector2)e.transform.position + Vector2.up * 1.2f - origin).normalized;
                else if (move.sqrMagnitude > 0.01f) aim = move.normalized;
                AimPoint = origin + aim * 4f;
            }
            AimDir = aim;

            // 射击
            bool fire = (ms != null && ms.leftButton.isPressed) || (gp != null && gp.rightTrigger.ReadValue() > 0.4f);
            // 开枪时不能跑：按住射击、或者刚开过枪的 0.35 秒内，按着 Shift 也只是走
            bool meleeIn = (ms != null && ms.rightButton.isPressed) || (gp != null && gp.buttonEast.isPressed);
            if (fire || meleeIn || Time.time - lastShotTime < 0.35f) sprintHeld = false;
            if (fire) handMelee = false;                                  // 开枪：手上换回枪
            if (fire && fireCd <= 0f && !IsDashing && !Reloading)
            {
                if (Weapon.melee > 0) Melee(Weapon);
                else if (Ammo(Weapon) <= 0) { if (Reserve(Weapon) > 0) StartReload(); else NoAmmo(); }
                else if (energy >= energyCost) Shoot();
                else NoEnergy();
            }
            if (meleeIn && MeleeWeapon != null) handMelee = true;          // 右键：近战武器拿到手上
            if (meleeIn && meleeCd <= 0f && !IsDashing && MeleeWeapon != null) Melee(MeleeWeapon);
            // 武器技能：C / 手柄 RB，放手上这把武器的技能（手上是枪就放枪的，刚挥过近战就放近战的）
            if ((kb != null && kb.cKey.wasPressedThisFrame) || (gp != null && gp.rightShoulder.wasPressedThisFrame)) TryWeaponSkill(InHand);
            bool reloadIn = (kb != null && kb.rKey.wasPressedThisFrame) || (gp != null && gp.leftTrigger.wasPressedThisFrame);
            if (reloadIn) StartReload();
            if ((kb != null && kb.gKey.wasPressedThisFrame) || (gp != null && gp.dpad.down.wasPressedThisFrame)) DropGun();
            if ((kb != null && kb.xKey.wasPressedThisFrame) || (gp != null && gp.dpad.left.wasPressedThisFrame)) DropMelee();

            // 换武器
            bool swap = (kb != null && kb.qKey.wasPressedThisFrame) || (gp != null && gp.buttonNorth.wasPressedThisFrame)
                        || (ms != null && Mathf.Abs(ms.scroll.ReadValue().y) > 0.1f);
            if (swap) { SwapWeapon(); handMelee = false; }

            // 调试：数字键 1–9 对应九类武器，同一个键连按会在这一类里按稀有度轮换，换掉手里这把
            if (kb != null)
                for (int k = 0; k < Weapons.Categories.Length; k++)
                {
                    var key = k < 9 ? kb[(UnityEngine.InputSystem.Key)((int)UnityEngine.InputSystem.Key.Digit1 + k)] : k == 9 ? kb.digit0Key : kb.minusKey;
                    if (key == null || !key.wasPressedThisFrame) continue;
                    var list = new System.Collections.Generic.List<WeaponDef>();
                    foreach (var w in Weapons.All) if (w.category == Weapons.Categories[k]) list.Add(w);
                    bool isMelee = list[0].melee > 0;
                    int cur = list.IndexOf(isMelee ? MeleeWeapon : Weapon);
                    var pick = list[(cur + 1) % list.Count];
                    handMelee = isMelee;
                    if (isMelee) MeleeWeapon = pick; else { Slots[ActiveSlot] = pick; SetAmmo(pick, MagSize(pick)); reserve[pick] = MagSize(pick) * 2; reloadT = 0f; }
                    fireCd = 0.15f;
                    GreyboxHUD.Message($"{k + 1}  {Weapons.Tag(pick)} · {pick.name}\n{pick.special}", 1.8f);
                }

            // 闪移
            bool dash = (kb != null && kb.spaceKey.wasPressedThisFrame) || (gp != null && gp.buttonSouth.wasPressedThisFrame);
            if (dash) dashBuf = 0.15f;                    // 提前一点按也算：冷却一好马上闪
            if (dashBuf > 0f && dashCd <= 0f && !IsDashing && !jumping) { dashBuf = 0f; StartDash(); }
        }

        void StartDash()
        {
            dashDir = move.sqrMagnitude > 0.01f ? move.normalized : AimDir;
            dashT = dashTime;
            hp.invulnerable = true;
            dodgedThisDash = false; trailT = 0f;
            Sfx.Play("dash", 0.9f);
            CameraRig.Shake(0.05f);
            Effects.Splash((Vector2)transform.position + Vector2.up * 0.1f, 7, 3.2f);
        }

        void FixedUpdate()
        {
            if (IsDead || Frozen) { rb.linearVelocity = Vector2.zero; return; }
            if (dashT > 0f)
            {
                // 先快后慢：起步 1.4 倍速，收尾 0.55 倍速，平均下来和原来的距离差不多
                float u = 1f - Mathf.Clamp01(dashT / dashTime);
                rb.linearVelocity = dashDir * dashSpeed * (1.4f - 0.85f * u);
                dashT -= Time.fixedDeltaTime;
                if (dashT <= 0f)
                {
                    hp.invulnerable = false;
                    dashCd = dashCooldown;
                    LastDashEnd = Time.time;
                    rb.linearVelocity = dashDir * moveSpeed;
                }
                return;
            }
            if (FixedLunge()) return;                              // 武器技能的突进
            float speed = sprintHeld && move.sqrMagnitude > 0.01f ? sprintSpeed : moveSpeed;
            float acc = stunT > 0f ? 25f : acceleration;          // 硬直时减速慢一点，被打得往后滑一小段
            rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, new Vector2(move.x, move.y * verticalScale) * speed, acc * Time.fixedDeltaTime);
        }

        void UpdateFacingVisuals()
        {
            // 最近 0.35 秒内开过枪：朝向跟瞄准走；否则跟移动方向走（元气骑士式）。LookDir 平时就是瞄准方向，技能转圈时由技能接管
            Vector2 f = Time.time - lastShotTime < 0.35f || move.sqrMagnitude < 0.01f ? LookDir : move;
            Facing = Mathf.Abs(f.x) > Mathf.Abs(f.y) ? (f.x > 0 ? Dir.Right : Dir.Left) : (f.y > 0 ? Dir.Up : Dir.Down);

            // 像素外观自己表示朝向。动作图没加载到时，仍用青色面罩。
            if ((visual == null || !visual.Ready) && visor != null)
            {
                switch (Facing)
                {
                    case Dir.Down: visor.transform.localPosition = new Vector2(0f, 1.95f); visor.sortingOrder = 1; break;
                    case Dir.Up: visor.transform.localPosition = new Vector2(0f, 1.95f); visor.sortingOrder = -1; break;
                    case Dir.Right: visor.transform.localPosition = new Vector2(0.22f, 1.95f); visor.sortingOrder = 1; break;
                    case Dir.Left: visor.transform.localPosition = new Vector2(-0.22f, 1.95f); visor.sortingOrder = 1; break;
                }
            }

            // 枪 360° 指向瞄准方向；朝上时画在身体后面
            float ang = Mathf.Atan2(LookDir.y, LookDir.x) * Mathf.Rad2Deg;
            gun.localRotation = Quaternion.Euler(0, 0, ang);
            gun.localPosition = new Vector2(0f, 2.15f) + LookDir * (0.45f - recoil);      // 开枪后枪往回顶一下
            var gsr = gun.GetComponent<SpriteRenderer>();
            gsr.sortingOrder = Facing == Dir.Up ? -2 : 2;
            gsr.flipY = LookDir.x < 0f;

            visual?.SetAim(LookDir);
            visual?.SetMove(move);
            if (visual != null) visual.Pose = ZeroVisual.PoseOf(meleeVisT > 0f ? meleeVisW : InHand, meleeVisT > 0f || InHand != Weapon);
            visual?.Tick(Facing, move.sqrMagnitude > 0.01f, sprintHeld && move.sqrMagnitude > 0.01f,
                IsDashing, dashDir, dashT, dashTime, shotVisual);
            shotVisual = false;
            UpdateHeldWeapon();
        }

        /// <summary>
        /// 完美闪避：闪移的无敌时间里正好躲过一发子弹或一次扑砍。一次闪移只算一次。
        /// 奖励：接下来 1 秒射速 +25%、暴击率 +20%；画面一瞬慢动作 + 白光。
        /// </summary>
        public void PerfectDodge()
        {
            if (!IsDashing || dodgedThisDash) return;
            dodgedThisDash = true;
            pdUntil = Time.time + 1f;
            Sfx.Play("perfect_dodge");
            Vector2 c = (Vector2)transform.position + Vector2.up * 1.2f;
            PixelFx.Play(PixelFx.Ring(20), c, 90f, Color.white, 20f);
            Effects.Flash(c, Color.white, 3.5f, 1.8f, 0.12f);
            Effects.Afterimage(body, new Color(1f, 1f, 1f, 0.7f));
            GameRoot.SlowMo(0.18f, 0.3f);
            GreyboxHUD.Message("PERFECT DODGE", 0.6f);
        }
    }
}
