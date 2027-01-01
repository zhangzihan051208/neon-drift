# Credits and asset notes

Zihan Zhang led game design, art direction and acceptance testing. AI agents handled most programming under his direction. The street image is a capture from the 1.0.3 playtest. The Pump Station No. 4 image is an earlier in-engine portfolio capture.

| Area | Source and scope |
| --- | --- |
| Pixel art | PixelLab generated directional enemy animation. Individual cover and portrait source records still need confirmation. |
| Engine | Unity and the Universal Render Pipeline. See the [package manifest](Packages/manifest.json) and [editor version](ProjectSettings/ProjectVersion.txt). |
| Developer tools | Unity MCP 2.0.1 and the NuGet-managed McpPlugin 9.0.1 family, Microsoft libraries and their dependencies. See the [exact package inventory](Assets/Plugins/NuGet/.nuget-installed.json). Inclusion in the repository does not imply inclusion in the Windows player. |
| Fonts | [UiKit.cs](Assets/NeonDrift/Scripts/UI/UiKit.cs) inherits Unity’s GUI label style. No standalone TTF or OTF files were found in the tracked tree. Lettering baked into the title and signs needs separate source confirmation. |
| Sound effects | [gen_sfx.py](Tools/gen_sfx.py) synthesizes effects. [Sfx.cs](Assets/NeonDrift/Scripts/Core/Sfx.cs) reuses the enemy telegraph clip for the water warning. |
| Music | The repository includes generators for the [score](Tools/gen_music.py) and [protocol stings](Tools/gen_ai_sting.py). A generator alone does not establish the provenance of each final audio file. |

## Items to verify before publishing this draft

- Which tools or source files provided the title artwork, portraits, signage and embedded lettering?
- Were any final WAV files substituted after synthesis? If so, which source and permission apply to each?
- Which third-party notices must accompany the redistributed plugins and assets? Record them alongside the matching versions.

All rights reserved for the original project material. Third-party components remain subject to their own terms. This document grants no license.
