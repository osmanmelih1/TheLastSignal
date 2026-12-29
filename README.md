# THE LAST SIGNAL

**CSE 4213 Game Programming · 3D track · Single-player survival game · Windows x64**

Twelve years after an outbreak, Tony and Morgan pick up a human voice on the radio. The signal comes from an abandoned hospital. To call for rescue, they have to cross the city, restore power and reach the roof.

[Controls](#controls) · [3D rubric](#architecture-and-evaluation) · [Course video](#course-video) · [Test results](Docs/Testing.md) · [Credits](#team-and-credits)

![Tony and Morgan overlooking the city from the rooftop main menu](Docs/Images/menu.jpg)

*Main menu from the development build. The Windows release candidate runs with development mode disabled.*

## Windows edition

**Windows download paused.** The team returned the GitHub release to draft while it reviews Unity attribution under §2.12 and the accompanying license notices. The Windows archive is unavailable for public download. The Unity source remains public. See the [package notices](Docs/UnityNotices.md).

If you already have an authorized copy, extract **TheLastSignal-Windows-x64.zip** into a new folder. Keep `TheLastSignal.exe`, `TheLastSignal_Data`, `UnityPlayer.dll` and all the other files together. Run `TheLastSignal.exe` and select **New Game**. Settings include audio levels, mouse sensitivity, display options, an FPS counter and English or Turkish subtitles.

The tested target is 64-bit Windows with a keyboard and mouse. The recorded test machine ran Windows 11 with 16 GB RAM and an RTX 3060 Laptop GPU. Minimum hardware requirements have not been established. The standalone game runs without the Unity Editor.

## How to survive

You play as Tony from an over-the-shoulder camera. Sprinting buys distance at the cost of breath and noise. A thrown bottle can clear a path or draw trouble towards your destination. There are 124 rounds across the four chapters. Save ammunition by breaking line of sight, moving quietly or using the axe.

| Chapter | What changes |
| --- | --- |
| **Forgotten City** | Read street signs, search abandoned buildings for supplies and find a way through the barricades. |
| **Silent Hospital** | In tight corridors a noise can travel farther than you can see. Explore the wards and recover access to the service areas. |
| **Awakening** | Work out how to restore power underground and find an escape route when the alarm sounds. |
| **Last Signal** | Operate the rooftop radio, hold out for 90 seconds and get both survivors aboard the helicopter. |

**Runners** pursue on sight and search the last place they saw you. **Listeners** pause at faint noises and investigate repeated or louder sounds. Both use a state machine, line-of-sight checks and NavMesh movement. **Morgan** follows independently, crouches, waits and catches up. She does not fight. Her footsteps are audible to the player without alerting enemies.

## Controls

| Input | Action |
| --- | --- |
| WASD or arrow keys · Mouse | Move · Look |
| Hold Left Shift · Space · C | Sprint while breath lasts · Jump · Toggle crouch when clearance allows |
| Hold Left Ctrl | Free look |
| Hold E | Pick up, open, interact or board |
| 1 · 2 · Q | Toggle axe · Toggle pistol · Return to the last item |
| Hold Tab, move the mouse, release Tab | Select equipment |
| Hold right mouse · Left click | Aim · Attack or use selection |
| G · H | Throw a bottle · Use a medkit when wounded |
| R | Reload during play or restart the chapter from pause or results |
| Esc · X | Pause, resume or go back · Skip the opening or ending |
| Mouse drag | Work the generator panel |
| Left/right arrows · Enter | Tune the radio · Confirm |
| Backspace | Leave the radio or cancel ladder boarding when available |

## Open the source project

Extract the complete **TheLastSignal-Source.zip** from the course submission or clone the [public delivery branch](https://github.com/osmanmelih1/TheLastSignal/tree/delivery/final) with Git LFS. The GitHub-generated source archives may contain LFS pointers. Use the supplied source ZIP for an offline copy of the assets.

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

The ten rows follow the CSE 4213 Game Programming — Final Project Rubric, pages 4–6. The weights total 100 points. The [scenario record](Docs/Testing.md#scenario-record) distinguishes the development build from the release candidate.

| 3D criterion | Weight | What to demonstrate | Evidence |
| --- | ---: | --- | --- |
| NPC and enemy AI | 25 | Compare the Runner’s sight-led pursuit with the Listener’s response to a bottle. Follow the state changes and NavMesh movement. | `npc` |
| Player control and camera | 15 | Jump, crouch and aim beside a wall with the Cinemachine shoulder camera. | `camera-final` |
| Core loop and game state | 10 | Pause, restart a chapter and compare rescue with defeat. | `full` |
| Level and environment design | 10 | Follow signs and lighting through four connected areas and inspect the baked navigation surfaces. | `passages` |
| 3D physics and interaction | 8 | Throw a bottle, open a door and collect supplies. | `wires` |
| UI and HUD | 7 | Watch health, ammunition and objectives change. Find a world-space sign. | `menus` |
| Animation and visual feedback | 8 | Compare locomotion blends, weapon actions and hit feedback. One reload animation threshold failed. | `combat` |
| Audio | 5 | Listen for positional enemy and door sounds and adjust the volume controls. | `npc-audio` |
| Code architecture | 7 | Trace a sound event to the hearing sensor and inspect the NPC settings. | [Design](Docs/Design.md) |
| Build, stability and performance | 5 | Launch the Windows build and review the measured frame rates and loading spike. | [Performance](Docs/Testing.md#human-feedback-and-performance) |

## Development history

The [development history](Docs/DEVELOPMENT_HISTORY.md) traces the sandbox, four chapters, playtest revisions and published `v1.0.0` release. It explains how the original development branches relate to the 11 commits that assembled the academic submission.

## Release and testing

The [v1.0.0 source tag](https://github.com/osmanmelih1/TheLastSignal/tree/v1.0.0) preserves the 28 December 2026 release snapshot. The Windows release is currently a draft. The original **TheLastSignal-Windows-x64.zip** contains the tested `FINAL-PRODUCTION-04-RC` build. See the [release notes](Docs/ReleaseNotes.md) for the checksum and scope.

The first automated runs passed **82 of 89** development scenarios and **33 of 34** release scenarios. The full journey passed all 377 checks. The release combat check missed one reload animation threshold. Both students reported playing the final version on their own computers. Individual sign-off for the 17 manual checks remains unrecorded.

Progress is lost on exit. Morgan may briefly obstruct the rooftop camera. Some door frames show a thin seam. See [testing and limitations](Docs/Testing.md) for the complete results and remaining issues.

### Course video

The team submitted the English-subtitled gameplay video to the **CSE 4213 SharePoint** area as `The_Last_Signal_220316013-220316017.mp4`. The instructor approved its 5:58 duration. Google Drive serves as the backup.

Local master SHA-256 `a17b203409c13779185f6b58c785960796bbaf25fbe175c66cf11a0c846e38a4`

## Team and credits

**Hayrunisa Öztürk** created the initial layouts and navigation meshes for all four chapters and delivered environment, character, animation, cinematic and audio packages. **Osman Melih Karadağ** set up the project, defined gameplay scope, directed integration and evaluated changes through playtesting.

The team used AI tools for implementation, content production, integration, testing and documentation. See [team contributions and AI disclosure](Docs/Contributions.md).

Public access does not grant a general open-source license to the team's work. Third-party materials remain subject to their respective licenses. See the [complete credits and source links](CREDITS.md) and [third-party notices](THIRD_PARTY_NOTICES.md) for attribution, modifications and license texts. Keep these files and the [Unity package notices](Docs/UnityNotices.md) with the project.

### Third-party assets

The table covers assets in the source project, including material used only during development. The two team contributions are listed above and recorded under L25 and L26. See [adaptation details and copyright notices](THIRD_PARTY_NOTICES.md) and [Unity package licenses](Docs/UnityNotices.md).

<details>
<summary>Show all 34 third-party asset and tool records</summary>

| ID | Work and source | Creator | License |
| --- | --- | --- | --- |
| L01 | [9mm Pistol](https://sketchfab.com/3d-models/43bc09f5aace4346a8a2b6e1580fc03f) | TORI106 | CC BY 4.0 |
| L02 | [Tactical First Aid Kit](https://sketchfab.com/3d-models/011c33c121284bc88bb765a85511dae1) | ruskoschey | CC BY 4.0 |
| L03 | [Old Filing Cabinet](https://sketchfab.com/3d-models/89729ff6718840d6a10e5ea20d6904ce) | Mik Santos | CC BY 4.0 |
| L04 | [Ammocans gameready animated PBR free](https://sketchfab.com/3d-models/4d14272e44bd4bb6898d91b223296606) | Alexandr Chub | CC BY 4.0 |
| L05 | [First Aid Kit](https://sketchfab.com/3d-models/114f9961147a408a8b4af0a70a799221) | vtomioka | CC BY 4.0 |
| L06 | [.25 ammo box](https://sketchfab.com/3d-models/06e8b2daf267410985a98081ce1379e4) | pavito | CC BY 4.0 |
| L07 | [Realistic HD Northern red oak (18/138)](https://sketchfab.com/3d-models/3bef4db57fd5492caccf4bb9059b05f2) | PlantCatalog | CC BY 4.0 |
| L08 | [Old hospital bed (PBR\|GR)](https://sketchfab.com/3d-models/3b2ccb0cc5fc4dda8c929300ccd3d49c) | tris.blend | CC BY 4.0 |
| L09 | [Fairheaven LT '80 - Low poly model](https://sketchfab.com/3d-models/e2678da920cc4be68dbc193727919ffb) | Daniel Zhabotinsky | CC BY 4.0 |
| L10 | [Shvan '92 - Low poly model](https://sketchfab.com/3d-models/09d718c9cf72401b8534d265a06a803f) | Daniel Zhabotinsky | CC BY 4.0 |
| L11 | [Riverside '88 - Low poly model](https://sketchfab.com/3d-models/8509a7f82665442592627940b7a1cfab) | Daniel Zhabotinsky | CC BY 4.0 |
| L12 | [Rusty Abandoned Truck with Interior - Game Ready](https://sketchfab.com/3d-models/68f715c39c07464db59e099bb8dc2d4e) | Rashad Ibrahimli | CC BY 4.0 |
| L13 | [Abandoned Generic Sedan 1 - Game Ready](https://sketchfab.com/3d-models/6a2169dafc254f399387a679305bb1bf) | Rashad Ibrahimli | CC BY 4.0 |
| L14 | [Crashed Abandoned Car - Game Ready](https://sketchfab.com/3d-models/66ef51a84c9843dda53bf0b4b9020011) | Rashad Ibrahimli | CC BY 4.0 |
| L15 | [Old Soviet backpack](https://sketchfab.com/3d-models/old-soviet-backpack-bb89dfa7ec13478e85645497dfeafdcd) | twilightfox | CC BY 4.0 |
| L16 | [The 100STYLE Dataset](https://github.com/orangeduck/100style-retarget) | Ian Mason, Sebastian Starke, Taku Komura, retargeted by Daniel Holden | CC BY 4.0 |
| L17 | [mindfront_male_trousers_1, mindfront_shoes_biker_boots_female](http://www.makehumancommunity.org) | Mindfront, MakeHuman Community | CC BY 4.0 |
| L18 | [Microsoft Rocketbox Avatar Library](https://github.com/microsoft/Microsoft-Rocketbox) | Microsoft | MIT |
| L19 | [ICT-FaceKit](https://github.com/ICT-VGL/ICT-FaceKit) | USC Institute for Creative Technologies | MIT |
| L20 | [Universal Animation Library 1 and 2 (Standard)](https://quaternius.com) | Quaternius | CC0 1.0 |
| L21 | [MakeHuman base, skin and T-shirt](http://www.makehumancommunity.org) | MakeHuman Community, Margaret Toigo | CC0 1.0 |
| L22 | [Poly Haven and ambientCG: textures, axe and furniture bases](https://polyhaven.com) | Poly Haven, ambientCG | CC0 1.0 |
| L23 | [Sign and wall lettering: Overpass, Barlow Condensed, Oswald, Alfa Slab One, Inter](https://openfontlicense.org) | Font authors | SIL OFL 1.1 |
| L24 | [Synthetic voices, Qwen3-TTS-12Hz-1.7B-VoiceDesign](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign) | Qwen | Apache-2.0 |
| L27 | [Fantozzi's Footsteps (Grass/Sand & Stone)](https://opengameart.org/content/fantozzis-footsteps-grasssand-stone) | Fantozzi | CC0 1.0 |
| L28 | [Different steps on wood, stone, leaves, gravel and mud](https://opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud) | TinyWorlds | CC0 1.0 |
| L29 | [100 CC0 metal and wood SFX](https://opengameart.org/content/100-cc0-metal-and-wood-sfx) | rubberduck | CC0 1.0 |
| L30 | [Zombies Sound Pack](https://opengameart.org/content/zombies-sound-pack) | artisticdude | CC0 1.0 |
| L31 | [Zombie noises and moans](https://opengameart.org/content/zombie-noises-and-moans) | ianzazz | CC0 1.0 |
| L32 | [Monster Sound Pack, Volume 1](https://opengameart.org/content/monster-sound-pack-volume-1) | Ogrebane | CC0 1.0 |
| L33 | [80 CC0 creature SFX](https://opengameart.org/content/80-cc0-creature-sfx) | rubberduck | CC0 1.0 |
| L34 | [80 CC0 creture SFX #2](https://opengameart.org/content/80-cc0-creture-sfx-2) | rubberduck | CC0 1.0 |
| L35 | [Undead Moans](https://opengameart.org/content/undead-moans) | AntumDeluge | CC0 1.0 |
| L36 | [Timeline Nav-Accelerations and Stance, Cinemachine Cameron jump (source only)](https://unity.com/legal/licenses/unity-companion-license) | Unity Technologies | Unity Companion License |

Kokoro-82M by hexgrad (Apache-2.0) was used for lip timing. Its model and audio are absent from the game. Font credits refer to lettering baked into artwork. The voice model is credited for generated output.

</details>

## Unity attribution

THE LAST SIGNAL was made with Unity®. Unity is a trademark or registered trademark of Unity Technologies<br>
Copyright © 2005-2026 Unity Technologies. All rights reserved.
