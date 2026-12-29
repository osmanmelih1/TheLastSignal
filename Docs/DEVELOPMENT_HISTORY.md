# Development history of The Last Signal

In The Last Signal, noise can draw a patrol away from a doorway or bring it straight to the player. In the design draft recorded on 18 December 2026, a radio signal draws a survivor to an abandoned hospital. Restoring power and reaching the roof make evacuation possible. The date of the original idea is unknown.

The team developed a gameplay sandbox alongside four greybox levels. Connecting them early allowed full-route testing before the final models, motion and dialogue arrived. See [Design and architecture](Design.md) for the finished systems.

## Development and delivery records

**The 11 commits on `delivery/final` through `v1.0.0` record how the team packaged the project for academic review.** This separate history groups settings, code, assets, scenes and documentation by subsystem. The release build came from a working tree based on `ad3ac76` with further changes. That commit alone cannot reproduce it.

The branch tips below describe the repository on 28 December 2026, before the change in visibility. Short hashes refer to the original repositories. Report titles refer to the team's internal records.

| Record | What it preserves |
| --- | --- |
| Remote branches | `main` at `c0bb734`, `dev/osman` at `544290a` and `dev/hayrunisa` at `c9a27a7` preserve early work. `integration/core` at `2fd0eff` combines both lines. `dev/osman-blender-03` at `cf566f4` includes the architectural shells. A separate `test/lfs-transfer` branch at `87b7165` preserves transfer tests. |
| Local production | The local `dev/osman-blender-03` branch continued for 17 more commits through `ad3ac76`. Those commits were outside the published branch histories. Later changes are documented by integration reports and file manifests. |
| Local offline work | `dev/osman-character-integration` diverged after `eacca50`. Its two distinct commits, `1ac936d` and `941fa50`, cover animation, equipment, storage and axe combat. Production later included related functionality on its own line. |

## Timeline

Dates refer to commits and reports from December 2026. Activities often overlapped.

