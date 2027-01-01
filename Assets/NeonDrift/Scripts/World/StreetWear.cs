using System.Collections.Generic;
using UnityEngine.Rendering.Universal;
using UnityEngine;

namespace NeonDrift
{
    // 每间街区只烘一层磨损，使用独立随机序列，不改变掩体和刷怪布局。
    public sealed class StreetWear : MonoBehaviour
    {
        Sprite surface;
        // 旧检修路灯，保留原来的落脚点和画布。
        public static void Lamp(Texture2D tex)
        {
            int w=tex.width, h=tex.height;
            var p=new Color32[w*h];
            Color32 black=Sprites.Hex("090c10"), steel=Sprites.Hex("24282c"), edge=Sprites.Hex("494949"),
                rust=Sprites.Hex("603823"), copper=Sprites.Hex("95613d"), light=Sprites.Hex("ffdfa0");
            void Box(int x,int y,int a,int b,Color32 c)
            {
                for(int j=y;j<y+b;j++)
                    for(int i=x;i<x+a;i++)
                        if(i>=0 && i<w && j>=0 && j<h) p[i+j*w]=c;
            }
            void Sleeve(int y,int width,int height)
            {
                int x=61-width/2;
                Box(x,y,width,height,black);
                Box(x+1,y+1,width*2/3,height-2,steel);
                Box(x+2,y+2,1,height-3,rust);
                Box(x+1,y+height-2,width-3,1,edge);
                Box(x+2,y+height-2,width/3,1,copper);
            }
            Sleeve(6,8,131);
            Sleeve(3,17,28);
            Sleeve(1,23,7);
            Sleeve(27,20,6);
            Sleeve(34,12,4);
            Sleeve(93,12,5);
            Sleeve(129,13,9);
            Box(54,10,9,13,black);
            Box(55,11,7,10,rust);
            for(int j=0;j<3;j++) Box(56,13+3*j,5,1,black);
            for(int i=0;i<48;i++)
            {
                int x=14+i, y=116+i/3;
                Box(x,y,1,7,black);
                Box(x,y+3,1,3,steel);
                Box(x,y+6,1,1,i%9<3?rust:edge);
                if(i>21) Box(x,y-1-(i-21)*4/5,1,3,steel);
                Box(x,y+8+(i-24)*(i-24)/60,1,1,black);
            }
            Box(12,107,6,15,black);
            Box(13,111,2,8,copper);
            for(int j=0;j<8;j++)
            {
                Box(10-j,111-j,11+j*2,1,black);
                Box(11-j,111-j,6+j,1,j==2?copper:rust);
            }
            Box(1,102,29,3,black);
            Box(3,102,24,1,copper);
            Box(6,91,19,11,black);
            Box(8,93,15,9,Sprites.Hex("ca722d"));
            Box(10,95,11,7,light);
            for(int x=9;x<24;x+=6) Box(x,92,1,10,rust);
            Box(5,90,21,3,black);
            Box(6,92,13,1,copper);
            var rng=new System.Random(704);
            for(int i=0;i<450;i++)
            {
                int k=rng.Next(p.Length);
                if(p[k].a>0 && k/w<90) p[k]=rng.Next(3)==0?rust:edge;
            }
            tex.SetPixels32(p);
            tex.Apply(false);
        }
        void OnDestroy()
        {
            if (surface == null) return;
            Destroy(surface.texture);
            Destroy(surface);
        }

