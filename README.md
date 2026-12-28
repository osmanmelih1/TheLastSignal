# THE LAST SIGNAL

**CSE 4213 Game Programming · 3D track · Single-player survival game · Windows x64**

Twelve years after an outbreak, Tony and Morgan pick up a human voice on the radio. The signal comes from an abandoned hospital. To call for rescue, they have to cross the city, restore power and reach the roof.

![The Last Signal main menu](Docs/Images/menu.jpg)

## Play the Windows edition

Extract **TheLastSignal-Windows-x64.zip** into a new folder. Keep `TheLastSignal.exe`, `TheLastSignal_Data`, `UnityPlayer.dll` and all the other files together. Run `TheLastSignal.exe` and select **New Game**. Settings include audio levels, mouse sensitivity, display options, an FPS counter and English or Turkish subtitles.

The tested target is 64-bit Windows with a keyboard and mouse. The recorded test machine ran Windows 11 with 16 GB RAM and an RTX 3060 Laptop GPU. Minimum hardware requirements have not been established. The standalone game runs without the Unity Editor.

## How to survive

You play as Tony from an over-the-shoulder camera. Sprinting buys distance at the cost of breath and noise. A thrown bottle can clear a path or draw trouble towards your destination. There are 124 rounds across the four chapters. Save ammunition by breaking line of sight, moving quietly or using the axe.

| Chapter | What changes |
| --- | --- |
| **Forgotten City** | Read street signs, search abandoned buildings for supplies and find a way through the barricades. |
| **Silent Hospital** | In tight corridors a noise can travel farther than you can see. Explore the wards and recover access to the service areas. |
| **Awakening** | Work out how to restore power underground and find an escape route when the alarm sounds. |
| **Last Signal** | Operate the rooftop radio, hold out for 90 seconds and get both survivors aboard the helicopter. |

**Runners** pursue on sight and search the last place they saw you. **Listeners** pause at faint noises and investigate repeated or louder sounds. Both use a state machine, line-of-sight checks and NavMesh movement. **Morgan** follows independently, crouches, waits and catches up. He does not fight. His footsteps are audible to the player without alerting enemies.

## Controls

| Input | Action |
| --- | --- |
| WASD or arrow keys · Mouse | Move · Look |
| Hold Left Shift · Space · C | Sprint while breath lasts · Jump · Toggle crouch when clearance allows |
| Hold Left Ctrl | Free look |
| Hold E | Pick up, open, interact or board |
| 1 · 2 · Q | Toggle axe · Toggle pistol · Quick switch |
| Hold Tab, move mouse, release Tab | Select equipment |
| Hold right mouse · Left click | Aim · Attack or use selection |
| G · H | Throw a bottle · Use a medkit when wounded |
| R | Reload during play or restart the chapter from pause or results |
| Esc · X | Pause, resume or go back · Skip the opening or ending |
| Mouse drag | Work the generator panel |
| Left/right arrows · Enter · Backspace | Adjust radio · Confirm · Cancel before transmission |

## Open the source project

Use the fully extracted **TheLastSignal-Source.zip** or clone the [`delivery/final` branch](https://github.com/osmanmelih1/TheLastSignal/tree/delivery/final) of the private `osmanmelih1/TheLastSignal` repository. Cloning requires repository access.

```powershell
git lfs install
git clone --single-branch --branch delivery/final https://github.com/osmanmelih1/TheLastSignal.git TheLastSignal
Set-Location TheLastSignal
git lfs pull
git lfs fsck
git rev-parse HEAD
```

The `v1.0.0` release points to `89ad8fbd0faad002e6436647b2e829485f969426`. The branch includes later documentation updates. The separate source ZIP contains the actual assets and needs no Git checkout. For either route, add the folder containing `Assets`, `Packages` and `ProjectSettings` to Unity Hub. Use **Unity 6.3 LTS (6000.3.30f1)** with Windows build support. Keep the supplied manifest and lock file. The first import requires access to the package registry and the pinned Git dependency unless cached. Open `Assets/_Game/Scenes/MainMenu.unity` and start Play Mode.

## Architecture and evaluation

The project uses C#, URP 17.3.0, Input System 1.20.1, Cinemachine 3.1.8, AI Navigation 2.0.17 and uGUI 2.0.0. Components coordinate through events, interfaces and ScriptableObject settings. [Design and architecture](Docs/Design.md) traces the main systems from input to extraction.

| Area | Example to inspect |
| --- | --- |
| NPC behaviour and perception | Compare a Runner and a Listener reacting to the same bottle. |
| Player and camera | Sprint, crouch and aim beside a wall. |
| Game loop and level design | Follow the current objective through streamed chapters, then restart a chapter. |
| Physics and interaction | Throw a bottle, open storage and pick up supplies. |
| Interface and feedback | Watch the HUD respond to damage, a reload and breath recovery. |
| Animation and audio | Compare foot contacts with spatial footsteps and enemy reactions. |
| Code structure and build | Inspect the configuration assets and the [recorded regression results](Docs/Testing.md). |

## Development history

The [development history](Docs/DEVELOPMENT_HISTORY.md) traces the sandbox, four chapters, playtest revisions and published `v1.0.0` release. It explains how the original development branches relate to the 11 commits that assembled the academic submission.

## Release and testing

[**The Last Signal — Final Release (v1.0.0)**](https://github.com/osmanmelih1/TheLastSignal/releases/tag/v1.0.0) was published on 28 December 2026. Download **TheLastSignal-Windows-x64.zip** from the release page. The archive contains the tested `FINAL-PRODUCTION-04-RC` build. See the [release notes](Docs/ReleaseNotes.md) for the checksum and scope.

The first automated runs passed **82 of 89** development scenarios and **33 of 34** release scenarios. The full journey passed all 377 checks. The release combat check missed one reload animation threshold. Both students reported playing the final version on their own computers. Individual sign-off for the 17 manual checks remains unrecorded.

Progress is lost on exit. Morgan may briefly obstruct the rooftop camera. Some door frames show a thin seam. See [testing and limitations](Docs/Testing.md) for the complete results and remaining issues.

**Gameplay video link pending.** The English-subtitled version is the preferred academic submission. A clean version and a Turkish-narrated version are also planned.

## Team and credits

**Hayrunisa Öztürk** created the initial layouts and navigation meshes for all four chapters and delivered environment, character, animation, cinematic and audio packages. **Osman Melih Karadağ** set up the project, defined gameplay scope, directed integration and evaluated changes through playtesting.

The team used AI tools for implementation, content production, integration, testing and documentation. See [team contributions and AI disclosure](Docs/Contributions.md).

This private academic project includes adapted third-party works. See the [complete credits and source links](CREDITS.md) and [third-party notices](THIRD_PARTY_NOTICES.md) for attribution, modifications and license texts. Keep these files with the project.
