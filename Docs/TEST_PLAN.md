# Test plan — acceptance and evidence
Use VERIFIED for direct inspection, TEAM-REPORTED for historical results and STUDENT-CONFIRMED for decisions. Record PASS or FAIL only for executed checks with evidence. Unexecuted checks are NOT RUN. Missing supporting evidence is PENDING EVIDENCE. See PROGRESS.md for sources.

Local branch and tree inspection (TEST-S03) VERIFIED. TEST-S02, TEST-S04 and TEST-S05 have TEAM-REPORTED historical outcomes only. TEST-D01 and TEST-D02 pending review. Other checks remain unverified.
CORE 04 (2026-12-18, base ada2c93, GameplaySandbox): TEST-P01 — AI-REPORTED PASS (Codex, 28/28 automated behavior tests, not independently re-run) and TEAM-REPORTED PASS (Osman, manual keyboard/mouse); 15° slope only, BUG-P02 deferred. TEST-P02 — camera collision configured and inspected (VERIFIED by review); wall/corner/narrow-corridor runs PENDING EVIDENCE. TEST-P03 — NOT RUN, open until GameSession pause/restart exists. No production acceptance inferred from setup.
CORE 05–07.3 (2026-12-19, base 996ce8f, uncommitted, GameplaySandbox): TEAM-REPORTED PASS (Osman, physical keyboard/mouse, 8/8): target damage/death, wall block, kill from behind, ammo, health kit, damage zone, H heal, quest item. AI-REPORTED results in PROGRESS.md. TEST-I01 and TEST-I04 PASS for sandbox scope. TEST-I02 partial (bottle NOT RUN). TEST-I03 partial (bottle throw/impact, door and generator NOT RUN, pending integration). No standalone build tested.
CORE 08–09 / TASK-N01 (2026-12-19, base 6c6eb29, uncommitted, GameplaySandbox, Claude Code via MCP EditorApplication.Step): Runner subcases AI-REPORTED PASS for TEST-AI01 (patrol, cone, range), TEST-AI02 (wall LOS, search then patrol), TEST-AI03 (single hit per attack, cooldown, dodge, no hit through wall, target death), TEST-AI06 Runner (vision parts and hearing radius tested separately), TEST-AI07 Runner partial (route around wall, stuck recovery; door and narrow-passage routes NOT RUN; velocity value verified, no Animator rig). Player/Combat regression AI-REPORTED PASS (shooting Runner, damage zone, grounding). Footstep noise from real movement NOT RUN by AI (virtual input not processed while the Editor was in the background). TEAM-REPORTED (Osman, physical mouse and keyboard, 9/9 PASS): patrol, chase, wall blocks sight, navigation, attack, gunshot noise, run noise, Runner death and Player/HUD regression. Still open: walk-noise radius boundary with real movement, door and narrow-passage routes (TEST-AI07), Animator velocity blend (TEST-AI07, TEST-V01), production scene tests (TEST-L02).
CORE 10 / TASK-N02 (2026-12-19, base 72f81dc, uncommitted, GameplaySandbox, Claude Code via MCP EditorApplication.Step): AI-REPORTED PASS for TEST-AI04 (Listener heard walk at 7 m not 9 m, run at 17.7 m not 21 m, gunshot at 39.6 m not 51 m, bottle at 25 m not 31 m; faint sound gives Listen, a second or loud sound gives Investigate; silent target out of sight ends the chase in Search after 2.5 s), TEST-AI05 (same scene: silent player 10 m ahead seen by Runner only; walk sound at 6 m heard by Listener only; bottle distraction drew the Listener 22 m away on a complete path), TEST-AI06 (both NPCs: range, cone and LOS tested separately, hearing independently; Listener states Patrol, Listen, Investigate, Chase, Attack, Search, Dead observed) and TEST-AI07 partial (both NPCs route around Test_Wall, stuck recovery after 2 s, agent velocity normalized 0.3 patrol and 1.0 chase; door and narrow-passage routes and Animator blend NOT RUN). Runner regression AI-REPORTED PASS after the shared NpcBrain refactor. Long escape and chase validation for both NPCs is deferred to the production scenes (TASK-L01/L02): the sandbox is 40 x 40 m and limited the Runner manual test. TEAM-REPORTED (Osman, physical mouse and keyboard, 8/8 PASS): patrol/listen, movement noise, gunshot noise, chase/attack, slower than Runner, death in four shots, Runner regression and Player/HUD. Limitation (TEAM-REPORTED): the sandbox area and its few walls and obstacles did not allow full validation of complex behavior, escape, hearing-radius boundaries or navigation. Still open: TEST-AI04 boundaries and TEST-AI07 doors, narrow passages and Animator blend in production scenes, TEST-I03 real bottle throw.
CORE 11–12 / TASK-G01 (2026-12-19, base 6c10653, uncommitted, GameplaySandbox, Claude Code via MCP EditorApplication.Step and API calls): AI-REPORTED PASS for TEST-G01 sandbox loop (fuse, generator, service door, radio, 30 s survival in order; out-of-order use refused; repeat activations ignored), TEST-G02 (Runner killed the player during the timer: Lost once, timer frozen, no later win; restart clean), TEST-G03 (timer reached zero: Won once, later lethal damage did not change the outcome) and TEST-P03 by API (pause froze time, timer, NPCs and input, freed the cursor; resume restored them; two restarts left one player, one session and reset objectives). Escape and R through real input NOT RUN by AI. TEAM-REPORTED (Osman, physical keyboard and mouse, 12/12 PASS): HUD, objective order, fuse, generator, NPC alarm reaction, service door, radio, 30 s timer, Escape pause/resume, Victory, Game Over and clean R restart from both outcomes. Still open: TEST-G01 across the four production chapters, TEST-U01 final menus, TEST-B01 and TEST-B02 standalone build.
Test on both Windows laptops with exact editor version and final standalone build. Store date, tester, commit, scene, steps, expected/actual, pass/fail/not run and evidence path. Severity: blocker (cannot build/finish), major (core functionality broken), minor (polish). No invented results.