        public static void Build(Transform parent, int bx, int by, int w, int h, int seed)
        {
            StreetRain.For(parent)?.FloorReady();
            var rng = new System.Random(seed * 491 + w * 31 + h);
            int width = (w+h)*32, height = width/2;
            var pixels = new Color32[width*height];
            Color32 seam = new Color32(2,5,9,162), rim = new Color32(78,83,86,46);
            Color32 paint = new Color32(144,105,56,94), tar = new Color32(6,9,13,157);
            // 以俯视地面像素为单位，投影成 2:1 菱形。
            void Dot(int x, int y, Color32 c)
            {
                if (x<1 || y<1 || x>=w*32-1 || y>=h*32-1) return;
                int at = (height-1-(x+y)/2)*width + h*32+x-y;
                pixels[at] = c;
                pixels[at+1] = c;
            }
            void Strip(int x,int y,int length,int depth,bool turn,Color32 c,int wear)
            {
                int gap=0;
                for(int u=0;u<length;u++)
                {
                    if(wear>0 && rng.Next(100)<wear) gap=rng.Next(1,wear+1);
                    if(gap-->0) continue;
                    for(int v=0;v<depth;v++)
                    {
                        if(wear>0 && rng.Next(100)<wear*3) continue;
                        Dot(x+(turn?v:u), y+(turn?u:v), c);
                    }
                }
            }
            int X=w*32, Y=h*32;
            for(int side=0;side<2;side++)
            {
                bool turn=side==1;
                int len=turn?Y:X;
                for(int i=0;i<len;i++)
                {
                    int damp = 9 + (int)(Mathf.PerlinNoise(i*.035f,seed+side)*36);
                    for(int j=0;j<damp;j++)
                        Dot(turn?j:i,turn?i:j,new Color32(4,8,10,(byte)rng.Next(60,162)));
                }
                for(int i=12;i<len-42;i+=rng.Next(48,85))
                {
                    int x=turn?19:i, y=turn?i:19;
                    Strip(x,y,39,12,turn,tar,0);
                    Strip(x,y,39,1,turn,rim,1);
                    for(int k=2;k<38;k+=4) Strip(x+(turn?1:k),y+(turn?k:1),10,1,!turn,rim,1);
                }
                for(int i=66;i<len-55;i+=rng.Next(89,139))
                {
                    Strip(turn?1:i,turn?i:1,(turn?X:Y)-2,2,!turn,seam,2);
                    Strip(turn?1:i+2,turn?i+2:1,(turn?X:Y)-2,1,!turn,rim,5);
                }
                // 前沿残留的卸货区标线
                for(int i=37;i<len-75;i+=92)
                {
                    int x=turn?X-52:i,y=turn?i:Y-52;
                    Strip(x,y,67,4,turn,paint,9);
                    Strip(x+(turn?8:0),y+(turn?0:8),67,2,turn,paint,11);
                }
            }
            for(int i=0;i<w*h/42;i++)
            {
                int x=rng.Next(44,X-110), y=rng.Next(44,Y-110);
                int a=rng.Next(34,99),b=rng.Next(21,63);
                var fill = i%2==0?tar:new Color32(48,52,58,43);
                for(int j=0;j<b;j++)
                    Strip(x+rng.Next(-3,4),y+j,a+rng.Next(-4,5),1,false,fill,7);
                Strip(x,y,a,2,false,seam,5);
                Strip(x,y+b,a,1,false,rim,5);
                Strip(x,y,b,2,true,seam,4);
                Strip(x+a,y,b,1,true,rim,4);
            }
            void Split(int x,int y,int dx,int dy,int len)
            {
                for(int i=0;i<len;i++)
                {
                    if(i%6==0) {dx=Mathf.Clamp(dx+rng.Next(-1,2),-1,1);dy=dy==0?1:dy;}
                    if(i==len/2 && len>25) Split(x,y,dy,-dx,len/3);
                    x+=dx; y+=dy;
                    if(rng.Next(4)==0) x+=rng.Next(-1,2);
                    Dot(x,y,seam);
                    if(rng.Next(3)==0) Dot(x+2,y,rim);
                }
            }
            for(int i=0;i<w*h/10;i++)
                Split(rng.Next(X),rng.Next(Y),rng.Next(-1,2),rng.Next(2)==0?1:-1,rng.Next(16,87));

            var tex = new Texture2D(width,height,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            var sprite=Sprite.Create(tex,new Rect(0,0,width,height),Vector2.one*.5f,32,0,SpriteMeshType.FullRect);
            var sr=Sprites.Make(parent,"Street wear",sprite,Color.white,-29993,Iso.W(bx+w*.5f,by+h*.5f));
            sr.gameObject.AddComponent<StreetWear>().surface=sprite;

            void Scrap(string name, float x,float y,bool flip,float opacity)
            {
                var e=Props.Find("bossarena",name);
                if(e==null) return;
                var s=Sprites.Make(parent,name,e.sprite,new Color(.72f,.73f,.78f,opacity),-29989,Iso.W(bx+x,by+y));
                s.flipX=flip;
            }
            for(int i=0;i<6;i++)
            {
                float x=(i%3+.5f)*w/3, y=(i/3+.5f)*h/2+rng.Next(-2,3);
                Scrap(i%3==0?"age_oil":"wet_slab_cracked",x,y,rng.Next(2)==0,.82f);
            }
            for(int k=3;k<h-2;k+=6)
            {
                Scrap("age_scale",.15f,k,true,.9f);
                Scrap("age_litter",1.3f,k+.6f,true,.78f);
            }
            for(int k=3;k<w-2;k+=7) Scrap("wet_slab_grate",k,1.3f,false,.8f);
        }
    }

