# Progress — 2026-12-18

## VERIFIED — local repository inspection
- Unity 6000.3.30f1, URP 17.3.0, Input System 1.20.1, AI Navigation 2.0.17 and Unity MCP 10.3.1-beta.13. Cinemachine 3.1.8 is installed locally. See TECHNICAL_DESIGN.md for sources. TEST-S07 compilation check NOT RUN.
- Local checkpoints after prefab cleanup (no remote refresh):
  - main: 505464896af550ac4060b8cafc852094b69ec753
  - dev/osman: 62f29bf9df8c853bff87cb61645a57180590003a
  - origin/dev/hayrunisa: 966a17f090dac357e3fe5d672bd0de4afd97628d
- All three trees: db45a973f2a5b5353d8b4dd10b2c78e81fd6ce1c. Equal tracked contents, distinct commits. Setup 9e53468, MCP pin 07b8105, shared instructions c8da037 and 62edeee. Temporary prefab commits 9fb1157 and 1ff5413 reverted by 62f29bf and 966a17f respectively.
- Osman, dev/osman, steps 19.5.1–19.6: ten imported documents matched source SHA256 before integration. Documentation and common instructions under local review. No release or runtime result implied.

## TEAM-REPORTED — historical checks on both PCs
- Git/LFS configured. Same Unity version and URP, shared project opened, initial Windows smoke builds built and launched. Final production build pending.
- Codex, Claude Code and Antigravity CLI installed and live MCP reads completed on both PCs. Codex reversible creation/deletion completed. Three historical TransformHandle serialization warnings during Osman's creation test, cause unknown. Capture logs if repeated.
- Both developers have Owner access to the Unity Cloud project identified in TECHNICAL_DESIGN.md.
- Osman Cube to Hayrunisa and Hayrunisa Sphere to Osman succeeded. GUIDs, normalized Git object hashes, transforms and components checked. LF/CRLF explained raw SHA256 differences for prefab text. Temporary local test branches removed. Both PCs reopened Unity after cleanup with zero Console errors and warnings.
- Earlier rubric review covered pages 1 and 4–7 and ten weights. PDF not independently rechecked during integration.

## Decisions and pending evidence
STUDENT-CONFIRMED by Osman (2026-12-18): the instructor approved joint submission by Osman and Hayrunisa. The official deadline is 27 December 2026. No written instructor evidence claimed. See RUBRIC.md and TEST-D01.

TASK-S04 (2026-12-18, Osman, dev/osman, base ada2c93) — Osman reports instructor permission for AI to write and edit gameplay and NPC code and integrate it in Unity. Written confirmation has not been verified. See RUBRIC.md for the source distinction. Codex updated the shared instructions and related documentation only. No gameplay or Unity changes in this task.

TASK-P01 / CORE 04 (2026-12-18, Osman, dev/osman, base ada2c93) — Codex implemented PlayerMotor.cs, PlayerCamera.cs, Player.prefab and the GameplaySandbox integration (Cinemachine 3.1.8 CinemachineCamera + ThirdPersonFollow with obstacle avoidance; test ramp 15°, step, wall, obstacle). Evidence, kept separate:
- AI-REPORTED (Codex): 28/28 automated behavior tests passed; Unity Console 0 errors, 0 warnings. Not independently re-run.
- TEAM-REPORTED (Osman): basic play with physical keyboard and mouse verified; BUG-P01 (edge sticking without input) fixed and retested.
- VERIFIED (Claude Code independent read-only review): code, prefab and scene diff inspected; active scene GameplaySandbox not dirty; Console showed no script errors (one MCP-for-Unity WebSocket log only). Verdict APPROVED WITH MINOR ISSUES. No Play Mode or tests run by the reviewer.
- Open: BUG-P02 deferred; TEST-P02 wall/corner/narrow-corridor subcases PENDING EVIDENCE; TEST-P03 open until GameSession exists. Review follow-ups recorded in TASKS.md.

Core player controller exists; remaining production gameplay has not started. Asset selection/import incomplete. Real LFS binary and complex dependency transfers, final builds, performance and rubric acceptance remain unverified. Automatic GEMINI.md discovery and unattended automation unverified. Next: TASK-S06 and TASK-S09 alongside independent preparation.

Update after each task: date, owner, branch/commit, completed work, evidence, blockers, next task. Do not overwrite Hayrunisa's independent setup report.

## TASK-P02 / CORE 05–07 — 2026-12-18

Osman owns the task and approved scope and testing on dev/osman, clean base `996ce8f`. Codex authored the implementation, Unity integration and checks below. Student review, physical input and independent replication remain pending. No commit. Rollback point is the base above. Isolate this task's diff, revert only its three modified Unity files and task notes, and remove only its newly introduced files with their matching metadata after approval.

Under `Assets/_Game`, Codex added Combat (Health, IDamageable, Weapon, SandboxTarget), Player (Inventory, PlayerAim, PlayerActions), Interaction (IInteractable, Interactor, Pickup) and Config (WeaponConfig, PickupConfig) scripts. PlayerCamera gates input before PlayerActions. PlayerMotor and input bindings are unchanged. Player.prefab uses a single ammo pool and camera-centre targeting with a second line of sight from CameraTarget. GameplaySandbox adds Target_Clear, Target_BehindWall and three trigger prefabs from Prefabs/Interactables. Config assets are CoreWeapon, Ammo, HealthKit and Fuse.

### AI-REPORTED evidence

Unity 6000.3.30f1 Windows Editor, GameplaySandbox. Local MCP `refresh_unity`, `manage_editor` play/stop, in-memory `execute_code` assertions and virtual Input System mouse/keyboard, `read_console`. The observations below are the evidence record. No persistent test runner or standalone build. Some checks repositioned colliders during play only. A first wall probe hit Player and skipped firing. The corrected run used PlayerAim and checked each shot separately. The final pass used the saved placement.

| Check | Observed |
|---|---|
| I01, REV-P02 PASS | Escape and reacquire plus hold left 12 rounds. Four subsequent clicks gave 75, 50, 25, 0 HP, 8 rounds and one target deactivation. Immediate second shot rejected, firing after 0.30 s accepted. Test_Wall and player-side cover blocked damage. Empty pool stayed at 0. |
| I02 partial | Short E ignored, held E granted 8 rounds once. Kit retained at full HP, H healed 90 to 100 and 50 to 85. Ammo and kit caps 60 and 3. Duplicate fuse rejected. Bottle pickup NOT RUN. |
| I03 partial | Interactor accepted pickups at 2 m forward, refused at 4 m and behind camera-side or player-side cover. All three saved placements reachable from spawn. Bottle throw/impact, door and generator prerequisites NOT RUN. These systems are outside this slice. |
| I04 PASS | Damage and healing emitted 40, 45, 100, 0 from 50 HP. Repeat lethal damage and healing after death rejected, one death event. Dead player could not shoot, interact or use kits. |
| P01 PASS | Walk 3.5 m/s, run 6 m/s, release to zero, jump about 1.20 m and land on flat ground and the 15° ramp. Existing BUG-P02 edge case NOT RUN. |
| P02 PASS for tested geometry | Mouse orbit by wall, corner and 2 m opening. No blocked camera-to-target segments over 637, 672 and 967 frames respectively, yaw error below 0.001°, camera returned to 4 m. No production door tested. P03 NOT RUN pending GameSession. |

Script compilation succeeded. A pre-existing MCP WebSocket warning recurred on reload. Final Console had zero errors and warnings. The cleanup helper initially looked up an inactive target. Both synthetic devices were verified and removed by ID. Play Mode off, scene saved and clean. Inspected `git status --short --branch --untracked-files=all`, `git diff --stat` and `git diff --check`. Unity's empty serialized name fields have trailing spaces. Preserve generated YAML. Next, student review and physical retest, then TASK-N01. Retain outstanding shared test cases for later integration.

## TASK-P02 / CORE 07.2 Gameplay Test HUD — 2026-12-18

Osman approved scope, MCP scene edits, Play Mode and regression tests on dev/osman (uncommitted, on top of CORE 05–07). Claude Code authored. Temporary sandbox HUD only, not TASK-U01.

Added `UI/SandboxHud`, `UI/WorldHealthBar`, `UI/HudFactory` (code-built uGUI, legacy built-in font, no TMP import) and `Combat/DamageZone`. `SandboxTarget` now flashes on hit, disables colliders, topples and then deactivates. `Weapon.OnHit(lethal)`, `Inventory.QuestItemCount` and `Inventory.OnQuestItemAdded` added. GameplaySandbox: `SandboxHUD`, `Test_DamageZone` at (3,0,-5) (10 dmg/s, floor 20 HP) and WorldHealthBar on both targets.

AI-REPORTED (MCP execute_code, EditorApplication.Step, virtual keyboard with Game View focused): Target_BehindWall blocked by Test_Wall from the front, from behind 75/50/25/0 with hitmarker (red on kill), bar "DESTROYED", collider off, deactivated. Zone ticked 90→50 while inside, stopped on walking out and after teleport (fix: per-tick overlap check). Held E: hold bar 0→1, kit picked up, notification. H healed 40→75 once per press, no effect with 0 kits. Fixed initial-snapshot order bug (Health.Awake may run after sibling OnEnable). Console 0 errors/warnings. Physical mouse/keyboard retest NOT RUN.

## TASK-P02 / CORE 05–07.3 checkpoint — 2026-12-19

Osman, dev/osman, base `996ce8f`, uncommitted. TEAM-REPORTED (Osman, physical mouse and keyboard, Unity Editor, GameplaySandbox): 8/8 manual checks PASS: target damage and death, wall blocks shots, kill target from behind, ammo pickup, health kit pickup, damage zone, H heal and quest item (fuse) pickup.

Checkpoint inspection by Claude Code (read-only): Unity Console 0 errors and 0 warnings, GameplaySandbox active and not dirty. Local AI configuration (`.codex/`, `.claude/settings.local.json`) is ignored and excluded. `git diff --check` reports only Unity-generated empty `m_Name:` trailing spaces, preserved.

TASK-P02 basic mechanics recorded as DONE. Open integration tests retained: bottle pickup/throw and impact sound (TEST-I02, TEST-I03), door and generator prerequisites (TEST-I03), TEST-P03 pending GameSession, REV-P02 pause integration with TASK-G01. Next: commit approval, then TASK-N01.

## TASK-N01 / CORE 08–09 SoundBus and Runner — 2026-12-19

Osman approved scope, code, MCP, prefab, scene, compilation and Play Mode on dev/osman, base `6c6eb29`, uncommitted. Osman separately approved adding five layers to the shared `ProjectSettings/TagManager.asset`: 6 Player, 7 Enemy, 8 World, 9 Interactable, 10 Projectile. Collision matrix unchanged. Unity also bumped the TagManager serialized version on save. Claude Code authored.

Added Audio/SoundBus (SoundKind Walk, Run, Gunshot, BottleImpact, Alarm; safe subscribe/unsubscribe), Player/PlayerNoise (footsteps from PlayerMotor state, gunshot from Weapon.OnFired), Config/NoiseConfig and Config/NpcConfig, AI/VisionSensor, AI/HearingSensor, AI/PatrolRoute, AI/RunnerBrain (Patrol, Investigate, Chase, Attack, Search, Dead), AI/AgentAnimationDriver with INpcAnimationSource (agent velocity to optional Animator Speed/Attack/Dead) and sandbox-only AI/NpcDebugLabel. PlayerMotor: `groundMask` (REV-P03) and read-only movement state (REV-P04). Assets: Config/RunnerConfig, Config/PlayerNoise, Art/Materials/M_Runner, Prefabs/Enemies/Runner (Enemy layer, NavMeshAgent, 75 HP, WorldHealthBar). Player.prefab moved to layer Player, PlayerNoise added. GameplaySandbox: NavMeshSurface `NavMesh` (render meshes, excludes Player/Enemy/Interactable/Projectile), baked data `Scenes/GameplaySandbox/NavMesh-NavMesh.asset`, `Runner_PatrolRoute` (4 waypoints north of Test_Wall), Runner at (10,0,14). Camera collision filter now ignores Player and Enemy layers.