| ID | Steps | Expected |
|---|---|---|
| TEST-S01 | Clone/fetch approved commit; check Unity version, real LFS binary on both PCs, verify tracked pointer OID and SHA256 of hydrated bytes | Same commit and bytes, no missing assets |
| TEST-S02 | Read project, scene, hierarchy and Console via each client on both PCs, then authorized disposable Codex object test | Live data matches Editor; reversible diff |
| TEST-S03 | Inspect branch refs, setup history and cleanup trees | Expected commits and identical tracked trees |
| TEST-S04 | Build and launch initial Windows smoke scene on both PCs | Both launch outside Editor, no final acceptance credit |
| TEST-S05 | Transfer Cube and Sphere in opposite directions, compare GUIDs, normalized blobs, transforms and components | Match despite text EOL differences, clean reverts |
| TEST-S06 | Transfer approved prefab with materials, textures and nested references | Both machines resolve dependencies and render correctly |
| TEST-S07 | Check compatibility and approval, then inspect installed Cinemachine and compile | Approved version resolves in manifest and lock, no compile errors |
| TEST-S08 | Observe Antigravity startup without explicit file prompt | Automatic instruction loading demonstrated or continue manual reading |
| TEST-S09 | Run approved supervised pilot per NIGHT_TASKS.md | Bounded stop and scoped changes only, unattended execution still unproven |
| TEST-AS01 | Inspect registry proof before import | Source, both seats, sharing rights, attribution, URP, size and LFS reviewed |
| TEST-P01 | Walk/run/jump on flat/slope, release input | Responsive movement, gravity and grounded state |
| TEST-P02 | Orbit camera near wall/door | No wall clipping or uncontrolled rotation |
| TEST-P03 | Pause/resume/restart while moving | Input and time recover; no duplicate player |
| TEST-I01 | Shoot target, wall and empty ammo | Correct hits, cooldown, no negative ammo |
| TEST-I02 | Pick up ammo/health/bottle, use kit | Counts and health clamp, pickup consumed once |
| TEST-I03 | Throw bottle, use door/generator at valid/invalid range | Physics landing, sound at impact, prerequisites enforced |
| TEST-I04 | Apply damage, heal and repeat lethal hit | Health bounded, damage applied once per hit, death emitted once |
| TEST-AI01 | Runner patrol, enter cone, leave cone | Correct states and distance checks |
| TEST-AI02 | Hide behind wall; lose sight | LOS blocks detection; last-known search then patrol |
| TEST-AI03 | Attack in/out of range, blocked path | Cooldown and single damage; safe stuck recovery |
| TEST-AI04 | Listener hears walk/run/gun/bottle at inside/outside radius | Appropriate cue response, no omniscient chase |
| TEST-AI05 | Compare both NPCs same scene; distract Listener away | Distinct observable behavior and valid NavMesh path |
| TEST-G01 | Complete all four chapters in order | Objective progression, fuse/power/roof/radio gates |
| TEST-G02 | Die during final timer; restart | Game Over once, timer stops, clean reset |
| TEST-G03 | Survive final timer | Victory once; no conflicting defeat or repeated completion |
| TEST-L01 | Navigate intended route without external help | Readable layout, no softlocks |
| TEST-L02 | Check colliders, doors, navmesh and lighting | No fall-through, stuck NPCs or missing materials |
| TEST-V01 | Move, fire, attack, receive damage | Locomotion/action animation, feedback and VFX visible |
| TEST-U01 | Compare HUD to actual counts, test all menus | Accurate UI, usable pause/restart/quit |
| TEST-A01 | Move near sound sources, change volume, pause | Spatial audio and volume behave as intended |
| TEST-C01 | Inspect component boundaries, ScriptableObjects, interfaces/events and meaningful commits. Both students explain core code and NPC transitions | Single-purpose components, configuration assets and event wiring verified. Reviewed gameplay and NPC source with student and AI contributions identified |
| TEST-B01 | Build Windows x64 with approved scenes; launch outside Editor | Build succeeds; no missing dependencies |
| TEST-B02 | Full standalone playthrough on both PCs | Start-to-victory and defeat/restart pass |
| TEST-B03 | Profile representative worst scene; inspect console/logs | Record FPS/frame time/memory; no unresolved errors/blockers |
| TEST-E01 | Shoulder aim/reload/recoil/flashlight/crouch, melee, health-kit crafting, inventory UI, notifications and advanced resources | Correct controls, magazine/reserve counts, costs, UI feedback and state changes |
| TEST-E02 | Brute, alert sharing, alternate route, mini boss | Distinct behavior, valid NavMesh and animation, playable routes and encounter |
| TEST-E03 | Intro/final/heli, radio/notes, environmental storytelling, dynamic alarm music/lights, fog/dust and enhanced audio/VFX | Readable licensed content, correct state transitions, cinematics skippable or robust, no blocked gameplay |
| TEST-E04 | Repeat all mandatory Core tests on Enhanced build | No regressions |

