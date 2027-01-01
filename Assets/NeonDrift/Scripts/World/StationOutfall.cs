using UnityEngine;

namespace NeonDrift
{
    /// <summary>明渠末端收入地下箱涵，穿过平台侧壁后自由落水。只画水工设施，水域判定归 BossPool。</summary>
    public sealed class StationOutfall : MonoBehaviour
    {
        const float End = RoomDirector.ChannelX1, Start = RoomDirector.ChannelX0;
        const float Center = (RoomDirector.ChannelY0+RoomDirector.ChannelY1)*.5f;
        readonly SpriteRenderer[] streaks = new SpriteRenderer[68], spray = new SpriteRenderer[48];
        Vector2 start, mouth;
        float age;
        Texture2D iron;
        Sprite lip;
        readonly SpriteRenderer[] mist=new SpriteRenderer[18];
        Sprite foam, haze;

        SpriteRenderer Draw(string label, Sprite sprite, Vector2 pos, int order)
        {
            var sr=new GameObject(label).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform,false);
            sr.transform.position=pos;
            sr.sprite=sprite;
            sr.sharedMaterial=Sprites.Unlit;
            sr.sortingOrder=order;
            return sr;
        }

        public void Build(int bx,int by)
        {
            Vector2 W(float x,float y) => Iso.W(bx+x,by+y);
            start=W(Start,Center);
            gameObject.AddComponent<ChannelSurface>().Build(start);
            foam=Cloud(32,9,true);
            haze=Cloud(58,42,false);
            float edge=GetComponentInParent<RoomDirector>().gx;
            // 检修板与地面齐平，断面收窄，地面上没有横跨通道的障碍物。
            void Plate(float a,float b,float w,string tint,int order)
            {
                Iso.Poly(transform,"Culvert",new[]{W(a,Center-w),W(b,Center-w),W(b,Center+w),W(a,Center+w)},Sprites.Hex(tint),order);
            }
            Plate(End-1,End+.16f,1.3f,"0b1014",-29984);
            for(int i=0;i<7;i++)
                Plate(End-.94f+i*.145f,End-.89f+i*.145f,1.3f,"48372d",-29983);
            Plate(End,edge,.56f,"090c10",-29985);
            for(float x=End;x<edge;x+=2)
            {
                Plate(x+.06f,Mathf.Min(edge,x+2),.49f,"15191c",-29984);
                Plate(x+.07f,x+.12f,.48f,"3a3028",-29983);
                for(int side=-1;side<=1;side+=2)
                {
                    float y=Center+side*.37f;
                    Iso.Poly(transform,"Seal",new[]{W(x+.12f,y),W(x+1.98f,y),W(x+1.98f,y+.045f),W(x+.12f,y+.045f)},Sprites.Hex("282322"),-29983);
                    for(int j=0;j<2;j++)
                    {
                        var bolt=Draw("Rivet",Sprites.Box(3,2),W(x+.21f+j*1.57f,y),-29982);
                        bolt.color=Sprites.Hex("665144");
                    }
                }
            }
            var rng=new System.Random(481);
            for(int i=0;i<streaks.Length;i++)
            {
                streaks[i]=Draw("Current",foam,start,-29984);
                streaks[i].transform.localScale=Vector3.one*(.35f+.72f*(float)rng.NextDouble());
                streaks[i].transform.rotation=Quaternion.Euler(0,0,-26.565f);
            }
            mouth=W(edge,Center)+new Vector2(1.05f,-1.34f);
            Pipe();
            // 多条半透明水束组成弧形水帘，越往下流速越快，边缘逐渐散开。
            for(int k=0;k<9;k++)
            {
                float offset=(k-4)*.104f;
                float luma=.075f+.048f*Mathf.Sin(k*4.8f)+.065f*(1-Mathf.Abs(k-4)/4f);
                Color tint=new Color(luma,luma+.064f,luma+.06f,.74f);
                for(int j=0;j<12;j++)
                {
                    float t=j/12f,u=(j+1)/12f;
                    var col=tint; col.a*=1-t*t;
                    Iso.Poly(transform,"Discharge",new[]{Fall(t,offset),Fall(t,offset+.109f),Fall(u,offset+.109f),Fall(u,offset)},col,-29998);
                }
            }
            for(int i=0;i<spray.Length;i++)
                spray[i]=Draw("Spindrift",Sprites.Box(i%3==0?2:1,1+rng.Next(5)),mouth,-29997);
            for(int i=0;i<mist.Length;i++) mist[i]=Draw("Mist",haze,mouth,-29996);
            Animate();
        }

        static Sprite Cloud(int w,int h,bool bubbles)
        {
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
            for(int j=0;j<h;j++)
            for(int i=0;i<w;i++)
            {
                float x=(i+.5f)*2/w-1,y=(j+.5f)*2/h-1;
                float n=Mathf.PerlinNoise(i*.15f+7.3f,j*.23f);
                float a=Mathf.Clamp01(1-x*x-y*y+(n-.55f)*1.2f);
                if(bubbles) a*=Mathf.PerlinNoise(i*.48f,j*.71f+.33f)>.49f ? 1f:.12f;
                tex.SetPixel(i,j,new Color(1,1,1,Mathf.Floor(a*6)/6));
            }
            tex.Apply(false,true);
            return Sprite.Create(tex,new Rect(0,0,w,h),Vector2.one*.5f,32,0,SpriteMeshType.FullRect);
        }