    /// <summary>街区共用一组地面雨环。灯随房间销毁，点采样遮罩由同一份灯牌素材复用。</summary>
    internal sealed class StreetRain : MonoBehaviour
    {
        const int Frames = 6, PoolSize = 14;
        static Sprite lampMask;
        public static Sprite LampMask => lampMask ? lampMask : (lampMask = Trace(null));
        static Sprite[] rings;

        RoomDirector room;
        bool floorReady;
        System.Random random;
        float nextTick, dropTime;
        int cursor;

        sealed class Reflection
        {
            public SpriteRenderer floor, source;
            public Sprite clipped;
            public Light2D light;
            public bool followsGlow, followsLight;
            public float initialAlpha, initialPower, brightness;
            public Color hue;
            public Vector2 center;
        }

        sealed class Drop
        {
            public SpriteRenderer sr;
            public Reflection reflected;
            public float start, duration;
            public int size, frame;
        }

        struct Basin { public Vector2 center, span; public ShockPuddle shock; }
        readonly List<Reflection> reflections = new List<Reflection>();
        readonly List<Reflection> bands = new List<Reflection>();
        readonly List<Basin> basins = new List<Basin>();
        readonly Drop[] drops = new Drop[PoolSize];

        public static StreetRain For(Transform parent)
        {
            if (!parent) return null;
            var r = parent.GetComponent<RoomDirector>();
            if (!r || (r.Kind != RoomKind.Combat && r.Kind != RoomKind.Event)) return null;
            var rain = parent.GetComponent<StreetRain>();
            if (!rain)
            {
                rain = parent.gameObject.AddComponent<StreetRain>();
                rain.room = r;
            }
            return rain;
        }

        // 路灯挂在房间下，低招牌门灯挂在房屋下。只在生成时匹配一次，避免串到邻近招牌或弹道灯。
        static Light2D At(Transform parent, Vector2 at)
        {
            if (!parent) return null;
            for (int i = parent.childCount - 1; i >= 0; --i)
            {
                var t = parent.GetChild(i);
                if (((Vector2)t.position - at).sqrMagnitude > .0001f) continue;
                var l = t.GetComponent<Light2D>();
                if (l) return l;
            }
            return null;
        }

        public void BindLamp(SpriteRenderer floor, Vector2 lightAt)
        {
            Link(floor, null, At(transform, lightAt), floor.color, floor.transform.position, true);
        }

        public void BindGlow(SpriteRenderer floor, SpriteRenderer source, Glow.Info info, bool sign, Vector2 axis)
        {
            var house = sign && source ? source.GetComponentInParent<Occluder>() : null;
            var light = house ? At(house.transform, axis) : null;
            Color tint = info.colors.Count > 0 ? info.colors[0] : Color.white;
            Vector2 center = house ? Glow.SeatSign(floor, room, house.transform) : (Vector2)floor.transform.position;
            Link(floor, source, light, tint, center, sign);
        }

        void Link(SpriteRenderer floor, SpriteRenderer source, Light2D light, Color tint, Vector2 center, bool band)
        {
            var image = new Reflection
            {
                floor = floor, source = source, light = light,
                followsGlow = source != null, followsLight = light != null,
                initialAlpha = floor.color.a, initialPower = light ? Mathf.Max(.001f, light.intensity) : 1f,
                brightness = 1f, hue = tint, center = center
            };
            reflections.Add(image);
            if (floorReady) Fit(image);
            if (band) bands.Add(image);
        }

