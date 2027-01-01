# Credits and asset notes

Zihan Zhang led game design, art direction and acceptance testing. AI agents handled most programming under his direction. The animated clip and street image are captures from 1.0.3 playtests. The Pump Station No. 4 image is an earlier in-engine portfolio capture.

| Area | Source and scope |
| --- | --- |
| Pixel art | PixelLab generated directional enemy animation. The title artwork, character portraits and signs are AI-generated. Zihan Zhang set the visual direction and selected the final assets. |
| Engine | Unity and the Universal Render Pipeline. See the [package manifest](Packages/manifest.json) and [editor version](ProjectSettings/ProjectVersion.txt). |
| Developer tools | Unity MCP 2.0.1 and the NuGet-managed McpPlugin 9.0.1 family, Microsoft libraries and their dependencies. See the [exact package inventory](Assets/Plugins/NuGet/.nuget-installed.json). Inclusion in the repository does not imply inclusion in the Windows player. |
| Fonts | [UiKit.cs](Assets/NeonDrift/Scripts/UI/UiKit.cs) inherits Unity’s GUI label style. No standalone TTF or OTF files were found in the tracked tree. Lettering on the title image and signs is part of the AI-generated artwork. |
| Sound effects | [gen_sfx.py](Tools/gen_sfx.py) synthesizes effects. [Sfx.cs](Assets/NeonDrift/Scripts/Core/Sfx.cs) reuses the enemy telegraph clip for the water warning. |
| Music | The music is AI-generated. Zihan Zhang directed and selected the tracks. The repository also contains generation scripts for the [score](Tools/gen_music.py) and [protocol stings](Tools/gen_ai_sting.py). |

All rights reserved for the original project material. Third-party components remain subject to their own terms. This document grants no license.
