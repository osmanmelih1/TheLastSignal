# Technical design — v0.2 draft
## Baseline
Unity 6000.3.30f1, URP, Windows PC. Pin package versions in Packages/manifest.json and packages-lock.json. VERIFIED locally on 2026-12-18 via ProjectVersion.txt, manifest, lock and local package metadata: URP 17.3.0, Input System 1.20.1, AI Navigation 2.0.17, Unity MCP 10.3.1-beta.13 pinned at e73e87feeb53013995d9c63f0227fc70765daaf8. Cinemachine 3.1.8 is installed locally and matches the manifest, lock and cached package metadata. TASK-S09 remains open pending full TEST-S07 verification. No Unity upgrade or new packages without approval. Use 1 Unity unit = 1 meter. Proposed Windows baseline 1080p, target 60 FPS on RTX 3060, validate on both laptops; target is not a rubric requirement.

ProjectSettings Cloud ID: 2ed2a75b-575b-4543-844a-0b0e624dd2d7. TEAM-REPORTED local MCP endpoint: http://127.0.0.1:8080/mcp. Verify live project and scene before use. The contracts below describe planned systems.

## Layout (proposed)
```
Assets/_Game/
  Scenes/Boot.unity
  Scenes/GameplaySandbox.unity
  Scenes/ForgottenCity.unity
  Scenes/SilentHospital.unity
  Scenes/Awakening.unity
  Scenes/LastSignal.unity
  Scripts/{Player,Combat,AI,Interaction,Game,UI,Audio,Config}/
  Prefabs/{Player,Enemies,Interactables,UI}/
  Config/  Art/  Audio/  Tests/
Assets/ThirdParty/  # only if vendor import permits relocation
```
The four chapters form one complete connected level. Use scene boundaries or additive scenes only after a small integration test. Default proposal: separate authoring scenes, sequential level loading with a single persistent session, no duplicate managers. Hayrunisa owns production scenes; Osman owns sandbox and gameplay prefabs. Shared scene wiring occurs in an agreed integration window. Keep .meta files with assets; no editing generated Library.

## System contracts (names proposed)
| Component | Responsibility / interface |
|---|---|
| PlayerMotor | Read action input; CharacterController move/gravity/jump; camera-relative direction; no game-state ownership |
| PlayerCamera | Cinemachine follow/orbit and obstruction; mouse input; no duplicate camera listeners |
| Health | Clamp health, ApplyDamage, Heal, OnChanged, OnDied once; shared IDamageable contract |
| Weapon | Fire cooldown, ammo pool, camera-aligned raycast and obstruction check, damage, sound; Enhanced reload/aim/recoil later |
| Inventory | Ammo, health kit and bottle counts; events; no UI dependencies |
| Interactor | Range/LOS check, IInteractable prompt and TryInteract; pickups/doors/generator/radio |
| SoundBus | Publish position, radius, kind, source; subscribe/unsubscribe safely; hearing independent of AudioSource |
| EnemyBrain | State transitions; per-enemy behavior; navigation and attack cooldown; avoid duplicate hit events |
| VisionSensor | Distance + cone dot product + LOS raycast; configured layer masks |
| HearingSensor | Compare squared distance to sound radius; record most relevant sound location; no automatic knowledge of player position |
| ObjectiveDirector | Ordered idempotent objective completion; prerequisite fuse/power/roof/radio; timer and feedback |
| GameSession | Menu/Playing/Paused/GameOver/Victory; persistent health/resources across scenes; reset on restart |
| HUDPresenter | Subscribe to health, inventory and objective events; render initial snapshot; unsubscribe |
| AudioService | Music, spatial SFX, mixer volume, pause policy; Enhanced dynamic layers |

## NPC decision design
Runner: Patrol -> Chase when visible; investigate suspicious sound/last-known location; Attack only in range with cooldown and valid target; Search on losing sight; Patrol after timeout. Listener: Wander -> Listen -> Investigate actual sound location; Chase if confirmed by close-range vision cone plus LOS or recent hearing cue under bounded tracking rules, Attack in range, return to listening when cue expires. Avoid omniscient pursuit through walls. Brute later: slow approach, telegraphed heavy attack, recovery window, higher durability, mini-boss gate. Configure speeds, ranges, damage, cooldown and search times as serialized fields or ScriptableObjects; test each transition in sandbox. NavMeshSurface bake per scene, verify agent radius/height, valid path and off-mesh recovery, avoid repeated SetDestination each frame. Animation uses agent velocity; damage once per attack. Physics layer matrix: Player, Enemy, World, Interactable, Projectile; confirm actual layer indices and collision rules before coding.

## Objective sequence
City tutorial -> weapon/ammo -> hospital entry -> locate fuse/equipment -> generator restore -> alarm and roof unlock -> activate radio -> survive timer -> victory. No hard dependency on killing every enemy unless explicitly designed. Prevent duplicate triggers and victory after death. Proposed timer 45–60 s, tune after playtest. Core ammo is a single usable pool, Enhanced uses magazine/reserve.

## Engineering rules
Prefer small components, explicit references, events, configuration assets; avoid global mutable singletons where possible. Use namespaces, readable code, meaningful commits. EditMode tests for pure logic, PlayMode tests for scene behavior. No blanket exception swallowing. Cache references and avoid per-frame allocations; profile before optimizing. Document package/license changes. Build output outside tracked content (Builds/). No secrets or absolute local paths in shared files. MCP is optional: human editor workflow remains fallback.

Implemented game flow (CORE 11–12): `GameSession` (Playing, Paused, Won, Lost; time scale, input, cursor, restart by scene reload, optional player spawn), `ObjectiveSystem` running an `ObjectiveSequence` asset (CollectItem, Event, Survive), `ObjectiveSwitch` and `Door` interactables that respect item, power and objective order. A carving NavMeshObstacle on a door is collected by NavMeshSurface bakes, so disable it while baking and keep the door panel out of the bake with a NavMeshModifier (ignore from build). Implemented structure (CORE 10): abstract `NpcBrain` holds sensing, NavMesh movement, stuck recovery, single-hit attacks and death; `RunnerBrain` and `ListenerBrain` only decide transitions. Shared `NpcState` enum, `NpcConfig` ScriptableObject with `ListenerConfig` subclass. Layers: 6 Player, 7 Enemy, 8 World, 9 Interactable, 10 Projectile. Both NPC types use vision cone, LOS raycast and hearing. Runner prioritizes sight with secondary hearing; Listener prioritizes sound and has narrow short-range vision. Validate all three perception checks independently on each type. AI may implement approved gameplay and NPC code and integrate it through local Unity MCP under AI_WORKFLOW.md.

Implemented bottle (CORE 13): `BottleThrower` on the player spends an `Inventory` bottle and launches the `ThrowableConfig` projectile prefab toward the camera centre; `ThrownProjectile` (Projectile layer, continuous dynamic Rigidbody, `Physics.IgnoreCollision` with the thrower) publishes one `BottleImpact` SoundBus event at its first contact and breaks. Input action `Player/Throw` (G). Pause, Won and Lost freeze it through time scale; restart removes it with the scene.
