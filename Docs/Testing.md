# Testing and known limitations

## Evidence from 27 December 2026

Automated scenarios ran on copies of the final development and release candidate builds. The release tests used an external harness on a copy. The shipped player has debugging and development mode off. The original test record is preserved in the development archive. These are first-run results.

| Build | Passed | Failed | Checks passed | Checks failed |
| --- | ---: | ---: | ---: | ---: |
| FINAL-PRODUCTION-04-Dev | 82 | 7 | 5,903 | 10 |
| FINAL-PRODUCTION-04-RC | 33 | 1 | 2,308 | 1 |

The full scenario passed 377/377 on both builds, including victory, restart and defeat. The 55 scenarios outside the initial RC run are marked **NOT RUN** in that column. Later targeted repeats are recorded separately.

### First-run failures

| Scenario | Observed result | Follow-up |
| --- | --- | --- |
| awakening-direct | Dev 51/53. The automated player died on the stairs. | Five of five Dev repeats passed. |
| camera-profiles | Dev 103/105. Two unused camera candidates missed thresholds. | Same failures as the prior build. |
| characters | Dev 31/33. Running foot contact and head height differed from older clip thresholds. | Remains open. |
| combat | Dev and RC 66/67. Pistol lowering during the reload missed an animation threshold. | Remains open on both builds. |
| companion-roof | Dev 14/15. Morgan occupied the center of the frame for 2.5% against a 2% limit. | Three of five repeats passed on each build. |
| sight-doors | Dev 11/12. A thin door-frame seam appeared at one angle. | Remains visible. |
| sight-swap | Dev 36/37. A transition screen was visible through one Awakening doorway. | Remains open. |

The earlier intermittent failures in companion-world, npc and passages passed this time. Further runs may vary.

The `morgan` scenario passed 31/31 checks in each build. Each run logged one warning about an agent being too far from the NavMesh during creation. The warning alone does not identify the affected agent. The full route logged no errors or warnings in either build.

### Human feedback and performance

Osman reported playing the final RC without a serious problem. Hayrunisa also played the final version on her own computer. This is general feedback. No per-item verdicts were supplied for the 17 manual checks. Listening quality, the second machine's specifications and its performance are unconfirmed.

The earlier standalone launch check used a separate copy and an extracted ZIP without the harness. Menu navigation, settings, controls, opening, movement, pause, return and skipping worked with zero logged errors. At 1920 × 1080 with VSync and the frame cap off, the lowest measured location average was 88 FPS at the forest entrance on an RTX 3060 Laptop. The four-enemy boulevard fight averaged 162 FPS, about 7% slower than the previous RC on that setup.

### Other limitations

- Restart uses the chapter entry state. Closing the game loses progress.
- The pistol has no separate visible magazine model.
- Morgan can leave the frame in Awakening, touch a narrow doorway or briefly obstruct the camera near the rooftop radio hut. Her clearance under the low shutter needs visual confirmation.
- Simultaneous attacks can crowd the audio mix. Dirt footsteps have no tagged surface in the current levels. Crouch and fastest sprint use concrete steps.
- Starting the rooftop with little ammunition can make survival difficult. One of ten simulated low-supply attempts was lost.

## Scenario record

Values are passed checks over attempted checks. Each column records the initial suite for that build.