## Release gate
Require reviewed TEST-D01 and TEST-D02 evidence and proof for every rubric criterion. Ensure all mandatory Core tests pass after any necessary fixes and retests, no known blockers, working Windows build on both PCs, credits/licenses/README, gameplay video 2–3 min, student explanation. Save actual release commit tag `v1.0-core`, build archive and separate backup. Verify submission channel and cutoff separately. Optional workflow pilots do not gate release. Enhanced gate repeats Core regression plus TEST-E01–TEST-E04. Proposed performance target 1080p/60 FPS on RTX3060, record actual measurements and settings; not an official threshold.

## Evidence template
Test ID | Evidence source | Date | Tester | Commit | Editor/build | Steps | Expected | Actual | Status | Evidence | Bug ID. Keep large videos/builds out of Git unless approved; store separately.

## Added rubric acceptance checks
| ID | Steps | Expected |
|---|---|---|
| TEST-AI06 | Test cone, occlusion raycast and hearing independently for both NPC types; observe each of their five states | Both combine all three sensors with distinct priorities; no tracking through walls by vision |
| TEST-AI07 | Repeat routes around obstacles, doors and narrow passages; observe animation during locomotion | Correct paths and recovery, no stuck agents during tests, blend speed follows agent velocity |
| TEST-C02 | Compare gameplay and NPC changes with contribution records. Have both students explain decisions and demonstrate how to test the code | Both students understand, explain and can test the implementation. AI work is clearly attributed |
| TEST-D01 | Verify instructor approval for shared submission and announced deadline | Review dated student confirmation in PROGRESS.md against RUBRIC.md, record reviewer, source, date, joint scope and exact deadline. No written evidence assumed. PENDING EVIDENCE until recorded |
| TEST-D02 | Review task links, academic boundaries, root hashes and rubric weights | Shared instructions match, ten weights total 100, no missing mappings |
