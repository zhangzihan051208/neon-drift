using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 一章的第一部分：4 间房，一次只存在一间。房间之间不连通、互相看不到，清完后爬后墙上的梯子转场。
    /// 第 2 或第 3 间打完会出现岔路（三把梯子）：继续小怪房，或者改去黑市 / 随机事件（顶替掉下一间小怪房）。
    /// 第 4 间打完给 AI 协议三选一，梯子通往 Boss 战。
    /// </summary>
    public class WorldBuilder : MonoBehaviour
    {
        public const int Part1Rooms = 4;

        public RoomDirector Current { get; private set; }
        public int Step { get; private set; }          // 第几间（1–4）
        public int ForkAt { get; private set; }        // 哪一间打完出现岔路

        static readonly Vector2Int[] Sizes =
        {
            new Vector2Int(27, 24), new Vector2Int(30, 22), new Vector2Int(25, 25), new Vector2Int(32, 20), new Vector2Int(22, 28),
        };
        static readonly Vector2Int SmallSize = new Vector2Int(22, 20);
        static readonly Vector2Int BossSize = new Vector2Int(60, 36);       // 4 号泵站：又大又空      // 黑市和事件房小一点

        PlayerController player;
        System.Random rng;

        public static WorldBuilder Build(PlayerController player)
        {
            var go = new GameObject("World");
            var wb = go.AddComponent<WorldBuilder>();
            wb.player = player;
            wb.rng = new System.Random(System.Environment.TickCount);
            wb.ForkAt = 2 + wb.rng.Next(2);             // 岔路放在第 2 或第 3 间之后：那时身上才攒得够买东西的信用点
            wb.Next(RoomKind.Combat);
            return wb;
        }

        /// <summary>拆掉当前这间，在同一个位置生成下一间。</summary>
        public void Next(RoomKind kind)
        {
            if (Current != null) { Current.gameObject.SetActive(false); Destroy(Current.gameObject); }
            Projectile.ClearAll();
            Step++;
            bool indoors = kind == RoomKind.Shop || kind == RoomKind.Signal;
            Atmosphere.SetOutdoors(!indoors);
            Sfx.Loop("rain_loop", indoors ? .035f : .22f);
            Backdrop.SetVisible(!indoors);
            var size = indoors ? new Vector2Int(12, 12) : kind == RoomKind.Boss ? BossSize : kind != RoomKind.Combat ? SmallSize : Step == 1 ? Sizes[0] : Sizes[rng.Next(Sizes.Length)];
            bool last = Step >= Part1Rooms;
            RoomKind[] exits = kind == RoomKind.Boss ? new RoomKind[0] : last ? new[] { RoomKind.Boss }
                             : !indoors && Step == ForkAt ? new[] { RoomKind.Combat, RoomKind.Shop, RoomKind.Event, RoomKind.Signal }
                             : new[] { RoomKind.Combat };
            Current = RoomDirector.Build(transform, Step, last, 0, 0, size.x, size.y, Side.None, 0, Side.None, 0, player, rng, kind, exits);
            PumpGround = null;
            if (Step == Part1Rooms && kind != RoomKind.Boss) StartCoroutine(PreparePumpGround());
        }

        // 随 World 生命周期保留一份原尺寸的地面像素。重开时 World 销毁，协程也随之终止。
        internal BossDressing.GroundPixels PumpGround;

        void OnDestroy() => PumpGround = null;

        System.Collections.IEnumerator PreparePumpGround()
        {
            yield return null;  // 先让上一间的延迟销毁完成，分配仍在进入第四间的淡黑期
            if (Step != Part1Rooms) yield break;
            // 与 GenerateBoss 的后墙延伸一致。消费时会核对实际尺寸和边界。
            PumpGround = new BossDressing.GroundPixels(0, 0, BossSize.x, BossSize.y, 6, 2);
            while (true)
            {
                yield return null;
                if (Step != Part1Rooms || PumpGround == null || Current == null) yield break;
                if (PumpGround.Slice(Current.Cleared ? 1.8 : 0.75)) yield break;
            }
        }
    }
}