| Scenario | Development | Release candidate |
| --- | --- | --- |
| `aim-body` | 19/19 | NOT RUN |
| `atmosphere` | 46/46 | NOT RUN |
| `aw-single-carried` | 41/41 | NOT RUN |
| `aw-single-fresh` | 53/53 | NOT RUN |
| `aw-stream-carried` | 38/38 | NOT RUN |
| `aw-stream-fresh` | 45/45 | NOT RUN |
| `aw-stream-restart` | 73/73 | 73/73 |
| `awakening-direct` | 51/53 **FAIL** | 53/53 |
| `axe` | 36/36 | 36/36 |
| `axe-duel` | 9/9 | NOT RUN |
| `beds` | 9/9 | 9/9 |
| `border` | 17/17 | NOT RUN |
| `bottle-aim` | 29/29 | NOT RUN |
| `breath` | 24/24 | 24/24 |
| `camera-final` | 7/7 | 7/7 |
| `camera-profiles` | 103/105 **FAIL** | NOT RUN |
| `characters` | 31/33 **FAIL** | NOT RUN |
| `city` | 75/75 | 75/75 |
| `city-revision` | 21/21 | 21/21 |
| `close-camera` | 11/11 | NOT RUN |
| `combat` | 66/67 **FAIL** | 66/67 **FAIL** |
| `companion-awakening` | 19/19 | NOT RUN |
| `companion-city` | 18/18 | NOT RUN |
| `companion-contact` | 13/13 | NOT RUN |
| `companion-doors-awakening` | 95/95 | NOT RUN |
| `companion-doors-city` | 99/99 | NOT RUN |
| `companion-doors-hospital` | 99/99 | NOT RUN |
| `companion-doors-start` | 43/43 | NOT RUN |
| `companion-hospital` | 19/19 | NOT RUN |
| `companion-jump` | 24/24 | NOT RUN |
| `companion-jump-stairs` | 18/18 | NOT RUN |
| `companion-jump-world` | 163/163 | NOT RUN |
| `companion-roof` | 14/15 **FAIL** | NOT RUN |
| `companion-world` | 185/185 | NOT RUN |
| `defense` | 404/404 | 336/336 |
| `defense-low` | 259/259 | NOT RUN |
| `developer` | 67/67 | NOT RUN |
| `display` | 8/8 | NOT RUN |
| `display-restore` | 13/13 | NOT RUN |
| `door-return` | 66/66 | 66/66 |
| `doorway` | 32/32 | NOT RUN |
| `double-load` | 10/10 | 10/10 |
| `equipment` | 39/39 | NOT RUN |
| `feedback` | 14/14 | NOT RUN |
| `final` | 159/159 | 159/159 |
| `final-skip` | 57/57 | 57/57 |
| `fire-direction` | 46/46 | NOT RUN |
| `framing` | 105/105 | NOT RUN |
| `free-look` | 22/22 | NOT RUN |
| `full` | 377/377 | 377/377 |
| `heads` | 8/8 | 8/8 |
| `hospital` | 37/37 | 37/37 |
| `hospital-power` | 186/186 | NOT RUN |
| `hud` | 31/31 | NOT RUN |
| `lamps` | 7/7 | NOT RUN |
| `light` | 18/18 | NOT RUN |
| `listener-v2` | 57/57 | NOT RUN |
| `low-gate` | 9/9 | 9/9 |
| `menus` | 38/38 | 38/38 |
| `morgan` | 31/31 | 31/31 |
| `morgan-view` | 63/63 | NOT RUN |
| `npc` | 30/30 | 30/30 |
| `npc-audio` | 15/15 | 15/15 |
| `opening` | 24/24 | 25/25 |
| `opening-live` | 6/6 | NOT RUN |
| `opening-skip` | 41/41 | 41/41 |
| `package-clips` | 47/47 | 47/47 |
| `passages` | 381/381 | NOT RUN |
| `player-v2` | 103/103 | NOT RUN |
| `power` | 178/178 | NOT RUN |
| `reach` | 100/100 | NOT RUN |
| `rescue` | 248/248 | 248/248 |
| `rescue-ladder` | 59/59 | 59/59 |
| `runner-crowd` | 2/2 | NOT RUN |
| `runner-v2` | 69/69 | NOT RUN |
| `seamless` | 24/24 | 24/24 |
| `sight-doors` | 11/12 **FAIL** | NOT RUN |
| `sight-loot` | 50/50 | 50/50 |
| `sight-morgan` | 55/55 | 55/55 |
| `sight-swap` | 36/37 **FAIL** | NOT RUN |
| `solids` | 13/13 | NOT RUN |
| `stealth` | 31/31 | NOT RUN |
| `steps` | 53/53 | 53/53 |
| `storage` | 21/21 | 21/21 |
| `story` | 9/9 | NOT RUN |
| `terminal` | 61/61 | 61/61 |
| `wave-cap` | 87/87 | 87/87 |
| `wires` | 24/24 | NOT RUN |
| `world` | 349/349 | NOT RUN |
