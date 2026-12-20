# Asset registry — third-party candidates and generated content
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
| GEN-M02 | TLS04 architectural shells (Apartment, Retail, Corner) and Rear_Solid / Rear_Window modules, BLENDER-04 export, 2026-12-20 | Codex generated the geometry, procedural PBR textures and checks in Blender 5.2.6. Osman defined the scope. Hayrunisa's A1 measurement files were only read. Claude Code ran the BLENDER-04-PILOT Unity import. | No external mesh or texture bundled. A1 references (Poly Haven, James Ray Cock, modular_urban_apartments_facade, CC0) were dimensional references only. Retain AI attribution. No public redistribution license granted here. | Static URP/Lit, 3 LODs, BoxColliders from Boxes.json. Osman approved the shells after human visual review at BLENDER-04-PILOT.2. Production placement pending (FC-SHELLS). |
| GEN-M01 | TLS_RelayCrate_07, BLENDER-02 export, 2026-12-20 | Codex generated the procedural model and maps for THE LAST SIGNAL. Osman approved the BLENDER-03 Unity pilot. | No external asset, purchase, seat or third-party credit requirement identified in the source records. Retain AI attribution. No public redistribution license granted here. | Static URP/Lit prop, no rig or animations. Osman approved the visual and technical pilot at BLENDER-03.2. Production placement pending. |

### GEN-M01 source and license record

- Local evidence outside Git under `TLS-Blender/` includes `README.md`, `GAME_READY.md`, `scripts/relay.py`, `scripts/bake_maps.py` and `game_ready/TLS_RelayCrate_07/QA.json`. The source BLEND SHA-256 is `defbb426fe49d31815e518af14193991da7cf7196f87f39b2a78def31f9d3f27`. All 15 QA file hashes matched. The source notes identify [Blender 5.2.6 LTS](https://www.blender.org/about/license/) as the authoring software. No software or external source assets bundled. Asset cost 0, no download.
- `Assets/_Game/Art/RelayCrate/` contains three FBXs and three 2048² PNGs (1,146,932 source bytes total, Git LFS filters verified), `M_RelayCrate.mat` and `RelayCrate.prefab`. The prefab uses 3,968 / 1,236 / 384 triangles and one 1.20 × 0.72 × 0.80 m BoxCollider. No redundant separate scalar maps or collision mesh imported.
- Unity 6000.3.30f1, URP 17.3.0. AI-REPORTED pilot results in [PROGRESS](PROGRESS.md#blender-03--relaycrate-pilot). The 1 / 100 instance renders measured 1.38 / 1.89 ms on the first PC. Standalone performance **NOT RUN**. Second PC tests **NOT RUN**. Cross-PC LFS retrieval remains unverified.

### GEN-M02 source and license record

- Local evidence outside Git: `TLS-Blender/BLENDER-04/` with `README.md`, `Manifest.json`, `Reports/QA.json`, `Reports/verify.log` and `scripts/`. All 114 QA SHA-256 entries matched on 2026-12-20. verify.log reports PASS for 57 FBX and 11,558 opening probes. Asset cost 0, no download.
- `Assets/_Game/Art/Architecture/` contains 15 FBX (closed LOD0–2 for five assets), 8 2048² PNG (three plaster tints, concrete, two normal maps, two packed URP maps), four URP/Lit materials `TLS04_*` and five `TLS04_*` prefabs. The copies are byte-identical to the source and use the Git LFS filter. Mount FBX, Collider FBX, separate grey maps and the other seven modules were not imported.
- AI-REPORTED pilot results in [PROGRESS](PROGRESS.md#blender-04-pilot--architectural-asset-integration). Human visual review PASS (Osman, BLENDER-04-PILOT.2). There are 20 "inconsistent LOD naming" import warnings, accepted as a known limitation. Future exports name nodes `_L0`, `_L1` and `_L2`. Standalone performance, NavMesh, second PC and A1 Mount fit **NOT RUN**.

## Approval checklist per candidate
Record exact title/version, creator, source, date, current price/currency, license URL and terms, seat/redistribution/attribution restrictions, proof location (no secrets), file formats, download/import size, render pipeline, rig/avatar, animations, texture sizes, LOD/collider availability, test scene results and approval. Assess performance on weaker laptop. Test imports on separate branch, inspect package scripts and settings, fix materials only with owner approval, keep original third-party licensing files. Check Git LFS quota and tracking before committing binaries; .meta files stay in Git. Avoid giant unneeded demo scenes/textures. Reject unverified licenses or complete gameplay kits. Higgsfield credits reserved for approved optional cinematics.

Official rubric p.7 permits credited third-party art/audio/fonts, not complete game kits. The AI policy in AI_WORKFLOW.md does not permit copying third-party gameplay or NPC logic.