        // 后墙进深在 PlaceBuildings 的末尾才确定。四块地面铺完后立刻收边，避免换房首帧闪到平台外。
        public void FloorReady()
        {
            if (floorReady) return;
            floorReady = true;
            foreach (var image in reflections) Fit(image);
        }

        void Fit(Reflection image)
        {
            if (!image.floor) return;
            image.clipped = Glow.FitToStreet(image.floor, room);
            if (image.clipped) image.floor.sprite = image.clipped;
        }

        void OnDestroy()
        {
            foreach (var image in reflections)
                if (image.clipped)
                {
                    Destroy(image.clipped.texture);
                    Destroy(image.clipped);
                }
        }

        // 两面墙上的长灯牌斜率相反。按左右半幅发光重心削弱斜度，短竖牌保留原形。
        static float Slant(Color32[] pixels, int width)
        {
            if (width < 50) return 0f;
            int left = 0, right = 0;
            float ly = 0f, ry = 0f;
            for (int i = 0; i < pixels.Length; ++i)
            {
                if (pixels[i].a == 0) continue;
                if (i % width < width / 2) { ly += i / width; ++left; }
                else { ry += i / width; ++right; }
            }
            if (left == 0 || right == 0) return 0f;
            return Mathf.Clamp((ry / right - ly / left) * 2f / width, -.55f, .55f);
        }

        /// <summary>低招牌用原发光像素，路灯用集中灯芯。横向断纹分层，保留原材质的动态逐行折射。</summary>
        public static Sprite Trace(Sprite sign)
        {
            bool isSign = sign != null;
            int sw = isSign ? sign.texture.width : 0, sh = isSign ? sign.texture.height : 0;
            int w = sign ? Mathf.Max(44, sw + 24) : 112;
            int h = sign ? Mathf.Clamp(sh + 42, 80, 120) : 106;
            Color32[] src = sign ? sign.texture.GetPixels32() : null;
            var dst = new Color32[w * h];
            var rng = new System.Random(812 + sw * 47 + sh);
            float slope = isSign ? Slant(src, sw) : 0f;
            float broad = Mathf.Clamp01((sw - 40f) / 35f);
            float phase = (slope < 0f ? 31.7f : 7.3f) + sw * .17f;
            for (int y = 0; y < h; ++y)
            {
                float v = (y + .5f) / h;
                float grain = (float)rng.NextDouble();
                int sway = Mathf.RoundToInt(2.4f * Mathf.Sin(y * .31f) + 1.4f * Mathf.Sin(y * .79f)) + rng.Next(-2, 3);
                float taper = Mathf.Clamp01(v * 12f) * Mathf.Clamp01((1f - v) * 5f);
                float row = (.5f + (v - .5f) * (1f - .24f * broad)) * sh + rng.Next(-1, 2);
                int stretch = grain > .80f ? 3 : 1;
                for (int x = 0; x < w; x++)
                {
                    int u = x - w / 2 + sway;
                    if (!isSign)
                    {
                        float a = u / 52f, b = 2f * v - 1f;
                        float pool = Mathf.Clamp01(1f - a * a - b * b);
                        float beam = Mathf.Clamp01(1f - Mathf.Abs(u) / (6f + 6f * grain + stretch * 3f) - .85f * b * b);
                        float glint = grain > .82f && (u + 65) % 13 < 9 ? .27f * pool * pool : 0f;
                        dst[y*w+x] = new Color(1f, 1f, 1f, .095f * pool * pool + .76f * grain * beam + glint);
                        continue;
                    }
                    int sx = u + sw / 2;
                    // 倒影落在不连续的湿斑内。沿列改变取样深度，留下短小的横向高光和暗水隙。
                    float wet = Mathf.PerlinNoise(phase + x * .057f, y * .041f + 2.8f);
                    int sy = Mathf.FloorToInt(row + slope * u * .77f + (wet - .5f) * 11f * broad);
                    if (sy < 0 || sy >= sh) continue;
                    Vector3 hue = Vector3.zero;
                    float weight = 0f;
                    // 累积预乘颜色，透明像素不会把光边采成黑边。少量长划痕拉开相邻亮行。
                    for (int k = -3; k <= 3; k++)
                    {
                        int px = sx + k * stretch;
                        if (px < 0 || px >= sw) continue;
                        var c = src[sy * sw + px];
                        float gain = (k == 0 ? .50f : Mathf.Abs(k) == 1 ? .17f : .07f) * c.a / 255f;
                        hue += new Vector3(c.r, c.g, c.b) * gain;
                        weight += gain;
                    }
                    if (weight <= .001f) continue;
                    hue /= weight * 255f;
                    float alpha = taper * (.39f + .86f * grain) * Mathf.Sqrt(weight);
                    float poolGlow = Mathf.SmoothStep(.09f, 1.2f, (wet - .29f) * 2.45f);
                    float edge = Mathf.SmoothStep(1f, .2f, (Mathf.Abs(u) / (float)sw - .24f) * 3.9f);
                    alpha *= Mathf.Lerp(.86f, poolGlow * edge, .34f + .66f * broad);
                    if (grain < .2f) alpha *= .42f;
                    if (wet > .56f && grain > .82f) hue = Vector3.Lerp(hue, Vector3.one, .19f);
                    dst[y*w+x] = new Color(hue.x, hue.y, hue.z, Mathf.Clamp01(alpha));
                }
            }
            var tex = Texture(w, h, dst, true);  // 近护栏的实例需要读回共享遮罩，按各自的斜边渐隐
            return Sprite.Create(tex, new Rect(0, 0, w, h), sign ? new Vector2(.5f, 0f) : Vector2.one * .5f,
                                 Sprites.PPU, 0, SpriteMeshType.FullRect);
        }