### AI-REPORTED evidence (MCP execute_code, EditorApplication.Step at 0.02 s)

| Check | Observed |
|---|---|
| TEST-AI01 | Patrol at 2 m/s, normalized speed 0.31. Player 8 m in front seen, 8 m behind not seen (out of cone), 20 m not seen (range). Patrol to Chase on sight |
| TEST-AI02 | Player behind Test_Wall at 8 m: in range and cone, LOS blocked. Chase to Search 0.52 s after losing sight, Search to Patrol after 6.02 s, never re-acquired |
| TEST-AI03 | In range 3.6 s: three attacks, 15 damage each at 1.56 s intervals (0.35 s windup + 1.2 s cooldown). Dodge during windup: resolved false, no damage, back to Chase. 1.2 m through the wall: no damage, Search. Lethal: one death event, then Patrol |
| TEST-AI06 Runner | Walk sound (r 4) at 6 m ignored, run sound (r 10) heard, Investigate at the sound point, arrive, wait 3.02 s, Patrol. Real Weapon.TryFire published a gunshot heard from 20 m outside the cone |
| TEST-AI07 Runner partial | Path around Test_Wall complete (6 corners), reached in 3.48 s with no stalled frames. Zero speed in patrol detected as stuck after 2.02 s, then patrol continued. Door and narrow-passage routes NOT RUN |
| Regression | Player grounded on layer Player with new mask. Camera-centre shots killed the Runner in 3 hits at 0.26 s spacing. Dead: agent and colliders off, hearing off, no reaction to later sound, visual toppled. Damage zone 85 to 65 |

The first shooting attempt missed because the test aimed from the camera pivot instead of the camera, a test-script error. The corrected run is the result above. Footstep noise from real movement NOT RUN: virtual keyboard input was not processed while the Editor was in the background, so the test device was removed by ID. Physical mouse and keyboard retest NOT RUN. No Animator rig yet, so animation is limited to the velocity value. Player death has no restart until GameSession (TASK-G01). Final Console: 0 errors, 0 warnings (an earlier MCP WebSocket warning recurred after reload). Play Mode off, scene saved and clean. Next: student physical retest, review, then commit approval and TASK-N02.

## TASK-N01 / CORE 08–09 checkpoint — 2026-12-19

TEAM-REPORTED (Osman, physical mouse and keyboard, 9/9 PASS): patrol, chase, wall blocks sight, navigation, attack, gunshot noise, run noise, Runner death and Player/HUD regression. TASK-N01 basic mechanics recorded as DONE. Open: Animator rig and velocity blend, door and narrow-passage routes, walk-noise radius boundary with real movement, production scene integration (TEST-AI07, TEST-V01, TEST-L02). Checkpoint inspection by Claude Code: Console 0 errors and 0 warnings, GameplaySandbox saved and clean, every new asset has its .meta, the scene NavMeshSurface references `NavMesh-NavMesh.asset` by GUID. That NavMesh data is a 13 KB Unity binary file. No LFS rule covers `.asset`, so it is committed as a normal Git binary. Approved TagManager layers 6–10 included. Next: TASK-N02 Listener.

## TASK-N02 / CORE 10 Listener — 2026-12-19

Osman approved scope, code, MCP, prefab, scene, compilation and Play Mode on dev/osman, base `72f81dc`, uncommitted. No package or ProjectSettings change. Claude Code authored.

Refactor: shared logic moved from RunnerBrain into abstract `AI/NpcBrain` with `NpcState` (Patrol, Listen, Investigate, Chase, Attack, Search, Dead). RunnerBrain keeps its behavior and serialized fields, so the Runner prefab and scene references are unchanged. `NpcDebugLabel` now works with any NpcBrain. `NpcConfig` is no longer sealed.

Added `AI/ListenerBrain` and `Config/ListenerConfig`. Listener differs from Runner: hearing multiplier 2 (walk heard at 8 m), short narrow vision (7 m, 70°), slower (patrol 1.4, investigate 2.4, chase 4.5 m/s, below player sprint 6), listens 1.5 s at each waypoint, a faint sound makes it stop and face the sound, a second sound or a loud one (radius 12 m or more) sends it to investigate, a sound within 4 m starts a chase that heard sounds keep alive for 2.5 s, heavier slower attack (25 damage, 0.6 s windup, 1.6 s cooldown), 100 HP. Assets: Config/ListenerConfig, Art/Materials/M_Listener, Prefabs/Enemies/Listener (Enemy layer, NavMeshAgent, WorldHealthBar, NpcDebugLabel, AgentAnimationDriver). GameplaySandbox: `Listener_PatrolRoute` (4 waypoints south of the spawn) and Listener at (-10,0,-12). Existing NavMesh reused.

### AI-REPORTED evidence (MCP execute_code, EditorApplication.Step at 0.02 s)

| Check | Observed |
|---|---|
| TEST-AI04 | Heard walk r4 at 7 m, not 9 m; run r10 at 17.7 m, not 21 m; gunshot r25 at 39.6 m, not 51 m; bottle r15 at 25 m, not 31 m. Patrolling plus one walk sound: Listen, then Patrol after 1.50 s of silence. Two walk sounds 0.5 s apart: Investigate. Investigate arrival: Listen after 2.98 s, Patrol 1.50 s later. Walk sound at 3 m: Chase toward the sound, Search after 2.52 s, Patrol 8.02 s later, destination never nearer than 30 m to the live player. Moving run sounds kept the chase for 3 s, silence ended it after 2.22 s |
| TEST-AI05 | Same scene, side by side: silent player 10 m ahead, Runner Chase, Listener not seeing. Walk sound about 6 m from both: Runner stayed on Patrol, Listener Listen. Bottle sound 22 m away: Listener Investigate, complete path, reached in 8.84 s, distance to the player 10.4 to 26.2 m |
| TEST-AI06 | Listener vision: 6 m front seen, 8 m front out of range, 50° off-axis out of cone, behind Test_Wall LOS blocked. Runner vision regression: 14 m front seen, behind and through wall not seen. All seven Listener states observed |
| TEST-AI07 partial | Listener path around Test_Wall complete, reached in 5.08 s, no stalled frames. Zero speed in patrol detected as stuck after 2.00 s, then patrol resumed. Normalized speed 0.27–0.31 patrol, 1.00 chase for both NPCs. Door and narrow-passage routes NOT RUN |
| Attack | Listener: 25 damage per hit at 2.22 s intervals, one resolution per attack. Runner regression: 15 damage, chase speed normalized 1.00 |
| Regression | Runner: lose sight to Search 0.52 s, Patrol 6.02 s later, walk sound at 6 m ignored, run sound gave Investigate, never entered Listen. Listener killed by 4 camera-centre shots; Dead disabled agent, colliders and hearing, visual toppled |

During one run the player was teleported into the Runner's route between checks and the Runner killed it, a test-isolation error. Later checks were repeated in a fresh Play session with the other NPC disabled. Long escape and chase validation for both NPCs is deferred to the production scenes (TASK-L01/L02): the sandbox is 40 x 40 m and limited the Runner manual test. Physical mouse and keyboard retest NOT RUN. No Animator rig, so animation is limited to the velocity value. Final Console: 0 errors and 0 warnings (the known MCP WebSocket warning appeared once after reload). Play Mode off, scene saved and clean. Next: student physical retest, then commit approval.

## TASK-N02 / CORE 10 checkpoint — 2026-12-19

TEAM-REPORTED (Osman, physical mouse and keyboard, 8/8 PASS): patrol/listen, movement noise, gunshot noise, chase/attack, slower than Runner, death in four shots, Runner regression and Player/HUD. Limitation (TEAM-REPORTED): the sandbox area and its few walls and obstacles did not allow full validation of complex behavior, escape, hearing-radius boundaries or navigation. TASK-N02 basic mechanics recorded as DONE. Open: production scene validation (long escape/chase, hearing boundaries, navigation), Animator rig and velocity blend, door and narrow-passage routes, real bottle throw (TEST-AI04, TEST-AI07, TEST-I03, TEST-L02, TEST-V01). Checkpoint inspection by Claude Code after the NpcBrain refactor: Runner and Listener prefabs keep their brain, config, sensor and visual references with no missing scripts. Scene instances keep their patrol routes and prefab links. Console 0 errors and 0 warnings, scene saved and clean, every new asset has its .meta. Next: TASK-G01 GameSession or bottle throwing per team priority.

## TASK-G01 / CORE 11–12 GameSession and objectives — 2026-12-19

Osman approved scope, code, MCP, prefab, sandbox, compilation and Play Mode on dev/osman, base `6c10653`, uncommitted. No package, ProjectSettings or production scene change. Claude Code authored.

Added `Game/GameSession` (Playing, Paused, Won, Lost; Escape pause/resume, R restart when not playing, time scale, AudioListener pause, player input and cursor; Won and Lost are final; restart reloads the scene, through the editor API when the scene is not in Build Settings; optional player spawn), `Config/ObjectiveSequence` asset type, `Game/ObjectiveSystem` (ordered CollectItem, Event and Survive steps, each completes once, last step wins the session, timer only while playing), `Interaction/ObjectiveSwitch` (generator, radio: item, prerequisite and order checks, optional SoundBus noise), `Interaction/Door` (item, power and order checks, carving NavMeshObstacle until opened) and temporary `UI/SessionHud` (objective, survival timer, Paused, Game Over and Victory overlays, keyboard hints). `PlayerCamera.EscapeReleasesCursor` and `SetYaw`, `PlayerMotor.Teleport` (REV-P02, REV-P05).

GameplaySandbox: `GameSystems` (GameSession, ObjectiveSystem, PlayerSpawn), `SessionHUD`, `ObjectiveLoop` with `Objective_Generator` (needs fuse, alarm noise 35 m), `ServiceRoom` (World-layer walls, 2 m doorway, `ServiceDoor` needs power) and `Objective_Radio` (needs power, noise 30 m). `Config/SandboxObjectives`: fuse, generator, service door, radio, survive 30 s. NavMesh rebaked into the existing asset, GUID unchanged. The first bake blocked the doorway because NavMeshSurface collects the carving obstacle; the final bake ran with the obstacle disabled. Scene YAML was reordered on save; no object was removed.

### AI-REPORTED evidence (MCP execute_code, EditorApplication.Step at 0.02 s)

| Check | Observed |
|---|---|
| TEST-G01 | Start Playing, time scale 1, objective 1/5 on HUD. Out of order: generator "Not yet", door "Locked - no power", radio "No power". Fuse completed step 1. Teleport to the generator and real Interactor aim activated it; both NPCs switched to Investigate on the alarm. Radio before the door refused. Door opened, path to the room changed from partial to complete. Radio started the 30 s survival. Steps started 1–4, completed 0–3, repeat activations and reports ignored |
| TEST-P03 (API) | Pause: time scale 0, timer 29.48 unchanged over 100 frames, Runner and Listener did not move, firing refused, cursor unlocked and visible, PAUSED overlay, audio paused. Resume restored time scale, timer and audio. Two restarts: one scene, one player, one session, one HUD, objectives at step 0, HP 100, ammo 12, fuse back, door closed, generator off, NPCs patrolling |
| TEST-G03 | Timer reached zero after 1424 frames: Won once, time scale 0, victory overlay. Later lethal damage: state stayed Won, Lose and a second Win refused |
| TEST-G02 | Runner killed the player during the timer: Lost once, one death event, timer frozen at 27.58, Game Over overlay, Win and Report refused |
| Regression | After restart: grounded, Listener listened to a run sound, Runner chased on sight and died to 3 camera-centre shots, damage zone 100 to 80 |

Escape and R were exercised through the GameSession API, not real keys: virtual input is not processed while the Editor is in the background. Physical retest NOT RUN. Production chapter integration remains open until the four scenes are merged and wired. Final Console: 0 errors and 0 warnings (the known MCP WebSocket warning appeared once after reload). Edit Mode time scale 1, scene saved and clean. Next: student physical retest, then commit approval.

