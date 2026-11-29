using System.Collections.Generic;

namespace NeonDrift
{
    /// <summary>一个武器技能：名字、一句话说明、冷却（秒）。具体效果写在 PlayerController.Skills.cs 里（按武器名分派）。</summary>
    public class SkillDef
    {
        public string name, desc;
        public float cd;
    }

    /// <summary>
    /// 每把武器一个独有的技能：枪的技能按 C（手柄 RB），近战武器的技能按 V（手柄右摇杆按下），各自冷却。
    /// 原则：位移、单体爆发这类「小技能」冷却短（3–6 秒）；大范围、控场、召唤这类「大技能」冷却长（9–14 秒）。
    /// 动作只用零现有的动作图能做好的（突进、挥砍、连击、蓄力、跳跃、开枪），不做转圈这类拼不好的。
    /// 技能不耗子弹、不耗电，只看冷却。文字写英文，中文翻译在 StreamingAssets/Lang/zh.tsv。
    /// </summary>
    public static class WeaponSkills
    {
        static SkillDef S(string name, float cd, string desc) => new SkillDef { name = name, cd = cd, desc = desc };

        static readonly Dictionary<string, SkillDef> byWeapon = new Dictionary<string, SkillDef>
        {
            // ---------------- 手枪
            ["Alleyway Pistol"] = S("Fan the Hammer", 6f, "Empties six quick shots in a fan"),
            ["Harmonic Smart Pistol"] = S("Lock-On Volley", 8f, "Locks onto up to 4 enemies and fires a homing round at each"),
            ["Verdict Revolver"] = S("Final Verdict", 10f, "One huge shot that pierces everything in a line"),
            // ---------------- 自动步枪
            ["Veteran Assault Rifle"] = S("Underbarrel Frag", 7f, "Lobs a grenade at the crosshair"),
            ["Torrent SMG"] = S("Bullet Hose", 10f, "Double fire rate and no ammo use for 2.5s"),
            ["Hornet Seeker SMG"] = S("Hive Release", 8f, "Releases 12 homing stingers all around you"),
            ["Neon Hime Arc Rifle"] = S("Hime's Song", 9f, "Lightning jumps through up to 6 enemies and stuns the first"),
            // ---------------- 霰弹枪
            ["Skullsplitter Shotgun"] = S("Breach Blast", 6f, "Point-blank blast that hurls enemies away, and you back"),
            ["Sawn-Off Double Barrel"] = S("Spin Blast", 7f, "Fires a full ring of pellets around you"),
            ["Dragon's Breath Shotgun"] = S("Dragon's Roar", 9f, "A cone of fire that sets everything ablaze"),
            // ---------------- 狙击步枪
            ["Spike Bolt-Action"] = S("Ricochet", 7f, "A round that bounces off walls 4 times and pierces"),
            ["Ghost Unicorn Railsniper"] = S("Phantom Mark", 10f, "Your next 3 hits are guaranteed crits"),
            ["Wrath Railgun"] = S("Overcharge", 14f, "Charges for half a second, then fires a massive beam"),
            // ---------------- 机枪
            ["Meatgrinder HMG"] = S("Lead Wall", 8f, "Fires a wide wall of bullets straight ahead"),
            ["Downpour Minigun"] = S("Storm Spiral", 10f, "Spins up and sprays a 360° spiral of bullets"),
            // ---------------- 爆炸武器
            ["Firework Grenade Launcher"] = S("Grand Finale", 9f, "Five fireworks in a fan"),
            ["Swarm Micro-Missiles"] = S("Full Salvo", 12f, "Launches 10 homing missiles at once"),
            // ---------------- 投掷
            ["Iron Star Shuriken"] = S("Star Storm", 6f, "Throws 8 stars in every direction"),
            ["Willow Throwing Knives"] = S("Blade Rain", 8f, "Knives rain down on the crosshair three times"),
            ["Caltrops"] = S("Spike Ring", 10f, "Scatters a ring of caltrops around you"),
            ["Armorbreak Javelin"] = S("Detonator Javelin", 8f, "A javelin that explodes on impact"),
            ["Moon Chakram"] = S("Lunar Trio", 7f, "Three chakrams fly out and back"),
            ["Senbon Needles"] = S("Pressure Points", 10f, "Needles every enemy nearby and stuns them"),
            // ---------------- 特殊武器
            ["Mag Nailgun"] = S("Staple Burst", 7f, "A tight burst of 12 piercing nails"),
            ["Furnace Flamethrower"] = S("Firewall", 10f, "Leaves a burning wall on the ground for 4s"),
            ["Tether Arc Cannon"] = S("Tesla Node", 14f, "Plants a coil that zaps nearby enemies for 5s"),

            // ---------------- 刀
            ["Nameless"] = S("Iaido Dash", 3.5f, "Dash forward and cut everything on the way, bullets included"),
            ["Pipe Machete"] = S("Hack Frenzy", 5f, "Three wild slashes in a row"),
            ["Daybreak Thermal Katana"] = S("Sunrise Slash", 8f, "A huge sweeping slash that leaves fire on the ground"),
            ["Mantis Arm Blades"] = S("Mantis Strike", 5f, "Dash to the nearest enemy and cross-slash"),
            ["Monomolecular Wire"] = S("Cat's Cradle", 10f, "Wires snap to every enemy around you and stun them"),
            ["Butterfly Knife"] = S("Backstab", 4f, "Blink behind the nearest enemy for a sure crit"),
            ["Whirl Chain Blade"] = S("Chain Lash", 8f, "Lash the chain blade back and forth four times"),
            ["Headsman Chainsaw Sword"] = S("Rev Up", 10f, "Grind through everything in front of you"),
            // ---------------- 钝器
            ["Crowbar"] = S("Overhead Smash", 6f, "A heavy blow that stuns"),
            ["Ironbreak Power Hammer"] = S("Earthshaker", 12f, "Leap to the crosshair and slam down: a huge shockwave. Untouchable in the air"),
            ["Demolisher Hydraulic Fists"] = S("Piston Rush", 7f, "Charge forward throwing five punches"),
            ["Brass Knuckles"] = S("One-Two", 4f, "Two heavy punches, the second sends them flying"),
            ["Stun Baton"] = S("Taser Burst", 9f, "Jab the ground: an electric shockwave stuns everything around"),
            ["Road Sign"] = S("STOP", 10f, "Slam the sign down: blocks bullets ahead and pushes enemies back"),
            // ---------------- 长柄
            ["Ice Pick"] = S("Flurry", 5f, "Six stabs in an instant"),
            ["Bayonet"] = S("Charge!", 4f, "Charge forward, skewering a line of enemies"),
            ["Rebar Spear"] = S("Pole Vault", 6f, "Vault over enemies and land with a shockwave. Untouchable in the air"),
            ["Fang Twin Daggers"] = S("Venom Fangs", 9f, "For 4s your stabs poison enemies"),
            ["Piercer Mag-Lance"] = S("Rail Thrust", 10f, "Charges, then a long thrust that pierces and stuns"),
        };

        /// <summary>这把武器的技能；没有就是 null。</summary>
        public static SkillDef Of(WeaponDef w) => w != null && byWeapon.TryGetValue(w.name, out var s) ? s : null;
    }
}
