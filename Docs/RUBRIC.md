# Official 3D rubric mapping — verified source, implementation pending
Version 0.2 | 2026-12-17
Source: CSE 4213 Game Programming — Final Project Rubric, 30 Nov 2026, 7 pages. Relevant pages: 1, 4–7. Official requirements below are paraphrased; implementation and tests are our proposed evidence, not awarded grades. Only the 3D track applies.

| Official criterion / page | Points | Excellent requirements | Core implementation and evidence |
|---|---:|---|---|
| NPC and enemy AI / 4 | 25 | At least two distinct NavMeshAgent NPC types; each has FSM/behavior tree with at least four states; perception combines vision cone, LOS raycast, and hearing or NPC alerting; animation follows agent velocity; no stuck NPCs | Runner vision-dominant, Listener hearing-dominant with limited vision; both use cone, LOS and hearing; five states each; TEST-AI01–TEST-AI07, inspector configuration and live demo |
| Player control and camera / 4 | 15 | Character controller, Input System, smooth movement, jumping and slopes; Cinemachine camera collision without wall clipping | TEST-P01–TEST-P03; wall, corner, narrow corridor and slope tests |
| Core loop and game state / 5 | 10 | Clear goal, win/lose, working main menu, pause, game over and restart; central state manager | Four-area objective chain, GameSession, victory and defeat; TEST-G01–TEST-G03, TEST-P03, TEST-U01 |
| Level and environment design / 5 | 10 | One complete level with distinct areas built with ProBuilder, Terrain or modular assets; lighting guides player; correctly baked NavMesh throughout | Four connected areas form one complete level; modular art, lighting and baked surfaces; TEST-L01–TEST-L02 |
| 3D physics and interaction / 5 | 8 | Correct Rigidbody, colliders, triggers, layers, raycasts; at least two interactive object types | Pickups, doors, switch and Rigidbody bottle; TEST-I01–TEST-I03 |
| UI and HUD / 5 | 7 | Event-driven HUD, world-space elements such as interaction prompts or NPC health bars, readable menus | Health/ammo/objective events, world-space prompts; TEST-U01 |
| Animation and visual feedback / 5 | 8 | Humanoid/rigged characters; Animator idle/walk/run blend trees and action states; VFX, hit feedback and careful post-processing | Player and NPC rigs, velocity blend, attack/hit actions; TEST-V01 |
| Audio / 6 | 5 | Music and spatial 3D audio for NPCs and environment; menu volume control | Music, spatial footsteps/creature/environment sounds, mixer; TEST-A01 |
| Code architecture / 6 | 7 | Small single-purpose components, no god class, ScriptableObjects, events/interfaces, meaningful Git commits | Component design, config SOs, event-driven UI, documented student and AI contributions; TEST-C01, TEST-C02 |
| Build, stability and performance / 6 | 5 | Standalone runs without crashes or Console errors; stable frame rate checked using Profiler | Windows build on both PCs, profiler capture, clean logs; TEST-B01–TEST-B03 |
| Total | 100 | | All criteria remain untested until evidence exists |

## Scoring (page 1)
Excellent = 100% of criterion points; Good = 75%; Basic = 40%; Missing = 0%. Excellent is reliable, clearly designed rather than copied and Inspector-tunable. Good has minor gaps or bugs; Basic is minimal, hard-coded or unreliable; Missing includes inability to explain code or a feature that fails in the build. Sum criterion weight times achieved fraction. No grade guaranteed. The official scope guidance (page 6) is about 5–10 minutes of complete polished play, not a large unfinished world.

## Mandatory submission and rules (page 7)
- Git repository containing Unity 6.3 LTS project, proper Unity .gitignore and commit history.
- Standalone Windows or macOS build; without a build, the build criterion is zero.
- Gameplay video 2–3 minutes showing all features to be graded; features absent from both video and demo are not graded.
- README with controls, chosen track, features mapped to criteria and credits for every third-party asset.
- Live demo in final week, including code questions.
- Third-party art, audio and fonts allowed if credited. Complete game templates/kits not allowed. The team's page 7 summary requires understanding tutorial and AI-generated code and assigns gameplay code, especially NPC/AI logic, to students. See the separately reported instructor permission below.
- Page 1 describes one original game per student. The PDF does not establish the joint exception, deadline or late policy.

## Separate course decisions
STUDENT-CONFIRMED by Osman (2026-12-18): the instructor approved joint submission by Osman and Hayrunisa. The official deadline is 27 December 2026. No written confirmation claimed. TEST-D01 remains pending evidence review. Submission channel, exact time and late policy remain open.

**AI development policy (2026-12-18, STUDENT-CONFIRMED by Osman).** Osman reports that the instructor permits AI to write and modify gameplay and NPC code directly and perform Unity integration. Written confirmation has not been verified. The project owner approved this workflow under AGENTS.md and AI_WORKFLOW.md. Both students must understand, explain and be able to test the code and disclose AI contributions. The rubric criteria and weights remain unchanged.

## Evidence register
For each criterion: page, owner, commit, scene, test IDs, actual result, screenshot/video timestamp, demo explanation, unresolved issues. Status: NOT TESTED for all. Joint permission: STUDENT-CONFIRMED. Core release gate requires evidence and confirmed submission arrangement.
