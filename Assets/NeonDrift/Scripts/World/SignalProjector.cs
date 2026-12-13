using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    // 一个机房只有一台投影机，两个协议入口按玩家距离切换信号。
    public sealed class SignalProjector : MonoBehaviour
    {
        readonly List<Pickup> inputs = new List<Pickup>();
        readonly List<Material> materials = new List<Material>();
        Pickup active;
        SpriteRenderer figure, baseRing;
        float age;
        int ai;
        static readonly int tint = Shader.PropertyToID("_Tint");
        static readonly int sync = Shader.PropertyToID("_Open");

        Material Layer(Shader shader, int mode, Color color)
        {
            var mat = new Material(shader);
            mat.SetFloat("_Mode",mode);
            mat.SetColor(tint,color);
            materials.Add(mat);
            return mat;
        }

        public static bool Connect(RoomDirector room, Pickup pick)
        {
            var sh=Shader.Find("NeonDrift/ChannelProjection");
            if (sh==null || Props.Find("interiors","projection_"+Protocols.AiId[pick.AI])==null) return false;
            if (!room.TryGetComponent<SignalProjector>(out var device))
            {
                device=room.gameObject.AddComponent<SignalProjector>();
                var pos=room.Center+Vector2.up*.68f;
                var chassis=Props.Find("interiors","emitter");
                if(chassis!=null)
                    Sprites.Make(room.transform,"Relay base",chassis.sprite,Color.white,-29801,pos-Vector2.up*1.48f);
                device.baseRing=Sprites.Make(room.transform,"Emitter",Sprites.Box(2,2),Color.white,-29800,pos);
                device.baseRing.transform.localScale=new Vector3(65,27,1);
                device.baseRing.sharedMaterial=device.Layer(sh,1,pick.LabelColor);
                device.figure=Sprites.Make(room.transform,"Projection",Sprites.Box(2,2),Color.white,Iso.Order(pos.y),pos+Vector2.up*2.7f);
                device.figure.transform.localScale=new Vector3(86,86,1);
                device.figure.sharedMaterial=device.Layer(sh,0,pick.LabelColor);
            }
            device.inputs.Add(pick);
            pick.Projected=true;
            var marker=pick.GetComponent<SpriteRenderer>();
            marker.sharedMaterial=device.Layer(sh,2,pick.LabelColor);
            marker.color=Color.white;
            marker.transform.localRotation=Quaternion.identity;
            marker.transform.Find("Core").gameObject.SetActive(false);
            pick.GetComponent<Pulse>().enabled=false;
            marker.transform.localScale=Vector3.one*1.65f;
            return true;
        }

        void LateUpdate()
        {
            if (GameRoot.I?.Player==null) return;
            Vector2 pos=GameRoot.I.Player.transform.position;
            Pickup closest=null;
            float best=float.MaxValue;
            foreach(var input in inputs)
            {
                if(input==null) continue;
                float d=((Vector2)input.transform.position-pos).sqrMagnitude;
                if(input==active) d-=.15f;
                if(d<best) { best=d; closest=input; }
            }
            if(closest==null)
            {
                figure.enabled=baseRing.enabled=false;
                return;
            }
            if(active!=closest)
            {
                active=closest;
                ai=closest.AI;
                figure.sharedMaterial.SetTexture("_Figure",Props.Find("interiors","projection_"+Protocols.AiId[ai]).tex);
                age=0;
                figure.sharedMaterial.SetColor(tint,closest.LabelColor);
                baseRing.sharedMaterial.SetColor(tint,closest.LabelColor);
            }
            age+=Time.deltaTime;
            float t=Time.time;
            float slip=Mathf.Pow(Mathf.Max(0,Mathf.Sin(t*2.7f)*Mathf.Cos(t*.83f)),5);
            float lean=(Mathf.PerlinNoise(t*1.3f,ai+1)-.5f)*4f+slip*Mathf.Sin(t*52)*3f;
            figure.transform.localRotation=Quaternion.Euler(0,0,lean);
            figure.transform.position=baseRing.transform.position+new Vector3(-lean*.05f,2.88f+.08f*Mathf.Sin(t*2),0);
            figure.sharedMaterial.SetFloat(sync,Mathf.Clamp01(age*3.5f));
            foreach(var input in inputs)
                if(input!=null) input.GetComponent<SpriteRenderer>().sharedMaterial.SetFloat(sync,input==active?1:.6f);
        }

        public void Dialogue(Camera cam)
        {
            if(active==null || DialogueScene.Blocking || ChoiceMenu.Blocking || age<.2f) return;
            float s=UiKit.S;
            Color color=Protocols.AiColor[ai];
            var point=cam.WorldToScreenPoint(baseRing.transform.position+Vector3.up*2.88f);
            float unit=cam.pixelHeight/(2*cam.orthographicSize);
            float x=Mathf.Max(8*s,point.x-unit*2.9f-181*s);
            var box=new Rect(x,Screen.height-point.y-32*s,181*s,66*s);
            UiKit.Panel(box,color,new Color(.036f,.026f,.05f,.95f),false);
            UiKit.Fill(new Rect(box.xMax,box.y+13*s,12*s,s),color);
            UiKit.Text(new Rect(x+8*s,box.y+3*s,165*s,14*s),Loc.T(Protocols.AiName[ai]),UiKit.St(10,TextAnchor.MiddleLeft,true),color);
            string line=Loc.T(Protocols.AiLine[ai]);
            int sep=line.IndexOf('：');
            if (sep<0) sep=line.IndexOf(':');
            if(sep>=0) line=line.Substring(sep+1).Trim();
            string typed=line.Substring(0,Mathf.Min(line.Length,(int)((age-.2f)*34)));
            UiKit.Text(new Rect(x+8*s,box.y+19*s,165*s,32*s),typed,UiKit.St(10,TextAnchor.UpperLeft,false,true),Color.white);
            UiKit.Text(new Rect(x+8*s,box.y+49*s,165*s,13*s),Loc.T("Choose a protocol")+"   /   "+Loc.T("Choose 1 of 3"),UiKit.St(8),color);
            foreach(var input in inputs)
            {
                if(input==null) continue;
                var sp=cam.WorldToScreenPoint(input.transform.position);
                var rect=new Rect(sp.x-40*s,Screen.height-sp.y+.49f*unit,80*s,14*s);
                UiKit.Fill(rect,UiKit.PanelBg);
                UiKit.Text(rect,Loc.T(Protocols.AiName[input.AI]),UiKit.St(9,TextAnchor.MiddleCenter,true),input.LabelColor);
            }
        }

        void OnDestroy()
        {
            foreach(var mat in materials) Destroy(mat);
        }
    }
}