        static Texture2D Texture(int w, int h, Color32[] pixels, bool readable = false)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(pixels);
            tex.Apply(false, !readable);
            return tex;
        }

        // 两种尺寸共用一张 12 帧小图集。落点亮一下，前沿短弧向外扩，后方留一条更淡的回波。
        static Sprite[] BakeRings()
        {
            const int w = 28, h = 16, width = w * Frames;
            var pixels = new Color32[width * h * 2];
            for (int size = 0; size < 2; size++)
            for (int f = 0; f < Frames; f++)
            {
                float radius = 1.2f + f * (size == 0 ? 1.18f : 2.08f);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x + .5f - w * .5f, v = y + .5f - h * .5f;
                    float d = Mathf.Sqrt(u * u + 4f * v * v);
                    float a = Mathf.Clamp01(1.22f - Mathf.Abs(d - radius)) * (v < 0f ? .76f : .45f);
                    if (f >= 2 && size == 1 && v < 0f)
                        a += .24f * Mathf.Clamp01(1f - Mathf.Abs(d - radius + 3f));
                    if ((x * 11 + y * 5 + f) % 13 < 3) a *= .21f;
                    if (f <= 1 && Mathf.Abs(u) < 1f && v >= 0f && v < 2f + size) a = f == 0 ? .98f : .46f;
                    if (f == 1 && v > 1f && v < 2f && Mathf.Abs(u) > 2f && Mathf.Abs(u) < 3f) a = .63f;
                    float fade = 1f - .15f * f;
                    pixels[(size * h + y) * width + f * w + x] = new Color(1f, 1f, 1f, a * fade);
                }
            }
            var tex = Texture(width, h * 2, pixels);
            var frames = new Sprite[Frames * 2];
            for (int i = 0; i < frames.Length; ++i)
                frames[i] = Sprite.Create(tex, new Rect((i % Frames) * w, (i / Frames) * h, w, h),
                                         Vector2.one * .5f, Sprites.PPU, 0, SpriteMeshType.FullRect);
            return frames;
        }

