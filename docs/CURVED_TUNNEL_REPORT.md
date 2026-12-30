# Curved tunnel: final report (T0 to T5)

Written on 30 December 2026, for branch `feature/curved-tunnel`.

**What is proven and what is not.** Claude could not run Unity or a phone. The code was compiled with Unity's own compiler for the Editor and for Android. The self-tests, the draw call counts, the interface layouts and the three visits ran outside Unity, with stand-in classes. Frame rate, memory on the phone, shader variants in the Android build and the final look are **not measured**. Sections 4 and 7 say what you must check.

## 1. What was built

| Milestone | Result | Commits |
|---|---|---|
| T0 | Design document | `e2dec80` |
| T1 | Curved path and movement along it | `bc1d762`, `17fe7d7` |
| T2 | The mine bent along the path | `c569f12`, `208514e` |
| T2B | The conveyor follows the bends | `1e7cb6c`, `788235f` |
| T2C | Only the visible part of the mine is drawn | `bc3eab9`, `dac2bbf` |
| T3 | Worn surfaces with shared textures, clear coat, reflections | `997d28b`, `ec821c2` |
| Signs | Every safety sign readable beside lamps and in the blackout | `d5c5dbe` |
| T4 | Lamp shadows, focus blur, running water, drifting dust, interface | `eb5a8fd` |
| T5 | Checks, settings watcher, this report | see `git log` for "(T5)" |

The seven graphics items of the plan:

| Item | Where it is |
|---|---|
| Procedural geometry | Bent rock shell, floor, rails, pipes, drain and conveyor, made at start |
| PBR materials | Two shared materials: worn parts, and painted parts with clear coat |
| GPU instancing | Moving coal on the conveyor |
| Procedural textures | Rust, steel, timber, paint, concrete and water, made at start |
| Shadow mapping | Cap lamp, High only |
| Depth of field | While standing still at a question, an object or the debrief, High only |
| Scroll animation | Debrief list, water, dust, conveyor |

The straight route and AR marker mode are the same as before T4. All 1,390 objects of the straight mine and the layout of its interface, upright and on its side, were compared with the commit before T4 and are identical. This was checked in stand-in classes, not in AR on a phone. One earlier change also reaches the straight route: T3 gave five signs smaller letters, because their text was larger than the board.

## 2. Settings

### Switches

Select the object with `MineSimulationManager` in `VRMode.unity`, heading **Curved Tunnel Effects**. Change them before pressing Play. To find a slow effect on the phone, switch one off, build and measure again.

| Field | Quality | What it does |
|---|---|---|
| Cap Lamp Shadows | High | Shadows of the cap lamp |
| Depth Of Field | High | Softens the far end while the trainee stands still |
| Flowing Water | High | Water in the drain and on two wet walls |
| Drifting Dust | High | Dust moves with the air until the fan stops |
| Reflections | High | Two reflection pictures, taken once each |
| Clear Coat | High | Second glossy layer on paint |
| Scrolling Debrief | High and Low | Debrief as a list. Off gives the old fixed certificate |
| Interface Style | High and Low | Colours, icons and sizes of Scenarios 03 to 05 |
| Calm Flashes | High and Low | Lamps and alarms fade instead of flickering fast |

`Curved Tunnel` in the same component switches the whole route.

### Quality

Scenario 1 uses the saved choice of `ScenarioQuality`. A phone starts in Low. On the phone, open any of Scenarios 03 to 05 and tap **QUALITY** on the first screen. In the Editor use **CoalMineVR > VR > Quality**.

Low keeps the mine as it was after T3. The interface and the calmer lamps are in both, because they cost almost nothing and concern readability and safety.

### Editor menus

| Menu under CoalMineVR > VR | Makes | Without it |
|---|---|---|
| **Create Mine Shadow Settings** | `Assets/Resources/MineSim/MineHigh_RPAsset.asset` and a quality level "Mine High (Scenario 1 only)" | No shadows, everything else works |
| Create Mine Finish Materials | `ClearCoatPaint.mat` (already committed) | Paint without clear coat |
| Create Instanced Coal Material | `InstancedLit.mat` (already committed) | Coal drawn without instancing on Android |

The game never selects the new quality level. It is there because Unity 6 keeps shadow shader code only for URP assets that a quality level uses.

## 3. Performance estimates

Target: 60 fps, about 150 draw calls and 300,000 triangles in view. Counted for 324 views along the route, for one eye, **without particles and interface**. Allow about 10 to 25 more draw calls for those; this is a guess and not a count.