        Vector2 Fall(float t,float offset) => mouth+new Vector2(2.15f*t+offset*(1+t*.35f),-.06f-1.08f*t-8.6f*t*t+offset*.24f);

        void Pipe()
        {
            // 逐像素绘制斜向出墙的铸铁筒，椭圆法兰和管口共用同一投影。
            iron=new Texture2D(96,96,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
            var px=new Color32[96*96];
            Color32[] ramp={Sprites.Hex("0a1014"),Sprites.Hex("181c20"),Sprites.Hex("302c2a"),Sprites.Hex("514038"),Sprites.Hex("75523a"),Sprites.Hex("0a0c0e")};
            for(int z=40;z>=0;z--)
            {
                bool flange=z>=35 || z<=5;
                int r=flange?24:20;
                for(int y=-r;y<=r;y++)
                for(int x=-r;x<=r;x++)
                {
                    float d=(x*x*1.65f+y*y)/(r*r);
                    if(d>1)continue;
                    int shade=y>13?3:y>5?2:y>-10?1:0;
                    if(flange)shade++;
                    if((x*13+y*23+z*37)%29==0)shade=1;
                    if(z==0)shade=d<.54f?5:d<.64f?1:d>.94f?0:y>0?3:2;
                    px[(37+y+z/2)*96+65+x-z]=ramp[shade];
                }
            }
            for(int j=0;j<96;j++)
            for(int i=0;i<96;i++)
            {
                int idx=j*96+i;
                if(px[idx].a==0)continue;
                float r=Mathf.Sqrt((i-65)*(i-65)*1.65f+(j-37)*(j-37));
                if(r<17.5f) continue;
                float pits=Mathf.PerlinNoise(i*.47f,j*.41f);
                float oxide=Mathf.PerlinNoise(i*.18f,j*.07f)+pits*.38f;
                Color c=px[idx];
                if(oxide>.73f)c=Color.Lerp(c,new Color(.42f,.195f,.098f),Mathf.Clamp01((oxide-.73f)*2.8f));
                if(pits<.32f)c=Color.Lerp(c,Color.black,.5f);
                if(r>22 && r<23 && j>37)c=Color.Lerp(c,new Color(.6f,.37f,.21f),.47f);
                px[idx]=c;
            }
            for(int b=0;b<10;b++)
            {
                float angle=b*Mathf.PI/5;
                int k=(37+Mathf.RoundToInt(20.5f*Mathf.Sin(angle)))*96+65+Mathf.RoundToInt(16*Mathf.Cos(angle));
                px[k]=px[k-1]=px[k+1]=px[k-96]=ramp[0];
                px[k+96]=ramp[4];
            }
            iron.SetPixels32(px);iron.Apply(false,true);
            lip=Sprite.Create(iron,new Rect(0,0,96,96),new Vector2(65/96f,37/96f),32);
            Draw("Cast iron outlet",lip,mouth,-29999);
        }

        void Update(){age+=Time.deltaTime;Animate();}
        void Animate()
        {
            for(int i=0;i<streaks.Length;i++)
            {
                float y=(i*37%67)/41f-.62f;
                float x=Mathf.Repeat(i*12.37f+age*(2.85f-Mathf.Abs(y-.18f)*1.65f),End-Start-2);
                float pull=Mathf.Clamp01((x-25)/5);
                y=(y+.09f*Mathf.Sin(x*1.6f+i))*(1-.5f*pull);
                var s=streaks[i];
                s.transform.position=start+Iso.W(1+x,y);
                s.color=new Color(.56f,.59f,.52f,(.18f+.13f*Mathf.Sin(age*3+i)+pull*.31f)*Mathf.Min(1,x));
            }
            for(int i=0;i<spray.Length;i++)
            {
                float t=Mathf.Repeat(age*(.8f+i%4*.07f)+i*.38197f,1);
                var s=spray[i];
                s.transform.position=Fall(t,.48f*Mathf.Sin(i*13.7f+age*1.8f));
                s.color=new Color(.55f,.65f,.61f,(1-t*t)*.65f);
            }
            for(int i=0;i<mist.Length;i++)
            {
                float k=Mathf.Repeat(age*(.44f+i%5*.038f)+i*.618f,1);
                var s=mist[i];
                s.transform.position=Fall(.74f+.22f*k,.32f*Mathf.Sin(i*23f)*(1+k*2))+Vector2.right*k*.55f;
                s.transform.localScale=Vector3.one*(.43f+1.13f*k);
                s.color=new Color(.48f,.57f,.54f,.115f*Mathf.Sin(k*Mathf.PI));
            }
        }
        void OnDestroy()
        {
            if(lip) Destroy(lip);
            if(iron) Destroy(iron);
            if(foam){Destroy(foam.texture);Destroy(foam);}
            if(haze){Destroy(haze.texture);Destroy(haze);}
        }
    }
}
