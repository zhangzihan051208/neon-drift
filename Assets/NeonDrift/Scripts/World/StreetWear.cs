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
}
