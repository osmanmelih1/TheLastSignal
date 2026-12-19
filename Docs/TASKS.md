# Task board — 18 December 2026
Owners are primary. Dependencies apply to integration and acceptance. Start independent preparation immediately on separate owned paths. One writer per scene, prefab or shared config. See PROGRESS.md for checkpoint evidence. TASK and TEST numbers are separate namespaces. Shared test IDs require only the relevant subcase per task and full coverage at release.

| ID | Owner | Task | Depends | Acceptance | Status |
|---|---|---|---|---|---|
| TASK-S01 | Both | Repo/branch setup | — | TEST-S03 (9e53468 and local branch refs) | DONE / VERIFIED |
| TASK-S02 | Both | Live project, LFS binary transfer, build | TASK-S01 | TEST-S01, TEST-S04 (binary via TASK-S06 only) | PARTIAL / TEAM-REPORTED smoke |
| TASK-S03 | Both | CLI/MCP read + controlled edit | TASK-S01 | TEST-S02 (Codex edits only) | DONE / TEAM-REPORTED |
| TASK-S04 | Both | Approve docs and rubric | TASK-S01 | TEST-D01, TEST-D02 (rubric mapping and synchronized instructions) | IN PROGRESS / STUDENT-CONFIRMED decisions |
| TASK-S05 | Hayrunisa | Asset shortlist/registry | TASK-S04 | TEST-AS01 | TODO |
| TASK-P01 | Osman | Player input/movement/camera | TASK-S04, TASK-S09 | TEST-P01, TEST-P02 | DONE (CORE 04) / AI-REPORTED + TEAM-REPORTED; TEST-P02 corridor subcases PENDING EVIDENCE; BUG-P02 deferred |
| TASK-P02 | Osman | Health/weapon/inventory/interaction | TASK-P01 | TEST-I01, TEST-I02, TEST-I03, TEST-I04 | DONE (CORE 05–07.3 basic mechanics) / AI-REPORTED + TEAM-REPORTED (Osman 8/8 manual). Bottle pickup/throw DONE (CORE 13 basic mechanics) / AI-REPORTED + TEAM-REPORTED (Osman 11/11 manual, sandbox-limited). Door/generator prerequisites covered by TASK-G01. Open: bottle distraction and NPC hearing-distance validation in production scenes (TEST-AI04, TEST-AI05, TEST-I03, TEST-L02). See PROGRESS.md |
| TASK-N01 | Osman | Sound bus and Runner | TASK-P02 | TEST-AI01, TEST-AI02, TEST-AI03, TEST-AI06, TEST-AI07 (Runner subcases) | DONE (CORE 08–09 basic mechanics) / AI-REPORTED + TEAM-REPORTED (Osman 9/9 manual). Open: Animator rig and velocity blend, door and narrow-passage routes, walk-noise radius boundary with real movement, production scene integration. See PROGRESS.md |
| TASK-N02 | Osman | Listener and distinct hearing | TASK-N01 | TEST-AI04, TEST-AI05, TEST-AI06, TEST-AI07 (both NPCs) | DONE (CORE 10 basic mechanics) / AI-REPORTED + TEAM-REPORTED (Osman 8/8 manual, sandbox-limited). Open: production scene validation (long escape/chase, hearing boundaries, navigation), Animator rig and velocity blend, door and narrow-passage routes, real bottle throw. See PROGRESS.md |
| TASK-L01 | Hayrunisa | City/hospital modular greybox | TASK-S04 | TEST-L01 (city and hospital) | GREYBOX DONE / TEAM-REPORTED (Hayrunisa), merged in integration/core (CORE 14.2). Scene references and NavMesh binding VERIFIED (CORE 14.3). TEST-L01 and Player/NPC tests NOT RUN |
| TASK-L02 | Hayrunisa | Generator/roof greybox and NavMesh | TASK-L01 | TEST-L01, TEST-L02 (all four areas, greybox navigation) | GREYBOX + NAVMESH DONE / TEAM-REPORTED (Hayrunisa, 40/40 technical route checks), merged in integration/core (CORE 14.2). Scene references and NavMesh binding VERIFIED (CORE 14.3). TEST-L01, TEST-L02 and real Player/NPC tests NOT RUN |
| TASK-G01 | Osman | Objective/state/final timer | TASK-P02, TASK-L02 | TEST-G01, TEST-G02, TEST-G03, TEST-P03 | DONE (CORE 11–12 sandbox basic mechanics) / AI-REPORTED + TEAM-REPORTED (Osman 12/12 manual). Sandbox regression on integration/core: AI-REPORTED (CORE 14.3) + TEAM-REPORTED (Osman 8/8, CORE 14.4) for Player, Combat, Runner, Listener, Bottle and GameSession. ForgottenCity integrated (CORE 15): AI-REPORTED + TEAM-REPORTED (Osman 16/16 manual). SilentHospital integrated with real ForgottenCity transition and carry-over (CORE 16): AI-REPORTED + TEAM-REPORTED (Osman 18/18 manual); Awakening integrated with real SilentHospital transition (CORE 17): AI-REPORTED + TEAM-REPORTED (Osman general manual play, chapter completed, detailed checks partial); LastSignal integrated with real Awakening transition, radio-triggered wave spawner and 90 s survival to Won (CORE 18): AI-REPORTED + TEAM-REPORTED (Osman 16/16 manual); Build Settings hold the four production chapters only. CORE 19: automated end-to-end runner (`Assets/_Game/Tests/E2E`) passes all four chapters, victory, defeat, restart and the Awakening direct start in the Editor and in a standalone Windows development build (AI-REPORTED, 95/0 after CORE 19.2 review, no artificial help; test hooks excluded from release builds, verified); generator aim and build NavMesh agent warning fixed. Open: Awakening dynamic alarm spawn (spawn markers unused), Level Design & Gameplay Polish (ForgottenCity: narrow, too easy with one Runner, little content; LastSignal: four enemies too few, winning easy, atmosphere not yet judgeable), final menus (TASK-U01) and standalone build tests (TEST-B01, TEST-B02). See PROGRESS.md |
| TASK-V01 | Hayrunisa | Models/rigs/animations/lighting/VFX | TASK-S05, TASK-N02 | TEST-V01, TEST-L02, TEST-AI07 | TODO |
| TASK-U01 | Both | HUD/menu and audio | TASK-G01, TASK-V01 | TEST-U01, TEST-A01, TEST-P03 | TODO |
| TASK-R01 | Both | Core gate, docs/build/video | TASK-S02, TASK-S04, TASK-S05, TASK-P01, TASK-P02, TASK-N01, TASK-N02, TASK-L01, TASK-L02, TASK-G01, TASK-V01, TASK-U01 | TEST-C01, TEST-C02, TEST-D01, TEST-D02, TEST-B01, TEST-B02, TEST-B03 (G0–G4, all Core functional tests, full release gate and separate tested build) | BLOCKED |
| TASK-E01 | Osman | Shoulder aim/recoil/reload/flashlight/crouch | TASK-R01 | TEST-E01 (controls) | BLOCKED |
| TASK-E02 | Hayrunisa | Radio and notes and environmental storytelling | TASK-R01 | TEST-E03 (story content and credits) | BLOCKED |
| TASK-E03 | Osman | Brute, melee, alert sharing, health-kit crafting, advanced resource management, inventory UI and richer notifications | TASK-R01 | TEST-E01, TEST-E02 (combat, resources, UI and alerts) | BLOCKED |
| TASK-E04 | Hayrunisa | Alternate routes/Brute presentation | TASK-E03 | TEST-E02 (routes, presentation and NavMesh) | BLOCKED |
| TASK-E05 | Both | Mini boss, dynamic alarm lights/music | TASK-E03, TASK-E04 | TEST-E02, TEST-E03 (encounter and dynamic alarm) | BLOCKED |
| TASK-E06 | Hayrunisa | Intro/final, helicopter evacuation, fog/dust, enhanced audio/VFX | TASK-R01 | TEST-E03 (robust or skippable cinematics and atmosphere) | BLOCKED |
| TASK-R02 | Both | Enhanced regression/release | TASK-E01, TASK-E02, TASK-E03, TASK-E04, TASK-E05, TASK-E06 | TEST-E01, TEST-E02, TEST-E03, TEST-E04, TEST-B01, TEST-B02, TEST-B03 (all Enhanced subcases and full Core regression on both PCs) | BLOCKED |
| TASK-S06 | Both | Real binary LFS transfer, child of TASK-S02 | TASK-S01 | TEST-S01 | DONE / VERIFIED (Osman PC) + TEAM-REPORTED (Hayrunisa PC): two-way PNG/OBJ LFS transfer, 7a57be5 and 87b7165 on test/lfs-transfer. Small files only, large-asset performance not tested. See PROGRESS.md |
| TASK-S07 | Both | Bidirectional basic prefab record | TASK-S01 | TEST-S05 | DONE / TEAM-REPORTED |
| TASK-S08 | Both | Complex dependency transfer | TASK-S01 | TEST-S06 | DONE / VERIFIED (Osman PC, Unity MCP) + TEAM-REPORTED (Hayrunisa PC): nested prefab, OBJ mesh, URP/Lit material and texture resolved after two-way transfer. See PROGRESS.md |
| TASK-S09 | Osman | Verify Cinemachine compatibility, installation approval and compilation | TASK-S01 | TEST-S07 | PARTIAL / 3.1.8 installed locally, approval and compile evidence pending |
| TASK-S10 | Hayrunisa | Optional automatic GEMINI.md discovery | — | TEST-S08 | TODO |
| TASK-S11 | Both | Optional supervised night pilot | — | TEST-S09 | TODO |

