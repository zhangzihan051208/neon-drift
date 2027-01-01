using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonDrift
{
    /// <summary>
    /// 4 号泵站的布景：让大场地不空。程序地表叠加泵站专用素材。
    /// - 地面：一张按 PPU 32 逐像素画的叠层，盖在沥青上：混凝土板和板缝、每块板深浅不一、裂缝、油渍和湿印、
    ///   泵和渠周围的黄黑警示带、靠护栏的黄色车道线。受灯光影响（Lit 材质），灯下会出现光斑。
    /// - 排水渠：渠沿、往下看得到的两面渠壁、水线。
    /// - 散件：油桶、货箱、轮胎、电缆盘、沙袋、控制箱、火桶、路灯，都靠墙或靠着机器摆，正中留给打斗。
    /// - 地面贴花：格栅、井盖、水坑、烟头。
    /// </summary>
    public static class BossDressing
    {
        const int PPU = 32;

        public static void Build(Transform t, int bx, int by, int gx, int gy, int dNW, int dNE)
        {
            var rng = new System.Random(4004);
            Ground(t, bx, by, gx, gy, dNW, dNE, rng);
            Channel(t, bx, by);
            Clutter(t, bx, by, gx, gy, rng);
            t.gameObject.AddComponent<StationWear>().Build(bx, by);
        }

        // ---------------------------------------------------------------- 地面
        static float Hash(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xffffff) / 16777215f; } }
        static float Noise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y); float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }
        static float Fbm(float x, float y) => Noise(x, y) * 0.55f + Noise(x * 2.1f + 17f, y * 2.1f + 5f) * 0.3f + Noise(x * 4.3f + 3f, y * 4.3f + 41f) * 0.15f;

        struct Band { public Rect outer, inner; }

        // 仅含确定性的地表底色。每个 World 最多持有一份，裂缝与散件仍由 Ground 的同一 rng 顺序绘制。
        internal sealed class GroundPixels
        {
            readonly int bx, by, gx, gy;
            readonly float tx0, ty0, tx1, ty1;
            readonly List<Band> bands = new List<Band>();
            internal readonly int W, H;
            internal readonly Vector2 min;
            internal readonly Color32[] px;
            int row, column;

            internal GroundPixels(int bx, int by, int gx, int gy, int dNW, int dNE)
            {
                this.bx = bx; this.by = by; this.gx = gx; this.gy = gy;
                tx0 = bx - dNW; ty0 = by - dNE; tx1 = bx + gx; ty1 = by + gy;
                Vector2[] cs = { Iso.W(tx0, ty0), Iso.W(tx1, ty0), Iso.W(tx1, ty1), Iso.W(tx0, ty1) };
                min = cs[0]; Vector2 max = cs[0];
                foreach (var c in cs) { min = Vector2.Min(min, c); max = Vector2.Max(max, c); }
                W = Mathf.CeilToInt((max.x - min.x) * PPU); H = Mathf.CeilToInt((max.y - min.y) * PPU);
                px = new Color32[W * H];

                // 警示带：泵、变电箱、渠的一圈
                void AddBand(Rect foot, float gap, float width)
                {
                    var inner = new Rect(foot.xMin - gap, foot.yMin - gap, foot.width + gap * 2, foot.height + gap * 2);
                    var outer = new Rect(inner.xMin - width, inner.yMin - width, inner.width + width * 2, inner.height + width * 2);
                    bands.Add(new Band { outer = outer, inner = inner });
                }
                foreach (var p in RoomDirector.PumpTiles) AddBand(new Rect(bx + p.x - 1.7f, by + p.y - 1.7f, 1.7f, 1.7f), 0.35f, 0.5f);
                foreach (var p in RoomDirector.TransformerTiles) AddBand(new Rect(bx + p.x - 0.9f, by + p.y - 0.9f, 0.9f, 0.9f), 0.3f, 0.4f);
                AddBand(Rect.MinMaxRect(bx + RoomDirector.ChannelX0, by + RoomDirector.ChannelY0, bx + RoomDirector.ChannelX1, by + RoomDirector.ChannelY1), 0.55f, 0.45f);
            }

            internal bool Matches(int x, int y, int w, int h, int nw, int ne) =>
                bx == x && by == y && gx == w && gy == h && tx0 == x - nw && ty0 == y - ne;

            // 每块最多 512 个像素，在块边界检查真实耗时。不等待时间流逝，不改游戏时钟。
            internal bool Slice(double milliseconds)
            {
                long until = System.Diagnostics.Stopwatch.GetTimestamp()
                    + (long)(System.Diagnostics.Stopwatch.Frequency * (milliseconds / 1000.0));
                while (row < H)
                {
                    int limit = Mathf.Min(column + 512, W);
                    Paint(row, column, limit);
                    column = limit;
                    if (column == W) { row++; column = 0; }
                    if (System.Diagnostics.Stopwatch.GetTimestamp() >= until) break;
                }
                return row == H;
            }

            // 短路线、直接建房或低帧率可能只准备了一部分，只补余下的同一份像素。
            internal void Finish()
            {
                while (row < H)
                {
                    Paint(row, column, W);
                    row++;
                    column = 0;
                }
            }

            void Paint(int j, int first, int limit)
            {
                float a = 1f / Iso.HW, b = 1f / Iso.HH;
                float wy = min.y + (j + 0.5f) / PPU;
                for (int i = first; i < limit; i++)
                {
                    float wx = min.x + (i + 0.5f) / PPU;
                    float A = wx * a, B = -wy * b;
                    float x = (A + B) * 0.5f, y = (B - A) * 0.5f;                       // 格子坐标
                    if (x < tx0 || x > tx1 || y < ty0 || y > ty1) continue;
                    Color c = new Color(0, 0, 0, 0);
                    // 混凝土板：4 格一块，隔一列错开半块；每块深浅不一
                    int sx = Mathf.FloorToInt(x / 4f); float yy = y + ((sx & 1) == 1 ? 2f : 0f);
                    int sy = Mathf.FloorToInt(yy / 4f);
                    float h = Hash(sx * 7 + 3, sy * 13 + 1);
                    float tone = (h - 0.5f) * 0.07f;                                            // 板和板之间只差一点，不要变成棋盘
                    float grain = Hash(i/2,j/2);
                    float grit = Noise(i*.061f,j*.13f);
                    Over(ref c, new Color(.32f,.33f,.34f,.23f+tone+.09f*(grit-.5f)+.04f*(grain-.5f)));
                    float fx = x / 4f - sx, fy = yy / 4f - sy;
                    float seam = Mathf.Min(Mathf.Min(fx, 1f - fx), Mathf.Min(fy, 1f - fy)) * 4f;  // 离板缝多少格
                    if (seam < .021f+.04f*grit) Over(ref c, new Color(.03f,.035f,.045f,.18f+.38f*grit));
                    else if (seam < 0.09f) Over(ref c, new Color(0.7f, 0.72f, 0.74f, 0.07f));   // 板边一道浅色倒角
                    // 油渍、湿印
                    // 湿痕顺板缝延伸，掺入剥蚀和零星横向高光，不描等高线。
                    float wet = Fbm(x*.13f,y*.41f) + .13f*grit + .05f*grain;
                    if (wet>.62f) Over(ref c,new Color(.035f,.05f,.07f,Mathf.Min(.49f,(wet-.62f)*2)));
                    if (wet>.73f && Hash(i/12,j)>.94f) Over(ref c,new Color(.39f,.42f,.44f,.13f));
                    if (seam<.18f && grit+grain>1.61f) Over(ref c,new Color(.08f,.07f,.06f,.43f));
                    float dx=x-bx, dy=y-by-18f;
                    float pool=Mathf.Clamp01(1f-(dx*dx*.012f+dy*dy*.023f));
                    if(pool>0) Over(ref c,new Color(.59f,.375f,.21f,pool*(.16f+.15f*grit)));
                    // 警示带
                    foreach (var bd in bands)
                    {
                        var p = new Vector2(x, y);
                        if (!bd.outer.Contains(p) || bd.inner.Contains(p)) continue;
                        float wear = Mathf.Clamp01(Fbm(x * 1.3f + 7f, y * 1.3f) * 1.6f - 0.25f);
                        bool yel = (Mathf.FloorToInt((x + y) * 1.6f) & 1) == 0;
                        Over(ref c, yel ? new Color(0.82f, 0.63f, 0.16f, 0.72f * wear) : new Color(0.05f, 0.05f, 0.05f, 0.55f * wear));
                        break;
                    }
                    // 靠护栏的车道线（虚线）
                    float lx = Mathf.Abs(y - (by + gy - 2.6f)), ly = Mathf.Abs(x - (bx + gx - 2.6f));
                    if ((lx < 0.09f && x > bx + 3 && x < bx + gx - 3 && Mathf.Repeat(x, 3f) < 1.9f) ||
                        (ly < 0.09f && y > by + 3 && y < by + gy - 3 && Mathf.Repeat(y, 3f) < 1.9f))
                        Over(ref c, new Color(0.85f, 0.78f, 0.45f, 0.45f * Mathf.Clamp01(Fbm(x, y) * 1.8f - 0.3f)));
                    if (c.a > 0.003f) px[j * W + i] = c;
                }
            }
        }

        static void Ground(Transform t, int bx, int by, int gx, int gy, int dNW, int dNE, System.Random rng)
        {
            var world = t.GetComponentInParent<WorldBuilder>();
            var pixels = world != null ? world.PumpGround : null;
            if (world != null) world.PumpGround = null;
            if (pixels == null || !pixels.Matches(bx, by, gx, gy, dNW, dNE))
                pixels = new GroundPixels(bx, by, gx, gy, dNW, dNE);
            pixels.Finish();
            int W = pixels.W, H = pixels.H;
            var min = pixels.min;
            var px = pixels.px;
            // 裂缝：随机折线，1 像素宽，从板缝或机器脚下往外裂
            for (int k = 0; k < 34; k++)
            {
                Vector2 p = new Vector2(bx + 2f + (float)rng.NextDouble() * (gx - 4), by + 2f + (float)rng.NextDouble() * (gy - 4));
                float ang = (float)rng.NextDouble() * 6.28f;
                int segs = 5 + rng.Next(10);
                for (int s = 0; s < segs; s++)
                {
                    ang += ((float)rng.NextDouble() - 0.5f) * 1.2f;
                    Vector2 q = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (0.35f + (float)rng.NextDouble() * 0.6f);
                    Line(px, W, H, min, Iso.W(p.x, p.y), Iso.W(q.x, q.y), new Color(0.02f, 0.025f, 0.035f, 0.7f));
                    if (rng.Next(6) == 0) { float a2 = ang + 1.2f * (rng.Next(2) == 0 ? 1 : -1); Line(px, W, H, min, Iso.W(q.x, q.y), Iso.W(q.x + Mathf.Cos(a2) * 0.5f, q.y + Mathf.Sin(a2) * 0.5f), new Color(0.02f, 0.025f, 0.035f, 0.55f)); }
                    p = q;
                }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px); tex.Apply(false, true);
            var sr = new GameObject("GroundDetail").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(t, true);
            sr.transform.position = min;
            sr.sprite = Sprite.Create(tex, new Rect(0, 0, W, H), Vector2.zero, PPU, 0, SpriteMeshType.FullRect);
            sr.gameObject.AddComponent<PumpGroundOwner>().Own(tex, sr.sprite);
            sr.sharedMaterial = Sprites.Lit;                                             // 受灯光影响：灯下有光斑
            sr.sortingOrder = -29995;
        }

        static void Over(ref Color c, Color o)
        {
            if (o.a <= 0f) return;
            float a = o.a + c.a * (1f - o.a);
            if (a <= 0f) return;
            c = new Color((o.r * o.a + c.r * c.a * (1f - o.a)) / a, (o.g * o.a + c.g * c.a * (1f - o.a)) / a, (o.b * o.a + c.b * c.a * (1f - o.a)) / a, a);
        }

        static void Line(Color32[] px, int W, int H, Vector2 min, Vector2 a, Vector2 b, Color col)
        {
            Vector2 pa = (a - min) * PPU, pb = (b - min) * PPU;
            int n = Mathf.CeilToInt(Vector2.Distance(pa, pb)) + 1;
            for (int s = 0; s <= n; s++)
            {
                Vector2 p = Vector2.Lerp(pa, pb, s / (float)n);
                int i = Mathf.FloorToInt(p.x), j = Mathf.FloorToInt(p.y);
                if (i < 0 || j < 0 || i >= W || j >= H) continue;
                Color c = px[j * W + i]; Over(ref c, col); px[j * W + i] = c;
            }
        }

        // ---------------------------------------------------------------- 排水渠
        static void Channel(Transform t, int bx, int by)
        {
            float x0 = bx + RoomDirector.ChannelX0, x1 = bx + RoomDirector.ChannelX1, y0 = by + RoomDirector.ChannelY0, y1 = by + RoomDirector.ChannelY1;
            Vector2 d = Vector2.down * 0.55f;                                               // 渠深（画面上往下多少单位）
            // 远处两面渠壁：往下看得到的立面，上半混凝土、下半水线以下的湿痕
            Vector2 a = Iso.W(x0, y0), b = Iso.W(x1, y0), c = Iso.W(x0, y1);
            t.gameObject.AddComponent<StationOutfall>().Build(bx, by);
            // 侧壁与近沿相交处逐层收口。整条边垂直下移会在两端漏出三角形。
            Vector2 EndAt(Vector2 tip, float depth)
            {
                var lift = a.y - tip.y;
                float inset = Mathf.Clamp01(-d.y * depth / (2f * Mathf.Max(0.001f, lift)));
                return Vector2.Lerp(tip, a, inset) + d * depth;
            }
            Iso.Poly(t, "ChannelWallNE", new[] { a, b, EndAt(b, .55f), a + d * 0.55f }, Sprites.Hex("3b434d"), -29987);
            Iso.Poly(t, "ChannelWallNE_Wet", new[] { a + d * 0.55f, EndAt(b, .55f), EndAt(b, 1f), a + d }, Sprites.Hex("1e262f"), -29987);
            Iso.Poly(t, "ChannelWallNW", new[] { c, a, a + d * 0.55f, EndAt(c, .55f) }, Sprites.Hex("2f363f"), -29987);
            Iso.Poly(t, "ChannelWallNW_Wet", new[] { EndAt(c, .55f), a + d * 0.55f, a + d, EndAt(c, 1f) }, Sprites.Hex("181f27"), -29987);
            // 渠沿上一道亮边，近处两边一道暗边（地面的边缘挡住水）
            Iso.Poly(t, "ChannelLipFar", new[] { Iso.W(x0 - 0.12f, y0 - 0.12f), Iso.W(x1, y0 - 0.12f), Iso.W(x1, y0), Iso.W(x0, y0), Iso.W(x0, y1), Iso.W(x0 - 0.12f, y1) }, Sprites.Hex("6d737a"), -29986);
            Iso.Poly(t, "ChannelLipNear", new[] { Iso.W(x1 + 0.12f, y1 + 0.12f), Iso.W(x0, y1 + 0.12f), Iso.W(x0, y1), Iso.W(x1, y1), Iso.W(x1, y0), Iso.W(x1 + 0.12f, y0) }, Sprites.Hex("15191f"), -29986);
            // 上游检修梯级
            for (int s = 0; s < 3; s++)
            {
                float k = s * 0.32f;
                Iso.Poly(t, "ChannelStep", new[] { Iso.W(x0 + k, y0 + 1f), Iso.W(x0 + k + 0.3f, y0 + 1f), Iso.W(x0 + k + 0.3f, y1 - 1f), Iso.W(x0 + k, y1 - 1f) }, Sprites.Hex(s == 0 ? "4a525c" : s == 1 ? "3a414a" : "2b3138"), -29986);
            }
        }

        // ---------------------------------------------------------------- 散件
        static readonly List<Rect> taken = new List<Rect>();

        static void Clutter(Transform t, int bx, int by, int gx, int gy, System.Random rng)
        {
            taken.Clear();
            // 机器的占地 + 正中打斗区 + 出生点，散件都避开
            foreach (var p in RoomDirector.PumpTiles) taken.Add(new Rect(bx + p.x - 2.4f, by + p.y - 2.4f, 3.1f, 3.1f));
            foreach (var p in RoomDirector.PillarTiles) taken.Add(new Rect(bx + p.x - 1.5f, by + p.y - 1.5f, 3f, 3f));
            foreach (var p in RoomDirector.TransformerTiles) taken.Add(new Rect(bx + p.x - 1.5f, by + p.y - 1.5f, 2.4f, 2.4f));
            taken.Add(Rect.MinMaxRect(bx + 12, by + 7, bx + 48, by + 29));
            taken.Add(new Rect(bx + gx * 0.5f - 4, by + gy - 6, 8, 6));

            // 设备集中在外围，给冲撞和出生点留出通路。支点为占地最前角。
            void Fixture(string id, float x, float y, bool flip)
            {
                var e = Props.Find("bossarena", id);
                if (e == null) return;
                var tile = new Vector2(bx + x, by + y);
                float w = flip ? e.footY : e.footX, h = flip ? e.footX : e.footY;
                taken.Add(new Rect(tile.x - w, tile.y - h, w, h));
                Props.Place(t, e, tile, flip, true);
            }
            Fixture("relief_pipe", 10.5f, 2.1f, false);
            Fixture("relief_pipe", 59f, 9.5f, true);
            Fixture("flood_bags", 2.2f, 24.6f, true);
            Fixture("flood_bags", 47f, 35f, false);

            void Wet(string variant, float x, float y, bool flip)
            {
                var e = Props.Find("bossarena", "wet_slab" + variant);
                if (e != null) Props.Decal(t, e, new Vector2(bx + x, by + y), flip, -29994);
            }
            Wet("_cracked", 8, 8, false);
            Wet("2", 53, 8, true);
            Wet("2", 9, 28, false);
            Wet("_cracked", 52, 30, true);
            Wet("2", 14, 14, false);
            Wet("1", 45, 22, false);

            // 沿右上护栏：货箱、油桶、轮胎、杂物，一段一段，留出空隙
            string[][] fenceRow = { new[] { "covers", "crates" }, new[] { "covers", "drums" }, new[] { "props", "bags" }, new[] { "covers", "tires" }, new[] { "signal", "cable_spool" }, new[] { "props", "boxes" }, new[] { "covers", "drums" }, new[] { "covers", "crates" } };
            float fx = bx + 13f;
            foreach (var f in fenceRow)
            {
                fx += 2.6f + (float)rng.NextDouble() * 2.4f;
                if (fx > bx + gx - 9) break;
                Put(t, f[0], f[1], new Vector2(fx, by + 1.6f + (float)rng.NextDouble() * 0.5f), rng, f[0] == "covers");
            }
            // 泵站主楼门口两边：路障、沙袋
            Put(t, "event", "barricade", new Vector2(bx + 2.6f, by + 14.2f), rng, true);

            Put(t, "boss", "control_box", new Vector2(bx + 2.4f, by + 27.5f), rng, true);
            // 机器旁边：油桶、电缆盘、控制箱
            Put(t, "covers", "drums", new Vector2(bx + 11.6f, by + 4.2f), rng, true);
            Put(t, "covers", "tires", new Vector2(bx + 52.2f, by + 3.6f), rng, true);
            Put(t, "signal", "cable_spool", new Vector2(bx + 11.5f, by + 33.6f), rng, false);
            Put(t, "covers", "crates", new Vector2(bx + 51.8f, by + 34f), rng, true);
            Put(t, "boss", "control_box", new Vector2(bx + 12.4f, by + 22.4f), rng, true);
            Put(t, "props", "boxes", new Vector2(bx + 49.6f, by + 15.6f), rng, false);
            Put(t, "props", "bricks", new Vector2(bx + 57.4f, by + 12.5f), rng, false);
            Put(t, "props", "bags", new Vector2(bx + 57.2f, by + 24f), rng, false);

            // 火桶：两个后角，暖光
            FireBarrel(t, new Vector2(bx + 3.2f, by + 4.2f));
            FireBarrel(t, new Vector2(bx + 57.6f, by + 21.3f));
            // 路灯：右上护栏边两盏，左边主楼前一盏（冷暖各半，地上有光斑）
            Lamp(t, new Vector2(bx + 21.5f, by + 1.1f), "ffc25a", rng);
            Lamp(t, new Vector2(bx + 39.5f, by + 1.1f), "cf8955", rng);
            Lamp(t, new Vector2(bx + 1.6f, by + 9.5f), "ffb070", rng);

            // 地面贴花：井盖、水坑、烟头
            Decal(t, "manhole", new Vector2(bx + 24f, by + 29.5f), rng);
            Decal(t, "manhole", new Vector2(bx + 37f, by + 7.4f), rng);
            Decal(t, "puddle1", new Vector2(bx + 6f, by + 13f), rng);
            Decal(t, "puddle2", new Vector2(bx + 33f, by + 31.5f), rng);
            Decal(t, "puddle1", new Vector2(bx + 52f, by + 27f), rng);
            Decal(t, "puddle2", new Vector2(bx + 27f, by + 4.5f), rng);
            Decal(t, "cigs", new Vector2(bx + 4.5f, by + 18f), rng);
            Decal(t, "cigs", new Vector2(bx + 55f, by + 9f), rng);
        }

        static void Put(Transform t, string cat, string name, Vector2 tile, System.Random rng, bool solid)
        {
            var e = Props.Find(cat, name);
            if (e == null) return;
            var r = new Rect(tile.x - Mathf.Max(1f, e.footX) - 0.3f, tile.y - Mathf.Max(1f, e.footY) - 0.3f, Mathf.Max(1f, e.footX) + 0.6f, Mathf.Max(1f, e.footY) + 0.6f);
            foreach (var o in taken) if (o.Overlaps(r)) return;
            taken.Add(r);
            Props.Place(t, e, tile, rng.Next(2) == 0, solid);
        }

        static void Decal(Transform t, string name, Vector2 tile, System.Random rng)
        {
            var e = Props.Find("decals", name);
            if (e != null) Props.Decal(t, e, tile, rng.Next(2) == 0, -29985);
        }

        static void FireBarrel(Transform t, Vector2 tile)
        {
            var e = Props.Find("props", "firebarrel");
            if (e == null) return;
            taken.Add(new Rect(tile.x - 1, tile.y - 1, 2, 2));
            var go = Props.Place(t, e, tile, false, true);
            if (e.fire.y >= 0f)
            {
                var f = Atmosphere.Fire(go.transform, (Vector2)go.transform.position + e.fire);
                foreach (var g in go.GetComponentsInChildren<SpriteRenderer>()) if (g.name == "Glow") f.glow = g;
                var l = Atmosphere.Lamp(t, (Vector2)go.transform.position + Vector2.up * 0.9f, Sprites.Hex("ff7a2e"), 5.5f, 1.3f, flicker: true);
                f.lamp = l.GetComponent<Flicker>();
            }
        }

        static void Lamp(Transform t, Vector2 tile, string col, System.Random rng)
        {
            var e = Props.Find("props", "lamp");
            if (e == null) return;
            taken.Add(new Rect(tile.x - 1, tile.y - 1, 2, 2));
            bool flip = rng.Next(2)==0;
            Props.Place(t, e, tile, flip, true);
            Vector2 foot = Iso.W(tile.x,tile.y)+Vector2.right*(flip ? 2.15f : -2.15f);
            Atmosphere.Lamp(t,foot,Sprites.Hex(col),6f,1.55f);
        }
    }

    /// <summary>只随 GroundDetail 销毁本间泵站新建的两项资源。换图或停用都不转移所有权。</summary>
    internal sealed class PumpGroundOwner : MonoBehaviour
    {
        Texture2D groundTexture;
        Sprite groundSprite;

        internal void Own(Texture2D createdTexture, Sprite createdSprite)
        {
            groundTexture = createdTexture;
            groundSprite = createdSprite;
        }

        void OnDestroy()
        {
            if (groundSprite) Destroy(groundSprite);
            if (groundTexture) Destroy(groundTexture);
        }
    }

    /// <summary>积水上的雨点涟漪：一圈小环，变大、变淡。</summary>
    public class BossRipple : MonoBehaviour
    {
        public static int Count;
        SpriteRenderer sr; float t, life = 0.5f, size;
        public static void Spawn(Transform parent, Vector2 at)
        {
            if (Count > 70) return;
            var go = new GameObject("Ripple");
            go.transform.SetParent(parent, true);
            go.transform.position = at;
            var r = go.AddComponent<BossRipple>();
            r.sr = go.AddComponent<SpriteRenderer>();
            r.sr.sprite = PixelFx.GroundRing();
            r.sr.sharedMaterial = Sprites.Unlit;
            r.sr.sortingOrder = -29983;
            r.size = Random.Range(0.35f, 0.7f) / r.sr.sprite.bounds.size.x;
            r.life = Random.Range(0.4f, 0.6f);
            r.Update();
        }
        void OnEnable() => Count++;
        void OnDisable() => Count--;
        void Update()
        {
            t += Time.deltaTime;
            float k = t / life;
            if (k >= 1f) { Destroy(gameObject); return; }
            float s = size * Mathf.Lerp(0.25f, 1f, k);
            transform.localScale = new Vector3(s, s, 1f);
            sr.color = new Color(0.62f, 0.82f, 0.9f, 0.45f * (1f - k));
        }
    }

    // 二阶段踩踏起手时，以青光和电弧标示即将通电的水面。通电后换蓝白。所有标记都在角色下面。
    internal sealed class WaterWarning
    {
        const int W = 224, H = 128, Ppu = 16, Step = 8, Cols = W / Step + 1;
        static readonly Color32 Cyan = new Color32(33, 248, 226, 242);
        static readonly Color32 Ice = new Color32(151, 238, 255, 235);
        readonly List<(BossPool pool, bool live)> active = new List<(BossPool, bool)>(32);
        readonly Color32[] pixels = new Color32[W * H];
        readonly byte[] grid = new byte[Cols * (H / Step + 1)];
        readonly SpriteRenderer surface, feet;
        readonly Sprite waterSprite, footSprite;
        readonly AudioSource chime;
        const float ToneGap = .20f;
        float lastWind = -1f;
        int tones;
        Vector2 anchor;
        float refresh;

        internal WaterWarning(Transform parent)
        {
            waterSprite = Sheet(W, H, Ppu);
            footSprite = Sheet(56, 18, 32);
            var tex = footSprite.texture;
            var ink = new Color32[tex.width * tex.height];
            // 双侧像素闪电，中央留空。暗边让亮水面上的小标也能辨认。
            string[] bolt = { "   ### ", "  ###  ", "  ###  ", " ###   ", "###    ", "#######",
                              "#######", "   ### ", "  ###  ", "  ##   ", " ##    ", " #     " };
            for (int pass = 0; pass <= 1; pass++)
            for (int y = 0; y < bolt.Length; y++)
            for (int x = 0; x < bolt[y].Length; x++)
            {
                if (bolt[y][x] != '#') continue;
                int pad = 1 - pass;
                var c = pass == 0 ? new Color32(14, 21, 33, 224) : new Color32(255, 255, 255, 255);
                for (int j = -pad; j <= pad; j++)
                for (int i = -pad; i <= pad; i++)
                {
                    int k = (14 - y + j) * tex.width + x + 5 + i;
                    ink[k] = ink[k + 39] = c;
                }
            }
            tex.SetPixels32(ink);
            tex.Apply(false, true);
            surface = Sprites.Make(parent, "ChargedShore", waterSprite, Color.white, -29956, Vector2.zero);
            feet = Sprites.Make(parent, "WaterContact", footSprite, Color.white, -29955, Vector2.zero);
            chime = Sfx.WaterChime(surface.gameObject);
            Hide();
        }

        static Sprite Sheet(int w, int h, int ppu)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(.5f, .5f), ppu, 0, SpriteMeshType.FullRect);
        }

        void Silence()
        {
            if (tones != 0 && chime) chime.Stop();
            tones = 0;
        }

        // 只在本次预警起手和第二个拍点发声。不预约播放，暂停、静音或打断后不补响。
        void Signal(float age, bool selected)
        {
            bool start = age >= 0f && lastWind < 0f;
            lastWind = age;
            float gain = Sfx.Master * Sfx.UserMaster * Sfx.UserEffects;
            if (!selected || age < 0f || Menus.Blocking || Time.timeScale <= 0f || gain <= .001f ||
                !chime || !chime.isActiveAndEnabled)
            {
                Silence();
                return;
            }
            if (start && age < ToneGap)
            {
                tones = 1;
                chime.pitch = 2f;
            }
            else if (tones == 1 && age >= ToneGap)
            {
                if (age >= ToneGap * 2f) { Silence(); return; }
                tones = 2;
                chime.pitch = 2.6f;
            }
            else return;
            chime.volume = Mathf.Clamp01(gain);
            chime.Play();
        }

        internal void Show(PlayerController pl, BossEnemy boss, List<BossPool> pools)
        {
            Vector2 at = (Vector2)boss.transform.position + Vector2.up * 0.1f;
            float age = boss.isActiveAndEnabled && boss.Hp && !boss.Hp.IsDead ? boss.WaterWindAge : -1f;
            bool selected = false;
            int n = 0;
            bool changed = false;
            foreach (var p in pools)
            {
                if (!p) continue;
                bool soon = age >= 0f && p.Near(at, 7f);
                p.Preview(soon);
                if (!p.IsLive && !soon) continue;
                selected |= soon;
                if (n == active.Count)
                {
                    active.Add((p, p.IsLive));
                    changed = true;
                }
                else if (active[n].pool != p || active[n].live != p.IsLive)
                {
                    active[n] = (p, p.IsLive);
                    changed = true;
                }
                n++;
            }
            Signal(age, selected);
            if (n == 0) { Hide(); return; }
            if (n < active.Count) { active.RemoveRange(n, active.Count - n); changed = true; }

            // 脚点直接走原判定，不能从低分辨率的岸线图反查。闪移中略去，停下的第一帧恢复。
            Vector2 foot = BossPool.PlayerFoot(pl, out var physicalFoot);
            byte state = State(foot, physicalFoot);
            feet.enabled = state != 0 && !pl.IsDashing;
            // 双音带亮脚边两枚闪电与近处短纹。已经带电的蓝白标识常亮，关闭音效也保留视觉预警。
            float beat = age >= ToneGap ? age - ToneGap : age;
            float glint = selected ? 1f - Mathf.SmoothStep(0f, 1f, beat / .16f) : 0f;
            feet.color = state == 2 ? (Color)Ice : Color.Lerp(Cyan, new Color32(222, 255, 249, 255), glint);
            feet.transform.position = foot;

            if (!surface.enabled || (foot - anchor).sqrMagnitude > 1.5625f)
            {
                anchor = new Vector2(Mathf.Round(foot.x), Mathf.Round(foot.y));
                surface.transform.position = anchor;
                changed = true;
            }
            if (!changed && Time.time < refresh) return;
            refresh = Time.time + .1f;
            Draw(foot, glint, selected);
            surface.enabled = true;
        }

        byte State(Vector2 point, Vector2? physical = null)
        {
            byte state = 0;
            foreach (var a in active)
            {
                if (physical.HasValue ? !a.pool.Contact(point, physical.Value) : !a.pool.Contains(point)) continue;
                if (a.live) return 2;
                state = 1;
            }
            return state;
        }

        void Draw(Vector2 foot, float glint, bool selected)
        {
            System.Array.Clear(pixels, 0, pixels.Length);
            Vector2 start = anchor - new Vector2(W, H) / (2f * Ppu);
            // 只给正在预警的积水一层稳定青光。电弧复用整片水面的原网格，岸边亮线仍按湿侧细化。
            if (selected)
            {
                var glow = new Color32(8, 226, 208, 49);
                for (int y = 0; y < H; y += 2)
                for (int x = 0; x < W; x += 2)
                {
                    if (State(start + new Vector2(x + 1, y + 1) / Ppu) != 1) continue;
                    int i = y * W + x;
                    int rim = Mathf.Min(Mathf.Min(x + 1, W - x - 1), Mathf.Min(y + 1, H - y - 1));
                    glow.a = (byte)Mathf.Min(49, rim * 2);
                    pixels[i] = pixels[i + 1] = pixels[i + W] = pixels[i + W + 1] = glow;
                }
            }
            for (int y = 0; y <= H / Step; y++)
            for (int x = 0; x <= W / Step; x++)
            {
                int i = y * Cols + x;
                var p = start + new Vector2(x, y) * (Step / (float)Ppu);
                byte s = grid[i] = State(p);
                if (x > 0 && (s == 0) != (grid[i - 1] == 0)) Edge(start, p, Vector2.left, s);
                if (y > 0 && (s == 0) != (grid[i - Cols] == 0)) Edge(start, p, Vector2.down, s);
                // 在深水处也留稀疏短波纹。按世界坐标错开，不跟着脚点滑动。
                int row = Mathf.RoundToInt(p.y * 2f);
                if (s == 0 || row % 3 != 0 || (Mathf.RoundToInt(p.x * 2f) + row) % 7 != 0) continue;
                // 不追加刷新。只增强脚点三单位内、即将带电的短纹中央三个像素。
                byte crest = s == 1 && (p - foot).sqrMagnitude <= 9f ? (byte)(118 + Mathf.RoundToInt(123f * glint)) : (byte)118;
                for (int j = -3; j <= 3; j++)
                {
                    bool peak = Mathf.Abs(j) <= 1;
                    Dot(x * Step + j, y * Step + (peak ? 1 : 0), s, peak ? crest : (byte)118);
                }
                for (int j = 0; j < 4; j++) Dot(x * Step + j, y * Step - 2, s, 84);
            }
            waterSprite.texture.SetPixels32(pixels);
            waterSprite.texture.Apply(false, false);
        }

        // 仅描危险区并集的外侧，水域交叠处不画假岸。四次二分收紧到湿侧约半个像素。
        void Edge(Vector2 start, Vector2 p, Vector2 dir, byte s)
        {
            Vector2 q = p + dir * (Step / (float)Ppu);
            Vector2 wet = s == 0 ? q : p, dry = s == 0 ? p : q;
            for (int i = 0; i < 4; i++)
            {
                Vector2 m = (wet + dry) * .5f;
                if (State(m) != 0) wet = m;
                else dry = m;
            }
            byte code = State(wet);
            Vector2 uv = (wet - start) * Ppu;
            int x = Mathf.FloorToInt(uv.x), y = Mathf.FloorToInt(uv.y);
            for (int j = -2; j < 2; j++)
                Dot(x + (dir.y == 0 ? 0 : j), y + (dir.x == 0 ? 0 : j), code, 193);
        }

        void Dot(int x, int y, byte code, byte alpha)
        {
            if ((uint)x >= W || (uint)y >= H) return;
            int i = y * W + x;
            if (pixels[i].a >= alpha) return;
            Color32 c = code == 2 ? Ice : Cyan;
            c.a = alpha;
            pixels[i] = c;
        }

        internal void Hide()
        {
            Silence();
            foreach (var a in active) if (a.pool) a.pool.Preview(false);
            active.Clear();
            if (feet) feet.enabled = false;
            if (surface) surface.enabled = false;
        }

        internal void Release()
        {
            Hide();
            if (feet) Object.Destroy(feet.gameObject);
            if (surface) Object.Destroy(surface.gameObject);
            if (waterSprite) { Object.Destroy(waterSprite.texture); Object.Destroy(waterSprite); }
            if (footSprite) { Object.Destroy(footSprite.texture); Object.Destroy(footSprite); }
        }
    }
}
