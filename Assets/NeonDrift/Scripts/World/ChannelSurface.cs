using UnityEngine;

namespace NeonDrift
{
    // 固定的剥蚀轮廓和流动的泥沙分层，电弧由 BossPool 单独叠加。
    public sealed class ChannelSurface : MonoBehaviour
    {
        // 等距投影最左端在 -2.50，最右端在 34.50，纵向需要 -17.25 到 1.25。
        // 四周各多绘一个世界单位，原来的范围会在尖角处露出平色底网格。
        const int W=608,H=320;
        const float span=RoomDirector.ChannelX1-RoomDirector.ChannelX0;
        Texture2D texture;
        Sprite sprite;
        Color32[] pixels=new Color32[W*H];
        readonly byte[] mud=new byte[512*64];
        struct Sample { public int pixel, u, v, speed; public float bank; }
        Sample[] wet;
        float age, next;
        static float N(float x,float y) => Mathf.PerlinNoise(x+43.2f,y+27.1f);
        public void Build(Vector2 start)
        {
            // 一个采样点覆盖两个环境像素。静态区域只绘一次。
            Vector2 origin=start+new Vector2(-3,-18);
            var samples=new System.Collections.Generic.List<Sample>(24000);
            for(int j=0;j<H;j++)
            for(int i=0;i<W;i++)
            {
                Vector2 uv=Iso.Tile(origin-start+new Vector2(i+.5f,j+.5f)/16);
                float x=uv.x, y=uv.y;
                if(x<-.48f || x>span+.48f || Mathf.Abs(y)>2.02f) continue;
                float grit=N((i-16)*.68f,(j-16)*.71f);
                float a=x+(y<0?23:0);
                float chip=Mathf.Max(0,N(a*1.6f,3)*.65f-.32f)+.065f*grit;
                float edge=Mathf.Min(Mathf.Min(x,span-x),Mathf.Min(y+1.5f,1.5f-y));
                float line=Mathf.Repeat(a+.14f*N(a*3,y*4),2.72f);
                float wall=y<0 ? .50f : .03f;
                int index=j*W+i;
                if(edge<wall-chip*.62f)
                {
                    float rough=N((i-16)*.12f,(j-16)*.14f);
                    float v=.155f+rough*.13f+grit*.08f;
                    if(edge>0) v*=Mathf.Lerp(.91f,.36f,edge*2);
                    if(edge<-.32f+chip*.65f) v*=.46f;
                    if(Mathf.Abs(edge+.1f)<.052f && chip<.09f) v+=.14f;
                    if(line<.075f || (grit<.32f && rough<.45f))v*=.39f;
                    float rust=Mathf.Clamp01((N(a*5,1.7f)-.54f)*4f)*Mathf.Clamp01(1-edge*1.7f);
                    pixels[index]=new Color(v*(.96f+rust*.42f),v*(1-rust*.29f),v*(1.02f-rust*.48f),.96f);
                }
                else
                {
                    float bank=Mathf.Clamp01((edge-wall+chip*.62f)*2.3f);
                    samples.Add(new Sample{pixel=index,u=(int)(x*16),v=Mathf.Clamp((int)((y+1.5f)*20),0,63),
                        speed=(int)(12+bank*15+10*Mathf.Clamp01((x-26)/5)),bank=bank});
                }
            }
            wet=samples.ToArray();
            for(int v=0;v<64;v++)
            for(int u=0;u<512;u++)
            {
                float bend=4*N(u*.03f,v*.05f);
                float f=.6f*N(u*.024f,v*.16f+bend)+.28f*N(u*.09f,v*.33f+bend)+.12f*N(u*.32f,v*.72f);
                mud[v*512+u]=(byte)(255*Mathf.Clamp01(f));
            }
            texture=new Texture2D(W,H,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
            sprite=Sprite.Create(texture,new Rect(0,0,W,H),Vector2.zero,16,0,SpriteMeshType.FullRect);
            var renderer=new GameObject("Silt and spalled concrete").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(transform,false);
            renderer.transform.position=origin;
            renderer.sprite=sprite;
            renderer.sharedMaterial=Sprites.Unlit;
            renderer.sortingOrder=-29985;
        }
        void Update()
        {
            age+=Time.deltaTime;
            if(age<next)return;
            next=age+.065f;
            foreach(var s in wet)
            {
                int row=s.v*512;
                int u=s.u-(int)(age*s.speed);
                int n=(mud[row+(u&511)]*2+mud[row+((s.u-(int)(age*11)+147)&511)])/3;
                float value=(n/13)*.015f*(.55f+.45f*s.bank);
                float clay=n>141?.045f:0;
                float foam=n>166?.09f:0;
                pixels[s.pixel]=new Color(value+clay+foam,value+.026f+foam,value+.017f-clay*.5f+foam,.88f);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }
        void OnDestroy(){if(sprite)Destroy(sprite);if(texture)Destroy(texture);}
    }
}
