# Asset registry — no assets approved yet
Use ready models/textures/animations/audio/VFX to speed up original student-led gameplay. No complete game kits or replacement NPC/gameplay code. Private repo is not a license. Both students must have necessary rights; check per-seat or extension terms and whether source assets may be shared with collaborators. Keep proof of license/purchase, creator and attribution. Do not upload restricted source assets to external AI services without permission.

| ID | Category / need | Candidate | Source URL | License/seat rights | URP/Unity | Size/LFS | Owner | Status |
|---|---|---|---|---|---|---|---|---|
| AS01 | City modular buildings/roads/cars/vegetation | TBD | TBD | TBD | TBD | TBD | Hayrunisa | Research |
| AS02 | Hospital walls/doors/rooms/medical props | TBD | TBD | TBD | TBD | TBD | Hayrunisa | Research |
| AS03 | Generator/pipes/electrical panels | TBD | TBD | TBD | TBD | TBD | Hayrunisa | Research |
| AS04 | Rooftop/antenna/skyline | TBD | TBD | TBD | TBD | TBD | Hayrunisa | Research |
| AS05 | Player humanoid and rig | TBD | TBD | TBD | TBD | TBD | Both | Research |
| AS06 | Runner/Listener models and animations | TBD | TBD | TBD | TBD | TBD | Both | Research |
| AS07 | Weapon/bottle/pickups/interaction props | TBD | TBD | TBD | TBD | TBD | Osman | Research |
| AS08 | Music, spatial SFX, ambience | TBD | TBD | TBD | TBD | TBD | Hayrunisa | Research |
| AS09 | UI fonts/icons and VFX | TBD | TBD | TBD | TBD | TBD | Hayrunisa | Research |
| AS10 | Enhanced Brute/mini boss, helicopter, cinematics, radio/notes, environmental storytelling, inventory icons, notifications, dynamic music/lights, fog/dust | TBD | TBD | TBD | TBD | TBD | Both | Planned after Core |

## Generated content (no external asset)
| ID | Content | Source | License | Notes |
|---|---|---|---|---|
| GEN-A01 | All QUALITY-05 sound effects, ambience beds, chapter music, menu theme and victory/defeat stingers | Original procedural synthesis in code: `Assets/_Game/Scripts/Audio/SoundLibrary.cs` and `Synth.cs` (AI-assisted, recorded in AI_WORKFLOW/PROGRESS) | Project-owned code; no third-party samples, recordings, downloads or packages | Generated at runtime, no audio files in the repository. AS08 (Hayrunisa) remains open for any licensed replacement audio; replacing a cue means mapping a clip to its `SoundCue`. |

## Approval checklist per candidate
Record exact title/version, creator, source, date, current price/currency, license URL and terms, seat/redistribution/attribution restrictions, proof location (no secrets), file formats, download/import size, render pipeline, rig/avatar, animations, texture sizes, LOD/collider availability, test scene results and approval. Assess performance on weaker laptop. Test imports on separate branch, inspect package scripts and settings, fix materials only with owner approval, keep original third-party licensing files. Check Git LFS quota and tracking before committing binaries; .meta files stay in Git. Avoid giant unneeded demo scenes/textures. Reject unverified licenses or complete gameplay kits. Higgsfield credits reserved for approved optional cinematics.

Official rubric p.7 permits credited third-party art/audio/fonts, not complete game kits. The AI policy in AI_WORKFLOW.md does not permit copying third-party gameplay or NPC logic.