| Date | Milestone | Implementation | Evidence |
| --- | --- | --- | --- |
| 17 Dec | Unity foundation | Set up Unity 6.3 with URP and verified the second development environment. | `d6825a5`, `9e53468` |
| 18 Dec | Design and sandbox | Recorded the survival loop, added test geometry and built a CharacterController with jumping and a mouse-controlled camera. | `c40e7b5`, `ada2c93`, `996ce8f` |
| 19 Dec | Player systems | Connected damage, aiming, ammunition, inventory, healing and hold-to-interact pickups to a sandbox HUD. | `6c6eb29` |
| 19 Dec | Perception and physics | Added Runner vision and hearing, a shared NPC state machine, the Listener and a physical bottle that emits noise on impact. | `72f81dc`, `6c10653`, `544290a` |
| 19 Dec | Level construction | Built city, hospital, basement and roof greyboxes, baked their navigation meshes and integrated the level branch. | `e474039`, `58afe95`, `e8ca8dc`, `c9a27a7`, `541f949` |
| 19 Dec | Playable route | Linked the city weapon pickup, hospital service door, basement alarm and rooftop radio to a session with objectives and a 90-second defense. | `58227c8`, `365647f`, `4df2dd8`, `f0dfb2a`, `70636f0` |
| 19 Dec | First route automation and presentation | Added an end-to-end runner, chapter lighting, menu and pause flow, HUD and procedural audio. | `a7dd2ca`, `391e41a`, `ef2587c`, `2fd0eff` |
| 20–21 Dec | Art and combat pilots | Tested a crate and modular buildings with levels of detail and colliders. Refined weapon feedback and stabilized the demo. | `cb54419`, `cf566f4`, local `b03327e`, `a71f155` |
| 22 Dec | World and equipment revisions | Reworked the hospital, basement and rooftop, added crouching and connected chapter streaming and storage. Offline work covered weapon sockets and axe switching. | Local `eacca50`, `cc1c5c5`, `356b84b` and offline commits above |
| 23 Dec | Encounter and asset preparation | Revised the rooftop encounter and NPC behaviour. Prepared character import tools and reviewed weapon, medical and throwable props. | Local `1f6e15b`, `6a4db48`, `1564422` and D1/D2 delivery review |
| 24 Dec | Playable demo and critique | Integrated city regions and temporary character motion, revised the HUD, camera and Listener, then replaced the player's demo clips. | Local `140b108`, `690cd84`, `cb38f05` |
| 25 Dec | Hospital and character integration | Rebuilt hospital navigation and lighting circuits. Separate passes brought in Runner, Awakening, Listener, Morgan, the helicopter and the rooftop environment. | Local `ad3ac76` and 25 Dec integration records below |
| 26 Dec | Story and playtest revisions | Connected the opening, boarding, ending and bilingual subtitles. Playtest follow-up addressed stamina, loot visibility and puzzle feedback. | `CINEMATIC_AND_RESCUE_REPORT`, `TLS-FINAL-HUMAN-PLAYTEST-POLISH-01` |
| 27 Dec | Final candidate | Updated run and crouch clips, integrated footsteps, enemy sounds and music, reduced ammunition from 148 to 124 rounds and ran regression tests. | `FINAL-PRODUCTION-04` package and regression reports, [test record](Testing.md) |
| 28 Dec | Academic release | Published the reviewed source snapshot and the existing Windows x64 candidate as `v1.0.0`. The team later returned the release to draft for attribution review. | [Source tag](https://github.com/osmanmelih1/TheLastSignal/tree/v1.0.0), [archive checksum](ReleaseNotes.md) |

## How the systems evolved

### Sound, combat and stealth

A Runner searches the last place it saw the player. A Listener can pause at a faint sound and investigate a repeated or louder cue. A bottle's first impact sends a `SoundBus` event that can redirect an investigation. A pistol shot can attract a second patrol, giving the axe a role at close range.

The early audio system used a fixed pool of voices. The final audio pass timed audible steps to foot contact while keeping enemy hearing on a separate schedule. Morgan's steps use surface recordings and emit no AI stimulus. The audio report lists 38 Morgan footsteps, 53 enemy recordings and eight chapter music and ambience loops. Automated checks covered playback and timing. Listening quality remains unconfirmed.

### From greyboxes to a continuous route

- **Forgotten City.** Eight city regions replaced much of the prototype scenery. The player can search storage and choose between the exposed boulevard and side streets. Later packages added signs, trees and building facades.
- **Silent Hospital.** The original fuse gate became part of a two-stage lighting system. The F1 panel opens the service route. Restoring generator power in the basement changes the hospital again.
- **Awakening.** The generator interaction became a four-wire puzzle using colour and symbols. Restoring power triggers an alarm and changes the return trip to the stairs.
- **Last Signal.** Radio tuning and phase locking precede the timed defense. The original survival objective expanded into a helicopter extraction with both characters aboard.

With [additive chapter loading](Design.md#chapter-and-session-lifetime), crossing a doorway transfers the active player and session. Walking back preserves objective progress.

### Characters, companion and ending

The team validated the player and Runner Humanoid avatars and checked 80 bones on each rig before replacing their capsule placeholders. The 24 December demo used temporary motion while the Listener still had a capsule. Player v2.0 supplied a controller and 121 clips. Separate integration passes on 25 December introduced Runner v2.0 and Listener v2.2.

The companion first traversed chapters as a capsule. Morgan's model and facial animation then joined the follow, wait, crouch and catch-up logic. The 25 December Morgan and helicopter report records ladder boarding before the team completed the cabin animation. The next day's cinematic report covers the 25-second opening, Morgan boarding before Tony, the seated characters and a 20-second ending. Both sequences support skipping and English or Turkish subtitles.

### Revisions after instructor feedback

Osman relayed oral feedback recorded on 24 December. The team removed enemy health bars and location labels during play, moved player health to the upper right, increased Listener movement speeds and repaired gaps at the map boundary. The exploration camera moved from 4.2 m to 3.5 m at that checkpoint. A later comparison led to 2.9 m for the final build. The instructor's own written assessment was unavailable.

## Testing and performance

| Evidence | Scope and result |
| --- | --- |
| Static review | The 23 December gameplay audit examined transition and boarding risks without running Unity. The submission audit later matched all 9,391 project files in the RC manifest to the delivery files. |
| Automated runs | The 26 December overnight RC passed 372/372 route checks. On 27 December the first `FINAL-PRODUCTION-04` runs passed 82/89 Dev and 33/34 RC scenarios. Both passed 377/377 route checks. The RC missed a pistol reload animation threshold. Its initial suite omitted 55 scenarios. |
| Standalone launch | A separate RC copy and an extracted ZIP ran without the test harness. The recorded checks covered menus, opening, movement, pause and skipping. |
| Human play | Osman reported passing 12/12 checks on the 24 December feedback build. His 25 December hospital and Runner review recorded 11 passes and one failure when a fallen Runner sank into stairs. Both students later reported playing the final version. The submission record contains general feedback without individual sign-off for the 17 final checks. |

The team used mesh levels of detail and profiled the cost of additional environment groups. In two uncapped 1080p runs on an RTX 3060 Laptop GPU, the final RC averaged 88 FPS at the forest entrance. The four-enemy boulevard fight averaged 165 and 162 FPS, about 7% slower than the preceding RC. These figures describe one setup. [Testing and limitations](Testing.md) separates first runs, repeats and unresolved defects.

## Team and evidence limits

Hayrunisa Öztürk built the initial layouts and navigation meshes and delivered environment, prop, character, animation, cinematic and audio packages. Osman Melih Karadağ set up the project, defined gameplay priorities, directed integration and reviewed revisions through play. AI tools wrote substantial portions of the gameplay code and automated tests and assisted with asset production, integration and documentation. Commit authorship alone cannot establish individual implementation shares. See [contributions and AI disclosure](Contributions.md) and [credits for adapted works](../CREDITS.md).

The internal production records for 25 December include the hospital and Runner handoff, overnight integration 02, Morgan and helicopter checkpoint, and D10 integration report. The final package, performance and regression reports belong to `TLS-FINAL-INTEGRATION-AND-SUBMISSION-01`. A package inventory alone cannot establish runtime use.

## Release milestone

GitHub published `v1.0.0` on 28 December 2026 at `89ad8fbd0faad002e6436647b2e829485f969426`. The Windows archive contains the existing `FINAL-PRODUCTION-04-RC` build. The team removed the video from GitHub Releases. The team submitted the English-subtitled gameplay video to the **CSE 4213 SharePoint** area as `The_Last_Signal_220316013-220316017.mp4`. The instructor approved its 5:58 duration. Google Drive serves as the backup. Academic acceptance and grading are outside this record.
