using UnityEngine;

namespace NeonDrift
{
    // 摊位只管理外观。价格、刷新、购买仍然由原来的交互物件处理。
    public sealed class MarketDisplay : MonoBehaviour
    {
        // 图集从左到右、从上到下，前五格对应 Item，后面按 ID 匹配，独立于掉落池顺序。
        static readonly string[] implantIds = {
            "overclock","breach","refract","crit","critdmg","weak","afterglow","eco",
            "fastload","bigmag","closeq","redundant","plating","deflect","parry","fireproof",
            "insulate","blastpad","shield","reactive","aftershock","nano","plates","repair",
            "overcharge","bulwark","doubledash","exo","springleg","quickdraw","stabilizer","slugs",
            "falcon","beltfeed","hidden","iai","tiblade","servo","highex","overheat",
            "pierce","scavenger","recycle"
        };
        static readonly Sprite[] icons = new Sprite[48];
        string goods;
        int price;
        Color accent;
        public static void Spread(Transform room, Vector2 center)
        {
            var cloth = Props.Find("interiors","tarp").sprite;
            var sr = Sprites.Make(room, "Old Ghost's canvas", cloth, Color.white, -29990,
                center - Vector2.up * 3.2f);
            sr.transform.localScale = new Vector3(.94f,.9f,1);
        }

        static Sprite Icon(int index)
        {
            if (icons[index] == null)
            {
                var tex = Props.Find("interiors","wares").tex;
                var rect = new Rect(index%8 * 48, (5-index/8)*48, 48,48);
                icons[index] = Sprite.Create(tex,rect,Vector2.one*.5f,48,0,SpriteMeshType.FullRect);
            }
            return icons[index];
        }

        public static void Supply(ItemPickup pickup)
        {
            var sprite = Icon((int)pickup.item);
            if (pickup.price>0) Place(pickup,sprite,Items.Name(pickup.item),pickup.price,UiKit.Amber);
            else
            {
                var sr=Sprites.Make(pickup.transform,"Supply",sprite,Color.white,1,Vector2.up*.3f);
                sr.transform.localScale=Vector3.one*.76f;
            }
        }

        public static void Implant(ActionPoint point, BuffDef buff)
        {
            int index = System.Array.IndexOf(implantIds,buff.id);
            Place(point, Icon(5+Mathf.Max(0,index)), buff.name, 90, Buffs.GroupColor[(int)buff.group]);
        }

        public static void Stock(WeaponPickup pickup)
        {
            var art = WeaponArt.GetSprite(pickup.def);
            if (art == null) Loot.WeaponIcon(pickup.transform,pickup.def);
            Place(pickup,art,pickup.def.name,pickup.price,pickup.LabelColor,true);
        }

        static void Place(Interactable owner, Sprite art, string name, int cost, Color color, bool longItem=false)
        {
            var tag = owner.gameObject.AddComponent<MarketDisplay>();
            tag.goods=name;
            tag.price=cost;
            tag.accent=color;
            if (art == null) return;
            var root = owner.transform;
            var shadow = Sprites.Make(root,"Contact",Sprites.Circle(32),new Color(0,0,0,.62f),-2,Vector2.zero);
            shadow.transform.localScale = new Vector3(longItem ? 1.65f : .91f,.31f,1);
            var sr=Sprites.Make(root,"Merchandise",art,Color.white,1,Vector2.zero);
            float scale = Mathf.Min((longItem?1.88f:1.04f)/art.bounds.size.x,1.04f/art.bounds.size.y);
            sr.transform.localScale = Vector3.one * scale;
            sr.transform.localRotation = Quaternion.Euler(0,0,longItem?12:0);
            sr.transform.localPosition = Vector3.up*.26f - sr.transform.localRotation * (art.bounds.center*scale);
        }

        public void DrawTag(Camera cam, bool selected)
        {
            Vector3 at = cam.WorldToScreenPoint(transform.position);
            float unit = cam.pixelHeight/(2*cam.orthographicSize);
            float s = Mathf.Min(UiKit.S,unit/32f);
            var box = new Rect(at.x-32*s, Screen.height-at.y+.26f*unit,64*s,21*s);
            UiKit.Fill(box,selected?new Color(.28f,.15f,.07f,.97f):new Color(.045f,.035f,.04f,.88f));
            UiKit.Fill(new Rect(box.x,box.y,box.width,s),selected?Color.white:accent);
            string title = Loc.T(goods);
            var st = UiKit.St(8*s/UiKit.S,TextAnchor.MiddleCenter);
            float w = st.CalcSize(new GUIContent(title)).x;
            if (w>62*s) st=UiKit.St(8*s/UiKit.S*62*s/w,TextAnchor.MiddleCenter);
            var line = new Rect(box.x,box.y+s,box.width,11*s);
            var saved = GUI.matrix;
            float ratio = Mathf.Min(1,62*s/Mathf.Max(1,st.CalcSize(new GUIContent(title)).x));
            GUIUtility.ScaleAroundPivot(new Vector2(ratio,1),line.center);
            UiKit.Text(line,title,st,Color.white);
            GUI.matrix=saved;
            line.y+=10*s;
            UiKit.Text(line,"₡ "+price,UiKit.St(8*s/UiKit.S,TextAnchor.MiddleCenter,true),UiKit.Amber);
        }
    }
}