Count the binary result once under TASK-S02. Complex transfers require their own evidence before relying on shared dependencies. Manual workflows allow production without TASK-S10 or TASK-S11. See ROADMAP.md for the Core checkpoint.

## Deferred follow-ups from CORE 04 review (2026-12-18)
| ID | Severity | Finding | Target task |
|---|---|---|---|
| BUG-P02 | LOW (deferred) | Held W keeps the player on a ramp edge; falls on release. Root cause unverified. Hypothesis: `climbing` check (PlayerMotor.cs:76) fires while walking uphill along a sloped edge (velocity.y > 0, edge normal tilted downhill). Verify with per-frame logs of supported/climbing/edgeNormal/velocity.y | Retest before TASK-R01; fix with TASK-L02 ramps |
| REV-P01 | MEDIUM | Ground stick 2 m/s loses contact on descents steeper than ~18° sprinting / ~30° walking; jump input may drop | Before TASK-L02 level slopes |
| REV-P02 | MEDIUM | RESOLVED in CORE 11–12 (AI-REPORTED): GameSession owns Escape for pause (`PlayerCamera.EscapeReleasesCursor` off), pause disables player input and frees the cursor, resume locks it again. Physical Escape pause/resume TEAM-REPORTED PASS | CLOSED |
| REV-P03 | LOW | RESOLVED in CORE 08–09 (AI-REPORTED): PlayerMotor `groundMask` excludes Player, Enemy and Projectile layers. Player prefab on layer Player, Runner on Enemy | Physical slope retest with TASK-L02 |
| REV-P04 | LOW | RESOLVED in CORE 08–09: PlayerMotor exposes IsGrounded, PlanarVelocity, PlanarSpeed, IsSprinting. Used by PlayerNoise | Animation use with TASK-V01 |
| REV-P05 | LOW | RESOLVED in CORE 11–12: `PlayerMotor.Teleport(position, yaw)` and `PlayerCamera.SetYaw`; restart reloads the scene | Checkpoints if added later |
| BUG-F01 | LOW | RESOLVED in CORE 17 (AI-REPORTED): pickups hide at Start when the player already owns the weapon or quest item | CLOSED |
| OPEN-H01 | LOW | Starting SilentHospital directly gives the prefab default armed player; JobTempAlloc internal warnings appear only during editor frame stepping, never in standalone E2E runs (CORE 19), cause unverified | Review before TASK-R01 |
| OPEN-B01 | MEDIUM | Every player build rewrites ProjectSettings (preloaded assets, batching, Graphics/URP shader prefiltering; once UnityConnect enabled) and URP assets; restored after CORE 19 builds | Team decision before TASK-R01 build |
| REV-P06 | LOW | No terminal fall speed; Escape/click read from devices, not rebindable actions | TASK-U01 (optional) |

## Work item template
ID / owner / branch / permitted paths / dependencies / acceptance tests / rollback point / status / commit / test evidence / blockers. Use small tasks (one outcome), never let agents claim DONE without evidence.

AI may implement explicitly approved gameplay and NPC tasks under AI_WORKFLOW.md. Record AI contributions, student review and test evidence separately.
