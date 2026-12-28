# Game design and technical architecture

## A journey built around noise

Tony has two ways to spend a scarce resource. Sprinting spends breath and attracts attention. Shooting spends ammunition and creates a second danger when nearby enemies investigate. The design gives the player a third choice. A bottle can move an investigation away from the route without killing anything. Supplies, cover and sight lines matter together.

The opening introduces Tony and Morgan on the road into Forgotten City. Street signs and lighting guide exploration. Hospital corridors restrict movement and make listening useful. Awakening moves the focus to operating machinery under pressure. The rooftop changes the objective from travel to survival, then to extraction. The closing sequence follows both survivors aboard the helicopter. Both cinematics support skipping and bilingual subtitles.

## A trace through the code

All paths in this section start at `Assets/_Game/Scripts/`.

1. **Control.** `Player/PlayerActions.cs` reads the Input System. `PlayerMotor` uses a CharacterController for movement, jumping and clearance. `PlayerStamina` limits running. `PlayerCamera` adjusts the shoulder view around obstructions. Aiming, equipment selection and animation have separate components.
2. **Interaction.** A reach check selects an `IInteractable`. Doors, storage and pickups respond to player input. `BottleThrower` launches a physical distraction. Combat uses `IDamageable` to apply damage. Weapon and throwable settings live in configuration assets.
3. **Perception.** `PlayerNoise` and `Audio/SoundBus` carry gameplay stimuli. `AI/HearingSensor` selects audible events. `VisionSensor` checks angle and occlusion. A visual target and the remembered position of a sound can differ.
4. **Decision and movement.** `AI/NpcBrain` owns common state transitions and navigation. `RunnerBrain` investigates sound, chases a visible target and searches after losing sight. `ListenerBrain` can enter a listening state. A second cue or a loud event prompts investigation. Close contact can start a chase that further sounds sustain at the last heard position. `AgentAnimationDriver` connects navigation speed to animation.
5. **Companion.** `CompanionPolicy` separates follow, catch-up, crouch, wait, recovery and cinematic decisions from navigation. `CompanionController` coordinates movement, cover and traversal. Morgan follows through doors and on stairs. His footsteps do not publish enemy detection events.
6. **Feedback.** Health, equipment and objective changes update the HUD. `AudioDirector` coordinates playback. `RecordedSounds` identifies clips and `FootContacts` times audible steps. The gameplay noise interval remains independent of the animation contact. Music, ambient beds and positional effects support the current location.

## Chapter and session lifetime

Build order is **MainMenu → ForgottenCity → SilentHospital → Awakening → LastSignal**. The five enabled scenes are under `Assets/_Game/Scenes`. Other scenes support development.

`Game/ChapterStreamer` loads the next area additively behind a door. On first crossing, `ChapterScene` adopts the running player, camera, HUD and session. The furthest chapter reached owns the current objectives and restart checkpoint. Walking back can reactivate the previous scene without rewinding the objective chain. A chapter restart restores entry state within the session.

`GameSession` manages play, pause and outcome. `ObjectiveSystem` uses an `ObjectiveSequence`. The final chapter connects `SignalTuning`, `EnemyWaveSpawner` and the rescue components. Boarding progresses in order, with Morgan preceding Tony. Defeat and successful evacuation lead to distinct outcomes.

## Reproducibility

`Packages/manifest.json` and `packages-lock.json` identify the dependencies, including the pinned Unity MCP Git revision `e73e87feeb53013995d9c63f0227fc70765daaf8`. Package caches and editor preferences are excluded. Preserve each asset's `.meta` file to keep serialized references stable. The supplied Windows x64 player uses Mono with Development Build and Script Debugging disabled.
