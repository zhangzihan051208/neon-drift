using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>平台构件按 32 PPU 绘制。每格水平 32 像素、落差 16 像素，两侧镜像共用纹理。</summary>
    static class EdgeArt
    {
        static readonly Dictionary<int,Sprite> cache=new Dictionary<int,Sprite>();
        // 左侧受旧钠灯照射，湿钢呈冷灰；锈红只留在积水和焊口处。
        static readonly Color32[] pal=System.Array.ConvertAll(
            "000000 090d12 111820 1b242c 29323a 40464a 646663 968266 271d1b 402b24 63402c 875332 af7940 d4a665 262b22 414536 171616 353132 53443c 725843".Split(' '),
            x=>(Color32)Sprites.Hex(x));

        sealed class Canvas
        {
            readonly int w,h;
            readonly Color32[] pixels;
            public Canvas(int width,int height){w=width;h=height;pixels=new Color32[w*h];}
            public void Dot(int x,int y,int c)
            {
                if(x>=0 && x<w && y>=0 && y<h)pixels[(h-1-y)*w+x]=pal[c];
            }
            public void Block(int x,int y,int width,int height,int c)
            {
                for(int i=0;i<width;i++)for(int j=0;j<height;j++)Dot(x+i,y+j,c);
            }
            public Sprite FinishFaded(int x,int y)
            {
                for(int j=0;j<h;j++)
                for(int i=0;i<w;i++)
                {
                    int k=j*w+i;
                    pixels[k].a=(byte)(pixels[k].a*Mathf.SmoothStep(0,1,(j-22f)/120f));
                }
                return Finish(x,y);
            }
            public Sprite Finish(int x,int y)
            {
                var tex=new Texture2D(w,h,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                tex.SetPixels32(pixels);tex.Apply(false,true);
                return Sprite.Create(tex,new Rect(0,0,w,h),new Vector2(x/(float)w,1-y/(float)h),32,0,SpriteMeshType.FullRect);
            }
        }

        public static Sprite Rail(int variant)
        {
            if(cache.TryGetValue(variant,out var sp))return sp;
            var c=new Canvas(40,52);
            var rng=new System.Random(481+variant);
            bool bent=variant==3 || variant==9;
            for(int u=0;u<32;u++)
            {
                int x=u+4, floor=30+u/2;
                int bend=bent ? Mathf.RoundToInt(5*Mathf.Sin(u*Mathf.PI/32)) : 0;
                // 踢脚边、下横档、扶手。断口只留在上横档。
                c.Block(x,floor-3,1,3,2);
                c.Dot(x,floor-3,rng.Next(6)==0?9:5);
                int y=floor-13+bend/2;
                c.Block(x,y,1,3,1);
                c.Dot(x,y,rng.Next(7)==0?10:5);
                c.Dot(x,y+1,variant%2==0?17:9);
                if(variant==6 && u>11 && u<24)continue;
                y=floor-25+bend;
                c.Block(x,y,1,5,1);
                int rust=(int)(Mathf.PerlinNoise(u*.25f,variant+.34f)*10);
                bool paint=variant==4 && u>=6 && u<28 && (u/4)%2==0;
                c.Dot(x,y,paint?13:rust>6?11:rng.Next(5)==0?6:7);
                c.Dot(x,y+1,paint?12:rust>5?10:18);
                c.Dot(x,y+2,paint?10:rust>5?9:17);
                c.Dot(x,y+3,rng.Next(8)==0?10:2);
            }
            if(variant==2 || variant==8)
            {
                // 残留的松弛绝缘线只搭在个别栏段。
                for(int x=0;x<32;x++)
                {
                    int y=9+x/2+Mathf.RoundToInt(13*Mathf.Sin(x*.09817f));
                    c.Block(4+x,y,1,2,1);
                    if(x<8)c.Dot(4+x,y,9);
                }
            }
            for(int x=-4;x<=4;x++)
            {
                int y=29+Mathf.Abs(x)/2;
                c.Block(x+4,y-2,1,4,2);
                c.Dot(x+4,y-2,6);
            }
            c.Block(2,4,5,26,1);
            c.Block(3,4,3,25,4);
            c.Block(3,5,1,23,variant%3==0?10:6);
            c.Block(1,3,6,3,3);
            c.Block(1,3,5,1,7);
            foreach(int y in new[]{7,18,26})
            {
                c.Block(1,y,7,3,2);
                c.Block(1,y,6,1,variant%3==1?10:5);
                c.Dot(3,y+1,7);
            }
            c.Dot(1,29,7);c.Dot(7,29,6);
            return cache[variant]=c.Finish(4,30);
        }

        public static Sprite Fascia(int variant)
        {
            int key=100+variant;
            if(cache.TryGetValue(key,out var sp))return sp;
            var c=new Canvas(32,64);
            var rng=new System.Random(707+variant);
            for(int x=0;x<32;x++)
            {
                int top=x/2;
                float seep=Mathf.PerlinNoise(.31f*x,variant+.36f);
                for(int z=0;z<39;z++)
                {
                    float n=Mathf.PerlinNoise(x*.21f,z*.12f+variant*3.1f);
                    int col=z>31?2:n>.58f?4:3;
                    if(z>16 && z<14+seep*23)col=seep>.7f?8:2;
                    if(z>30 && n>.58f)col=14;
                    if(x==0 && variant%3==0)col=1;
                    if(rng.Next(25)==0)col=2;
                    if(z<4)col=z==0?6:z==3?1:4;
                    if(z>=36+(int)(seep*3))col=1;
                    c.Dot(x,top+z,col);
                }
                // 水平铸铁总管的暗面、反光和锈蚀，夹箍跨过整根管。
                int y=top+7;
                c.Block(x,y+1,1,11,1);
                c.Dot(x,y,3);
                c.Dot(x,y+1,seep>.64f?11:6);
                c.Dot(x,y+2,seep>.6f?10:18);
                c.Block(x,y+3,1,3,seep>.52f?9:17);
                c.Block(x,y+6,1,2,seep>.68f?8:2);
                int joint=variant%2==0?9:23;
                if(x>=joint && x<joint+5)
                {
                    c.Block(x,y-2,1,14,x==joint+4?1:4);
                    c.Dot(x,y-2,6);
                    c.Block(x,y+6,1,4,2);
                    if(x==joint+1){c.Block(x,y,1,6,6);c.Dot(x,y+9,7);}
                }
            }
            return cache[key]=c.Finish(0,0);
        }

        public static Sprite EndPost()
        {
            if(cache.TryGetValue(201,out var sp))return sp;
            var c=new Canvas(16,36);
            c.Block(2,27,12,5,1);
            c.Block(3,27,10,2,5);
            c.Block(4,3,8,27,1);
            c.Block(5,3,5,25,4);
            c.Block(5,3,2,25,18);
            foreach(int y in new[]{3,12,23})
            {
                c.Block(3,y,10,4,2);
                c.Block(3,y,9,1,6);
                c.Dot(5,y+2,7);c.Dot(10,y+2,6);
            }
            c.Block(4,2,8,1,7);
            c.Block(5,8,5,2,11);
            return cache[201]=c.Finish(8,30);
        }

        public static Sprite Support(int variant)
        {
            int key=210+variant;
            if(cache.TryGetValue(key,out var sp))return sp;
            var c=new Canvas(88,202);
            // 阴暗的承重墩、斜撑和防腐钢套，底部逐渐没入雨雾。
            int radius=variant%2==0?15:18;
            for(int y=0;y<180;y++)
            for(int x=-radius;x<=radius;x++)
            {
                float salt=Mathf.PerlinNoise((x+21)*.24f,y*.085f+variant*9);
                int shade=x<0?3:2;
                if(salt<.38f)shade--;
                if(salt>.68f && x<0)shade=4;
                if(x==-radius || x==radius || y<13)shade=1;
                if(y>42 && y<55)shade=y==43?5:y<46?17:1;
                if(y==47 && (x+radius)%7==2)shade=18;
                if(y>89 && shade>1)shade--;
                if(y>130+salt*29)shade=1;
                c.Dot(44+x,y-Mathf.Abs(x)/2,shade);
            }
            for(int y=0;y<34;y++)
            {
                int x=39-y*3/4;
                c.Block(44-x,y,7,1,2);
                c.Dot(44-x,y,4);
                c.Block(38+x,y,7,1,1);
                c.Dot(38+x,y,3);
            }
            if(variant%3==0)
            {
                c.Block(34,12,3,105,1);
                c.Block(34,12,1,95,9);
                for(int y=25;y<103;y+=24)c.Block(33,y,5,2,4);
            }
            var sprite=c.FinishFaded(44,0);
            return cache[key]=sprite;
        }

        public static Sprite Gutter(bool grate)
        {
            int key=grate?230:231;
            if(cache.TryGetValue(key,out var sp))return sp;
            var c=new Canvas(32,36);
            for(int x=0;x<32;x++)
            {
                int y=x/2+2;
                c.Block(x,y,1,8,1);
                c.Dot(x,y,4);
                c.Dot(x,y+7,3);
                for(int j=1;j<=6;j++)
                    if(grate && (x+j)%5<2)c.Dot(x,y+j,j==1?6:17);
                    else if(!grate && (x+j*7)%17==2)c.Dot(x,y+j,3);
            }
            return cache[key]=c.Finish(0,19);
        }

        public static Sprite Outlet(int length,bool large,int variant)
        {
            int key=1000+length*16+variant+(large?8:0);
            if(cache.TryGetValue(key,out var sp))return sp;
            int r=large?7:5,mid=17;
            var c=new Canvas(36,length+28);
            var rng=new System.Random(key);
            for(int j=0;j<=length;j++)
            {
                int y=j+4;
                bool ring=j<6 || j==length/2 || j==length/2+1 || j==length/2+2;
                int radius=ring?r+2:r;
                for(int x=-radius;x<=radius;x++)
                {
                    float k=(float)x/radius;
                    int col=k<-.85f?1:k<-.5f?6:k<-.22f?18:k<.27f?17:k<.7f?2:1;
                    if(Mathf.PerlinNoise(x*.28f+15,j*.12f+variant)>.58f)col=k<0?10:8;
                    if(ring)col=j==0||j==length/2?6:j==5||j==length/2+2?1:k<-.35f?5:3;
                    if(ring && (j==2 || j==length/2+1) && Mathf.Abs(x)==radius-2)col=7;
                    if(rng.Next(39)==0)col=9;
                    c.Dot(mid+x,y,col);
                }
            }
            for(int y=0;y<6;y++)for(int j=-r-2;j<=r+2;j++)for(int x=-r-2;x<=r+2;x++)
            {
                float d=(x*x*1.35f+j*j)/((r+2f)*(r+2f));
                if(d>1)continue;
                int col=j<-4?6:j<0?18:2;
                if(y==5)col=d<.43f?1:d<.59f?8:d>.89f?2:j<0?11:9;
                c.Dot(mid+x+y,length+4+j+y,col);
            }
            for(int x=-1;x<=1;x++)c.Dot(mid+5+x,length+8-r,7);
            c.Block(mid+4-r/2,length+9+r,1,2+variant,15);
            return cache[key]=c.Finish(mid,8);
        }
    }
}
