# NEON DRIFT 霓虹漂流 · 武器技能

> 每把武器一个独有技能。**技能键只有一个：C（手柄 RB），放手上那把武器的技能**——平时手上是枪；右键挥过近战之后刀会留在手上，这时按 C 放近战武器的技能；开枪或换枪就换回枪。每把各自冷却，不耗子弹和电。
> 原则：位移、单体爆发这类小技能冷却短（3–6 秒）；大范围、控场、召唤这类大技能冷却长（9–14 秒）。
> 代码：技能表 `Assets/NeonDrift/Scripts/Combat/WeaponSkills.cs`，效果 `Player/PlayerController.Skills.cs`。武器槽下面一条显示技能名和冷却；捡武器时的提示里也会写技能。

| 类别 | 武器 | 技能 | 冷却 | 效果 |
|---|---|---|---|---|
| 手枪 | Alleyway Pistol | 扇击（Fan the Hammer） | 6 秒 | 瞬间打出扇形六连发 |
| 手枪 | Harmonic Smart Pistol | 锁定齐射（Lock-On Volley） | 8 秒 | 锁定最多 4 个敌人，各打一发追踪弹 |
| 手枪 | Verdict Revolver | 终审（Final Verdict） | 10 秒 | 一发巨弹，贯穿整条直线 |
| 自动步枪 | Veteran Assault Rifle | 枪挂榴弹（Underbarrel Frag） | 7 秒 | 往准星处打一发榴弹 |
| 自动步枪 | Torrent SMG | 泼水扫射（Bullet Hose） | 10 秒 | 2.5 秒内射速翻倍且不耗子弹 |
| 自动步枪 | Hornet Seeker SMG | 放蜂（Hive Release） | 8 秒 | 向四周放出 12 只追踪蜂刺 |
| 自动步枪 | Neon Hime Arc Rifle | 霓姬之歌（Hime's Song） | 9 秒 | 闪电在最多 6 个敌人之间跳跃，第一个被定身 |
| 霰弹枪 | Skullsplitter Shotgun | 破门（Breach Blast） | 6 秒 | 贴脸一炮把敌人轰飞，自己也被震退 |
| 霰弹枪 | Sawn-Off Double Barrel | 回旋（Spin Blast） | 7 秒 | 向四周打出一整圈霰弹 |
| 霰弹枪 | Dragon's Breath Shotgun | 龙吼（Dragon's Roar） | 9 秒 | 喷出一锥烈焰，点燃一切 |
| 狙击步枪 | Spike Bolt-Action | 跳弹（Ricochet） | 7 秒 | 一发能在墙上反弹 4 次的穿透弹 |
| 狙击步枪 | Ghost Unicorn Railsniper | 幽灵标记（Phantom Mark） | 10 秒 | 接下来 3 次命中必定暴击 |
| 狙击步枪 | Wrath Railgun | 过载轰击（Overcharge） | 14 秒 | 蓄力半秒，射出巨型光束 |
| 机枪 | Meatgrinder HMG | 弹幕墙（Lead Wall） | 8 秒 | 向正前方打出一整排子弹 |
| 机枪 | Downpour Minigun | 暴雨螺旋（Storm Spiral） | 10 秒 | 原地转一圈，泼出螺旋弹幕 |
| 爆炸武器 | Firework Grenade Launcher | 终场烟花（Grand Finale） | 9 秒 | 扇形打出五发烟花 |
| 爆炸武器 | Swarm Micro-Missiles | 全弹发射（Full Salvo） | 12 秒 | 一次发射 10 枚追踪导弹 |
| 投掷 | Iron Star Shuriken | 旋星（Star Storm） | 6 秒 | 向八个方向掷出手里剑 |
| 投掷 | Willow Throwing Knives | 刀雨（Blade Rain） | 8 秒 | 准星处连落三轮飞刀 |
| 投掷 | Caltrops | 地刺阵（Spike Ring） | 10 秒 | 在身边撒一圈铁蒺藜 |
| 投掷 | Armorbreak Javelin | 爆破标枪（Detonator Javelin） | 8 秒 | 命中就爆炸的标枪 |
| 投掷 | Moon Chakram | 三月轮（Lunar Trio） | 7 秒 | 三片月轮飞出去再飞回来 |
| 投掷 | Senbon Needles | 点穴（Pressure Points） | 10 秒 | 给附近每个敌人扎上一针并定身 |
| 特殊武器 | Mag Nailgun | 钉墙（Staple Burst） | 7 秒 | 密集射出 12 根穿透钉 |
| 特殊武器 | Furnace Flamethrower | 火墙（Firewall） | 10 秒 | 在地上留下一道烧 4 秒的火墙 |
| 特殊武器 | Tether Arc Cannon | 特斯拉线圈（Tesla Node） | 14 秒 | 插下一个线圈，5 秒内电击附近的敌人 |
| 刀 | Nameless | 拔刀突进（Iaido Dash） | 3.5 秒 | 向前突进，路上的敌人和子弹一刀两断 |
| 刀 | Pipe Machete | 乱砍（Hack Frenzy） | 5 秒 | 连砍三刀 |
| 刀 | Daybreak Thermal Katana | 日出斩（Sunrise Slash） | 8 秒 | 一记大横斩，刀过之处地上起火 |
| 刀 | Mantis Arm Blades | 螳螂突袭（Mantis Strike） | 5 秒 | 冲到最近的敌人面前，十字斩 |
| 刀 | Monomolecular Wire | 翻花绳（Cat's Cradle） | 10 秒 | 丝线缠住周围每个敌人并定身 |
| 刀 | Butterfly Knife | 背刺（Backstab） | 4 秒 | 闪到最近敌人身后，必定暴击 |
| 刀 | Whirl Chain Blade | 链刃连抽（Chain Lash） | 8 秒 | 链刃左右来回抽四下 |
| 刀 | Headsman Chainsaw Sword | 轰油门（Rev Up） | 10 秒 | 持续锯开前方的一切 |
| 钝器 | Crowbar | 当头一棒（Overhead Smash） | 6 秒 | 一记重击，打晕敌人 |
| 钝器 | Ironbreak Power Hammer | 震地（Earthshaker） | 12 秒 | 跳到准星处砸下去，掀起巨大的冲击波；空中不吃子弹 |
| 钝器 | Demolisher Hydraulic Fists | 液压连拳（Piston Rush） | 7 秒 | 向前冲，连打五拳 |
| 钝器 | Brass Knuckles | 左右勾拳（One-Two） | 4 秒 | 两记重拳，第二拳把人打飞 |
| 钝器 | Stun Baton | 电击爆发（Taser Burst） | 9 秒 | 电棍往地上一戳，电击冲击波电晕周围的敌人 |
| 钝器 | Road Sign | 停！（STOP） | 10 秒 | 把路牌往前一拍：挡掉前方的子弹，推开敌人 |
| 长柄 | Ice Pick | 连刺（Flurry） | 5 秒 | 一瞬间刺出六下 |
| 长柄 | Bayonet | 冲锋（Charge!） | 4 秒 | 向前冲锋，捅穿一排敌人 |
| 长柄 | Rebar Spear | 撑杆跳（Pole Vault） | 6 秒 | 长矛一撑，从敌人头上跳过去，落地震一圈；空中不吃子弹 |
| 长柄 | Fang Twin Daggers | 毒牙（Venom Fangs） | 9 秒 | 4 秒内刺中的敌人会中毒 |
| 长柄 | Piercer Mag-Lance | 磁轨贯穿（Rail Thrust） | 10 秒 | 蓄力后长距离贯穿突刺，并定身 |

