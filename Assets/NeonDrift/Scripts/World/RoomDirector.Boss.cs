using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonDrift
{
    /// <summary>
    /// Boss 房「4 号泵站」的布置（RoomDirector 的另一半）。
    /// 60×36 格的大场地：左上（x = 0 那面后墙）后面是泵站主楼和防洪闸，右上那面是护栏；
    /// 正中一条混凝土排水渠，四角四台排水泵，渠两头两个变电箱，渠左右各两根水泥柱。
    /// 物件的图在 StreamingAssets/Props/bossarena（fal 出图后像素化，和关卡同一个画风）。
    /// </summary>
    public partial class RoomDirector
    {
        BossArena arena;

        public static readonly Vector2[] PillarTiles = { new Vector2(17, 10), new Vector2(17, 27), new Vector2(43, 10), new Vector2(43, 27) };
        public static readonly Vector2[] PumpTiles = { new Vector2(8, 6), new Vector2(55, 6), new Vector2(8, 31), new Vector2(55, 31) };
        public static readonly string[] PumpNames = { "A", "B", "C", "D" };
        public static readonly Vector2[] TransformerTiles = { new Vector2(10, 19.5f), new Vector2(51, 19.5f) };
        public const float ChannelX0 = 14f, ChannelX1 = 46f, ChannelY0 = 16.5f, ChannelY1 = 19.5f;

        void GenerateBoss(System.Random rng)
        {
            int x0 = bx, y0 = by, x1 = bx + gx, y1 = by + gy;
            var t = transform;
            BackNW = 6; BackNE = 2;
            int dNE = BackNE, dNW = BackNW;
            Color floor = Sprites.Hex("262e3a");
            Iso.Ground(t, "Floor", x0, y0, x1, y1, floor, -30000);
            Iso.Ground(t, "FloorNE", x0, y0 - dNE, x1, y0, floor, -30000);
            Iso.Ground(t, "FloorNW", x0 - dNW, y0, x0, y1, floor, -30000);
            Iso.Ground(t, "FloorCorner", x0 - dNW, y0 - dNE, x0, y0, floor, -30000);
            Color dk = new Color(0f, 0f, 0f, 0.5f), cl = new Color(0f, 0f, 0f, 0f);
            Iso.Gradient(t, "WallAO", new[] { new Vector2(x0, y0), new Vector2(x0 + 2.2f, y0), new Vector2(x0 + 2.2f, y1), new Vector2(x0, y1) }, new[] { dk, cl, cl, dk }, -29978);
            Iso.Gradient(t, "WallAO", new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y0 + 1.2f), new Vector2(x0, y0 + 1.2f) }, new[] { dk * 0.6f, dk * 0.6f, cl, cl }, -29978);

            // 平台边：往后扩出来那两段的朝镜头边 + 最后面的护栏
            var prng = new System.Random(4);
            Platform.Edge(t, new Vector2(x0 - dNW, y1), new Vector2(x0, y1), prng);
            Platform.Edge(t, new Vector2(x1, y0 - dNE), new Vector2(x1, y0), prng);
            Platform.Fence(t, new Vector2(x1, y0 - dNE), new Vector2(x1, y0), false, prng);
            Platform.Fence(t, new Vector2(x0 - dNW, y0 - dNE), new Vector2(x1, y0 - dNE), true, prng);

            var bounds = new GameObject("Bounds");
            bounds.transform.SetParent(t, false);
            Iso.Edge(bounds, new Vector2(x0, y0), new Vector2(x1, y0));
            Iso.Edge(bounds, new Vector2(x0, y0), new Vector2(x0, y1));
            EdgeWithGap(bounds, new Vector2(x0, y1), new Vector2(x1, y1), -1, rail: true);
            EdgeWithGap(bounds, new Vector2(x1, y0), new Vector2(x1, y1), -1, rail: true);
            // 右上那面后墙：一排矮护栏挡着，后面是看得见的平台边
            Platform.Fence(t, new Vector2(x0, y0), new Vector2(x1, y0), true, prng);

            arena = gameObject.AddComponent<BossArena>();
            arena.Build(this, rng);
            WaveCount = 1;
        }

        void BeginBoss()
        {
            GameRoot.I.EnterRoom(this);
            arena.StartFight();
        }
    }

    /// <summary>4 号泵站的场景机关、积水、Boss 血条和战后流程。</summary>
    public class BossArena : MonoBehaviour
    {
        RoomDirector room;
        public BossEnemy Boss { get; private set; }
        public bool Phase2 { get; private set; }
        bool fighting, over;
        readonly List<BossPool> pools = new List<BossPool>();
        readonly List<BossPillar> pillars = new List<BossPillar>();
        readonly List<BossPump> pumps = new List<BossPump>();
        readonly List<BossTransformer> transformers = new List<BossTransformer>();
        static Texture2D hankFace;
        float barShow;

        public static readonly Color HankCol = Sprites.Hex("d9a35a");

        Vector2 T(float x, float y) => new Vector2(room.bx + x, room.by + y);

        public void Build(RoomDirector r, System.Random rng)
        {
            room = r;
            var t = transform;
            BossDressing.Build(t, room.bx, room.by, room.gx, room.gy, room.BackNW, room.BackNE);   // 地面细节、渠壁、散件、灯
            // 泵站主楼：贴着左上那面后墙（x = 0），只看得到朝镜头的长墙面；永远在人后面
            var st = Props.Find("bossarena", "station");
            if (st != null)
            {
                var go = Props.Place(t, st, T(0f, 32.5f), false, false, shadow: false);
                go.name = "House_PumpStation";
                Object.DestroyImmediate(go.GetComponent<IsoBlock>());
                Object.DestroyImmediate(go.GetComponent<YSort>());
                go.GetComponent<SortingGroup>().sortingOrder = Buildings.BackLayer + Iso.Order(go.transform.position.y) + 3;
                Vector2 gate = (Vector2)go.transform.position + new Vector2(12.8f, 8.3f);
                Atmosphere.Lamp(go.transform, gate, Sprites.Hex("ff9a3c"), 8.75f, 1.39f, flicker: true);        // 闸门两边的壁灯
                Atmosphere.Lamp(go.transform, gate + new Vector2(-4f, 1.5f), Sprites.Hex("ff8a1e"), 5f, .928f);
                Atmosphere.Lamp(go.transform, gate + new Vector2(4.5f, 3f), Sprites.Hex("ff8a1e"), 5f, .928f);
            }
            BuildChannel();
            var pe = Props.Find("bossarena", "pillar");
            foreach (var p in RoomDirector.PillarTiles)
            {
                if (pe == null) break;
                var go = Props.Place(t, pe, T(p.x, p.y), false, true);
                go.name = "Pillar";
                // 两组旧检修吊架跨渠布置，钢梁已拆走，柱顶仍有被切断的梁头。
                RigRemains(go, p, false);
                var bp = go.AddComponent<BossPillar>();
                bp.arena = this; bp.tile = T(p.x, p.y);
                pillars.Add(bp);
            }
            var pu = Props.Find("bossarena", "pump");
            for (int i = 0; i < RoomDirector.PumpTiles.Length && pu != null; i++)
            {
                var p = T(RoomDirector.PumpTiles[i].x, RoomDirector.PumpTiles[i].y);
                bool flip = i % 2 == 1;                                                // 右边两台照镜子摆，管口朝场地中间
                var go = Props.Place(t, pu, p, flip, false);
                go.name = "Pump_" + RoomDirector.PumpNames[i];
                FixFoot(go, p, 1.7f, 1.7f);
                var bp = go.AddComponent<BossPump>();
                bp.Setup(this, RoomDirector.PumpNames[i], p, Iso.W(room.bx + room.gx / 2f, room.by + room.gy / 2f));
                pumps.Add(bp);
                Atmosphere.Lamp(go.transform, (Vector2)go.transform.position + Vector2.up * 2.3f, Sprites.Hex("ff8a1e"), 5.625f, 1.16f, flicker: true);   // 泵上的橙色警示灯
            }
            var tr = Props.Find("bossarena", "transformer");
            foreach (var p0 in RoomDirector.TransformerTiles)
            {
                if (tr == null) break;
                var p = T(p0.x, p0.y);
                var go = Props.Place(t, tr, p, false, false);
                go.name = "Transformer";
                FixFoot(go, p, 0.9f, 0.9f);
                var bt = go.AddComponent<BossTransformer>();
                bt.arena = this;
                transformers.Add(bt);
            }
            // 门灯向前投到湿地，场地中央保留冷暗环境色。
            Atmosphere.Lamp(t,Iso.W(room.bx+4,room.by+18),Sprites.Hex("ed995b"),11.25f,1.624f);
        }

        /// <summary>按手写的占地加碰撞（图的底边是管子和碎块，自动算的不准）。</summary>
        static void FixFoot(GameObject go, Vector2 front, float fx, float fy)
        {
            foreach (var c in go.GetComponents<Collider2D>()) Object.DestroyImmediate(c);
            Props.AddFoot(go, front, fx, fy);
            var ib = go.GetComponent<IsoBlock>();
            if (ib == null) ib = go.AddComponent<IsoBlock>();
            ib.x1 = front.x; ib.y1 = front.y; ib.x0 = front.x - fx; ib.y0 = front.y - fy;
        }

        void BuildChannel()
        {
            float x0 = room.bx + RoomDirector.ChannelX0, x1 = room.bx + RoomDirector.ChannelX1, y0 = room.by + RoomDirector.ChannelY0, y1 = room.by + RoomDirector.ChannelY1;
            // 渠沿：深色混凝土一圈，再往里是水
            Iso.Poly(transform, "ChannelRim", new[] { Iso.W(x0 - 0.5f, y0 - 0.5f), Iso.W(x1 + 0.5f, y0 - 0.5f), Iso.W(x1 + 0.5f, y1 + 0.5f), Iso.W(x0 - 0.5f, y1 + 0.5f) }, Sprites.Hex("1a2029"), -29990);
            Iso.Poly(transform, "ChannelLip", new[] { Iso.W(x0 - 0.15f, y0 - 0.15f), Iso.W(x1 + 0.15f, y0 - 0.15f), Iso.W(x1 + 0.15f, y1 + 0.15f), Iso.W(x0 - 0.15f, y1 + 0.15f) }, Sprites.Hex("39414c"), -29989);
            var ch = BossPool.Rect(transform, new Vector2(x0, y0), new Vector2(x1, y1));
            pools.Add(ch);
        }

        // ---------------------------------------------------------------- 开打
        public void StartFight()
        {
            if (fighting || over) return;
            fighting = true;
            Boss = Enemy.Spawn<BossEnemy>(Iso.W(room.bx + 30, room.by + 11));
            Boss.arena = this;
            Boss.transform.SetParent(room.transform, true);
            Say("Another one after my pumps. The Dome sent you? ...Doesn't matter who.", 5f);
            CameraRig.Shake(0.15f);
        }

        public void BeginPhase2()
        {
            Phase2 = true;
            Say("You want to tear down my pumps? Then see what this place is like without them!", 4.5f);
            StartCoroutine(Flood());
            foreach (var p in pumps) p.Run(true);
            foreach (var tr in transformers) tr.Light(true);
            GreyboxHUD.Message("The floodgate is open. Hack a transformer (F) while he stands in the water", 4f);
        }

        IEnumerator Flood()
        {
            Sfx.Play("explosion", 0.5f);
            // 水从渠里漫出来，几片一片接一片铺满中场
            var spots = new[]
            {
                (30f, 18f, 9f, 6.5f), (20f, 18f, 7f, 6f), (40f, 18f, 7f, 6f), (30f, 10f, 7f, 4f), (30f, 26f, 7f, 4f),
                (12f, 18f, 4.5f, 4f), (48f, 18f, 4.5f, 4f), (22f, 11f, 4f, 3f), (38f, 25f, 4f, 3f),
            };
            foreach (var s in spots)
            {
                AddPool(new Vector2(room.bx + s.Item1, room.by + s.Item2), s.Item3, s.Item4, -1f, 2.2f);
                yield return new WaitForSeconds(0.25f);
            }
        }

        // ---------------------------------------------------------------- 积水
        public void AddPool(Vector2 tile, float rx, float ry, float life, float grow)
        {
            if (over) return;
            // 不铺到场地外面去
            tile.x = Mathf.Clamp(tile.x, room.bx + 1f + rx * 0.5f, room.bx + room.gx - 1f - rx * 0.5f);
            tile.y = Mathf.Clamp(tile.y, room.by + 1f + ry * 0.5f, room.by + room.gy - 1f - ry * 0.5f);
            pools.Add(BossPool.Ellipse(transform, tile, rx, ry, life, grow, new System.Random(pools.Count * 37 + 5)));
        }

        public bool InWater(Vector2 world)
        {
            foreach (var p in pools) if (p != null && p.Contains(world)) return true;
            return false;
        }

        /// <summary>Boss 第二阶段踩踏：离落点 radius 以内的积水带电（不电 Boss 自己）。</summary>
        public void Electrify(Vector2 at, float radius, float seconds)
        {
            Sfx.Play("shock_live", 1f, at);
            var pulse = new BossPool.Pulse();
            foreach (var p in pools) if (p != null && p.Near(at, radius)) p.Live(seconds, false, pulse);
        }

        /// <summary>骇入变电箱：所有积水带电，Boss 站在水里就被电。</summary>
        public void Overload(Vector2 from, float seconds)
        {
            Sfx.Play("shock_live", 1f, from);
            CameraRig.Shake(0.15f);
            var pulse = new BossPool.Pulse();
            foreach (var p in pools) if (p != null) p.Live(seconds, true, pulse);
        }

        void Update()
        {
            pools.RemoveAll(p => p == null);
            if (barShow < 1f && fighting && Boss != null) barShow = Mathf.Min(1f, barShow + Time.deltaTime * 2f);
            var pl = GameRoot.I != null ? GameRoot.I.Player : null;
            if (pl == null || over) return;
            // 带电的积水：闪移中不结算。玩家的显示脚点和物理脚点都在水中才尝试伤害，变压器过载还能击晕水中的 Boss。
            Vector2 pf = BossPool.PlayerFoot(pl, out var physicalFoot);
            foreach (var p in pools)
            {
                if (!p.IsLive) continue;
                if (!pl.IsDashing) p.ShockPlayer(pl, pf, physicalFoot);
                if (p.HurtsBoss && Boss != null && p.Contains(Boss.transform.position)) Boss.Shocked(6f, 3f);
            }
        }

        // 判伤仍由上面的 Update 处理。等本帧角色、机甲与水域都更新完，再按同样的脚点绘制提示。
        WaterWarning waterWarning;

        void LateUpdate()
        {
            var pl = GameRoot.I != null ? GameRoot.I.Player : null;
            if (over || !pl || GameRoot.I.Room != room)
            {
                ReleaseWarning();
                return;
            }
            if (!Phase2 || !Boss || pl.IsDead || pl.Frozen)
            {
                waterWarning?.Hide();
                return;
            }
            if (waterWarning == null) waterWarning = new WaterWarning(transform);
            waterWarning.Show(pl, Boss, pools);
        }

        void OnDisable() => waterWarning?.Hide();
        void OnDestroy() => ReleaseWarning();

        void ReleaseWarning()
        {
            waterWarning?.Release();
            waterWarning = null;
        }

        // ---------------------------------------------------------------- 柱子、泵
        void RigRemains(GameObject column, Vector2 tile, bool broken)
        {
            var post=column.transform.Find("Sprite");
            if (post==null) return;
            bool near=tile.y-room.by>RoomDirector.ChannelY1;
            bool east=tile.x-room.bx>30;
            void Mount(string id, Transform parent, float height, int order, bool flip)
            {
                var part=Props.Find("bossarena",id);
                if(part==null)return;
                var sr=new GameObject(id).AddComponent<SpriteRenderer>();
                sr.transform.SetParent(parent,false);
                sr.transform.localPosition=Vector3.up*height;
                sr.transform.localScale=Vector3.one/parent.lossyScale.x;
                sr.sprite=part.sprite;
                sr.flipX=flip;
                sr.sharedMaterial=Sprites.Unlit;
                sr.sortingOrder=order;
                sr.color=east ? new Color(.83f,.81f,.78f) : Color.white;
            }
            // 锚座随断桩保留，梁头随柱体晃动、倒塌。
            Mount("rig_foot",column.transform,0,-1,east);
            if(broken)return;
            float high=post.GetComponent<SpriteRenderer>().sprite.bounds.max.y;
            Mount("rig_cap",post,high-.17f,1,!near);
        }

        public void PillarBroken(BossPillar b)
        {
            pillars.Remove(b);
            var se = Props.Find("bossarena", "stump");
            if (se != null)
            {
                var go = Props.Place(room.transform, se, b.tile, false, false);
                go.name = "Stump";
                RigRemains(go,b.tile,true);
                FixFoot(go, b.tile, 0.45f, 0.45f);
            }
            Vector2 p = b.transform.position;
            Effects.Splash(p, 20, 5f);
            Effects.Sparks(p + Vector2.up * 1.5f, Sprites.Hex("b8b2a4"), 24, 6f);
            for (int i = 0; i < 7; i++)
            {
                var d = Sprites.Make(room.transform, "Rubble", Sprites.Box(3 + Random.Range(0, 4), 2 + Random.Range(0, 3)), Sprites.Hex(Random.value < 0.5f ? "5c5850" : "403d38"), -29983,
                                     (Vector2)room.transform.InverseTransformPoint(p + new Vector2(Random.Range(-1.4f, 1.4f), Random.Range(-0.7f, 0.5f))));
                d.sharedMaterial = Sprites.Unlit;
            }
            CameraRig.Shake(0.3f);
            Sfx.Play("explosion", 0.7f, p);
            Destroy(b.gameObject);
        }

        public void PumpBroken(BossPump p)
        {
            if (Boss != null && !over)
            {
                Boss.Stun(1.5f);                                                                // 汉克愣一下
                Say($"That's pump {p.label}... took me three weeks to fix.", 3.5f);
            }
        }

        // ---------------------------------------------------------------- 对白
        public static Texture2D HankFace()
        {
            if (hankFace != null) return hankFace;
            string path = Path.Combine(Application.streamingAssetsPath, "Enemies", "hank", "idle_se.png");
            if (!File.Exists(path)) return null;
            var src = new Texture2D(2, 2);
            if (!src.LoadImage(File.ReadAllBytes(path))) return null;
            const int x = 72, y = 130 - 70, w = 62, h = 62;                                   // 第一帧里汉克的头肩
            hankFace = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            hankFace.SetPixels(src.GetPixels(x, y, w, h));
            hankFace.Apply();
            Object.Destroy(src);
            return hankFace;
        }

        public static void Say(string line, float seconds) => GreyboxHUD.Speaker(HankFace(), HankCol, "OLD HANK", line, "", seconds, "PUMP STATION NO. 4");

        // ---------------------------------------------------------------- 血条
        void OnGUI()
        {
            if (!fighting || over || Boss == null || Menus.OnTitle || Menus.Blocking) return;
            float s = UiKit.S;
            // UiKit 已按屏幕高度缩放字体。给左右状态面板留出空间，窄屏将血条移到面板下方。
            bool narrow = Screen.width < 804f * s;
            float w = Mathf.Min(300f * s, Screen.width - 30f*s), h = 7f * s;
            var r = new Rect((Screen.width - w) / 2f, (narrow ? 88 : 26) * s, w, h);
            var c = new Color(1f, 1f, 1f, barShow);
            UiKit.Text(new Rect(r.x, r.y - 15f * s, w, 13f * s), Loc.T("DRAIN KING · OLD HANK"), UiKit.St(10f, TextAnchor.MiddleCenter, true), new Color(HankCol.r, HankCol.g, HankCol.b, barShow));
            UiKit.Fill(new Rect(r.x - 2f * s, r.y - 2f * s, r.width + 4f * s, r.height + 4f * s), new Color(0f, 0f, 0f, 0.7f * barShow));
            UiKit.Fill(new Rect(r.x, r.y, r.width * Boss.HpFrac * barShow, r.height), UiKit.Hp * c);
            UiKit.Fill(new Rect(r.x + r.width * 0.5f - 1f * s, r.y, 2f * s, r.height), new Color(1f, 0.85f, 0.5f, 0.8f * barShow));    // 半血的刻度：第二阶段
            if (Boss.IsStunned) UiKit.Text(new Rect(r.x, r.y + h + 3f * s, w, 12f * s), Loc.T("STUNNED · DAMAGE x2"), UiKit.St(9f, TextAnchor.MiddleCenter, true), new Color(1f, 0.85f, 0.4f, barShow));
        }

        // ---------------------------------------------------------------- 战后
        public void OnBossDead(Vector2 at, Vector2 facing)
        {
            if (over) return;
            over = true;
            EnemySprite.Corpse(room.transform, at, "boss", 2f, facing, 999f);
            Projectile.ClearAll(keepThrown: true);
            foreach (var p in pumps) p.Run(false);
            Say("The pumps... who's going to run them tonight?", 4f);
            StartCoroutine(Aftermath(at));
        }

        IEnumerator Aftermath(Vector2 at)
        {
            GameRoot.SlowMo(1.2f, 0.35f);
            yield return new WaitForSecondsRealtime(1.3f);
            // 机甲连环爆炸
            for (int i = 0; i < 6; i++)
            {
                Vector2 p = at + new Vector2(Random.Range(-1.6f, 1.6f), Random.Range(0.4f, 3.6f));
                Effects.Flash(p, Sprites.Hex("ff9a3c"), 4f + i, 2f, 0.18f);
                Effects.Burst(p, Sprites.Hex("ffb35a"));
                Effects.Sparks(p, Sprites.Hex("ffd27a"), 14, 7f);
                Sfx.Play("explosion", 0.8f, p, 0.15f, 0f);
                CameraRig.Shake(0.25f + i * 0.04f);
                yield return new WaitForSeconds(0.22f);
            }
            // 最后一下最大，把离得最近的柱子炸断
            BossPillar near = null; float bd = float.MaxValue;
            foreach (var b in pillars) { float d = Vector2.Distance(b.transform.position, at); if (d < bd) { bd = d; near = b; } }
            Effects.Flash(at + Vector2.up * 2f, Sprites.Hex("fff0c0"), 12f, 3f, 0.35f);
            CameraRig.Shake(0.6f);
            HitFeel.Rumble(0.8f, 0.8f, 0.5f);
            Vector2 stumpTile;
            if (near != null) { stumpTile = near.tile; near.Break(); }
            else stumpTile = room.transform.Find("Stump") != null ? Iso.Tile(room.transform.Find("Stump").position) : Iso.Tile(at) + new Vector2(3f, 3f);
            yield return new WaitForSeconds(0.8f);

            // 黑屏
            var pl = GameRoot.I.Player;
            var prb = pl.GetComponent<Rigidbody2D>();
            for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime) { GreyboxHUD.Fade = t / 0.8f; yield return null; }
            GreyboxHUD.Fade = 1f;
            pl.Frozen = true; prb.linearVelocity = Vector2.zero;
            // 换成战后场地：水退了，机甲成了残骸，断柱旁边坐着汉克
            foreach (var p in pools) if (p != null && !p.IsChannel) Destroy(p.gameObject);
            var corpse = room.transform.Find("Corpse_boss");
            if (corpse != null) Destroy(corpse.gameObject);
            foreach (var tr in transformers) tr.Light(false);
            Vector2 wt = Iso.Tile(at);
            wt.x = Mathf.Clamp(wt.x, room.bx + 7f, room.bx + room.gx - 7f);           // 残骸别压着护栏和主楼
            wt.y = Mathf.Clamp(wt.y, room.by + 6f, room.by + room.gy - 7f);
            // 也别压在排水渠上：渠两边各留 3 格，往近的那边挪
            float cy0 = room.by + RoomDirector.ChannelY0 - 2.8f, cy1 = room.by + RoomDirector.ChannelY1 + 5.2f;
            if (wt.x > room.bx + RoomDirector.ChannelX0 - 3f && wt.x < room.bx + RoomDirector.ChannelX1 + 4f && wt.y > cy0 && wt.y < cy1)
                wt.y = wt.y - cy0 < cy1 - wt.y ? cy0 : cy1;
            var we = Props.Find("bossarena", "wreck");
            if (we != null)
            {
                var w = Props.Place(room.transform, we, wt, false, false);
                w.name = "MechWreck";
                FixFoot(w, wt, 2.6f, 2.6f);
                Atmosphere.Fire(w.transform, (Vector2)w.transform.position + new Vector2(0.4f, 2.6f));      // 残骸上还在烧
            }
            Scorch(Iso.W(wt.x, wt.y), 4.5f);
            Scorch((Vector2)Iso.W(stumpTile.x, stumpTile.y) + new Vector2(1.2f, -0.2f), 2.5f);

            // 汉克：倒下的那截柱子从断桩往右下方躺，他坐在上面
            Vector2 sw = Iso.W(stumpTile.x, stumpTile.y);
            Vector2 hankAt = sw + new Vector2(1.45f, -0.25f);
            var hank = HankNpc.Spawn(room.transform, hankAt);
            ActionPoint.Spawn(room.transform, hankAt + Vector2.up * 0.2f, "Old Hank", "Talk", p =>
            {
                if (hank != null) StartCoroutine(Talk(hank));
                return true;
            });
            // 零站到汉克面前
            Vector2 zero = hankAt + new Vector2(-0.6f, -3.2f);
            if (!room.Contains(zero, 2f)) zero = room.Center;
            pl.transform.position = zero; prb.position = zero;
            room.MarkCleared();
            yield return new WaitForSecondsRealtime(0.6f);
            pl.Frozen = false;
            for (float t = 0f; t < 1.2f; t += Time.unscaledDeltaTime) { GreyboxHUD.Fade = 1f - t / 1.2f; yield return null; }
            GreyboxHUD.Fade = 0f;
            GreyboxHUD.Message("Pump Station No. 4 is quiet. Talk to Hank (E)", 4f);
        }

        /// <summary>「泄洪」：汉克机甲上拆下来的高压水炮。一次喷 5 发沉重的水弹，能穿透 1 个敌人。</summary>
        static WeaponDef Floodgate() => new WeaponDef
        {
            name = "Floodgate", category = "特殊武器", rarity = Rarity.Legendary, mag = 6, reload = 2.0f, energy = 2.5f, fireRate = 0.9f, speed = 15f, damage = 1.6f,
            spread = 12f, pellets = 5, pierce = 1, life = 0.6f, radius = 0.16f, bullet = "pellet", color = Sprites.Hex("8fe6f2"), muzzle = 9, trail = 1f, shake = 0.16f,
            weight = 8, crit = 0.08f, special = "Hank's pressure cannon · 5 heavy water slugs that pierce 1 enemy"
        };

        void Scorch(Vector2 at, float size)
        {
            for (int i = 0; i < 3; i++)
            {
                var s = Sprites.Make(room.transform, "Scorch", Sprites.Circle(64), new Color(0.02f, 0.02f, 0.03f, 0.35f), -29983,
                                     (Vector2)room.transform.InverseTransformPoint(at + Random.insideUnitCircle * size * 0.2f));
                float k = size * Random.Range(0.6f, 1f);
                s.transform.localScale = new Vector3(k * 1.41f, k * 0.7f, 1f);
                s.sharedMaterial = Sprites.Unlit;
            }
        }

        bool talked;
        IEnumerator Talk(HankNpc hank)
        {
            if (talked) yield break;
            talked = true;
            string[] lines =
            {
                "The Dome offered me a new pump for you. A brand new one.",
                "Twenty years the company never fixed a single pump down here. I took the 'drain fee' and fixed them myself.",
                "Everyone thinks I'm a thug. Fine. The streets stayed dry.",
                "Go on, kid. The water won't wait for either of us.",
            };
            foreach (var l in lines)
            {
                hank.Talk(true);
                Say(l, 4.2f);
                yield return new WaitForSeconds(4.2f);
            }
            hank.Talk(false);
            Chest.Spawn(room.transform, (Vector2)hank.transform.position + new Vector2(-2.2f, -1.6f));
            // 奖励二选一：「泄洪」专属重武器 / 「排水王机甲外壳」专属装甲；另一件折成信用点
            Vector2 c0 = (Vector2)hank.transform.position + new Vector2(0.6f, -2.4f);
            ActionPoint wpn = null, arm = null;
            wpn = ActionPoint.Spawn(room.transform, c0 + new Vector2(-1.3f, 0f), "Floodgate", "Take Floodgate (heavy weapon) · the other becomes ₡30", p =>
            {
                WeaponPickup.Spawn(room.transform, c0 + new Vector2(-1.3f, 0f), Floodgate());
                p.credits += 30;
                if (arm != null) Destroy(arm.gameObject);
                Sfx.Play("weapon_pickup");
                return true;
            });
            arm = ActionPoint.Spawn(room.transform, c0 + new Vector2(1.3f, 0f), "Drain King Plating", "Take Drain King Plating (+1 armor) · the other becomes ₡30", p =>
            {
                p.maxArmor += 1;
                p.credits += 30;
                if (wpn != null) Destroy(wpn.gameObject);
                Sfx.Play("armor_regen");
                GreyboxHUD.Message("Drain King Plating: +1 armor plate", 2.5f);
                return true;
            });
            // 可选：帮汉克重启一台泵
            BossPump restart = null;
            foreach (var p in pumps) if (p.Broken) restart = p;
            if (restart == null && pumps.Count > 0) restart = pumps[0];
            if (restart != null)
                ActionPoint.Spawn(room.transform, (Vector2)restart.transform.position + new Vector2(0f, -0.4f), $"Pump {restart.label}", "Restart pump", p =>
                {
                    restart.Restart();
                    Say("...You're just like her when she was little. Always meddling.", 5f);
                    return true;
                });
            GameRoot.I.CompleteRun();
            GreyboxHUD.Message("Chapter 1 complete: The Flooded District. Open the crate · press R to start over", 999f);
        }
    }

    /// <summary>一片积水：格子坐标里的椭圆（或排水渠的长方形），代码画的网格，带电时叠加电弧、冒火花。</summary>
    public class BossPool : MonoBehaviour
    {
        Vector2 c; float rx, ry; bool rect; Vector2 r0, r1;
        float life, grow, age, liveT, rippleT;
        public bool HurtsBoss { get; private set; }
        public bool IsLive => liveT > 0f;
        public bool IsChannel => rect;
        static Material flood;
        MeshRenderer arcs;
        static Material electricity;
        Mesh mesh; Vector2[] shape; Color[] cols; float[] jag;
        static readonly Color Calm = new Color(0.03f, 0.075f, 0.1f, 0.94f), Shine = new Color(0.075f, 0.17f, 0.215f, 0.94f);

        // 每池只有一份运行时网格，水面和子物体 WaterArcs 共用。材质供所有水池复用。
        void OnDestroy()
        {
            var owned = mesh;
            mesh = null;
            if (owned) Object.Destroy(owned);
        }

        public static BossPool Ellipse(Transform parent, Vector2 tile, float rx, float ry, float life, float grow, System.Random rng)
        {
            var p = Make(parent, "Pool");
            p.c = tile; p.rx = rx; p.ry = ry; p.life = life; p.grow = Mathf.Max(0.01f, grow);
            const int N = 32;
            p.jag = new float[N];
            for (int i = 0; i < N; i++) p.jag[i] = 0.9f + (float)rng.NextDouble() * 0.14f;
            p.Rebuild(0.05f);
            return p;
        }

        public static BossPool Rect(Transform parent, Vector2 a, Vector2 b)
        {
            var p = Make(parent, "ChannelWater");
            p.rect = true; p.r0 = a; p.r1 = b; p.life = -1f; p.grow = 0.01f; p.age = 1f;
            p.c = (a + b) / 2f; p.rx = (b.x - a.x) / 2f; p.ry = (b.y - a.y) / 2f;
            p.Rebuild(1f);
            return p;
        }

        static BossPool Make(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = Vector3.zero;
            var p = go.AddComponent<BossPool>();
            p.mesh = new Mesh { name = name };
            go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Sprites.MeshUnlit;
            // 电弧复用水面网格，只覆盖放电的像素，所有水域共用同一条电纹。
            var overlay=new GameObject("WaterArcs");
            overlay.transform.SetParent(go.transform,false);
            overlay.AddComponent<MeshFilter>().sharedMesh=p.mesh;
            p.arcs=overlay.AddComponent<MeshRenderer>();
            if (electricity==null) electricity=new Material(Resources.Load<Shader>("PumpArcs"));
            p.arcs.sharedMaterial=electricity;
            p.arcs.sortingOrder=-29980;
            p.arcs.enabled=false;
            if (name != "ChannelWater")
            {
                if (flood == null) flood = new Material(Resources.Load<Shader>("PumpFlood"));
                mr.sharedMaterial=flood;
            }
            mr.sortingOrder = name == "ChannelWater" ? -29988 : -29984;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return p;
        }

        void Rebuild(float k)
        {
            Vector2 o = transform.position;
            if (rect)
            {
                shape = new[] { Iso.W(r0.x, r0.y), Iso.W(r1.x, r0.y), Iso.W(r1.x, r1.y), Iso.W(r0.x, r1.y) };
            }
            else
            {
                int n = jag.Length;
                shape = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    shape[i] = Iso.W(c.x + Mathf.Cos(a) * rx * k * jag[i], c.y + Mathf.Sin(a) * ry * k * jag[i]);
                }
            }
            // 中心点 + 一圈，扇形三角
            var v = new Vector3[shape.Length + 1];
            v[0] = Iso.W(c.x, c.y) - o;
            for (int i = 0; i < shape.Length; i++) v[i + 1] = shape[i] - o;
            var tri = new int[shape.Length * 3];
            for (int i = 0; i < shape.Length; i++) { tri[i * 3] = 0; tri[i * 3 + 1] = (i + 1) % shape.Length + 1; tri[i * 3 + 2] = i + 1; }
            mesh.Clear();
            mesh.vertices = v;
            mesh.triangles = tri;
            cols = new Color[v.Length];
            mesh.colors = cols;
            mesh.RecalculateBounds();
        }

        public bool Contains(Vector2 world)
        {
            Vector2 t = Iso.Tile(world);
            if (rect) return t.x >= r0.x && t.x <= r1.x && t.y >= r0.y && t.y <= r1.y;
            float k = Mathf.Clamp01(age / grow) * 0.9f;
            if (k <= 0.05f) return false;
            float dx = (t.x - c.x) / (rx * k), dy = (t.y - c.y) / (ry * k);
            return dx * dx + dy * dy <= 1f;
        }

        public bool Near(Vector2 world, float radius) => Vector2.Distance(world, Iso.W(c.x, c.y)) < radius + Mathf.Max(rx, ry) * 0.8f;

        // 玩家刚离水时，插值显示位置和物理位置可能相差一帧。任一脚点已到岸就放行。
        internal static Vector2 PlayerFoot(PlayerController pl, out Vector2 physicalFoot)
        {
            var body = pl.GetComponent<Rigidbody2D>();
            var offset = Vector2.up * .1f;
            Vector2 shown = (Vector2)pl.transform.position + offset;
            physicalFoot = body ? body.position + offset : shown;
            return shown;
        }

        internal bool Contact(Vector2 shown, Vector2 physical) => Contains(shown) && Contains(physical);

        // 同一轮通电的所有水域共用一次玩家结算。独立通电各自计时，不能借另一轮的余电延长。
        internal sealed class Pulse { internal bool spent; }
        readonly List<(Pulse pulse, float left)> charges = new List<(Pulse, float)>(2);
        bool preview;

        internal void Preview(bool soon)
        {
            if (preview == soon) return;
            preview = soon;
            arcs.enabled = IsLive || preview;
        }

        public void Live(float seconds, bool hurtsBoss) => Live(seconds, hurtsBoss, new Pulse());

        internal void Live(float seconds, bool hurtsBoss, Pulse pulse)
        {
            liveT = Mathf.Max(liveT, seconds);
            HurtsBoss = hurtsBoss || (HurtsBoss && liveT > 0f);
            if (seconds > 0f) charges.Add((pulse, seconds));
        }

        // Overlapping pools share one pulse per discharge. Armor and shields also consume that hit.
        internal void ShockPlayer(PlayerController pl, Vector2 pf, Vector2 physicalFoot)
        {
            if (pl.Hp.IsDead || pl.Hp.IsInvulnerable || !Contact(pf, physicalFoot)) return;
            foreach (var charge in charges)
            {
                var pulse = charge.pulse;
                if (pulse.spent) continue;
                // 扣甲和应急护盾吸收都会令 Damage 返回 false，也只结算一次。
                pulse.spent = true;
                pl.Hp.Damage(1f, Vector2.zero, DamageKind.Shock);
                return;
            }
        }

        void Update()
        {
            age += Time.deltaTime;
            if (!rect && age < grow + 0.1f) Rebuild(Mathf.SmoothStep(0.05f, 1f, Mathf.Clamp01(age / grow)));
            float fade = 1f;
            if (life > 0f)
            {
                if (age > life) { Destroy(gameObject); return; }
                fade = Mathf.Clamp01((life - age) / 2f);
            }
            if (liveT > 0f)
            {
                liveT -= Time.deltaTime;
                for (int i = charges.Count - 1; i >= 0; i--)
                {
                    var item = charges[i];
                    item.left -= Time.deltaTime;
                    if (item.left <= 0f) charges.RemoveAt(i);
                    else charges[i] = item;
                }
                if (liveT <= 0f) HurtsBoss = false;
                if (Random.value < 0.35f && shape.Length > 0)
                {
                    Vector2 a = shape[Random.Range(0, shape.Length)], b = Iso.W(c.x, c.y);
                    Effects.Sparks(Vector2.Lerp(a, b, Random.value), Sprites.Hex("dffcff"), 1, 3f);
                }
            }
            // 雨点涟漪：按面积算频率
            rippleT -= Time.deltaTime * (rect ? rx * ry * 0.5f : rx * ry * 0.35f * Mathf.Clamp01(age / grow));
            while (rippleT <= 0f)
            {
                rippleT += 1f;
                Vector2 tp = rect ? new Vector2(Random.Range(r0.x + 0.3f, r1.x - 0.3f), Random.Range(r0.y + 0.6f, r1.y - 0.2f))
                                  : c + Random.insideUnitCircle * 0.8f * new Vector2(rx, ry).magnitude * 0.6f;
                if (rect || Contains(Iso.W(tp.x, tp.y))) BossRipple.Spawn(transform, Iso.W(tp.x, tp.y));
            }
            arcs.enabled = IsLive || preview;
            if (!rect)
            {

                var state=new Color(1,1,1,.96f*fade);
                for(int i=0;i<cols.Length;i++) cols[i]=state;
                mesh.colors=cols;
                return;
            }
            // 明渠保留独立底色和表层泥沙。
            float tt = Time.time;
            for (int i = 0; i < cols.Length; i++)
            {
                Color col = i == 0 ? Color.Lerp(Calm, Shine, 0.5f + 0.5f * Mathf.Sin(tt * 1.3f + c.x)) : Color.Lerp(Calm, Shine, 0.25f + 0.25f * Mathf.Sin(tt * 2.1f + i * 1.7f));
                if (rect) col = new Color(.016f+col.r*.24f,.022f+col.g*.15f,.024f+col.b*.12f,col.a);
                col.a *= fade;
                cols[i] = col;
            }
            mesh.colors = cols;
        }
    }

    /// <summary>水泥柱：能挡子弹和人。Boss 冲撞撞上去会晕 2 秒，撞 3 次就断。</summary>
    public class BossPillar : MonoBehaviour
    {
        public BossArena arena;
        public Vector2 tile;
        int hits;

        public void Hit(Vector2 dir)
        {
            hits++;
            StartCoroutine(Shake());
            if (hits >= 3) Break();
        }

        public void Break() { if (arena != null) arena.PillarBroken(this); }

        IEnumerator Shake()
        {
            var s = transform.Find("Sprite");
            if (s == null) yield break;
            Vector3 b = s.localPosition;
            for (float t = 0f; t < 0.3f; t += Time.deltaTime) { s.localPosition = b + (Vector3)(Random.insideUnitCircle * 0.08f * (1f - t / 0.3f)); yield return null; }
            s.localPosition = b;
        }
    }

    /// <summary>排水泵：第二阶段启动，往场地中间喷水把零往中间推。可以打坏（汉克会愣一下）。</summary>
    public class BossPump : MonoBehaviour
    {
        public string label;
        BossArena arena;
        Vector2 front, toward;
        Health hp;
        bool running;
        float sprayT;
        SpriteRenderer wetPump;
        public bool Broken => hp != null && hp.IsDead;

        public void Setup(BossArena a, string l, Vector2 tile, Vector2 center)
        {
            arena = a; label = l; front = tile;
            // 反光跟随泵的损坏、重启，战斗结束后不残留一层重复的灯。
            Vector2 foot = transform.position;
            Atmosphere.Lamp(transform, foot + Vector2.up * 1.95f, Sprites.Hex("fc883a"), 6.2f, 1.6f);
            wetPump = Glow.WetLight(transform, foot, new Color(.99f, .38f, .06f, .6f));
            toward = (center - (Vector2)transform.position).normalized;
            hp = gameObject.AddComponent<Health>();
            hp.Init(Team.Enemy, 14f);
            var box = gameObject.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = new Vector2(2.6f, 2.4f);
            box.offset = new Vector2(0f, 1.3f);
            hp.Damaged += (amt, dir) => { Effects.Sparks((Vector2)transform.position + Vector2.up * 1.3f, Sprites.Hex("ffb35a"), 4, 4f); Sfx.Play("enemy_hit", 0.7f, transform.position, 0.1f, 0.05f); };
            hp.Died += () =>
            {
                running = false;
                Effects.Flash((Vector2)transform.position + Vector2.up * 1.2f, Sprites.Hex("ff9a3c"), 4f, 1.6f, 0.2f);
                Effects.Burst((Vector2)transform.position + Vector2.up * 1.2f, Sprites.Hex("ffb35a"));
                Sfx.Play("explosion", 0.7f, transform.position);
                var sr = GetComponentInChildren<SpriteRenderer>();
                if (sr != null) sr.color = new Color(0.55f, 0.5f, 0.48f);
                foreach (var l2 in GetComponentsInChildren<UnityEngine.Rendering.Universal.Light2D>()) l2.enabled = false;
                if (wetPump) wetPump.enabled = false;
                arena.PumpBroken(this);
            };
            hp.invulnerable = true;                                    // 第一阶段打不坏（还没启动）
        }

        public void Run(bool on)
        {
            if (Broken) return;
            running = on;
            hp.invulnerable = !on;
        }

        public void Bump() => Effects.Sparks((Vector2)transform.position + Vector2.up, Sprites.Hex("ffd27a"), 6, 4f);

        public void Restart()
        {
            var sr = GetComponentInChildren<SpriteRenderer>();
            if (wetPump) wetPump.enabled = true;
            if (sr != null) sr.color = Color.white;
            foreach (var l2 in GetComponentsInChildren<UnityEngine.Rendering.Universal.Light2D>()) l2.enabled = true;
            Sfx.Play("item_use", 1f, transform.position);
            Effects.SparksDir((Vector2)transform.position + Vector2.up * 1.2f, toward, new Color(0.6f, 0.9f, 0.95f, 0.8f), 10, 6f, 20f);
        }

        void Update()
        {
            if (!running) return;
            Vector2 nozzle = (Vector2)transform.position + Vector2.up * 0.6f + toward * 1.4f;
            sprayT -= Time.deltaTime;
            if (sprayT <= 0f) { sprayT = 0.06f; Effects.SparksDir(nozzle, toward, new Color(0.6f, 0.9f, 0.95f, 0.7f), 2, 8f, 18f); }
            // 水流把零往场地中间推（离泵越近推得越狠）
            var pl = GameRoot.I != null ? GameRoot.I.Player : null;
            if (pl == null || pl.IsDead || pl.IsDashing) return;
            Vector2 d = (Vector2)pl.transform.position - nozzle;
            float along = Vector2.Dot(d, toward);
            if (along < 0f || along > 9f) return;
            float side = Mathf.Abs(d.x * toward.y - d.y * toward.x);
            if (side > 1.6f + along * 0.25f) return;
            var rb = pl.GetComponent<Rigidbody2D>();
            rb.position += toward * (3.2f * (1f - along / 9f) + 0.8f) * Time.deltaTime;
        }
    }

    /// <summary>变电箱：第二阶段亮起，骇入后所有积水带电 1.5 秒，Boss 站在水里就被电晕 3 秒。</summary>
    public class BossTransformer : MonoBehaviour, IHackable
    {
        public BossArena arena;
        float cd;
        UnityEngine.Rendering.Universal.Light2D glow;

        public Vector2 HackPoint => (Vector2)transform.position + Vector2.up * 1f;
        public int HackCost => 1;
        public bool CanHack => arena != null && arena.Phase2 && cd <= 0f && arena.Boss != null;
        public string HackName => "Overload Transformer";

        void OnEnable() => Hacker.Extra.Add(this);
        void OnDisable() => Hacker.Extra.Remove(this);

        // 灯条与变电箱共用冷却时间，不再根据亮度猜测何时可以再次骇入。
        const float Recharge = 9f;
        const int Segments = 6;
        SpriteRenderer[] leds;
        SpriteRenderer wetLight;
        Transform housing;
        static readonly Color Ready = Sprites.Hex("88f5ff"), Charging = Sprites.Hex("f4ac52"), Off = Sprites.Hex("32434c");
        void BuildStrip()
        {
            var back = Sprites.Make(transform, "Relay", Sprites.Box(39, 8), Sprites.Hex("0d161c"),
                Iso.Order(transform.position.y) + 4, Vector2.zero);
            housing = back.transform;
            housing.position = HackPoint + Vector2.up * 1.52f;
            // 装置原画有缩放，指示灯仍按场景像素对齐。
            var size = transform.lossyScale;
            housing.localScale = new Vector3(1f / size.x, 1f / size.y, 1f);
            wetLight = Glow.WetLight(housing, transform.position, Color.clear);
            leds = new SpriteRenderer[Segments];
            for (int i = 0; i < Segments; i++)
                leds[i] = Sprites.Make(housing, "Charge", Sprites.Box(5, 4), Ready, back.sortingOrder + 1,
                    Vector2.right * ((i * 6 - 15f) / Sprites.PPU));
        }

        public void Light(bool on)
        {
            if (on && housing == null) BuildStrip();
            if (housing != null) housing.gameObject.SetActive(on);
            if (glow == null) glow = Atmosphere.Lamp(transform, HackPoint, Sprites.Hex("4fdbfb"), 6.85f, 0f);
            glow.intensity = on ? 1.55f : 0f;
        }

        public void OnHacked(PlayerController p)
        {
            cd = Recharge;
            arena.Overload(HackPoint, 1.5f);
            PixelFx.Play(PixelFx.Zap(7), HackPoint, 0f, Sprites.Hex("9ff4ff"), 22f);
            Effects.Sparks(HackPoint, Sprites.Hex("dffcff"), 16, 6f);
            GreyboxHUD.Message("Transformer overloaded: every puddle is live", 1.5f);
        }

        void Update()
        {
            if (cd > 0f) cd -= Time.deltaTime;
            if (glow == null || housing == null || !housing.gameObject.activeSelf) return;
            if (arena == null || arena.Boss == null || !arena.Phase2) { Light(false); return; }
            bool ready = CanHack;
            var tint = ready ? Ready : Charging;
            glow.color = tint;
            tint.a = ready ? .64f : .22f;
            wetLight.color = tint;
            glow.intensity = ready ? 1.55f + .22f * Mathf.Sin(Time.time * 4f) : .36f;
            int bars = Mathf.FloorToInt(Segments * (1f - Mathf.Clamp01(cd / Recharge)));
            for (int i = 0; i < Segments; i++)
                leds[i].color = ready ? Ready : i < bars ? Charging : Off;
        }
    }

    /// <summary>战后坐在断柱上的汉克（StreamingAssets/Enemies/hank：idle 4 帧、talk 6 帧、look 6 帧，单方向 se，每帧 179×130）。</summary>
    public class HankNpc : MonoBehaviour
    {
        SpriteRenderer sr;
        Sprite[] idle, talk, look;
        bool talking;
        float t, lookT = 5f;
        Sprite[] cur;

        public static HankNpc Spawn(Transform parent, Vector2 at)
        {
            var go = new GameObject("Hank");
            go.transform.SetParent(parent, true);
            go.transform.position = at;
            var h = go.AddComponent<HankNpc>();
            h.idle = Load("idle_se", 4); h.talk = Load("talk_se", 6); h.look = Load("look_se", 6);
            var s = new GameObject("Sprite");
            s.transform.SetParent(go.transform, false);
            h.sr = s.AddComponent<SpriteRenderer>();
            h.sr.sharedMaterial = Sprites.Unlit;
            h.cur = h.idle;
            if (h.idle != null) h.sr.sprite = h.idle[0];
            go.AddComponent<SortingGroup>();
            go.AddComponent<YSort>().isStatic = true;
            var col = go.AddComponent<BoxCollider2D>();                               // 倒下的那截柱子挡人
            col.size = new Vector2(2.6f, 0.5f); col.offset = new Vector2(0f, 0.35f);
            Props.Shadow(parent, Iso.Tile(at) + new Vector2(0.6f, 0.6f), 2.2f, 1.2f, 0.4f);
            return h;
        }

        static Sprite[] Load(string name, int n)
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Enemies", "hank", name + ".png");
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path))) return null;
            tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp;
            int w = tex.width / n;
            var fr = new Sprite[n];
            for (int i = 0; i < n; i++) fr[i] = Sprite.Create(tex, new Rect(i * w, 0, w, tex.height), new Vector2(0.5f, 0.12f), 56f, 0, SpriteMeshType.FullRect);
            return fr;
        }

        public void Talk(bool on) { talking = on; t = 0f; }

        void Update()
        {
            if (sr == null || idle == null) return;
            t += Time.deltaTime;
            Sprite[] want = talking && talk != null ? talk : cur;
            float fps = talking ? 8f : cur == look ? 6f : 3f;
            if (!talking)
            {
                lookT -= Time.deltaTime;
                if (cur == idle && lookT <= 0f && look != null) { cur = look; t = 0f; }
                else if (cur == look && t * fps >= look.Length) { cur = idle; t = 0f; lookT = Random.Range(5f, 9f); }
                want = cur;
            }
            sr.sprite = want[(int)(t * fps) % want.Length];
        }
    }
}
