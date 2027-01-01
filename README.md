# NEON DRIFT

Fight through four rain-soaked streets. When the Drain King floods his station, turn the water against him.

[Download the Windows x64 demo · 1.0.3](https://zhangzihan051208.github.io/#neon) · [中文](README.zh.md) · [Credits](CREDITS.md)

<p><img src="images/portfolio/street.png" alt="A dash through a rainy street during a fight" width="49%"> <img src="images/portfolio/station.png" alt="The Drain King at Pump Station No. 4" width="49%"></p>

- **Read the attack.** The spear locks its aim 0.15 seconds before impact. Dodge when the line stops turning.
- **Choose a protocol.** Choose an upgrade on a neon stage, a foundry console or a vault door.
- **Turn the tide.** In phase two, draw the Drain King into the water and hack a transformer with **F**.

**My role** · I designed the encounters, directed the art and set the playtest criteria. AI agents wrote most of the code under my direction. One visual test checked whether the gold warning still let players see the hammer rising.

**Run locally** · Run `git lfs pull`. Open the project in Unity 6000.6.7f1, load [SampleScene](Assets/Scenes/SampleScene.unity) and press Play. Rooms load at runtime. The Windows build uses Unity 6000.6.9f1.

**Code** · [StabberEnemy.cs](Assets/NeonDrift/Scripts/Enemies/StabberEnemy.cs) locks the lunge direction just before impact. [RoomDirector.cs](Assets/NeonDrift/Scripts/World/RoomDirector.cs) adjusts spawn markers when the player moves through them. [RoomDirector.Boss.cs](Assets/NeonDrift/Scripts/World/RoomDirector.Boss.cs) connects the flood, transformers and warning arcs.

Working student, game development · From May 2027 · 15 hours per week, more in August and September · [Portfolio](https://zhangzihan051208.github.io/)

© Zihan Zhang. All rights reserved. Third-party materials retain their own terms.
