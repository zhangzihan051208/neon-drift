using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 灰盒原型的入口。点 Play 后自动生成：摄像机设置、玩家、由街区拼成的世界、HUD。
    /// 场景里放一个 NoBootstrap 组件可以关掉它（以后做正式场景时用）。
    /// </summary>
    public class GameRoot : MonoBehaviour
    {
        public static GameRoot I { get; private set; }

        public PlayerController Player { get; private set; }
        public RoomDirector Room { get; private set; }
        public int RoomIndex { get; private set; }
        public int Deaths { get; private set; }
        public WorldBuilder World { get; private set; }
        public bool RunComplete { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindAnyObjectByType<NoBootstrap>() != null) return;
            if (I != null) return;
            var go = new GameObject("[NeonDrift]");
            go.AddComponent<GameRoot>();
        }

        void Awake()
        {
            I = this;
            CameraRig.Setup();
            Atmosphere.Setup(Camera.main);
            Backdrop.Setup();                                     // 平台外面的背景：雾带、远处楼群、水面、巨柱
            GameSettings.Load();                                  // 语言、音量、震动等设置
            gameObject.AddComponent<GreyboxHUD>();
            gameObject.AddComponent<Menus>();
            StartRun();
            Menus.I.ShowTitle();                                  // 先进开始页面
            gameObject.AddComponent<LoadingScreen>();             // 开机加载画面盖在开始页面上，音乐和音效读完再淡出
        }

        // 由本局持有预读，旧场景的工作线程不会写进下一局。
        internal BossPngBuffer BossPngs { get; private set; }

        internal void DropBossPngs()
        {
            BossPngs?.Cancel();
            BossPngs = null;
        }

        void OnDisable() => DropBossPngs();

        public void StartRun()
        {
            DropBossPngs();
            if (climbCo != null) { StopCoroutine(climbCo); climbCo = null; }
            FadingToBoss = false;
            GreyboxHUD.Fade = 0f;
            if (World != null) Destroy(World.gameObject);
            if (Player != null) Destroy(Player.gameObject);
            Projectile.ClearAll();
            foreach (var p in Pickup.All.ToArray()) Destroy(p.gameObject);
            RunComplete = false;
            AiDebut.OnRunStart();
            Room = null;
            RoomIndex = 1;
            Player = PlayerController.Spawn(Vector2.zero);
            World = WorldBuilder.Build(Player);
            PlaceInRoom();
            ShowIntro();
        }

        /// <summary>开局的操作提示（从开始页面进游戏时也再显示一次）。</summary>
        public void ShowIntro()
        {
            GreyboxHUD.Message("WASD move · LMB shoot · RMB melee · C weapon skill · Space dash · R reload · Q swap · F hack · E interact\nEsc: pause & full controls · Ammo is scarce: melee kills give bullets back", 6f);
        }

        /// <summary>玩家走进一个街区时由街区调用。</summary>
        public void EnterRoom(RoomDirector room)
        {
            Room = room;
            RoomIndex = room.Index;
            if (room.Kind != RoomKind.Boss)
            {
                if (RoomIndex == WorldBuilder.Part1Rooms) BossPngs ??= EnemySprite.PrefetchBoss();
                else DropBossPngs();
            }
            Player?.OnRoomStart();
            if (room.Kind == RoomKind.Shop) GreyboxHUD.Message("Old Ghost's black market: walk up to an item and press E to buy", 3f);
            else if (room.Kind == RoomKind.Event) GreyboxHUD.Message($"Event: {room.EventName}", 2.5f);
            else if (room.Kind == RoomKind.Signal) { }                                     // 幽灵频道房：入侵台词由房间自己显示
            else if (room.Kind == RoomKind.Boss) GreyboxHUD.Message("Pump Station No. 4", 2.5f);
            else if (room.Index > 1) GreyboxHUD.Message($"Room {room.Index}", 1.5f);
        }

        /// <summary>第一章打完（Boss 战后和汉克说完话）。</summary>
        public void CompleteRun() => RunComplete = true;

        public void OnPlayerDied()
        {
            DropBossPngs();
            Deaths++;
            GreyboxHUD.Message($"You died (death #{Deaths}). Press R to restart at the clinic", 999f);
        }

        void PlaceInRoom()
        {
            var r = World.Current;
            Player.transform.position = r.SpawnPoint;
            CameraRig.I.SetTarget(Player.transform, r.ViewRect);        // 镜头只框住这一间
        }

        // ---------------------------------------------------------------- 爬梯子转场
        Coroutine climbCo;
        public bool Climbing => climbCo != null;
        // 只在前往泵站的淡黑段提示。进第四间回亮时也在爬梯，不能只看房间编号。
        public bool FadingToBoss { get; private set; }

        public void Climb(Ladder l)
        {
            if (climbCo != null || Player == null || Player.IsDead) return;
            if (Room != null && !Room.Cleared) return;
            climbCo = StartCoroutine(DoClimb(l));
        }

        IEnumerator DoClimb(Ladder l)
        {
            var p = Player;
            var rb = p.GetComponent<Rigidbody2D>();
            p.Frozen = true;
            rb.linearVelocity = Vector2.zero;
            rb.simulated = false;
            if (!l.IsDoor) Sfx.Play("ladder");
            // 走到梯子脚下
            Vector2 start = p.transform.position;
            p.ClimbMove = (l.Foot - start).sqrMagnitude > 0.01f ? (l.Foot - start).normalized : Vector2.up;
            for (float t = 0f; t < 0.2f; t += Time.deltaTime)
            {
                p.transform.position = Vector2.Lerp(start, l.Foot, t / 0.2f);
                yield return null;
            }
            // 往上爬，画面渐黑
            Vector2 travel = l.IsDoor ? new Vector2(1f, 0.5f) : Vector2.up * 2.4f;
            p.ClimbMove = travel.normalized;
            FadingToBoss = l.target == RoomKind.Boss;
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                p.transform.position = l.Foot + travel * (t / 0.6f);
                GreyboxHUD.Fade = t / 0.6f;
                yield return null;
            }
            GreyboxHUD.Fade = 1f;
            p.ClimbMove = Vector2.zero;
            World.Next(l.target);
            PlaceInRoom();
            yield return new WaitForSeconds(0.15f);
            // Keep the destination visible across both room creation and the boss's first frame.
            p.Frozen = false;
            rb.simulated = true;
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                GreyboxHUD.Fade = 1f - t / 0.4f;
                if (GreyboxHUD.Fade < 0.84f) FadingToBoss = false;
                yield return null;
            }
            GreyboxHUD.Fade = 0f;
            FadingToBoss = false;
            climbCo = null;
        }

        void Update()
        {
            // 商店、事件与协议选择界面也能利用上一间的帧。进泵站后只由 LoadSet 接管。
            if (BossPngs != null && RoomIndex == WorldBuilder.Part1Rooms)
                BossPngs.DecodeFrame(Room && Room.Cleared ? 2 : 1);
            if (Menus.Blocking) return;                           // 菜单开着：不交互、不重开
            Interactable.Tick(Player);
            var kb = Keyboard.current;
            var gp = Gamepad.current;
            bool restart = (kb != null && kb.rKey.wasPressedThisFrame) || (gp != null && gp.startButton.wasPressedThisFrame);
            if (restart && Player != null && (Player.IsDead || RunComplete))
            {
                GreyboxHUD.Message("", 0f);
                StartRun();
            }
        }

        // ---------------------------------------------------------------- 顿帧
        Coroutine stopCo;
        float stopEnd, slowEnd;                                 // 正在放的顿帧 / 慢动作什么时候结束（真实时间）

        /// <summary>
        /// 顿帧。同一瞬间好几处都要顿（技能打中 + 暴击 + 敌人死）时取最长的那个，不会被后来的短顿帧缩短；
        /// 慢动作（清场、完美闪避）正在放时不顿，免得把慢动作顶掉。
        /// </summary>
        public static void Hitstop(float seconds)
        {
            if (I == null) return;
            float now = Time.unscaledTime;
            if (now < I.slowEnd) return;
            if (I.stopCo != null && I.stopEnd >= now + seconds) return;
            if (I.stopCo != null) I.StopCoroutine(I.stopCo);
            I.stopEnd = now + seconds;
            I.stopCo = I.StartCoroutine(I.DoHitstop(seconds));
        }

        /// <summary>慢动作（完美闪避）：seconds 是真实时间，scale 是时间流速。</summary>
        public static void SlowMo(float seconds, float scale)
        {
            if (I == null) return;
            if (I.stopCo != null) I.StopCoroutine(I.stopCo);
            I.slowEnd = Time.unscaledTime + seconds; I.stopEnd = 0f;
            I.stopCo = I.StartCoroutine(I.DoSlow(seconds, scale));
        }

        IEnumerator DoSlow(float seconds, float scale)
        {
            Time.timeScale = scale;
            yield return new WaitForSecondsRealtime(seconds);
            Time.timeScale = 1f;
            stopCo = null;
        }

        IEnumerator DoHitstop(float seconds)
        {
            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(seconds);
            Time.timeScale = 1f;
            stopCo = null;
        }
    }
}
