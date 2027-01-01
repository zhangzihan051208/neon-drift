using UnityEngine;

namespace NeonDrift
{
    /// <summary>泵站的老化痕迹。动态部分重复使用同一批精灵，随房间销毁。</summary>
    public sealed class StationWear : MonoBehaviour
    {
        readonly SpriteRenderer[] steam = new SpriteRenderer[6];
        readonly Vector2[] outlets = new Vector2[2];
        SpriteRenderer bulb;
        UnityEngine.Rendering.Universal.Light2D lamp;
        float age;


        public void Build(int bx, int by)
        {
            Vector2 W(float x, float y) => Iso.W(bx+x, by+y);
            SpriteRenderer Art(string id, Vector2 at, int order, bool flip=false)
            {
                var e = Props.Find("bossarena", "age_"+id);
                var sr = new GameObject("Wear_"+id).AddComponent<SpriteRenderer>();
                sr.transform.SetParent(transform, false);
                sr.transform.position = at;
                sr.sprite = e?.sprite;
                sr.flipX = flip;
                sr.sharedMaterial = Sprites.Unlit;
                sr.sortingOrder = order;
                return sr;
            }
            // 主楼外沿与前护栏，贴近边界，保留中央战斗区。
            Art("wall", W(0.35f, 13.2f), -15000);
            Art("wall", W(0.28f, 30.8f), -15001).color = new Color(.69f,.74f,.79f);
            Art("rail", W(21,35.9f), Iso.Order(W(21,35.9f).y));
            Art("tools", W(3.2f,26), Iso.Order(W(3.2f,26).y));
            // 南侧拆下的吊索，北侧靠泵房检修带堆放的短料。贴地，不给战斗区添加障碍。
            void Salvage(string id,Vector2 at)
            {
                var e=Props.Find("bossarena",id);
                if(e==null)return;
                var sr=new GameObject(id).AddComponent<SpriteRenderer>();
                sr.transform.SetParent(transform,false);
                sr.transform.position=at;
                sr.sprite=e.sprite;
                sr.sharedMaterial=Sprites.Unlit;
                sr.sortingOrder=-29985;
                sr.color=new Color(.74f,.74f,.72f);
            }
            Salvage("rig_hook",W(16.1f,28.3f));
            Salvage("rig_beams",W(44.6f,8.35f));
            Art("cable", W(9.7f,5.6f), -29985);
            Art("cable", W(53.3f,31.8f), -29985,true);
            Art("oil", W(54,6.6f), -29985);
            Art("oil", W(8.6f,31.7f), -29985,true);
            var sign = W(1.25f,15.8f);
            Art("notice",sign,Iso.Order(sign.y),true);
            var lightPos = sign + new Vector2(.1f,1.66f);
            bulb = Art("notice",lightPos,Iso.Order(sign.y)+1);
            bulb.sprite = Sprites.Box(5,3);
            bulb.color = Sprites.Hex("ef7739");
            lamp = Atmosphere.Lamp(transform,lightPos,Sprites.Hex("ff762e"),3.2f,.64f);
            outlets[0]=W(7.7f,1.7f)+Vector2.up*1.65f;
            outlets[1]=W(58.5f,7.3f)+Vector2.up*1.65f;
            for (int i=0;i<6;i++) steam[i]=Art("mist",outlets[i/3],Iso.Order(outlets[i/3].y-2)+2,i%2==1);

        }

        void Update()
        {
            age+=Time.deltaTime;
            float blink=age%5.8f;
            bool on=blink>1.1f || (blink>.16f && blink<.24f) || (blink>.41f && blink<.8f);
            bulb.enabled=on;
            lamp.intensity=on ? .64f : .03f;
            for(int i=0;i<6;i++)
            {
                float k=Mathf.Repeat(age+i%3*.39f+i/3*2.7f,6.4f)/2.3f;
                var s=steam[i];
                s.enabled=k<1;
                if(k>=1) continue;
                s.transform.position=outlets[i/3]+new Vector2(k*(.35f+i%3*.28f),k*1.7f);
                s.color=new Color(.72f,.81f,.86f,.49f*Mathf.Sin(k*Mathf.PI));
            }

        }
    }
}
