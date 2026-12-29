# Team contributions and AI-assisted development

## Student work

**Hayrunisa Öztürk** built the initial layouts and navigation meshes for all four chapters. Her later deliveries included the city, hospital, basement, rooftop, helicopter, characters, Morgan, rescue and cinematic animation, revised locomotion, music, ambience and enemy sounds. She also played the final version on her computer.

**Osman Melih Karadağ** set up the project, defined gameplay priorities, specified tasks, selected integration approaches and reviewed changes through hands-on testing and feedback. He reported no serious problem in his final play session.

## Reading the Git history

The delivery branch assembles a reviewed snapshot of work by both students. Its commits describe packaging boundaries. The original development branches retain the chronology. The delivery branch has its own root. The release tag identifies the packaged game source. Later documentation changes do not move that tag.

| Original development reference | Recorded work |
| --- | --- |
| Hayrunisa · `e474039`, `58afe95`, `e8ca8dc` | City and hospital layouts, basement and rooftop greyboxes |
| Hayrunisa · `c9a27a7` | Navigation meshes across the four levels |
| Osman · `ef2587c`, `2fd0eff` | Menu and HUD integration, procedural audio |
| Osman · `356b84b`, `690cd84` | Chapter transitions and storage, gameplay and presentation revisions |
| Osman · `cb38f05`, `ad3ac76` | Player animation and Silent Hospital package integration |

These references identify recorded commits. Several features also involved AI implementation and content supplied outside Git. The release build came from the working tree based on `ad3ac76` with further changes. Its source manifest identifies the exact files. No individual development commit represents that entire tree.

## AI disclosure

AI tools directly wrote a substantial portion of the gameplay code and automated tests. The students chose scope, reviewed results and directed revisions.

| Tool or workflow | Recorded involvement |
| --- | --- |
| Claude Code | Shared NPC logic, Runner and Listener behaviour, Morgan follow logic, audio generation and playback, foot contacts, ammunition balance, scene integration, rescue, opening and ending integration, menus, camera fixes, industrial and facade models, automation, builds and reports |
| Codex | Player movement, camera, combat, subtitle infrastructure, architectural assets, FBX privacy tooling, documentation and local delivery preparation |
| ChatGPT | Project records assign planning, rubric mapping, prompting and evidence review. A detailed session record remains unconfirmed. |
| Antigravity | Reserved for research and alternatives. Specific completed contributions remain unconfirmed. |
| Asset production | Hayrunisa used AI assistance for environments, characters, animation, cinematics and sound packages. Claude assisted music production. Qwen3-TTS generated voices from text descriptions. Kokoro helped measure lip timing. The complete tool inventory awaits her review. |

The game uses local state machines and perception rules. No live generative service drives gameplay. See the [credits](../CREDITS.md) for adapted recordings, movement data and models.

## Review status

Both students still need to confirm their individual descriptions and final code review. Each should be able to explain and demonstrate the implementation. Osman reported instructor permission for joint submission and AI-assisted coding. Written confirmation was not verified.