## 技能动作

只用零现有的动作图能做好的动作，不做转圈这类拼出来不好看的（那几个技能已经改成连抽、冲刺）。

| 动作 | 怎么做的 | 用在哪些技能 |
|---|---|---|
| 突进 | 放闪移动作冲出去，到头接一刀 | 拔刀突进、刺刀冲锋、螳螂突袭 |
| 挥砍 / 横扫 | 现有的竖劈、横劈，配上更大的刀光 | 日出斩、当头一棒、停！、翻花绳、电击爆发 |
| 跳跃 | 下蹲 → 抛物线跳起（左右用跑步图里腿收起来那帧，其他方向用举起武器那帧）→ 最高点举起 → 往下劈 → 落地下蹲。人物图往上抬，影子留在地上变小变淡。**空中无敌、不和敌人碰撞**，能从敌人头上越过去、子弹从身下飞过；墙和掩体照样挡 | 震地、撑杆跳 |
| 连击 | 竖劈 / 横劈交替重播 | 乱砍、链刃连抽、液压连拳、左右勾拳、连刺、轰油门 |
| 蓄力 | 挥砍停在举起来的那一帧，再劈下去 | 磁轨贯穿 |
| 加持 | 人物身边冒一圈往上飘的小火苗 + 脚下淡光，**不改人物本身的颜色**，颜色往暖灰里压一点 | 泼水扫射、幽灵标记、毒牙、过载轰击、蓄力类 |
| 开枪 | 举枪开火的姿势；暴雨螺旋时身体跟着枪口转一圈（八个方向的开枪图本来就有） | 所有枪械和投掷武器的技能 |

### 技能特效

- **立体冲击波**：地面层（中心白光、裂纹、碎块、扬尘）+ 立起来的一圈墙。墙分前后两半：远处的半圈矮、暗，画在人物后面；近处的半圈高、亮，画在人物前面。刚砸下去墙最高，往外推的过程中变矮、变网点、断开。
- **直线刀光**：两头尖、中间粗、带一点弧度的长刀痕。拔刀突进沿路一整道；背刺一道短的。
- **弯月刀光**（十字斩）：两头尖的月牙，外沿一道白边，靠内弧那一半是网点；从一头扫出来，收尾时尾巴往刀尖收走。两道交叉，都往敌人那边鼓。
- **大刀光**：日出斩 270°、链刃连抽 220°（左右交替）。

### 技能手感：一律按暴击来

- **按下去**：镜头往技能方向轻轻一顶，手柄轻震。
- **打中每个敌人**：身上一个白色十字闪光 + 白红冲击（暴击的样式，小一号）。
- **整次技能合起来**：暴击音效、白闪、震屏、顿帧、镜头往打中的方向顶、手柄震动。轻重分档：子弹类最轻（一次会打中很多下），挥砍中等，钝器、爆炸、大招最重；打中的敌人越多越重一点。
- 多段、多目标的技能不会叠成卡顿：两次之间至少隔 0.08 秒；同一瞬间好几处都要顿帧时取最长的那个，清场慢动作时不顿帧。
- 只是手感，**不加伤害**；真的暴击了照样另外出「暴击」字。

### 以后补美术会更好看的

1. **投掷**：手里剑、飞刀、标枪、月轮现在用开枪姿势，应该是甩手扔出去。
2. **重武器蓄力**：举过头顶的姿势（现在借用挥刀的蓄力帧，大锤、长枪看起来不够重）。
3. **突刺**：长柄往前直刺（现在借用竖劈）。
4. **跳跃**：下蹲、起跳、上升、最高点、下落、落地 6 帧，8 个方向（现在朝上、朝下、斜方向腾空借用举武器那帧，有点僵）。

格子规格和现有挥砍图一样：240×216、脚底在离下边 28 行、8 个方向、PPU 56，另配一份每帧手的位置（melee_grips.json 同样格式）。