## TASK-G01 / CORE 11–12 checkpoint — 2026-12-19

TEAM-REPORTED (Osman, physical keyboard and mouse, 12/12 PASS): HUD, objective order, fuse, generator, NPC alarm reaction, service door, radio, 30 s timer, Escape pause/resume, Victory, Game Over and clean R restart from both outcomes. TASK-G01 sandbox basic mechanics recorded as DONE. REV-P02 closed after the physical Escape check. Open: integration in the four production scenes, final menus (TASK-U01) and standalone build tests (TEST-B01, TEST-B02). Checkpoint inspection by Claude Code: Console 0 errors and 0 warnings, GameplaySandbox saved and clean with no missing scripts, ObjectiveSystem references SandboxObjectives, Runner and Listener instances keep their prefab links, the door obstacle is enabled, the NavMesh asset kept GUID 23dc4057… and every new asset has its .meta. Next: merge planning with Hayrunisa's production scenes, then chapter integration.

## TASK-P02 / CORE 13 Bottle pickup and throw — 2026-12-19

Osman approved scope, code, MCP, prefab, sandbox, Input Actions, compilation and Play Mode on dev/osman, base `58227c8`, uncommitted. No package, ProjectSettings or production scene change. Existing layer 10 Projectile reused; collision matrix unchanged. Claude Code authored.