Draw calls. "Ahead" is the highest value while looking along the route. "Worst" is the highest value in any direction.

| Place | Upright High: ahead / worst | Upright Low: ahead / worst | On its side High: ahead / worst | On its side Low: ahead / worst |
|---|---|---|---|---|
| Start (z -8) | 29 / 59 | 29 / 59 | 62 / 62 | 62 / 62 |
| First bend (z -7 to 4) | 142 / **166** | 143 / 165 | 167 / 184 | 165 / 184 |
| Second bend (z 26 to 48) | 90 / 138 | 89 / 138 | 139 / **224** | 135 / 222 |
| Refuge bay (z 48 to 52) | 50 / 82 | 47 / 77 | 86 / 98 | 82 / 97 |
| Third bend (z 50 to 72) | 69 / 104 | 69 / 102 | 106 / 195 | 104 / 191 |
| Junction (z 84 to 88) | 45 / 109 | 45 / 109 | 72 / 116 | 73 / 117 |
| Lift | 17 / 45 | 17 / 45 | 20 / 49 | 20 / 49 |
| Mean of all views | 41 | 41 | 73 | 72 |
| Views over 150 | 2 of 324 | 2 of 324 | 23 of 324 | 22 of 324 |
| Most triangles in one view | 155,000 | 140,000 | 234,000 | 210,000 |

Shadows on High come on top, in a separate pass: 4 draw calls on average, 9 at most (10 with the emergency beam) and up to 74,000 triangles. They add nothing to the main picture. With them the worst view on its side has at most about 234 draw calls and 308,000 triangles.

**What is reached.**

- Triangles are under the target everywhere without shadows, and at the target with them.
- Upright, 322 of 324 views stay under 150 draw calls. The exceptions are at the end of the first bend, looking back into the long straight. The worst view was 166 after T3 and still is. Over all upright shapes up to nearly square it is 172, also as after T3.
- On its side, the view is 111 degrees wide and up to 224 draw calls are needed at the inner side of the second bend, where the tunnel can be seen in two directions.

**Why not less.** Rock and ballast need a piece every 3 m, because the phone lights each object with four lamps at most and longer pieces show edges in the light. In the worst upright view the rock takes 60 draw calls, joined props 26, the conveyor 33, lamps 13, ballast 12 and signs 9. Going under 150 would need longer rock pieces or fewer lamps, and both can be seen. The hiding was checked in six views. Looking along the route, 80 to 100 % of the drawn objects have at least one point in sight, so little is left to gain. Looking sideways it is 43 to 55 %. Hiding more there would have to follow the direction of the head, and objects could appear late during a quick turn.

**Other cost on High:** 50 MB of textures (Low 12 MB), one 1024 shadow map (2 to 4 MB), and depth of field, which processes the whole picture while it is on.

## 4. Tests

### Done outside Unity

| Test | Result |
|---|---|
| Compile for Editor and Android | No errors |
| Curved tunnel self-test, with sections, shadows and water | 28 of 29. The missing one needs the assets of the shadow menu, which do not exist outside Unity |
| Conveyor self-test, straight and curved | 33 of 34. The missing one looks for a project file that the test setup cannot read |
| Section hiding on the finished mine, 225 places | No hidden object would have been visible. Shadows and water are hidden with their sections |
| Straight mine and its interface against the commit before T4 | Identical |
| Entering and leaving three times, High and Low | Nothing left of about 675 (High) and 600 (Low) meshes, materials, textures and conveyor sounds. The original URP asset and the reflection probe setting came back each time |
| Longest texts, 1080 x 2340 and 2340 x 1080 | Everything fits. The smallest button side is 110 units or more |
| Contrast of every safety sign, normal light, blackout, beside coloured lamps | 4.7:1 or better |
| Question texts, answers, points, time limits, references, session code | Unchanged |

The three visits did not include the interface, the focus blur and the sound sources. Their clean-up was read in the code only. The leak watcher below covers them.

### To do in Unity

