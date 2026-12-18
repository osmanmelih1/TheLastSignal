# THE LAST SIGNAL — Master Game Design Document
Version 0.2 | Draft | Osman & Hayrunisa

## 1. Project identity
Third-person single-player action/survival/stealth game for Windows PC. Unity 6000.3.30f1 LTS, URP. Semi-realistic cinematic visual style. Core target 5–8 minutes; Enhanced target 8–12 minutes. Academic target 100/100, not a guaranteed grade. ChatGPT, Claude Code, Codex and Antigravity support student-led development.

## 2. Story and pillars
Twelve years after an epidemic, a survivor receives a human radio signal from an abandoned hospital. Restore power, reach the rooftop communications equipment, transmit a signal and survive until evacuation. Sound is both a tool and a danger. Pillars: exploration, resource management, distinct enemy behaviors, atmospheric tension and a complete playable narrative.

## 3. Core loop
Explore → collect resources → perceive threats → fight, evade or distract → complete objective → advance. Health and ammunition are limited. Death leads to Game Over; completing the final survival objective leads to Victory.

## 4. Chapters
| Chapter | Core | Enhanced |
|---|---|---|
| Forgotten City | Movement/camera tutorial, weapon/ammo pickup, Runner encounter, hospital entrance | Cinematic opening, radio dialogue, environmental storytelling |
| Silent Hospital | Reception, rooms, corridors, Listener, bottle distraction, health/ammo, fuse/equipment | Flashlight, crouch stealth, notes, crafting, alternate routes |
| Awakening | Generator interaction, power restoration, alarm attracts enemies, roof access | Brute awakening, mini boss, dynamic music and alarm lights |
| Last Signal | Activate rooftop communications, timed survival, Victory | Helicopter evacuation cinematic, enhanced audio/VFX |

## 5. Player and interactions
Core: CharacterController, Input System, walk/run/jump, slope handling, third-person Cinemachine camera and collision, shooting with raycast, health/damage, ammo and health pickups, bottle throwing, doors, switches, physics layers/triggers. Enhanced: shoulder aim, recoil, reload, flashlight, crouch, melee, health kit crafting and advanced resource management.
Proposed controls: WASD movement, mouse camera, Shift run, Space jump, E interact, LMB fire, G bottle, H health kit, Esc pause; Enhanced RMB aim, R reload, Ctrl crouch, F flashlight, Tab inventory/crafting, V melee. Core ammunition uses a simple usable ammo pool; magazine/reload behavior belongs to Enhanced.

## 6. NPC AI
Runner (Core): fast, vision cone, range and line-of-sight raycast; Patrol, Investigate, Chase, Attack, Search. Listener (Core): hearing-focused; Wander, Listen, Investigate, Chase, Attack. Both implement vision cone, LOS raycast and hearing with different priorities (Listener has short-range limited vision, not total blindness). Both use NavMesh, tunable Inspector parameters, velocity-driven animation, navigation/stuck and state-transition tests. Brute (Enhanced): slow, strong, durable, distinct pursuit/attack behavior and mini-boss encounter. Enhanced also adds enemy alert sharing. Both students must understand, explain and be able to test gameplay and NPC behavior, including AI contributions.

## 7. Sound mechanic
Sound events carry world position and radius. Proposed tuning (meters): crouch 1.5 (Enhanced), walk 4, run 10, bottle impact 15, gunshot 25, generator alarm 35. Bottle/alarm originate at their respective objects. Values are provisional. Hearing is distinct from audible playback; use spatial audio and test detection boundaries.

## 8. World and presentation
Four compact modular areas, readable navigation, baked NavMesh, lighting cues, semi-realistic assets, cohesive materials. Core: humanoid rigs, idle/walk/run blend tree, action animations, hit feedback, VFX and post-processing, ambient music, spatial audio and volume controls. Enhanced: fog, dust, visual polish, dynamic alarm lighting/music and opening/final cinematics. Higgsfield credits reserved for optional cinematic work. Assets must be licensed for intended team use; no complete game kits or replacement of original gameplay/AI work.

## 9. UI and states
Core: main menu, playing, pause, game over, victory, restart; event-driven health/ammo/objective HUD and world-space interaction prompts. Enhanced: inventory, crafting, richer notifications. HUD should reflect actual ammo model, not imply magazine reload in Core.

## 10. Architecture and collaboration
Component-based C#, ScriptableObjects for configuration where useful, events/interfaces, clear ownership and meaningful commits. Separate gameplay and environment scenes/prefabs where practical. Osman primarily gameplay/NPC; Hayrunisa primarily environment/visuals; both review and understand code. main stable; dev/osman and dev/hayrunisa are existing working branches. No simultaneous edits to shared files without coordination. AI may implement approved gameplay and NPC tasks under AI_WORKFLOW.md. Record AI contributions. Never push directly to main. Live MCP reads and Codex reversible edits are team-reported. Binary LFS transfer and unattended automation remain unverified.

## 11. Delivery gates
Core must be playable from start to victory, with both distinct NPCs, working interactions, UI, audio, animations, Windows standalone build, console/profiler checks, rubric evidence, explainable code, README/asset credits and 2–3 minute gameplay video. Save v1.0-core tag and separate tested build before Enhanced work. Enhanced adds all planned features without jeopardizing Core. No feature is removed from the ultimate plan. STUDENT-CONFIRMED by Osman (2026-12-18): the instructor approved joint submission by Osman and Hayrunisa. The official deadline is 27 December 2026. See RUBRIC.md for evidence limits.

## 12. Open decisions
Final asset selection and licenses, character identity, exact scene dimensions, balance values, input bindings, final extraction timer, performance target, submission channel, cutoff time and late policy. Draft does not claim implementation or successful tests. Follow AI_WORKFLOW.md for shared decisions and commit approval.

## 13. Enhanced sequencing
Tier 1: shoulder aim, recoil/reload, flashlight, crouch, radio/notes. Tier 2: Brute, melee, health-kit crafting, alternate routes, alert sharing and advanced resource management. Tier 3: opening/final cinematics, Brute mini boss, dynamic alarm lights/music, fog/dust and helicopter evacuation. All remain in scope; Core release is the prerequisite. See ROADMAP.md and TEST_PLAN.md.
