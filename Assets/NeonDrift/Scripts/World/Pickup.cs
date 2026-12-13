using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 增益拾取物。两种：
    ///   单个增益：走上去直接拿走，同一组的其余几个消失（旧做法，留着备用）；
    ///   三选一的光球（SpawnChoice）：走上去打开选择页面 ChoiceMenu（AI 协议用这个 AI 的海报，义体用诊所的海报），选完光球消失。
    /// </summary>
    public class Pickup : MonoBehaviour
    {
        public static readonly List<Pickup> All = new List<Pickup>();

        [System.NonSerialized] public BuffDef buff;
        [System.NonSerialized] public List<BuffDef> choices;           // 三选一的光球：打开选择页面
        int group, ai = -1;
        bool opened;
        public int Group => group;
        public int AI => ai;
        public bool Projected { get; set; }
        static readonly Color ClinicCol = new Color(1f, 0.70f, 0.28f);
        public string Label => choices != null ? (ai >= 0 ? Protocols.AiName[ai] : "Ripperdoc") + "\nChoose 1 of 3"
            : buff.ai >= 0 ? $"{buff.name}\n[{buff.slot}] {buff.desc}" : $"{buff.name}\n{buff.desc}";
        public Color LabelColor => choices != null ? (ai >= 0 ? Protocols.AiColor[ai] : ClinicCol)
            : buff.ai >= 0 ? Protocols.AiColor[buff.ai] : Buffs.GroupColor[(int)buff.group];

        /// <summary>三选一的光球：外面一圈这个 AI 的颜色（义体是琥珀色），中间一颗发光的白芯。ai = -1 是义体。</summary>
        public static Pickup SpawnChoice(Transform parent, Vector2 pos, List<BuffDef> options, int group, int ai)
        {
            Color c = ai >= 0 ? Protocols.AiColor[ai] : ClinicCol;
            var sr = Sprites.Make(parent, "Choice", Sprites.Box(18, 18), c, 0, pos + Vector2.up * 0.35f);
            sr.transform.localRotation = Quaternion.Euler(0, 0, 45);
            sr.sortingOrder = Iso.Order(pos.y);
            sr.gameObject.AddComponent<Pulse>();
            var core = Sprites.Make(sr.transform, "Core", Sprites.Box(8, 8), Color.white, sr.sortingOrder + 1, Vector2.zero);
            core.sharedMaterial = Glow.Mat();
            Atmosphere.Lamp(sr.transform, pos + Vector2.up * 0.4f, c, 2.6f, 0.9f, true);
            var p = sr.gameObject.AddComponent<Pickup>();
            p.choices = options; p.group = group; p.ai = ai;
            return p;
        }

        public static Pickup Spawn(Transform parent, Vector2 pos, BuffDef b, int group = 0)
        {
            Color c = b.ai >= 0 ? Protocols.AiColor[b.ai] : Buffs.GroupColor[(int)b.group];
            var sr = Sprites.Make(parent, "Buff", Sprites.Box(14, 14), c, 0, pos);
            sr.transform.localRotation = Quaternion.Euler(0, 0, 45);
            sr.sortingOrder = Iso.Order(pos.y);
            sr.gameObject.AddComponent<Pulse>();
            var p = sr.gameObject.AddComponent<Pickup>();
            p.buff = b; p.group = group;
            return p;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Update()
        {
            var pl = GameRoot.I?.Player;
            if (pl == null || pl.IsDead) return;
            Vector2 d = (Vector2)transform.position - ((Vector2)pl.transform.position + Vector2.up * 0.4f);
            if (choices != null)
            {
                if (opened || d.magnitude >= 0.8f || ChoiceMenu.Blocking) return;
                opened = true;
                Color c = LabelColor; Vector2 at = transform.position;
                ChoiceMenu.Show(choices, ai, b =>
                {
                    pl.ApplyBuff(b);
                    Effects.Burst(at, c);
                    GreyboxHUD.Message($"{Buffs.GroupName[(int)b.group]}: {b.name}  {b.desc}", 2.5f);
                    if (this != null) Destroy(gameObject);
                });
                return;
            }
            if (d.magnitude < 0.8f)
            {
                pl.ApplyBuff(buff);
                Sfx.Play("buff");
                Effects.Burst(transform.position, GetComponent<SpriteRenderer>().color);
                GreyboxHUD.Message($"{Buffs.GroupName[(int)buff.group]}: {buff.name}  {buff.desc}", 2.5f);
                foreach (var p in All.ToArray()) if (p.group == group) Destroy(p.gameObject);
            }
        }
    }
}