1. **CoalMineVR > VR > Create Mine Shadow Settings**, once.
2. **CoalMineVR > VR > Run Curved Tunnel Self-Test**. Good: `Total: 29/29 passed`.
3. **CoalMineVR > VR > Run Conveyor Self-Test**. Good: `34/34`.
4. **CoalMineVR > VR > Watch for Leaks in Play** on, Quality High. Open `MainMenu`, press Play, wait 3 seconds. Enter Scenario 1 and leave it three times: once with the back button, once by failing, once through the debrief. Good: from the third menu visit on `[Leak Watch] ... Nothing more than last time`, and each time `[Settings Watch] Main menu: all settings as on the first visit`. The visits record real sessions, so use a test trainee.
5. Stop Play inside Scenario 1. Good: `[Settings Watch] Play ended. URP asset as before`.

## 5. Known limits

1. **Shadows can hardly be seen.** The lamp sits 12 cm above the eyes, so a shadow is mostly hidden behind the object that throws it. In rendered test views fewer than 0.4 % of the points changed visibly. If the phone is slow on High, switch this off first.
2. **Loose rocks and the fallen roof throw no shadow.** Only fixed parts do.
3. **Depth of field appears rarely.** It must not blur text, warnings or hazards, so it starts behind the furthest one in view and stays off when that is further than 18 m away. At the first question, looking straight ahead, a route sign about 26 m away keeps it off. It appears when the trainee looks to the side, at some views of the second question, and in the lift at the debrief. The far part of the running belt is not treated as a hazard.
4. **No depth of field from the gas leak to the end of the escape**, and none after a failed drill.
5. **No contact patches on Low.** The plan had them, but Low had to look as after T3.
6. **Drills last about 16 to 20 s longer** on the curved route. New sessions look slower than old ones in the dashboard. Scores and countdowns are not affected.
7. **The smoke maze keeps its own look.** Its controller may only be changed for the bends.
8. **Screen sleep stays off and 60 fps stays requested** after leaving Scenario 1. This was so before and is the same in Scenario 2.
9. The directional light of `VRMode.unity` stays on. It throws no shadows on High, because the shadow asset switches them off.

## 6. Points for the guide to confirm

1. The words, colours and places of the refuge bay, route and distance signs match what DGMS and the mine use.
2. The distances on the signs (for example "SHAFT 50 m") are acceptable for a training mine.
3. The conveyor beside the walkway, its clearance and its stop arrangement are realistic for this drift.
4. The drain, the wet walls and the refuge bay stand at sensible places.
5. Longer drill times are acceptable when old and new sessions are compared.
6. Calmer lamp failure and alarms still feel like an emergency. Without **Calm Flashes** the old fast flicker returns.

## 7. Phone checklist, Galaxy S24 FE

Use a **Development Build** with **Autoconnect Profiler**, connected by USB. Do the list in Low first, then in High. Let the phone cool down between the two.

| # | Step | Good |
|---|---|---|
| 1 | Open Scenario 1 for the first time | Starts within a few seconds. The log shows `[MineSim] Mine surfaces made in ... ms`; note the number |
| 2 | Walk to the first question and look around | 16.7 ms per frame or less. No rock, lamp or sign appears or vanishes |
| 3 | At the end of the first bend, turn slowly all the way round | Slowest place upright. Note the highest frame time |
| 4 | In the second bend, turn the phone on its side and look to both sides | Slowest place on its side. Note the highest frame time |
| 5 | High: look for shadows beside pipes and arches while moving the head | Thin, steady edges. No stripes or flicker on rock or floor |
| 6 | High: stand still at a question and look to the side | The far end softens within half a second. Text, signs and buttons stay sharp. It clears at once when you walk |
| 7 | Read both questions, the result and the debrief, upright and on its side | Nothing cut off or overlapping. The debrief scrolls smoothly and rows fade in |
| 8 | Trigger the roof fall and the blackout | No fast flashing. WEAR MASK stays free of the message bar |
| 9 | Read each sign from about 5 m in the blackout | All readable with the cap lamp |
| 10 | Walk the second and third bend in the dark to the junction | The way is clear without help |
| 11 | High: press Home during the drill, wait 10 seconds, return | The picture is the same as before |
| 12 | Leave by the back button, by failing and through the debrief, then open Scenario 2 and one of Scenarios 03 to 05 | They look as they always did |
| 13 | Memory in the Profiler after the first and the third visit | About the same |
| 14 | Play for 10 minutes | No falling frame rate, phone not too hot to hold |
| 15 | AR marker mode | Straight tunnel, old interface, no new effects |

If High is too slow, switch off in this order and measure after each: Cap Lamp Shadows, Depth Of Field, Clear Coat, Reflections. Otherwise keep the phone on Low, which is the default.
