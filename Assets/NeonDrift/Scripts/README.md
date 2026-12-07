# 代码地图

改代码前先看这里：东西放在哪、新东西该放哪。

| 文件夹 | 放什么 |
|---|---|
| `Core/` | 启动和全局：GameRoot（入口、停顿 / 慢动作）、截图 AutoShot（F12 截图；菜单「NEON DRIFT / 自动截图」走一遍关键画面存到 `Screenshots/auto/`）、镜头、设置、多语言、音效 Sfx、音乐 Music、WAV 解码 Wav、精灵 / 材质工具 |
| `Combat/` | 战斗通用：生命 Health、子弹 Projectile、武器表 Weapons、像素特效 PixelFx、光效 Effects、**打击手感 HitFeel**、受击形变 HitPunch、战斗痕迹 Debris |
| `Enemies/` | 敌人基类 Enemy 和各种敌人 |
| `Player/` | 零：PlayerController（按职责拆成几个文件，见下）、外观 ZeroVisual、增益 Buffs、骇入 Hacker、协议 Protocols |
| `World/Backdrop.cs` | 平台外面的背景：读 `StreamingAssets/Backdrop/`（`Tools/backdrop_gen.py` 生成）的远景和巨柱，按房间类型换主题；视差、闪灯、全息投影、蒸汽、低雾、雨点涟漪 |
| `World/ChannelAvatar.cs` | 幽灵频道 AI 的全息像：读 `StreamingAssets/Channel/`（`Tools/ai_gen.py` 生成），入侵时浮在协议后面，协议拿走后消失；对话框的半身像也从这里取（`GreyboxHUD.Speaker`） |
| `UI/ChoiceMenu.cs` | 三选一的选择页面（AI 协议、义体）：左边半身像海报（`StreamingAssets/Channel/poster_*.png`，540×800，`Tools/poster_gen.py` 生成，人物姿势在 `Tools/poses.py`，赛璐璐渲染在 `Tools/illust.py`）、斜色带、三张选项卡；打开时暂停，必须选一个。由 `Pickup.SpawnChoice` 放下的光球打开 |
| `UI/DialogueScene.cs` | 对话页面（AI 登场剧情）：左 AI 动态立绘、右零立绘（`StreamingAssets/Channel/zero_talk.png`），打字机对白，对白在 `StreamingAssets/Channel/debuts.json`（中英文写在一起）。登场记录和入侵挑 AI 的权重在 `Player/AiDebut.cs` |
| `UI/LivePortrait.cs` | Live2D 式分层立绘：读 `StreamingAssets/Channel/live/<id>/`，呼吸、歪头、头发飘、眨眼、鼠标视差（嘴不单独动），每帧叠进一张 RenderTexture 给选择页面画 |
| `UI/` | 开机加载画面 LoadingScreen、菜单 Menus（含操作说明页）、战斗界面 GreyboxHUD；共用画法（切角面板、键帽、分段条）在 UiKit |
| `World/` | 房间、地图、道具、掉落、场景物件 |

## PlayerController 的拆分（partial class）

| 文件 | 管什么 |
|---|---|
| `PlayerController.cs` | 字段、生成、输入、移动、闪移、朝向、完美闪避 |
| `.Shooting.cs` | 开火、各武器开火附带效果、换弹、没子弹 / 没电 |
| `.Melee.cs` | 近战判定和伤害、刀光、挥砍时武器大小和颜色、近战奖励 |
| `.Skills.cs` | 武器技能（C 放手上那把的）、跳跃：每把武器的技能效果、冷却、突进；技能表在 `Combat/WeaponSkills.cs` |
| `.HeldWeapon.cs` | 手上那把武器的显示、枪口位置 |
| `.Inventory.cs` | 武器槽、切枪、捡 / 丢武器、负重 |
| `.Stats.cs` | 暴击、增益、受伤减免、护甲 |

## 约定

- **手感数值集中放**：命中 / 击杀 / 后坐 / 停顿 / 镜头顶 / 震动的数字只写在 `HitFeel.cs` 的参数表里，别的地方调用 `HitFeel.xxx`，不要再到处写 `GameRoot.Hitstop(0.05f)`。
- **一个文件一件事**：一个文件超过 ~500 行、或者同时管两件不相关的事，就拆（PlayerController 用 partial class 拆的方式可以照搬）。
- **不复制粘贴**：两处出现同样的十几行，就提成一个方法（例：WAV 解码只在 `Wav.cs`；三种近战共用 `MeleeHitArc`）。
- **注释写「为什么」**：中文，`/// <summary>` 写这个东西干什么、参考了什么；改了行为要顺手改注释，过期注释直接删。
- **不用的代码删掉**，不要留开关注释掉。
- 代码里给玩家看的文字写英文，翻译放 `StreamingAssets/Lang/zh.tsv`。