        void Start()
        {
            // 房间已生成。只收集本街区内的普通水贴花与电箱积水，不扫角色和动态特效。
            random = new System.Random(1843 + room.Index * 17 + room.gx * 31 + room.gy);
            foreach (Transform child in transform)
            {
                if (child.name != "puddle1" && child.name != "puddle2" && child.name != "Puddle") continue;
                var decal = child.GetComponent<SpriteRenderer>();
                if (decal) basins.Add(new Basin { center = decal.bounds.center, span = (Vector2)decal.bounds.extents * .58f });
            }
            foreach (var sp in ShockPuddle.All)
                if (sp && sp.transform.parent == transform)
                    basins.Add(new Basin { center = sp.transform.position, span = new Vector2(1.15f, .52f), shock = sp });

            if (rings == null || !rings[0]) rings = BakeRings();
            for (int i = 0; i < drops.Length; i++)
            {
                var sr = Sprites.Make(transform, "Street ripple", rings[0], Color.white, -29968, Vector2.zero);
                sr.enabled = false;
                drops[i] = new Drop { sr = sr };
            }
        }

        float Noise() => (float)random.NextDouble();
        Vector2 Offset(Vector2 span)
        {
            float a = Noise() * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(a) * span.x, Mathf.Sin(a) * span.y) * Mathf.Sqrt(Noise());
        }

        void DropAt(float now)
        {
            int pick = random.Next(10);
            Reflection reflected = null;
            Vector2 at;
            int size = 1;
            if (pick < 4 && basins.Count > 0)
            {
                var pool = basins[random.Next(basins.Count)];
                at = pool.center + Offset(pool.span);
                if (pool.shock && (!pool.shock.CanHack || !pool.shock.Inside(at))) return;
            }
            else if (pick < 8 && bands.Count > 0)
            {
                reflected = bands[random.Next(bands.Count)];
                if (reflected.brightness < .2f) return;
                at = reflected.center + Offset(new Vector2(.76f, .84f));
            }
            else
            {
                size = 0;
                at = Iso.W(room.bx + Noise() * room.gx, room.by + Noise() * room.gy);
            }
            if (!room.Contains(at, .66f)) return;
            var drop = drops[cursor++ % PoolSize];
            drop.size = size;
            drop.reflected = reflected;
            drop.frame = -1;
            drop.start = now;
            drop.duration = (size == 0 ? .24f : .32f) + .08f * Noise();
            drop.sr.transform.position = new Vector2(Mathf.Round(at.x * Sprites.PPU), Mathf.Round(at.y * Sprites.PPU)) / Sprites.PPU;
            drop.sr.enabled = true;
        }

        void LateUpdate()
        {
            if (random == null) return;     // 转场若发生在本帧 Update 之后，等待 Start 建好雨环池
            // 先读当前光源，再写倒影透明度。遮挡、灭灯、火桶衰减都只算一次。
            foreach (var image in reflections)
            {
                if (!image.floor) continue;
                float k = 1f;
                if (image.followsGlow)
                    k = image.source && image.source.enabled && image.source.gameObject.activeInHierarchy ? image.source.color.a : 0f;
                if (image.followsLight)
                    k *= image.light && image.light.isActiveAndEnabled ? Mathf.Clamp01(image.light.intensity / image.initialPower) : 0f;
                image.brightness = k;
                Color c = image.floor.color;
                float alpha = image.initialAlpha * k;
                if (Mathf.Abs(c.a - alpha) > .001f) { c.a = alpha; image.floor.color = c; }
            }

            float now = Time.time;
            if (now < nextTick || Time.deltaTime <= 0f) return;
            nextTick = now + 1f / 30f;
            if (dropTime <= now)
            {
                DropAt(now);
                dropTime = now + .034f + .012f * Noise();
            }
            foreach (var d in drops)
            {
                if (!d.sr.enabled) continue;
                int f = Mathf.FloorToInt((now - d.start) * Frames / d.duration);
                if (f >= Frames) { d.sr.enabled = false; continue; }
                if (f == d.frame) continue;
                d.frame = f;
                d.sr.sprite = rings[Frames * d.size + f];
                Color c = new Color(.49f, .68f, .77f);
                if (d.reflected != null) c = Color.Lerp(c, d.reflected.hue, .69f * d.reflected.brightness);
                c.a = d.size == 0 ? .27f : .39f;
                d.sr.color = c;
            }
        }
    }
}