Added `Config/ThrowableConfig` (projectile prefab, throw speed 14 m/s plus 2.5 m/s upward, cooldown 0.8 s, spawn distance, impact noise 15 m, lifetime 8 s, blocking mask), `Combat/ThrownProjectile` (Rigidbody with continuous dynamic detection, ignores the thrower's colliders, one `SoundKind.BottleImpact` SoundBus event at the first contact, then breaks) and `Player/BottleThrower` (camera-centre aim, spawn pulled back from a wall in front of the eye, spends one bottle). `Inventory` gains bottles (capacity 3), `PickupConfig` gains `Bottle`, `PlayerActions` reads the new optional `Player/Throw` action (keyboard G, no other G binding) under the existing pause, death and camera gates, `SandboxHud` shows `Bottles n/3 [G]` and notifications. Assets: Art/Materials/M_Bottle, Config/Bottle, Config/BottleThrow, Prefabs/Interactables/BottlePickup (Interactable layer, trigger) and BottleProjectile (Projectile layer). Player.prefab: BottleThrower. GameplaySandbox: BottlePickup_1–3 at x -2.25 beside the spawn.

### AI-REPORTED evidence (MCP execute_code; Physics.Simulate at 0.02 s for flight, EditorApplication.Step at 0.02 s for game and NPC frames)

| Check | Observed |
|---|---|
| TEST-I02 bottle | Start 0, throw with 0 refused. Three pickups 1, 2, 3, repeat use refused, pickups deactivated, fourth bottle refused at capacity 3. HUD `Bottles: 3/3 [G]`, three "+1 bottle" notices. Real Interactor: refused at 4.5 m, accepted at 1.5 m |
| TEST-I03 throw | Arc: spawn y 1.65, apex 1.94, impact 11.75 m away (ServiceDoor). Downward throw landed 2.47 m from the player. Projectile on Projectile layer, collision with the player's CharacterController ignored. Immediate second throw refused (cooldown). Exactly one impact event per throw in every case, none after a further 10–25 physics steps |
| Walls | 14 m/s and 80 m/s into Test_Wall at x -3: impact on the near face z 7.75, centre never past 7.52. Thrown 0.4 m from the wall: spawn pulled back, impact at the wall with 0.09 m shallow contact, no pass-through |
| TEST-AI04/05 | Real throw from (6,-6): impact (-9.15,-6.03), 15.1 m from the player. Listener 8.9 m away: Investigate, complete path to the impact point, reached in 3.20 s, closest to the player 15.4 m, then Listen and Patrol. Runner 18.5 m away (outside 15 m): stayed on Patrol. Drop 4.6 m from the Runner: Runner heard, Investigate to the impact, back to Patrol; Listener 32.1 m away (outside 30 m) heard nothing |
| Game state | Paused during flight: projectile did not move for 50 frames, no event, throw refused; resume gave one impact. After Win: in-flight bottle frozen, throw refused. After death (Lost): throw refused. Restarts: one player, one session, bottles 0, three pickups back, no projectiles, HUD reset |
| Regression | Camera-centre shot hit Target_Clear, ammo 12 to 11 |

Test notes: two early target placements hit Target_Clear instead of the wall (test geometry, repeated at x -3). Real-time frames stopped advancing while the Editor was in the background, so a first pause check was invalid and repeated with EditorApplication.Step. The Main Camera was positioned by the test script before each throw; Cinemachine did not follow scripted yaw while the Editor was unfocused. Runner and Listener were disabled only for the physics checks. Physical G key and mouse retest NOT RUN. Final Console: 0 errors and 0 warnings. Play Mode off, scene saved and clean. Next: student physical retest, then commit approval.

## TASK-P02 / CORE 13 checkpoint — 2026-12-19

TEAM-REPORTED (Osman, physical keyboard and mouse, 11/11 PASS): bottle pickup, HUD counter, G throw, physical arc, impact collision, inventory spend, empty inventory refusal, Runner and Listener reaction to the bottle, pause, restart and gameplay regression. Limitation (TEAM-REPORTED): both NPCs reacted, but the sandbox area and its few obstacles did not allow full measurement of reaction accuracy, detection distance or distraction effectiveness. TASK-P02 basic bottle mechanics recorded as DONE. Open: bottle distraction and NPC hearing-distance validation in the production scenes (TEST-AI04, TEST-AI05, TEST-I03, TEST-L02). Checkpoint inspection by Claude Code: Console 0 errors and 0 warnings, GameplaySandbox saved and clean, every new asset has its .meta, `Player/Throw` is the only G binding. Next: production scene integration planning.

## CORE 14.2 integration/core — 2026-12-19

Osman approved the controlled integration; Hayrunisa approved keeping Osman's `Assets/_Game/Art/Materials.meta` GUID (f25be71a…). Local branch `integration/core` from main `c0bb734`, `--no-ff` merges of dev/osman `544290a` and origin/dev/hayrunisa `c9a27a7`, created in a separate git worktree so the open Unity project was not touched. Claude Code performed the merges. Not pushed.

VERIFIED (git inspection): only conflict was the expected add/add folder meta, resolved with Osman's blob; no file references either folder GUID. Every other file matches its source branch byte for byte, so material, prefab, scene and NavMesh GUIDs are unchanged. No missing or orphan .meta, no duplicate GUID, no conflict markers. All scene, prefab and material references resolve to project assets or package scripts (NavMeshSurface, NavMeshModifier, URP light and camera data); the only package-internal GUIDs not found are in the unchanged URP template `Assets/Settings`. Hayrunisa changed no ProjectSettings, Packages or Input Actions.

TEAM-REPORTED (Hayrunisa, L01/L02): greybox scenes ForgottenCity, SilentHospital, Awakening and LastSignal with Environment prefabs and Greybox materials; one NavMeshSurface per scene (Humanoid r0.5 h2 step 0.75 slope 45), one island per scene, 40/40 technical route checks PathComplete. Integration risks from her commit: door jambs cut by 0.06–0.13 m for r0.40/0.45 agents, lamp pole clearance 0.43 m below the Listener radius 0.45 m, carving door obstacles must be excluded before rebake. Environment objects use layer Default, not World.

NOT RUN: Unity compile and Console on integration/core, Play Mode, TEST-L01, TEST-L02 and real Player, Runner and Listener tests in the four scenes. Next: open integration/core in Unity, verify Console and missing references, then push approval. (Compile, Console and sandbox regression covered by CORE 14.3–14.4 below.)

## CORE 14.3–14.5 integration/core checkpoint — 2026-12-19

Base `745d20c`, worktree `TLS-integration`. Osman approved the scope, Play Mode, the documentation commit and the push of `integration/core`. Claude Code authored. No gameplay, asset, scene or NavMesh change; no production scene saved.

VERIFIED (Claude Code via local Unity MCP, read-only scene inspection): MCP instance `TLS-integration@c307a127`, project root `C:/UnityProjects/TLS-integration`, Unity 6000.3.30f1. No compilation errors. Awakening (744 objects), ForgottenCity (828), SilentHospital (609), LastSignal (754) and GameplaySandbox (62): 0 missing scripts, 0 missing prefabs, 0 null materials, 0 error shaders, 0 broken object references. Each scene has one NavMeshSurface with NavMesh data assigned and a non-empty triangulation. No scene was left dirty.

Console warning (open, harmless, not changed): `Main Object Name 'NavMesh' does not match filename 'NavMesh-NavMesh'` for the baked `NavMesh-NavMesh.asset` files in the five scene folders. Renaming would touch baked assets and needs owner approval.

AI-REPORTED (CORE 14.3, GameplaySandbox Play Mode, Claude Code via MCP `EditorApplication.Step` and API calls; the Editor stopped advancing frames in the background):

| Area | Observed |
|---|---|
| Player | Grounded after spawn and restart; 30 damage, heal 10, health kit pickup and use, ammo pickup 11 to 19 |
| Combat / Runner | Runner saw the teleported player, Chase then Attack, 15 damage per hit. Killed from 8.3 m in 3 hits (75, 50, 25, 0; lethal flag once). Dead: agent, collider and hearing off, later gunshot ignored |
| Listener | Run sound gave Listen, then Patrol (faint-sound design; second sound needed for Investigate) |
| Bottle | Three pickups to 3/3, pickups deactivated; throw accepted, immediate second throw refused (cooldown); one BottleImpact event, radius 15, 0.38 s after the throw |
| GameSession | Pause sets timeScale 0, Resume 1; player death gives Lost; Win gives Won, Pause and Lose refused after Win; Restart restores Playing, timeScale 1, bottles 0, Runner on Patrol |

Limitations: aim used a scripted Main Camera `LookAt`; Cinemachine did not follow scripted yaw in the background. In the bottle test the `OnThrown` callback did not return the projectile reference to the test script, so the spawned projectile is evidenced only by the impact sound event, not by inspecting the object. A temporary `EditorApplication.update` hook was registered and removed before leaving Play Mode. Final Console: 0 errors, 0 warnings. GameplaySandbox open and clean, Play Mode off.

TEAM-REPORTED (CORE 14.4, Osman, physical keyboard and mouse, GameplaySandbox on integration/core): 8/8 PASS.

Git (CORE 14.5): `EditorBuildSettings.asset`, `ProjectSettings.asset` and `ShaderGraphSettings.asset` showed as modified after Unity opened the worktree. Identical to HEAD after removing CR bytes (SHA-256 compare), so line endings only; restored to HEAD. Afterwards Unity rewrote `Assets/Settings/Mobile_RPAsset.asset` (URP asset version 12 to 13, added `m_ReflectionProbeAtlas` and `m_AllowPostProcessAlphaOutput`, removed `m_UseLegacyLightmaps`). This is a real content change from the URP template asset upgrade; left uncommitted and not reverted, pending team decision.

Decision (CORE 14.6, Osman approved): keep the `Mobile_RPAsset.asset` change. VERIFIED read-only: URP 17.3.0 `UniversalRenderPipelineAsset` migration 12 to 13 only bumps the version and marks the asset dirty; new fields carry defaults and the removed `m_UseLegacyLightmaps` is no longer a serialized field. `PC_RPAsset` was already version 13 with the same field set. Windows default quality (PC) and the Graphics default pipeline use `PC_RPAsset`, so the Windows build is unaffected. Reverting would make Unity reapply the upgrade on every open.

Open: TEST-L01, TEST-L02, real Player, Runner and Listener tests and bottle distraction in the four production scenes; no gameplay objects are placed there yet.

## TASK-S06 / TASK-S08 two-way LFS and nested prefab transfer — 2026-12-19

Test branch `test/lfs-transfer` (not merged; test assets are not in `integration/core`). Two computers: Osman's PC (worktree `TLS-integration`) and Hayrunisa's PC. Osman approved the scope and this documentation commit. Claude Code ran the checks on Osman's PC.

Test package under `Assets/_Test/Transfer/`: `T_Transfer_Checker.png` (LFS, GUID `3c0093b17fe202045a4149a9ad83de94`), `SM_Transfer.obj` (LFS, OID `8d1a83b56cf8491f19f4089c03bd91b4023611a407b07f50099411d4f1b30346`), `M_Transfer.mat` (URP/Lit, Base Map = the PNG), `P_Transfer_Child.prefab` (OBJ mesh + material) and `P_Transfer_Parent.prefab` (two nested Child instances), with all `.meta` files.

- Forward, Osman to Hayrunisa: commit `7a57be5` (Osman). VERIFIED on Osman's PC: pushed, `origin/test/lfs-transfer` = `7a57be5`, no LFS objects left to push, PNG OID `01c54973304c1598ec51c8d0cdd9d262acf51d020bf5733ec87e69d479a131c4`. TEAM-REPORTED (Hayrunisa): received and checked on her PC.
- Reverse, Hayrunisa to Osman: commit `87b7165` (Hayrunisa) changes one pixel of the PNG. VERIFIED on Osman's PC (Unity Editor closed): fetch, fast-forward only `7a57be5..87b7165`, `git lfs pull`. Only the PNG changed. SHA-256 of hydrated bytes = LFS OID = `02f2db0b3d4dbbb243ccd3c7b6fb157a12c25de3700b2a9fac3542574f2327ea`. GUID unchanged. 256x256 RGBA8. Pixel compare against the previous file (stdlib PNG decoder): exactly one changed pixel, file top-left (0,0) red 200 to 201 (Unity texture coordinates start bottom-left, where the value is still 200). OBJ, material, prefabs and all `.meta` files unchanged.
- Unity (VERIFIED, Claude Code via local MCP, temporary unsaved `PrefabUtility.LoadPrefabContents` preview, then unloaded): PNG imported at 256x256 with GUID kept. Parent holds `Child_0` and `Child_1`, both linked to `P_Transfer_Child.prefab`, mesh from `SM_Transfer.obj`, material `M_Transfer` on `Universal Render Pipeline/Lit` with Base Map `T_Transfer_Checker.png`. 0 missing references or scripts, no unsupported (pink) shader, Console 0 errors and 0 warnings. GameplaySandbox not dirty. Git clean afterwards.
- Line endings: `URPProjectSettings.asset` and `ShaderGraphSettings.asset` showed as modified after Unity opened; identical to HEAD after removing CR bytes, restored to HEAD.

Evidence types: Git refs and diffs, LFS pointer and `git lfs ls-files`, SHA-256 of hydrated files, pixel comparison, Unity MCP inspection and Console, team report from Hayrunisa's PC.

Limitation: a small PNG and OBJ do not prove large-asset LFS performance or every file format (FBX, audio, large textures, scenes). Result: TASK-S06 / TEST-S01 PASS, TASK-S08 / TEST-S06 PASS. Test branch and Hayrunisa's worktree kept.

## CORE 15.1–15.4 Forgotten City gameplay integration — 2026-12-19

Base `33aeaa1`, branch `integration/core`, worktree `TLS-integration`. Osman approved the plan, the scope, Play Mode, this commit and the push. Claude Code authored the code and the scene wiring through local Unity MCP.

Code: `Inventory` gains `HasWeapon` (Inspector `startsWithWeapon`, default on so GameplaySandbox keeps its armed start), `TryAddWeapon`, `HasItem` (id `weapon` maps to the weapon) and an event-free `RestoreState`. `Weapon.TryFire` refuses without the weapon. `PickupConfig` adds kind `Weapon` (weapon plus rounds). `ObjectiveSystem` adds `winOnComplete` (default on; off in intermediate chapters) and completes CollectItem steps from inventory changes. `GameSession` runs early (execution order -50) and restores `ChapterCarryOver` state in Start. New `Game/ChapterCarryOver` (HP, ammo, kits, bottles, weapon, quest items, kept for chapter restart and cleared for a new game), `Game/ObjectiveZone` (trigger reports an objective event) and `Game/ChapterExit` (reports its event, then stores state and loads the next chapter only when enabled and listed in Build Settings). `SandboxHud` shows "No weapon" and a weapon notice. Assets: `Config/WeaponPickup`, `Config/ForgottenCityObjectives` (8 steps: move, jump, run, look, pistol, supplies, plaza, enter hospital), `Prefabs/Interactables/WeaponPickup`.

ForgottenCity: new `Gameplay` root with Player (unarmed, 0 ammo), CinemachineCamera (sandbox follow settings), GameSystems, HUD and SessionHUD, five pickups on the weapon, ammo, bottle and health markers, Runner on its spawn marker with a route over the four patrol markers (debug label disabled), six objective zones and `ChapterExit_ToSilentHospital` (transition disabled). Only existing-object change: CinemachineBrain added to the scene Main Camera. VERIFIED: marker transforms, NavMesh data and Environment prefabs unchanged; Hayrunisa's exit trigger untouched; 857 objects, 0 missing scripts, broken references, null materials or unsupported shaders; Console 0 errors and 0 warnings; no compile errors.

AI-REPORTED (Claude Code, Play Mode via MCP `EditorApplication.Step` and API calls): firing refused without weapon; out-of-order zone ignored; 8 objective steps in order; pistol pickup +12 ammo, second take refused; ammo, bottle and health kit pickups; Runner Patrol, Chase, Attack (15 damage) and death in 4 shots; chapter end keeps `Playing` (no Won) and loads nothing; state restore through a stored snapshot and Restart (HP 63, ammo, kit, bottle, weapon, quest item, HUD correct); death gives Lost; Clear plus Restart gives a fresh new game. GameplaySandbox regression: armed start, fuse-generator-door-radio-survive loop ends in Won.

TEAM-REPORTED (CORE 15.3, Osman, physical keyboard and mouse, ForgottenCity): 16/16 PASS: player spawn, movement, camera collision, tutorial and HUD, unarmed fire refused, weapon pickup +12 ammo, firing, resource pickups, Runner patrol, chase, attack and death, stairs and raised platform up and down, no snagging in passages, objective order, hospital entrance objective, pause/resume and restart.

BUG-P02 and REV-P01 were not observed on this route (stairs and raised dock); they stay open globally. NOT RUN: a real chapter transition into SilentHospital and carry-over across a real scene load (SilentHospital has no gameplay setup and is not in Build Settings). Known minor defect BUG-F01: after a restart with the weapon carried over, the weapon pickup is still shown; taking it is refused.

## CORE 16.1–16.4 Silent Hospital gameplay integration — 2026-12-19

Base `365647f`, branch `integration/core`. Osman approved the scope, Build Settings change, Play Mode, this commit and the push. Claude Code authored the scene wiring through local Unity MCP. No code change in CORE 16; it reuses the CORE 15 systems.

SilentHospital: new `Gameplay` root with Player, CinemachineCamera, GameSystems (GameSession, ObjectiveSystem with `winOnComplete` off), HUD and SessionHUD, pickups on the two bottle, two ammo, health and fuse markers, Listener on its spawn marker with a route over the seven wander markers (debug label disabled), a fuse-locked `ServiceDoor` panel filling the existing 2 m doorway at x 4, z 49–51 (carving NavMeshObstacle, NavMeshModifier ignore-from-build), two objective zones and `ChapterExit_ToAwakening` (transition disabled). New asset `Config/SilentHospitalObjectives` (reception, corridor, fuse, service door, service exit). ForgottenCity: `ChapterExit_ToSilentHospital` transition enabled. Build Settings: ForgottenCity and SilentHospital added after the existing SampleScene.

VERIFIED: marker transforms, NavMesh data and Environment prefabs unchanged; Hayrunisa's exit trigger untouched; SilentHospital 640 and ForgottenCity 857 objects with 0 missing scripts, broken references, null materials or unsupported shaders; no compile errors. Unity added `UniversalAdditionalLightData` to 20 scene lights (the Hospital light prefabs and the fuse spot light carry none) when the scene was saved: all 20 are identical URP defaults (`m_UsePipelineSettings: 1`, version 4), the standard URP editor addition, no lighting change intended. CinemachineBrain added to the scene Main Camera.

AI-REPORTED (Claude Code, Play Mode via MCP `EditorApplication.Step` and API calls): real scene load from ForgottenCity carried HP 78, ammo 19, kit 1, bottle 1 and weapon, with one player and one session and correct HUD; Restart and restart after death restored the chapter entry state; Listener patrolled all seven markers (longest stop 1.4 s); bottle distraction drew the Listener to the impact 15.5 m away on a complete path without finding the hidden player (a first throw hit the wall beside the player, a test setup error); door locked without fuse, fuse pickup, door open, NavMesh path complete after opening and partial while closed; objective order enforced; chapter end kept `Playing` without loading Awakening.

TEAM-REPORTED (CORE 16.3, Osman, physical keyboard and mouse): 18/18 PASS: real ForgottenCity to SilentHospital transition, HP and inventory carry-over, player, camera and HUD, Listener patrol, hearing, distraction, chase, attack and death, pickups, stairs and corridors, fuse and door, objectives, pause, restart, death and stable normal play.

Console: Unity-internal `JobTempAlloc` warnings appeared once after the AI stepping session (paused `EditorApplication.Step` plus scene loads); the console was empty at this checkpoint. Exact cause unverified; kept open.

Open: SampleScene is still first in Build Settings and must be removed or moved before the build (TEST-B01); starting SilentHospital directly gives the prefab default armed player (development shortcut, not a new-game path); broader NPC tests (TEST-AI04 boundaries, TEST-AI07 doors and narrow passages with physical routes, Listener through the 2 m service door) remain open; Awakening transition disabled.

Player feedback (Osman, ForgottenCity): the area is narrow, a single Runner makes it too easy and there is little content. A Level Design & Gameplay Polish phase is planned after all four chapters are integrated.

## CORE 17.1–17.4 Awakening gameplay integration — 2026-12-19

Base `4df2dd8`, branch `integration/core`. Osman approved the scope, Build Settings change, Play Mode, this commit and the push. Claude Code authored the code and the scene wiring through local Unity MCP.

Code: `Pickup` hides itself at Start when the player already owns its one-of-a-kind item (`PickupConfig.IsOwnedBy`: quest item or weapon); this fixes BUG-F01 and lets a backup fuse appear only when Awakening starts without one. New `Interaction/SwitchActivationToggle` turns objects on when an `ObjectiveSwitch` activates (main lights on generator power). New asset `Config/AwakeningObjectives` (corridor, fuse, generator, stairwell door, roof).

Awakening: new `Gameplay` root with Player, CinemachineCamera, GameSystems (`winOnComplete` off), HUD and SessionHUD, health kit and two ammo pickups on their markers, `FusePickup_Backup` beside the corridor health marker, `GeneratorSwitch` (requires fuse, Alarm sound radius 35, enables `Lights_PowerOn_Main`, tints Hayrunisa's panel only at runtime) in front of `Generator_Placeholder`, power-locked `StairwellDoor` panel in the existing doorway at x 7–9, z 48 (carving obstacle, ignore-from-build), Runner on the four AlarmHall patrol markers, Listener between the West and East alarm spawn markers (debug labels disabled), one objective zone and `ChapterExit_ToLastSignal` (transition disabled). SilentHospital: `ChapterExit_ToAwakening` transition enabled. Build Settings: Awakening added. CinemachineBrain added to the Awakening Main Camera.

VERIFIED: marker transforms, NavMesh data and Environment prefabs unchanged; Awakening 776 and SilentHospital 640 objects with 0 missing scripts, broken references, null materials or unsupported shaders; no compile errors; Console clean.

AI-REPORTED (Claude Code, Play Mode via MCP `EditorApplication.Step` and API calls): real SilentHospital to Awakening load carried HP, ammo, kit and fuse; backup fuse hidden when the fuse is carried and the fuse step completes at once (BUG-F01 fix); started directly without a fuse the backup fuse is shown and usable, no softlock; generator refused before the fuse step, one Alarm event, both NPCs heard it and walked to the generator (Runner to 1 m, Listener to 6 m), main lights on; a first version placed the alarm at the `Marker_SoundSource_GeneratorAlarm` point inside the generator body, off the NavMesh, so NPCs could not reach it; the sound origin was moved to the generator interact marker and retested. Runner chased and attacked (15 damage), Runner died in 3 shots and Listener in 4; stairwell door locked and NavMesh partial without power, complete to the roof after opening; roof exit kept `Playing` without loading LastSignal; death restart restored the chapter entry state (lights off, objectives reset).

TEAM-REPORTED (CORE 17.3, Osman, physical keyboard and mouse): all 20 planned checks tried in general play; chapter completed with an "ALL OBJECTIVES COMPLETE" screenshot. Not recorded as a strict 20/20 PASS: basic manual play passed, detailed checks partial. Console cleared before the run; afterwards 1 expected chapter-complete log, 0 warnings, 0 errors. JobTempAlloc warnings did not recur in normal play; they appeared only after AI stepping sessions; exact cause open.

Open: crate in front of the stairwell door narrows the approach to about 1.5 m (physical NPC pass not measured); broader NPC tests (TEST-AI04 boundaries, TEST-AI07 doors and narrow passages, alarm response timing); the three alarm spawn markers are unused, no dynamic alarm spawn exists; LastSignal transition disabled.

## CORE 18.1–18.4 LastSignal final gameplay integration — 2026-12-19

Base `f0dfb2a`, branch `integration/core`. Osman approved the scope, Build Settings change, Play Mode, this commit and the push. Claude Code authored the code and the scene wiring through local Unity MCP.

Code: new `Game/EnemyWaveSpawner` spawns a fixed, Inspector-defined list of NPC prefabs once when an `ObjectiveSwitch` activates. Each entry has a spawn point and a delay counted in play time only (paused and game-over time does not count). An entry whose spawn point has no complete NavMesh path to the rally point is skipped with a warning, so no unreachable NPC appears. After each spawn an Alarm cue at the rally point draws the NPCs in. `NpcBrain.AssignPatrolRoute` sets the route of a runtime-spawned NPC. New asset `Config/LastSignalObjectives`: transmit from the radio (Event `ls_radio`), then survive 90 s (Survive, Inspector-tunable; GAME_DESIGN gives no exact timer).

LastSignal: new `Gameplay` root with Player, CinemachineCamera, GameSystems (`winOnComplete` on: Won when the timer ends), HUD, SessionHUD, two ammo and two health kit pickups on their markers, `RadioTransmitter` switch at `Marker_Interact_RadioConsole` (tints Hayrunisa's radio status light only at runtime), `Wave_PatrolRoute` (survival centre, LZ, radio, ammo marker) and `EnemyWaveSpawner` using the four wave spawn markers: Runner West 0 s, Listener East 8 s, Runner North-West 30 s, Runner Stairhouse 50 s. CinemachineBrain added to the Main Camera. Awakening: `ChapterExit_ToLastSignal` transition enabled. Build Settings: ForgottenCity, SilentHospital, Awakening, LastSignal; SampleScene removed from the list (file kept).

VERIFIED: markers, NavMesh data and Environment prefabs unchanged; LastSignal 772 objects with 0 missing scripts, broken references, null materials or unsupported shaders; no compile errors.

AI-REPORTED (Claude Code, MCP `EditorApplication.Step` with teleports and direct API calls; the player was healed artificially during the wave run): real Awakening to LastSignal load carried HP, ammo and weapon; radio activates once, repeated activation and a second `Begin` spawn nothing; pause froze timer and NPCs; all four NPCs spawned (0 skipped), stayed on the NavMesh and reached the player; Won at timer end, lethal damage after Won stays Won; death during survival gives Lost, timer and spawns stop, no Won; restart after Won and after Lost restores the chapter entry state. Defect found and fixed: the new objectives asset reference was lost when the scene was opened (the reference check missed it because the field was empty, not broken); Play Mode caught it. Unhealed idle player died in about 9 s.

TEAM-REPORTED (CORE 18.3, Osman, physical keyboard and mouse): LastSignal 16/16 PASS; Console 0 logs, warnings and errors; restart chapter-entry snapshot correct. Feedback: 90 s is right, the roof is large enough, resources are sufficient, four enemies are too few and winning is easy; the final atmosphere cannot be judged yet because of visual quality. Balance goes to the Level Design & Gameplay Polish phase.

## CORE 19 Automated end-to-end verification and Windows development build — 2026-12-19

Base `70636f0` (CORE 18 commit, pushed), branch `integration/core`, uncommitted. Osman approved large task packages with automated testing first, AI self-review and fix/retest loops, Play Mode and builds. Claude Code authored the test infrastructure, the fixes and these records.

Test infrastructure (`Assets/_Game/Tests/E2E`, compiled only in the Editor and development builds): `E2ERunner` plays the four chapters from a new game. Its checks cover chapter order, single player, session state, carry-over stored at each exit and applied at entry, hidden owned-item pickups, locked doors and switches before their step, pickup collection, objective order, NavMesh path cleared by doors, alarm heard and alarm reaction, single radio activation, bounded wave with no unreachable spawn, pause freezing timer, NPCs and spawns, victory at timer end, defeat on death, final outcomes, restart to entry state after victory and after defeat, softlock (180 s per step), and Console errors. Scenarios: `full`, `awakening-direct` (no carried fuse; bot holds fire until the generator alarm), `final` (LastSignal started directly) and `all`. `E2EPlayerBot` plays one level below the input devices. It steers `PlayerMotor` along NavMesh paths, turns `PlayerCamera`, interacts through the real `Interactor` raycast and range, fires through `Weapon.TryFire` with real aim, and uses kits through `Inventory.TryUseKit`. Physics, triggers, AI, damage and objectives are the real game. The report lists every intervention as InputBypass, ApiProbe or Artificial (teleport or forced interaction). `E2EEditorTools` adds the menu "The Last Signal/E2E" and `BuildWindowsDevelopment` (`Builds/Windows-Dev`, ignored by Git). Reports go to `Logs/E2E` in the Editor; in a build, use `-tlsE2E all -tlsE2EReport <path>`, and the player exits with code 0 when every check passes.

Gameplay hooks (no behaviour change for device input): `PlayerMotor.ScriptedMove`, `ScriptedSprint` and `RequestScriptedJump`, `PlayerCamera.SetLook`, plus read-only `Door.EventId`, `ChapterExit.EventId`, `Pickup.Config`, `PickupConfig.ItemKind` and `GrantsItem`, and `EnemyWaveSpawner.EntryCount` and `RallyPoint`.

Defects found and fixed by the loop: (1) the Awakening `GeneratorSwitch` trigger sat behind Hayrunisa's cabinet colliders, so the camera ray could hit it only at its edges. Its collider was moved in front of the cabinets (z 23.5–24.0; centre 0.65), with no visual change. (2) In builds every scene load logged "Failed to create agent because there is no valid NavMesh", because NPC agents were enabled before the NavMeshSurface data loaded. The Runner and Listener prefabs now keep the NavMeshAgent disabled, and `NpcBrain.Start` snaps the NPC to the NavMesh and enables the agent. The sandbox NPCs were rechecked. (3) Runner defects: Unity coroutines did not resume while `Time.timeScale` was 0 during editor frame stepping, and timed waits used game time. The runner now drives its steps from `Update` and waits in frames. The pickup check now compares with the state on the interaction frame.

AI-REPORTED (Claude Code): Editor, scenario `all`, after the fixes: PASS 94 passed, 0 failed, 0 issues, 0 artificial interventions, 0 stuck, 0 teleports, 0 Console errors. Before the fixes: 2 FAIL (pickup check), 2 ISSUE (generator aim) and 2 artificial interactions. The Awakening alarm drew both NPCs (Runner 13.1→11.1 m, Listener 19.6→17.5 m, Investigate). Windows x64 development build: Succeeded, 165 MB, 0 errors, 0 warnings. Standalone `-tlsE2E all` (1280×720 windowed): exit 0, PASS 94/0/0/0, 0 Console errors and warnings in 22 s (frame-locked game time). A plain launch without the argument loaded ForgottenCity with no errors and no E2E activity. The editor JobTempAlloc warnings (now OPEN-E01) appeared only during editor frame stepping, never in the standalone runs.

Not covered: device input (keyboard, mouse, Hold E timing, Escape and R keys), animation and visual quality, audio, HUD readability, frame rate and the second PC. Both builds re-wrote `ProjectSettings/ProjectSettings.asset`, `GraphicsSettings.asset` and the URP assets: URP shader prefiltering, preloaded assets, batching, and once `UnityConnectSettings` `m_Enabled` and the URP global settings list. These build-time changes were restored with `git restore`. They will recur on every build until the team decides whether to keep them.

### CORE 19.2 review and checkpoint — 2026-12-19

Independent-style review of the CORE 19 diff by Claude Code, with fixes:
- `PlayerMotor` scripted input and `PlayerCamera.SetLook` are now compiled only in the Editor and development builds (`UNITY_EDITOR || DEVELOPMENT_BUILD`), like the whole E2E folder. VERIFIED with a release (non-development) Windows build to a temporary folder: Succeeded, 0 errors and 0 warnings. Its `Assembly-CSharp.dll` and `RuntimeInitializeOnLoads.json` contain no E2E types, `ScriptedMove` or `SetLook`; the development build contains them. The release build was not kept.
- False-coverage fix: the door NavMesh check probed along the panel instead of across it, so the SilentHospital `ServiceDoor` path check had been skipped silently. It now probes across the thinnest axis, logs when the check cannot apply, and passes for ServiceDoor and StairwellDoor.
- Startup errors are no longer hidden. When a run is requested (`-tlsE2E` or the editor menu), errors and warnings logged while the first scene loads are buffered and reported as `startup console clean` failures. An unknown scenario name fails instead of running `all`. Each report now states its coverage and what it does not cover.

Regression after the fixes, AI-REPORTED: Editor `all` PASS, 95 passed, 0 failed, 0 issues, 0 artificial. Development build Succeeded (165 MB, 0 errors, 0 warnings). Standalone `-tlsE2E all`: exit 0, PASS 95/0/0/0, 0 Console errors and warnings, no startup errors.

Locations (all ignored by Git): Editor reports `Logs/E2E/e2e-report-<timestamp>.txt` (latest `e2e-report-20261219-175632.txt`); standalone report copy `Logs/E2E/standalone-e2e-report-20261219.txt`; development build `Builds/Windows-Dev/TheLastSignal.exe`. Build-time ProjectSettings, Graphics, UnityConnect and URP changes were restored again and are not committed. OPEN-B01 and OPEN-H01 stay open.

## QUALITY-01 automated quality infrastructure — 2026-12-19

Osman owns the scope and authorized implementation, Play Mode and builds. Codex wrote the test changes, ran verification and updated PROGRESS, TASKS and TEST_PLAN. No new human test or independent review claimed. Clean start on `integration/core` at `a7dd2ca9c67b1c99368129cb574809523c7ae23a`. Local MCP on loopback, Unity 6000.3.30f1, ForgottenCity clean in Edit Mode before and after. Evidence collected before checkpoint.

Under `Assets/_Game/Tests/E2E`, added E2EInput and E2ENpcChecks with Unity-generated metadata. Changed E2ERunner, E2EPlayerBot and E2EReport. Scoped observation accessors in Scripts/AI/HearingSensor, Config/PickupConfig, Game/ChapterExit and EnemyWaveSpawner, Interaction/Door and Pickup, Player/Inventory to Editor/development. No saved Unity object changes. Runtime-only operations used the normal scenes, transient runner, virtual devices, spawned enemies and thrown bottle. No environment, marker, baked NavMesh, package or design changes.

CORE 19.2's 95 passes included four post-death NavMesh shortcuts and empty alarm observations. QUALITY-01 samples live agents, correlates actual alarm reception, waits for both generator responders before shooting, checks every supply and measures tutorial behavior. Event handlers detach on scene change or cleanup. Iterator disposal also releases bottle listeners on abort. Test devices are removed and the Player map device filter restored. An issue or artificial help now fails the run. See TEST_PLAN for scope and input classification.

### AI-REPORTED results

| Run | Result and local evidence under Logs/E2E |
|---|---|
| Initial Editor all | 138 passed, 3 failed in `e2e-report-20261219-182446.txt`. Probing a moving door sampled above the floor after opening. The original helper treated missing endpoints as a clear path. Reused the original floor points and required a complete path after opening. |
| Intermediate all | Editor `e2e-report-20261219-182640.txt` and focused player `quality01-window1.txt` passed 143/143. Hidden `quality01-dev1.txt` failed 10 checks without focus and required termination after reporting. Batch `quality01-batch1.txt` failed 4 checks without cursor capture, exit 1. Kept the player running in the background through Quit and added explicit resident and generator checks. |
| Final Editor all | PASS 149/149, `e2e-report-20261219-183046.txt`. Focused Game view and SessionState request via MCP, normal Play Mode without frame stepping. Edit Mode afterward showed two devices and zero SoundBus listeners. |
| Final Windows x64 development all, twice | PASS 149/149 each, exit 0 both. `quality01-final1.txt`, `quality01-final2.txt` and matching .log files. No issues, artificial help, teleports, stuck events, Console warnings or errors in any final positive run. |
| Negative controls | Unknown scenario in `quality01-invalid.txt` produced FAIL, exit 1. The final hidden-window negative run `quality01-hidden-final.txt` correctly failed 12 checks without focus, exited 1 and needed no termination. Separate MCP report probes returned Success=false for empty, issue and artificial-help cases. |
| Builds | BuildPipeline.BuildPlayer with the four enabled scenes, StandaloneWindows64, Development and None. Both Succeeded with 0 errors and 0 warnings. `Builds/QUALITY-01-Dev-Final/TheLastSignal.exe` and `Builds/QUALITY-01-Release/TheLastSignal.exe`. Mono.Cecil inspection of Assembly-CSharp.dll and comparison of RuntimeInitializeOnLoads.json verified E2E types, scripted controls and test-only accessors excluded from release. Release gameplay NOT RUN. No release checkpoint created. |

Player command used `TheLastSignal.exe -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -tlsE2E all -tlsE2EReport <report.txt> -logFile <player.log>` in a focused window. Each final positive report had 11 VirtualAction, 5 VirtualKey, 18 InputBypass, 8 ApiProbe and 107 observed game checks. W 3.50 m/s, sprint 6.00 m/s, jump rise 1.20 m then landed, yaw/pitch changes 14.4/7.2 degrees on both target and main camera, short E rejected and 0.40 s hold granted weapon. G spent one of three bottles, cooldown rejected a repeat, one contact and one corresponding BottleImpact. 15 supplies granted and one kit correctly refused at capacity. Both generator routes drew both NPCs. Victory wave had live NavMesh observations for all four agents and the defeat run for both agents. ServiceDoor and both StairwellDoor checks changed PathPartial to PathComplete.

### Open items and handoff

- BUG-P02 ramp-edge sticking and REV-P01 steep downhill grounding/jump risk remain open, targeted slope cases NOT RUN. REV-P06 remains open by code inspection, no fall-speed clamp and direct cursor/key reads. Virtual Escape, R and H success does not establish remapping.
- OPEN-H01 reproduced in a separate Play Mode scene load after verifying no carry-over. SilentHospital Playing with weapon and 12 rounds.
- OPEN-E01 covers the historical JobTempAlloc warning during Editor stepping. It did not recur here. Cause unknown.
- Initial script-only refresh missed two new types (CS0246), resolved by a full asset refresh. Transient MCP WebSocket warnings during reload, final Console clean.
- OPEN-B01 reproduced. Development builds rewrote PC_RPAsset shader prefiltering, URP global list, ProjectSettings preloads and batching, UnityConnect enabled and GraphicsSettings line endings. Reviewed with git diff and restored affected files byte-for-byte from clean prebuild copies after builds. Team baseline decision pending.
- Physical inputs, feel, visuals, audio, HUD, performance, exhaustive NPC navigation, second PC and student review NOT RUN. Next, independent review and targeted ramp tests. Rollback after approval by reverting only the QUALITY-01 hunks against a7dd2ca and removing only the two new test files with their matching metadata. Checked `git status --short --branch --untracked-files=all`, `git diff --stat`, `git diff --check` and the new files. No Git publication during the original test run.

### QUALITY-01.2 final checkpoint (2026-12-19)

Osman authorized commit and push to integration/core only. Codex reviewed the diff, event lifetimes, GUIDs and existing reports. The 149/149 results above predate these two corrections.

- The runner could omit required interactions when objectives advanced automatically. E2ERunner now fails unobserved prerequisite, pickup, door, generator, radio and survival checks per route. Only an owned fuse counts toward the hidden backup check. The compiled RequiredChecks sets matched 15 chapter sections in three existing reports. Removing one observation at a time left the expected gap in all 57 comparisons.
- A local MCP Edit Mode probe reproduced one retained callback in the static SoundBus delivery snapshot despite zero subscriptions. SoundBus now clears that snapshot after dispatch. Repeating the probe gave one delivery, zero listeners and zero retained callbacks. With duplicate registration and removal during dispatch, two publishes produced callback counts 2, 0, 2 and no retained references.
- Existing development and release assemblies and startup registrations were rechecked. Mono.Cecil found 22 E2E types and test members combined in development, zero in release. The added runner checks remain guarded. The SoundBus cleanup introduces no test API. Editor compilation succeeded. One MCP WebSocket warning occurred during reload. No Play Mode, full regression or rebuild at checkpoint. Physical devices, second PC and profiling remain NOT RUN.
- Scope includes the original files above, Scripts/Audio/SoundBus.cs and these three documents. No build-generated settings included. Keep OPEN-H01 and OPEN-E01 separate. Independent human review remains pending.

## QUALITY-02 visual and atmosphere upgrade — 2026-12-19

Base `224784f`, branch `integration/core`, uncommitted. Osman requested the task with development, review, fixes and testing without further approval; no commit or push. Claude Code authored the tooling, assets, scene changes and these records through local Unity MCP. TASK-V01 lighting is Hayrunisa's area: none of her Environment, Lighting, Marker or NavMesh objects, light prefabs or light values were edited; the work is additive.

Changes: two Editor tools under `Assets/_Game/Scripts/Editor`. `NightSkyGenerator` (menu The Last Signal/Visual/Regenerate Night Skies) computes lat-long night panoramas from code (gradient, horizon glow, cloud layer, stars, moon at the existing moonlight direction, distant skyline); no external asset. `ChapterAtmosphereSetup` (menu Apply Atmosphere To All Chapters) is idempotent and sets per chapter: trilight ambient, exponential-squared fog, skybox (ForgottenCity, LastSignal), a custom environment reflection, Main Camera post-processing with SMAA High and dithering, and a new `Atmosphere` root with a global Volume (ACES, bloom, colour adjustments, white balance, split toning, vignette, film grain; chromatic aberration in the interiors), box-projected reflection probes baked to EXR (3, 3, 3, 1) and an unshadowed warm fill light in the two outdoor chapters. Awakening has `Volume_PowerOff` (red emergency tension) and `Volume_PowerOn` (neutral, brighter); the existing generator `SwitchActivationToggle` now enables PowerOn and disables PowerOff. New assets under `Assets/_Game/Art/Rendering` (Sky, Volumes, Reflections). `PC_RPAsset` colour grading LDR to HDR. Smoothness 0.5 to 0.32 on M_Runner and M_Listener, 0.5 to 0.42 on M_GB_HospitalFloor.

Findings during the loop: the scenes had no skybox and no lighting data, so the environment reflection fell back to Unity's built-in daylight sky; windows and metal glowed blue at night and lit the greybox artificially. URP split toning is neutral at 0.5 grey, so the first dark tints crushed the image; ACES also crushed the existing low scene values until exposure was raised (+1.95 to +3.2 EV). A first pass that also raised SSAO made Unity reserialize `PC_Renderer.asset` (asset version upgrade); it was reverted and SSAO left at 0.4.

VERIFIED: scene diffs remove only RenderSettings and Main Camera flags (and Awakening's empty `disableOnActivate`); Environment, Markers, NavMesh, colliders and gameplay objects unchanged. Four scenes with 0 missing scripts, broken references, null materials or unsupported shaders; no compile errors; Console clean.

AI-REPORTED (Claude Code): Editor E2E `all` PASS 149/0/0/0 (`Logs/E2E/e2e-report-20261219-190611.txt`), the full regression missing after QUALITY-01.2. Windows x64 development build `Builds/QUALITY-02-Dev` Succeeded, 183 MB (165 MB before), 0 errors, 0 warnings. Standalone `-tlsE2E all` twice: PASS 149/0/0/0, exit 0, 0 Console errors and warnings (`quality02-standalone1/2`). Unknown scenario: FAIL, exit 1. Play Mode ApiProbe: generator `Activated` swaps the Volumes (exposure 3.1 to 2.8, vignette 0.42 to 0.24) with the main lights.

Performance (Editor offscreen benchmark, not game FPS): 1920x1080, four views per chapter, 60 timed renders after warmup, median of three interleaved runs, RTX 3060 Laptop. ms/frame before to after: ForgottenCity 1.85 to 2.03, SilentHospital 1.78 to 2.29, Awakening 1.68 to 2.17, LastSignal 1.44 to 1.84 (`Logs/QUALITY-02/perf-compare.txt`).

Evidence outside Git: `Logs/QUALITY-02/screens/final/{before,after,compare}`. "Before" images use HEAD scene copies in a temporary folder that was removed afterwards; they share the new material smoothness values.

OPEN-B01 reproduced: the build rewrote PC_RPAsset prefiltering, URP global settings, ProjectSettings, GraphicsSettings and UnityConnect. Restored byte-for-byte from a pre-build snapshot; the only intended settings change is `m_ColorGradingMode: 1`.

NOT RUN: physical-device play, HUD readability in a live frame (the MCP capture fell back to a camera render without overlay UI), in-game FPS and profiler, second PC, human visual review. Limits: the player capsule and pickups use Unity's default Lit material (unchanged); Awakening probes are baked in the power-off state; sky textures are 4096x2048 BC7 without mipmaps.

### QUALITY-02 final visual correction — 2026-12-19

Osman approved the overall atmosphere from the before/after images and asked for a readability pass. Claude Code changed only ForgottenCity and SilentHospital through `ChapterAtmosphereSetup`, which gained an "Apply Atmosphere To Open Chapter" menu so the other chapters are not re-baked. ForgottenCity: ambient scale 2.5 to 3.2, contrast 20 to 17. SilentHospital: ambient sky colour #1A2422 to #202C2A, scale 2.6 to 3.2, contrast 26 to 22, and six unshadowed warm accent lights (intensity 0.6, range 2.4) under `Atmosphere/PickupAccents`, placed above the pickup positions without modifying the pickups. M_Listener base colour #526173 to #72869C (also affects the Listener in Awakening and LastSignal). Bloom, vignette, saturation and exposure unchanged.

VERIFIED: Awakening and LastSignal scenes, Volume profiles and reflection probes byte-identical to the approved state (md5); ForgottenCity and SilentHospital diffs remove only RenderSettings and Main Camera lines; Environment, Gameplay, Markers and NavMesh unchanged; no new downloads or packages; compile and Console clean; Edit Mode.

AI-REPORTED: darkest ForgottenCity view black pixels 27 to 19 percent; SilentHospital Listener separates from the corridor end, floor and desk pickup readable (`Logs/QUALITY-02/screens/final2/{after,compare}`). Editor E2E `all` PASS 149/0/0/0 (`Logs/E2E/e2e-report-20261219-194928.txt`). Standalone rerun, human review and HUD in a live frame NOT RUN for this pass.

### QUALITY-02.3 final checkpoint — 2026-12-19

Osman approved the final2 comparison images; no further lighting changes. Checkpoint verification by Claude Code: branch `integration/core`, local HEAD equal to remote 224784f before commit; scope limited to PC_RPAsset (colour grading HDR), three material files, four chapter scenes, `Assets/_Game/Art/Rendering/**`, two Editor tools and these docs. All four scenes keep their roots (Environment, Lighting, Main Camera, Markers, NavMesh, Gameplay plus new Atmosphere), marker counts and NavMesh data; no Environment, Markers, NavMesh or prefab files changed. 31 new `.meta` files have unique GUIDs not present in tracked metas. Sky PNGs and reflection EXRs are covered by the LFS filter.

Evidence kept: Editor E2E `all` PASS 149/0/0/0 (`Logs/E2E/e2e-report-20261219-194928.txt`). NOT RUN after the final readability correction: standalone build and standalone E2E, physical-device (keyboard and mouse) playtest, performance measurement.

### QUALITY-03.2 gameplay balance and encounter upgrade — 2026-12-19

Claude Code, on `integration/core` 391e41a, uncommitted. Based on the QUALITY-03.1 analysis; ForgottenCity and SilentHospital untouched.

- `EnemyWaveSpawner`: optional `maxAlive` (0 = unlimited). A due entry waits while that many spawned NPCs are alive and spawns in list order as soon as one dies, so the cap delays but never drops entries. Editor/development-only probes `MaxAlive`, `Elapsed`, `Trigger`, `DueCount`.
- Awakening: `Gameplay/Enemies/AlarmWaveSpawner` triggered by GeneratorSwitch, rally `Marker_Interact_Generator`, Runner patrol route, cue Alarm 40 m: Runner at `Alarm_02_East` after 4 s and Runner at `Alarm_03_ServiceEntry` after 14 s (NavMesh paths 26.7 m and 19.6 m).
- LastSignal: wave of 8 with `maxAlive` 3: Runner West 0 s, Listener East 6 s, Runner NW 18 s, Runner Stairhouse 30 s, Runner West 42 s, Listener NW 54 s, Runner East 66 s, Runner Stairhouse 76 s. New `Gameplay/Pickups/AmmoPickup_03_North` (AmmoPickup prefab, +8) at (-6, 12.5, 22) without a marker.
- E2E: wave expects 8 entries and cap 3; new checks "wave alive cap" (independent per-frame count of living wave NPCs) and "generator alarm spawns" (every due entry spawned, none skipped); LastSignal supply count 4 to 5. No check relaxed.

Ammo economy (AI-REPORTED, bot): wave needs 6 x 3 + 2 x 4 = 26 hits. Victory run used 33 shots for 8 kills (79 percent hits); LastSignal entry ammo 36 plus 24 from supplies, capped at 60. A direct start (12 + 24 = 36) is close to the requirement.

VERIFIED: Editor TEST-E2E01 `all` PASS 178/0/0/0, 0 interventions beyond the existing ApiProbe (`Logs/E2E/e2e-report-20261219-201407.txt`). Windows development build succeeded (183 MB, 0 errors, 0 warnings); standalone `all` exit 0, PASS 178 (`Logs/QUALITY-03/standalone1.txt`), consoleErrors 0. OPEN-B01 reproduced and restored from `Logs/QUALITY-03/prebuild/snapshot.tar`; a float-only M_Listener reserialization was reverted. Console clean, Edit Mode.

Open risks: the bot kills fast, so the peak observed was 1 to 2 living wave NPCs and the cap-hold path was not exercised live. Human difficulty playtest, physical device and performance NOT RUN.

### QUALITY-03.3 targeted wave validation — 2026-12-19

Claude Code added the E2E scenario `wave-cap` (menu "The Last Signal/E2E/Run LastSignal wave cap check (Play Mode)", standalone `-tlsE2E wave-cap`), not part of `all`. The bot does not fight; ApiProbe keeps the player alive with `Health.Heal`, kills chosen wave NPCs and applies lethal damage, each reported as an intervention (kill x4, heal x1, lethal x1, scene load x1).

VERIFIED (`Logs/E2E/e2e-report-20261219-202044.txt`, PASS 49/0/0/0): at 30.5 s the fourth entry is due with 3 spawned and 3 alive; after one death it spawns within 1 frame at the Stairhouse marker. At 42.5 s the fifth entry is held; a death during pause keeps it held (elapsed frozen) and it spawns on resume. At timer end the game is Won with 5 spawned, 8 due and 3 held entries, no skips, and nothing spawns after victory even when a slot frees. With the fourth entry held, defeat releases nothing. Restart after victory and after defeat restores the entry state and clears the wave. No defect found; no code fix, balance, visual or scene change.

Behaviour to note: when the player keeps three wave NPCs alive, entries still held at 90 s never spawn because victory ends the wave. That is by design: no entry is skipped or misplaced, and spawning stops once the session is over.

Regression: Editor TEST-E2E01 `all` PASS 178/0/0/0 (`Logs/E2E/e2e-report-20261219-202147.txt`). Awakening and LastSignal roots, marker counts (25, 22) and missing-script count (0) unchanged; Console clean; Edit Mode. NOT RUN: standalone rerun after this test-only change, physical-device playtest, performance.

### QUALITY-03.4 final checkpoint — 2026-12-19

QUALITY-03.2 and 03.3 committed on `integration/core` without new test runs. Evidence kept: Editor `all` 178/178 (`Logs/E2E/e2e-report-20261219-202147.txt`), standalone development `all` 178/178 (`Logs/QUALITY-03/standalone1.txt`, before the test-only `wave-cap` addition), Editor `wave-cap` 49/49 (`Logs/E2E/e2e-report-20261219-202044.txt`). TASKS: Awakening alarm spawn and LastSignal wave density moved from open to closed (AI-REPORTED). Still NOT RUN: standalone `wave-cap`, human difficulty playtest on a physical device, performance.

### QUALITY-04 professional UI, main menu and game flow — 2026-12-19

Claude Code, on `integration/core` fea3289; committed in the QUALITY-04 final checkpoint after Osman approved the visuals from the screenshots. No geometry, NavMesh, marker, atmosphere or balance change; chapter scenes not modified. No external assets or packages (OS fonts, code-built uGUI, procedural UI audio).

- New `MainMenu` scene (Build Settings index 0, built by `The Last Signal/UI/Build Main Menu Scene And Mixer`): LastSignal sky backdrop with slow camera drift, title, NEW GAME / SETTINGS / CREDITS / QUIT, keyboard and mouse navigation.
- `SceneFlow`: New Game clears `ChapterCarryOver`; Main Menu and New Game fade on unscaled time. Restart Chapter keeps the existing reload of the chapter entry state. Chapter exits keep their instant load.
- Settings (`GameSettings`, `SettingsPanel`): master/music/SFX through `Assets/_Game/Audio/Resources/MainMixer.mixer` (exposed `MasterVolume`, `MusicVolume`, `SFXVolume`), mouse sensitivity multiplier, PlayerPrefs `TLS.Settings.*`.
- `SessionHud` rebuilt: objective panel (auto height), evacuation timer, chapter title cards, pause menu (Resume, Restart Chapter, Settings, Main Menu), cinematic Won/Lost screens. `SandboxHud` rebuilt: health segments and damage vignette, ammo, kits, bottles, quest items, interaction hold bar, hitmarker, notification stack. HUD hides while paused or over. `GameSession` gives Esc to an open settings page first.
- Scaling: CanvasScaler 1920×1080 reference, match 0.5; checked in screenshots at 720p, 1080p and 1440p.
- Fix found by standalone run: hover selection only follows a moving mouse, so a page opening under a resting cursor keeps the keyboard focus.

VERIFIED (AI-REPORTED): Editor TEST-E2E01 `all` PASS 204/0/0/0 (`Logs/E2E/e2e-report-20261219-205056.txt`); Windows development build 0 errors/0 warnings, standalone `all` exit 0 PASS 204 (`Logs/QUALITY-04/standalone2.txt`; first standalone run `standalone1.txt` failed 3 settings checks before the hover fix); standalone `wave-cap` exit 0 PASS 50 (`Logs/QUALITY-04/standalone-wavecap.txt`, 49 earlier checks + title card/HUD). Editor `wave-cap` rerun stalled because the unfocused Editor stopped ticking frames and was stopped: NOT RUN in the Editor for QUALITY-04. The E2E run now starts in MainMenu. OPEN-B01 reproduced and restored from `Logs/QUALITY-04/prebuild-settings.tar`; float-only M_Listener reserialization reverted. Screenshots: `Logs/QUALITY-04/screens`. NOT RUN: physical keyboard/mouse playtest, audio listening test, performance, second PC.

### QUALITY-05 professional audio and sound design — 2026-12-19

Claude Code, on `integration/core` ef2587c, uncommitted. No scene, prefab, geometry, NavMesh, marker, atmosphere, UI layout or balance change. No external audio, downloads or packages: every sound is original procedural synthesis in code (ASSET_REGISTRY GEN-A01).

- Architecture (`Assets/_Game/Scripts/Audio`): `Synth` (seeded DSP, thread-safe), `SoundLibrary` (37 cues with variants, 16 music/ambience tracks, per-cue mix spec), `AudioDirector` (persistent; synthesis on a worker thread, fixed pool of 10 2D + 24 3D voices with per-cue instance/cooldown limits, priority stealing, custom 3D roll-off, distance culling, wall occlusion low-pass, music/ambience/stinger sources), `PlayerAudio` and `NpcAudio` (added at runtime, observe existing events only), `MasterLimiter` (peak limiter on the listener's final mix).
- Sounds: gunshot, dry fire, hit confirm, flesh impact, pain/death; walk/run steps, jump, landing; Runner and Listener idle/detection/chase/attack/death/steps (distinct designs); bottle throw/break, pickups, kit use, door, switch, generator start + hum loop, alarm, radio; chapter stinger and transition.
- Music: menu theme and ambience; per chapter a calm and a sample-aligned tension layer cross-faded by threat (chasing NPCs or an active wave) plus an ambience bed; victory/defeat stingers.
- Mixer: effects and ambience -> SFX, music and stingers -> Music, all under Master (existing settings sliders). Pause ducks music and holds world sound with the AudioListener; Won/Lost cut effects; restart keeps the chapter loops; scene fades take music down; returning to the menu restores the menu theme.
- Minimal existing-code changes: `SoundBus.Published` observer event (not a hearing listener; AI delivery unchanged), `Weapon.OnDryFire`, `UiSounds` drone handed to the director, credits line. E2E runner switches two fields of the active InputSettings (background behaviour, Editor Game View routing) for the run and restores them afterwards (verified in Edit Mode; the project has no InputSettings asset), so virtual devices survive a focus change; the dry-fire probe recaptures the cursor first, as a player would. Editor runs still need Unity in the foreground for cursor lock: runs interrupted by other foreground apps were discarded and repeated.

VERIFIED (AI-REPORTED, final code): Editor TEST-E2E01 `all` PASS 241/0/0/0 (`Logs/E2E/e2e-report-20261219-220625.txt`, 204 earlier checks + 37 audio checks); Editor `wave-cap` PASS 56/56 (`Logs/E2E/e2e-report-20261219-220707.txt`); Windows development build 0 errors/0 warnings; standalone `all` exit 0 PASS 241/241 (`Logs/QUALITY-05/standalone-all.txt`), standalone `wave-cap` exit 0 PASS 56/56 (`Logs/QUALITY-05/standalone-wavecap.txt`). Route-dependent receiver checks can vary by one between runs (an earlier standalone run had 240/0). Mix peak after limiter 0.850, pre-limiter peaks 1.08–1.58, clipped samples 0. OPEN-B01 reproduced and restored from `Logs/QUALITY-05/prebuild-settings.tar`; float-only M_Listener reserialization reverted. Console clean, Edit Mode. NOT RUN: audio listening and human evaluation of the sound design, physical devices, performance, second PC.

### QUALITY-05.2 targeted audio polish — 2026-12-19

Claude Code, uncommitted, on top of the uncommitted QUALITY-05 work. Code only (`SoundLibrary.cs`, `AudioDirector.cs`, `MainMenuController.cs`); no scene, prefab, package or asset change.

- Dry fire was inaudible: its 2.5 ms click sat inside the 4 ms de-click fade and it played at 0.6 volume. New hammer/spring clack with 6 ms pre-roll and a 1.7 kHz body, volume 1.0: loudest 20 ms window effectively about +6.7 dB, energy kept behind the 1.3 kHz wall filter 0.36 -> 0.55.
- Bottle break was almost pure 2.3–9 kHz, which the wall low-pass removed. New mid-band crash plus shards, volume 1.0, range 50 m; about 47% of the energy survives the wall filter.
- Siren-like sweeps (Runner detect/attack/death `Screech`, Listener detect whine and death sine glide) replaced by a shared organic `Growl` voice: jittered glottal pulses, octave-down subharmonic, breath rasp, two formants and throat rattle. Runner is higher and ragged, Listener deep and wet. `Screech` removed.
- Masking: tension loops get about -6 dB around 0.5–1.6 kHz (loop-seam safe), and nearby enemy vocals briefly dip the tension layer to 0.6 (`AudioDirector.VoiceDuck`).
- Credits: AI-Assisted Development section removed from the screen; AI records in Docs/AI_WORKFLOW.md and PROGRESS are kept.
- TEAM-REPORTED: manual test of the Master/Music/SFX settings PASS.
- BUG-AI01 logged in TASKS (LastSignal crate-top safe spot), not fixed.

VERIFIED (AI-REPORTED): compile clean, Console has no errors or warnings; offline Edit Mode synthesis check of the changed cues (all variants) and two tension loops: no NaN, peaks 0.85 (cues) and 0.70 (loops), small loop-seam steps. NOT RUN: in-game listening of the new sounds, full Editor E2E, wave-cap and standalone regressions (deferred to the next batch QA), physical devices, performance, second PC.

### QUALITY-05.3 audio checkpoint — 2026-12-19

TEAM-REPORTED manual listening results for QUALITY-05/05.2: dry fire PASS; Credits PASS; NPC voices accepted for now (OPEN-A03, may improve later); bottle break sometimes heard, sometimes not, cause unverified (BUG-A01 OPEN, not fixed); tension music change not clearly noticeable (OPEN-A02, review in the next QA). Master/Music/SFX settings PASS (QUALITY-05.2). No new development. QUALITY-05 and 05.2 committed together on `integration/core`. Full Editor E2E, wave-cap and standalone regressions for the 05.2 changes NOT RUN, deferred to the next batch QA; the last full results (241/241 Editor and standalone, 56/56 wave-cap) predate 05.2.

### BLENDER-03 — RelayCrate pilot

2026-12-20 · AI-REPORTED · `dev/osman-blender-03` from `2fd0eff`. Osman selected the scope and approved the isolated pilot. Codex verified BLENDER-02, imported GEN-M01, created the prefab and test scene through local Unity MCP, measured renders and updated the registry. Osman approved the visual and technical pilot at BLENDER-03.2. Independent review remains pending.

- `Get-FileHash` and the existing Blender Python runtime verified the source, FBX data, 2,594 non-overlapping UV charts and all packed pixels against Metallic, AO and Roughness. Unity uses sRGB BaseColor (BC7), tangent-space Normal (BC5, green unchanged), linear URP (BC7, R metallic, G occlusion, A smoothness). Metallic alpha scale 1. All three have 12 mip levels. Shared URP/Lit, one submesh per LOD, imported normals and MikkTSpace tangents.
- Reopened `Assets/_Game/Tests/RelayCrate/RelayCratePilot.unity` outside Build Settings. Toggle `Additional 99` for the count comparison. For detail, disable that group and Grid Camera, enable Detail Camera. The 100 prefab links, 300 mesh and material bindings, UV0, normals, tangents and 300 axis raycasts passed. The single World-layer box has a bottom-centred pivot on the prefab and centre (0, 0.36, 0) m.
- At vertical FOV 32°, PC LOD bias 2, tested 3% either side of the 46%, 18% and 1.8% thresholds. Automatic renders matched forced references pixel-for-pixel at 8.825/9.371 m (0→1), 22.552/23.947 m (1→2) and 225.520/239.469 m (2→culled). The close automatic view matched LOD0. The number and stripes remain legible up close. Forced LOD2 flattens the lid vents and simplifies the strap ends.
- Unity 6000.3.30f1 Edit Mode, PC_RPAsset, RTX 3060 Laptop, same 1920×1080 Grid Camera at 44°. Timed `Camera.Render` batches with a final one-pixel readback. Warmed each count for 90 renders, then alternated order over nine runs, each with 12 warmups and 60 timed renders. All instances in view. The predicted forced LOD mix reproduced both automatic frames exactly. Triangle counts cover crate geometry only. RGB error is full-frame mean absolute channel difference from forced LOD0, range 0–255.

| Crates | LOD0 / 1 / 2 | Triangles | RGB error | Median ms/render | Run range ms |
|---|---|---|---|---|---|
| 1 | 0 / 0 / 1 | 384 | 0.026 | 1.377 | 1.282–1.641 |
| 100 | 0 / 6 / 94 | 43,512 | 2.961 | 1.886 | 1.681–2.619 |

Local evidence in `Logs/BLENDER-03/` includes `compare.html`, PNGs, `renders-warm.csv`, `grid-check.txt`, `transitions.csv` (3 means hidden) and `validation.txt`. Initial `renders.csv` is superseded. The first cleanup attempted to reset 99 disabled groups. The corrected run restored active state first and added no warnings. One MCP WebSocket warning recovered. No Unity Console errors or project compile failures. Unity rewrote a Listener colour and URP settings line endings during asset saves. With explicit approval, verified both hashes and restored just those two paths with `git restore --worktree`. Checked `git diff --stat` and `git status --short --branch --untracked-files=all`. The pilot remained local until the BLENDER-03.2 checkpoint.

#### BLENDER-03.2 — Visual and technical checkpoint

2026-12-20 · STUDENT-CONFIRMED by Osman. The pilot is approved. The close view retains the readable 07 marking, orange stripes and latch detail. LOD2 simplifies the lid vents and strap ends at distance. All 100 crates fit in the grid view. Visual references from BLENDER-03.1 are `detail-LOD0.png`, `detail-LOD2.png`, `grid-100.png` and `switch-0-near.png` in the local evidence folder. The last image shows the prefab through a Unity camera. The screenshots stay outside Git.

Future models should use photorealistic, aged and worn PBR surfaces. Keep this approved RelayCrate unchanged. Production placement requires separate review.

AI-REPORTED by Codex. The 12 new GUIDs are unique under Assets. Unity resolved the prefab and scene dependencies within the pilot folders, built-in resources and existing URP package. The six FBX and PNG hashes match BLENDER-02 and use Git LFS filters. Scope is limited to both RelayCrate folders, their metadata and these two records.

Standalone performance **NOT RUN**. Second PC tests **NOT RUN**. Play Mode, E2E and production integration **NOT RUN**. Check visible transitions on the second PC before placement. If rollback is approved, revert only the BLENDER-03.2 commit and keep BLENDER-02 sources intact.

### BLENDER-04-PILOT — Architectural asset integration

2026-12-20 · AI-REPORTED · `dev/osman-blender-03` from `cb54419`, uncommitted. Osman set the scope (WORLD-01.2 step 1). Claude Code imported GEN-M02 through local Unity MCP into an isolated pilot. No production scene, gameplay system, RelayCrate asset, Hayrunisa file or package changed. Osman's visual review and independent review are pending.

- Source: all 114 BLENDER-04 QA hashes matched. The 23 copied FBX and PNG files are byte-identical. The closed `*_LOD0/1/2` family was used because the A1 meshes are not in the project. Collider FBX were left out; colliders come only from `Boxes.json`.
- Assets: 15 FBX, 8 textures (BC7, 12 mips, Repeat; BaseColor sRGB, Normal green unchanged, URP.png linear with alpha), four URP/Lit `TLS04_*` materials (URP.png as Metallic and Occlusion, smoothness from Metallic alpha), and prefabs `TLS04_Apartment`, `_Retail`, `_Corner`, `_Rear_Solid` and `_Rear_Window`. Each prefab has a left-bottom-front pivot, a LODGroup at 0.40 / 0.15 / 0.01, layer World and static flags. The BoxCollider counts are 97 / 71 / 137 / 1 / 4.
- Scene: `Assets/_Game/Tests/Architecture/ArchitecturePilot.unity`, outside Build Settings. It has Day and Night lighting groups and an inactive volume that references `VP_ForgottenCity` read-only.

| Check | Result |
|---|---|
| Triangles per LOD equal to QA.json (Apartment 9032/4106/1732, Retail 5806/2856/1202, Corner 13444/5852/2540) | PASS |
| Bounds vs Manifest, all LODs, error 0.00 mm. Pivot and World layer | PASS |
| BoxColliders vs LOD0 mesh, 11,724 raycasts (0.25 m grid, front and top), hit/miss and first hit within 0.05 m | PASS 100% |
| LOD transitions at FOV 50, bias 2: Apartment 64 / 172 m, Corner 68 / 182 m, Retail 80 / 215 m. At 45 m the automatic view matches LOD0 (RGB diff 0.000). Forced LOD2 at 12 m: 0.528 | PASS |
| Day and night, near and far renders | PASS (visual, AI-assessed) |

Performance, Edit Mode `Camera.Render` at 1920×1080: the pilot scene took 1.94 ms close up and 1.80 ms at 220 m. A temporary 100-building grid, which was not saved, took 2.16 ms at street level (17/68/15 LOD mix, 463k building triangles) and 1.53 ms from the air (97 at LOD2). Game view stats (880×377) showed 69 / 48 draw calls for the scene and about 425 for the grid. Static batching does not apply in Edit Mode. Details are in `Logs/BLENDER-04-PILOT/` (`validation.txt`, `performance.csv`, `compare.html`, 19 PNGs), which stays outside Git.

Console: 0 errors. There are 20 importer warnings "inconsistent LOD naming" because each FBX holds a single LOD. They are harmless. Unity rewrote the line endings of `ProjectSettings/URPProjectSettings.asset` (no content diff). It was left unstaged and has not been restored, pending approval. Play Mode, standalone performance, light bake, NavMesh, A1 Mount fit, second PC and E2E are **NOT RUN**. Rollback: remove only `Assets/_Game/Art/Architecture/`, `Assets/_Game/Tests/Architecture/`, their `.meta` files and these two records.

#### BLENDER-04-PILOT.1 / .2 — Cleanup and approved checkpoint

2026-12-20 · STUDENT-CONFIRMED by Osman. Osman reviewed all comparison images. Human visual review is **PASS**. Apartment, Retail, Corner and the Rear_Solid and Rear_Window modules are approved as architectural shells.

- With Osman's approval, Claude Code checked `ProjectSettings/URPProjectSettings.asset` again. The normalized diff was empty, so only the line endings had changed. Only that file was restored with `git restore --worktree`.
- The 20 "inconsistent LOD naming" import warnings are accepted as a known limitation. Each FBX contains a single node with a `_LOD1` or `_LOD2` suffix, and Unity's name-based LOD detection expects all LODs in one file. Unity added no automatic LODGroup, and all five prefabs keep three valid LODs. A fix would require renaming source nodes, which changes the source hashes and Unity fileIDs, so it was not applied.
- Future Blender exports will name nodes with `_L0`, `_L1` and `_L2` instead of `_LOD0`, `_LOD1` and `_LOD2`.
- Standalone performance, NavMesh and second PC tests are **NOT RUN**. Play Mode, light bake, A1 Mount fit and production placement (FC-SHELLS) are also **NOT RUN**.
