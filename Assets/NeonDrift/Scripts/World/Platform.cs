using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 平台的前沿（朝镜头的两条边）：混凝土厚板侧面、沿边的锈水管和出水口落水、下面一排桩子。
    /// 只用于 y = 常数 或 x = 常数 的边，并且是街区/街道的前侧（y 最大或 x 最大的那条）。
    /// </summary>
    public static class Platform
    {
        const float Slab=0.6f;
        static readonly Color Water=new Color(.27f,.32f,.29f,.42f);

        static void Place(Transform parent,string label,Sprite sprite,Vector2 pos,bool flip,int order)
        {
            var sr=new GameObject(label).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent,false);
            sr.transform.position=pos;
            sr.sprite=sprite;
            sr.flipX=flip;
            sr.sharedMaterial=Sprites.Unlit;
            sr.sortingOrder=order;
        }

        public static void Edge(Transform parent,Vector2 a,Vector2 b,System.Random rng)
        {
            float len=(b-a).magnitude;
            if(len<.01f)return;
            Vector2 dir=(b-a)/len;
            bool alongX=Mathf.Abs(a.y-b.y)<.001f;
            Vector2 inward=alongX?new Vector2(0,-.35f):new Vector2(-.35f,0);
            int count=Mathf.RoundToInt(len);
            var grates=new bool[count];
            for(int i=0;i<count;i++)
            {
                var tile=a+dir*i;
                Place(parent,"Slab and header",EdgeArt.Fascia(rng.Next(12)),Iso.W(tile.x,tile.y),!alongX,-30010);
            }


            for(float t=.8f;t<len-.3f;t+=3f)
            {
                Vector2 tile=a+dir*t+inward;
                Place(parent,"Pile",EdgeArt.Support(rng.Next(6)),Iso.W(tile.x,tile.y)+Vector2.down*(Slab*Iso.S*.8f),rng.Next(2)==0,-30020);
            }
            // 主排水口附近留出空隙，侧管不要穿过主水流。
            var room=parent.GetComponent<RoomDirector>();
            bool main=!alongX && room!=null && room.Kind==RoomKind.Boss;
            for(float t=1.5f+(float)rng.NextDouble()*2;t<len-.8f;t+=4f+(float)rng.NextDouble()*2)
            {
                Vector2 tile=a+dir*t;
                if(main && Mathf.Abs(tile.y-room.by-(RoomDirector.ChannelY0+RoomDirector.ChannelY1)*.5f)<2.8f)continue;
                grates[Mathf.FloorToInt(t)]=true;
                bool big=rng.Next(3)==0;
                int length=28+8*rng.Next(5);
                Vector2 top=Iso.W(tile.x,tile.y)+Vector2.down*(11f/32);
                top=new Vector2(Mathf.Round(top.x*32),Mathf.Round(top.y*32))/32;
                Place(parent,"Branch outlet",EdgeArt.Outlet(length,big,rng.Next(4)),top,alongX,-30003);
                float side=alongX?-1:1;
                Drain(parent,top+new Vector2(side*5,-length-2)/32,(big?8f:6f)/32,big,side);
            }
            for(int i=0;i<count;i++)
            {
                var tile=a+dir*i;
                if(main && Mathf.Abs(tile.y-room.by-17.5f)<1f) continue;
                Place(parent,"Gutter",EdgeArt.Gutter(grates[i]),Iso.W(tile.x,tile.y),!alongX,-29991);
            }
        }

        public static void Fence(Transform parent,Vector2 a,Vector2 b,bool back,System.Random rng,float gap0=-1f,float gap1=-1f)
        {
            int n=Mathf.RoundToInt((b-a).magnitude);
            if(n<1)return;
            Vector2 dir=(b-a)/n;
            int last=-1;
            for(int i=0;i<n;i++)
            {
                if(gap0>=0 && i+1>gap0 && i<gap1)continue;
                Vector2 p=a+dir*i;
                Vector2 at=Iso.W(p.x,p.y);
                int order=back ? Buildings.BackLayer-3500+Iso.Order(at.y+.05f) : Iso.Order(at.y-.55f);
                int id=rng.Next(12);
                // 不连排断口、缆线和警示漆。
                if(last==id || last==6 || i==0 || i==n-1 || i+1==gap0 || i==gap1)id=i%2==0?0:5;
                Place(parent,"Guardrail",EdgeArt.Rail(id),at,dir.y>0,order);
                if ((i==n-1 && dir.x>0) || (gap0>=0 && i+1==gap0))
                {
                    Vector2 end=Iso.W(p.x+dir.x,p.y+dir.y);
                    Place(parent,"Guardrail cap",EdgeArt.EndPost(),end,false,order+2);
                }
                last=id;
            }
        }
        static void Drain(Transform parent, Vector2 pos, float width, bool big,float side)
        {
            var go = new GameObject("Drain");
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = big ? .84f : .63f;
            main.gravityModifier=1.45f;
            main.prewarm=true;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, big ? 0.12f : 0.08f);
            main.startColor = Water;
            main.maxParticles = 80;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = big ? 90f : 55f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(width, 0.02f, 0.02f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(side*.48f-.09f,side*.48f+.09f);
            vel.y = new ParticleSystem.MinMaxCurve(-3.8f,-2.4f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale=.038f;
            r.lengthScale = 1f;
            r.sharedMaterial = Sprites.MeshUnlit;
            r.sortingOrder = -30001;
            ps.Play();
        }
    }
}
