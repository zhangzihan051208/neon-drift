# NEON DRIFT 霓虹漂流

零是一个被备份了 47 次的雇佣兵。试玩版从雨夜的积水区开始，穿过四间街区，最后在 4 号泵站挑战排水王。

[下载 Windows x64 试玩版 1.0.3](https://zhangzihan051208.github.io/#neon) · [看实机视频 · 0:38](https://zhangzihan051208.github.io/media/neon-drift-1.0.3.mp4) · [English](README.md) · [制作与素材记录](CREDITS.md)

<p><img src="images/portfolio/street.png" alt="零在雨夜的街区突进" width="49%"> <img src="images/portfolio/station.png" alt="4 号泵站与排水王" width="49%"></p>

- **看准再躲。** 第三间穿刺手的预警线会追着玩家转，出手前最后 0.15 秒才锁定方向。
- **在场景里选协议。** 霓虹舞台、铸造控制台和金库门禁上的屏幕就是选项面板。
- **借水反击。** 等第二阶段开闸，把排水王引入积水，按 **F** 入侵变压器。

**我的工作**　我负责玩法与关卡设计、美术方向和验收，代码主要由我指挥的 AI 智能体实现。比如举锤的预警，验收时将同一帧的两种着色放在一起，检查玩家还能不能分清肩甲和抬起的手臂。

**本地运行**　用 Git LFS 拉取素材，在 Unity 6000.6.7f1 打开 [SampleScene](Assets/Scenes/SampleScene.unity) 并点播放。房间在运行时生成。Windows 试玩版使用 6000.6.9f1 构建。

**代码入口**　[突刺方向和时机](Assets/NeonDrift/Scripts/Enemies/StabberEnemy.cs) · [出生圈避让](Assets/NeonDrift/Scripts/World/RoomDirector.cs) · [水位、变压器和电弧](Assets/NeonDrift/Scripts/World/RoomDirector.Boss.cs)

求职意向：工作学生（游戏开发） · 2027 年 5 月起 · 每周 15 小时，8 至 9 月可增加

## 文档

- [世界观与设定](docs/NEON-DRIFT-世界观与设定.md)：世界观、剧情主线、势力角色、区域、玩法设计（武器 / 装甲 / 义体 / AI 协议）、美术方向
- [剧情与人物](docs/NEON-DRIFT-剧情与人物.md)：主题（数字永生、AI 与人）、主角与 NPC 的人生和关系线、对白样例、结局
- [美术 · 主角「零」](docs/美术/角色-零.md)：角色设定图、精灵规格、设计要点
- [第一关：积水区](docs/关卡/01-积水区.md)：路线、环境元素、教学流程、敌人、房间模板、Boss 战、美术与音频
- [武器技能](docs/NEON-DRIFT-武器技能.md)：45 把武器各自的技能（C 放手上那把的）、冷却、效果
- [音乐设计](docs/NEON-DRIFT-音乐设计.md)：各区域曲目、零的主题、探索 / 战斗分层、混音规则
- [代码地图](Assets/NeonDrift/Scripts/README.md)：脚本放在哪、怎么拆、几条约定

文档包含后续设计，试玩范围为积水区第一章。原有设计参考包括《哈迪斯》的据点循环和《元气骑士》的双武器切换。

© Zihan Zhang。保留所有权利。第三方内容适用各自条款。
