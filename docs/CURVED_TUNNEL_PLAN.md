# CoalMineVR: curved tunnel and graphics plan for Scenario 1

This file is the instruction set for Claude Code. Work on one milestone per session, the one the user names. Finish it, commit, report and stop.

## 1. Goal

`MineSimulationManager.cs` builds a straight tunnel from the start to a T-junction, where the trainee turns right to the lift (the shaft cage). The user wants the tunnel to wind through three bends before it reaches the same junction and lift. The drill keeps its four checks, scoring, texts and phase order.

After the curve works, improve the graphics with these seven items: procedural geometry, PBR materials, GPU instancing, procedural textures, shadow mapping, depth of field and scroll animation.

Compare with `docs/curved_tunnel_plan.png`. The drawing shows the trainee's start at the lower left, the three bends, and the junction on the right with the lift below it.

## 2. Facts from the code (main at 832f921)

Check these before you rely on them. Line numbers may have moved.

- Unity 6000.5.10f1, URP 17.5, Android ARM64, IL2CPP, new Input System. Test phone: Samsung Galaxy S24 FE.
- Everything is placed in "mine space": x is sideways (right is +x), y is up, z is distance along the tunnel. `basePos` is the trainee in mine space.
- `MineToWorld`, `MineToWorldRot`, `WorldToMine` and `Place` already convert between mine space and the world. Today they do nothing outside AR marker mode.
- All drill logic compares `basePos.z` with constants: sounding gate 4.3, slab 6.4, roof fall 12.2, fall trigger 15.5, self-rescuer 27, drift end 34.5, cross-cut 37. Conveyor: z 8 to 24.5, x 1.15 to 2.0.
- Most props are placed with literal coordinates in the `Build...` methods. Static objects under `staticRoot` are merged by `StaticBatchingUtility.Combine` at the end of `BuildMine`.
- `CmvrCaveKit.Tunnel` builds a displaced shell along one straight axis. `Railway`, `PipeRun`, `Duct`, `Cable` and `Rod` are straight too.
- The mobile URP asset uses Forward rendering, 4 additional lights per object, no additional light shadows, no soft shadows, render scale 0.8. The VRMode camera has post-processing off. The lights created by Scenario 1 have shadows off, but `VRMode.unity` also has an active directional light with soft shadows.
- `Mobile_RPAsset` is shared by all scenes, including AR.

## 3. The route

Keep mine space as the coordinate system of the drill. z becomes the distance along the curved centre line. Only the conversion to the world changes, so the gates, triggers and scoring stay as they are.

Centre line, starting at world (0, -10) and facing +Z:

| z from | z to | Shape |
|---|---|---|
| -10 | -7 | straight |
| -7 | 4.00 | right bend, 90 degrees, radius 7 |
| 4.00 | 26.00 | straight, 22 m (checks 1 and 2) |
| 26.00 | 47.99 | left bend, 180 degrees, radius 7 |
| 47.99 | 49.99 | straight, 2 m |
| 49.99 | 71.98 | right bend, 180 degrees, radius 7 |
| 71.98 | 85.98 | straight, 14 m, up to the junction |

Compute the bend lengths from the radius; the table is rounded. Set `DriftEndZ` to the end of the route (about 86) and `XcutZ` to `DriftEndZ + 2.5` (about 88.5). The other drill constants keep their values.

Expected world position and heading of the centre line, for the self-test (tolerance 0.05 m and 0.5 degrees):

| z | world X | world Z | yaw |
|---|---|---|---|
| -8 | 0.00 | -8.00 | 0 |
| 4.3 | 7.30 | 0.00 | 90 |
| 15.5 | 18.50 | 0.00 | 90 |
| 27 | 30.00 | 0.07 | 82 |
| 37 | 36.00 | 7.00 | 0 |
| 60.98 | 20.00 | 21.00 | 0 |
| 85.98 | 41.00 | 28.00 | 90 |

The cross-cut, junction and lift move as one rigid block at the end of the route, so the trainee still turns right to the lift. The lift ends up near world (43.5, 12.8). In a plan check with a half width of 2.9 m, about 2 m of rock remains between the cross-cut block and the second bend, and about 7 m between the bends.

### Conveyor

The conveyor runs along the right side for almost the whole route, from z 8 to `DriftEndZ - 2.5` (about 83.5), as one continuous belt that follows the bends. Today it ends at z 24.5. The belt grows from 16.5 m to about 75.5 m.

- It stops 2.5 m before the junction because the trainee turns right there. The end chute must not narrow that corner.
- The self-rescuer cabinet stands on the right at z 27, in the belt's path. Move the cabinet, its sign, light and glow to the left wall at the same z. Check 3, its texts and its timer stay the same. Keep it clear of the air and water pipes on the left, and turn the direction sign at z 18 so that it points to the new place.
- The walking limit beside the belt (x at most 0.85) applies along the whole belt.
- Anything else added on the right side must stay above or behind the belt. The refuge bay goes on the left.

## 4. Rules for every milestone

Git
- Branch `feature/curved-tunnel`, created from an up-to-date `main`. Commit with explicit paths only. Never use `git add .` or `git add -A`. Do not push.
- Never write `.meta`, `.unity`, `.prefab` or `.asset` files by hand. If an asset is needed, write an Editor menu script that creates it.
- Do not stage `.vscode/`, `OpenXR Package Settings.asset`, `Changes_After_Dec12_2026.md` or `DIPEX_2027_Project_Dossier.md`.

Files
- Allowed to change: `MineSimulationManager.cs`, `SmokeMazeController.cs` (only what the bends need), `CoalConveyor.cs` (following the path, drawing its coal with instancing, and hiding its sections with the rest of the mine), and new files.
- `BlastingSimulationManager.cs`, `Assets/Scripts/ArInspection/`, `BackendSync.cs`, `MainMenuController.cs`, `Assets/Scripts/Scenarios/` and `TrainerDashboard/` stay unchanged. You may call `ScenarioQuality`.
- `CmvrCaveKit` is also used by Scenario 2 and Scenarios 03 to 05. Changes there must be additive, and existing calls must produce the same meshes.
- Put new code in small files under `Assets/Scripts/MineSim/`. The manager already has about 6,700 lines. Search the project for each new class name first; `MineTunnel` is already taken.

Drill
- Do not change question texts, correct answers, points, time limits, regulation references or the session code `S01_ROOF_GAS_SMOKE`.
- The longer walk must not use up a countdown. List every timer that runs while the trainee walks and state whether the new length affects it.

Code
- No `UnityEngine.Input`, no `FindObjectOfType` or `FindFirstObjectByType`, no `UnityEditor` in runtime code.
- Destroy every mesh, material, texture and buffer created at runtime. No per-frame garbage.
- You cannot run Unity. Say what you checked outside Unity and list exactly what the user must check.

## 5. Milestones

### T0: study (no code)

Read `docs/VR_POLISH_REPORT.md` section 6 for the conveyor settings. Read `MineSimulationManager.cs` in sections, then `SmokeMazeController.cs`, `CoalConveyor.cs` and `docs/VR_POLISH_DESIGN.md` sections 3 and 4.

Write `docs/CURVED_TUNNEL_DESIGN.md` with:
- a table of every object built in the drift, marked "bend" (long objects that must follow the curve), "move" (small objects that only shift and rotate) or "special";
- every place that mixes mine space and world space, including `basePos` writes, `yaw` writes, camera, particles, physics, colliders, lights, AR marker mode, the developer panel in `OnGUI`, and the cage ride;
- every timer that runs during walking;
- where the seven graphics items fit, their cost on the phone, and open questions.

Commit the document and stop.

### T1: the path and movement

- `MinePath`: straight lines and arcs, calculated exactly. It gives position, heading and curvature at z, converts mine to world and world to mine, and treats z beyond `DriftEndZ` as the rigid junction block. World to mine must use the previous z as a hint so that it cannot jump to a neighbouring bend.
- Add an inspector field `curvedTunnel`. Off gives today's straight tunnel with today's constants. Keep it off by default until T2 is finished.
- Send the four conversion helpers through `MinePath`, then through `envRoot` in AR marker mode. Fix every place from the T0 list.
- Movement: joystick and keys act in the direction the trainee is looking. Convert that world movement into mine space using the local heading, and divide the forward part by (1 - curvature x sideways position), so that speed is equal on the inside and outside of a bend. The existing `ClampToWalkable` limits then follow the curve.
- Turn help: when the trainee pushes forward and is not dragging to look, rotate the view gently with the bend. Limit it to about 45 degrees per second, stop it while the trainee is looking around, and add an inspector field to turn it off. Do not use it in AR marker mode.
- AR marker mode: check the slide limit of 60 m in `HandleInput`, because the far end of the new route may need more.
- Editor menu `CoalMineVR/VR/Run Curved Tunnel Self-Test`: the table in section 3, smooth joins between sections, mine to world and back for a grid of points over the whole route, no jumps when walking the route in small steps, equal speed on both sides of a bend, clearance between tunnel sections, and identical results to the old code when `curvedTunnel` is off.

### T2: procedural geometry and the full drill

Build the mine in mine space as today, then bend it once, before static batching.

- Long objects follow the curve through their vertices: tunnel shell, rails, ballast, pipes, cable, duct, wire mesh and lifeline. Rotate normals and tangents with the path, keep vertex colors and UVs, and update the bounds. Objects with too few vertices along z need extra divisions first; keep divisions at 0.5 m or less in bends.
- Small objects move as a unit: arches, sleepers, bolts, signs, props, lamps, the mine car, cabinet and beacons. Text must not be deformed.
- The conveyor keeps its present length in this milestone and moves as one unit. T2B extends it.
- Extend the arches, lamps, services, distance markers and rib rubble to the new length. Leave the empty stretch between check 3 and the junction interesting enough to walk: a refuge bay, a drain, old timber sets, direction signs. Do not add training content.
- Replace the flat floor collider with one that follows the curve. Loose rocks must not fall through it.
- Gas haze is one 16 m box and reaches into the second bend. Split it into sections along the path.
- Smoke maze: the escape direction and the limits are one straight box today. Give it the local heading and local limits from `MinePath` for every checkpoint, so that no board appears inside rock. The controller must still work alone without them.
- Lights: keep the number of active real-time lights at or below today's. Switch off lamps that are far away along the path.
- Check the cage ride, the camera turn inside the cage, falling boulders, the developer panel jumps and the debrief.
- Make `curvedTunnel` true by default at the end.

Tests: no vertex of a prop lies inside the walking space unless it did before, no gaps at section joins, no mirrored or inverted triangles, and the walking route is clear from start to lift.

### T2B: full-length conveyor

- This milestone changes only the curved route. AR marker mode and the straight tunnel keep the short conveyor, the cabinet on the right wall and today's coal drawing.
- T2 built the refuge bay on the right wall near z 43 to 48, in the belt's path. Move it to the left wall, on the short straight near z 48 to 50 if it fits. Lead the air and water pipes over its doorway, correct its signs, and check that enough rock remains behind it.
- The arrow on the "SELF-RESCUER CACHE" sign at z 18 points back towards the start. Make it point towards the cabinet on both routes. Change only the arrow.
- Estimate the draw calls in view before and after. If the new belt adds more than 30, explain why.
- Move the self-rescuer station to the left wall, and check that check 3 can still be reached, focused and tapped.
- Let `CoalConveyor` take a path. Without one, it must behave exactly as today, and the present 17 checks must still pass.
- Build the belt, return belt, frame, idler sets, legs, pull-cord and guards in sections that follow the bends, with divisions of 0.5 m or less. Frame, belt and coal must use the same curve so that nothing drifts apart.
- Measure distance along the belt's own centre line, not the tunnel's. The belt is on the outside of the second bend (radius about 8.6 m) and on the inside of the third (about 5.4 m). Belt texture, rollers and coal must keep one speed everywhere.
- Coal pieces turn with the belt. Allow extra spacing for the inside of bends so that pieces never overlap, and keep them seated in the trough.
- At today's density the belt needs about 410 pieces instead of 90. Draw them with GPU instancing in this milestone, one shared mesh group per section, and only for sections near the trainee. Low quality uses about half. Raise the limit of Maximum Pieces to match.
- The roof fall stops the whole belt, as today. The rubble still buries the part near z 10 to 14.4.
- The motor sound comes from the nearest point of the belt, not from one place 70 m away. Dust stays at both ends only.
- Extend the conveyor self-test: spacing in both bends, seating, equal speed, constant pool, recycling at the new end, no contact with signs, cabinet, arches or pillars, and a free corner at the junction.

### T2C: draw calls

Performance only, before T3 adds detail. No new visuals. The hiding of tunnel sections was part of T5 and moved here.

- This milestone changes only the curved route. AR marker mode and the straight tunnel keep static batching and today's drawing.
- Explain where the 2,146 estimated draw calls come from, by object group and material, and compare the estimate with measurements in Unity.
- Draw only what the trainee can see. Work it out from the distance along the path and the bends, for the real camera position in the frame that is being drawn. Nothing may appear or vanish in view, including during the roof fall, the blackout, the smoke maze, the cage ride and the developer jumps.
- The drill uses `enabled` and `SetActive` for its own effects. Hide with `Renderer.forceRenderingOff`, so that the two never disturb each other. An object that is not registered is always drawn.
- Join small static objects that share a material within a section into one mesh. Keep the rock shell and the ballast in their 3 m pieces, because longer pieces show edges in the lamp light. Sections near an extra lamp are 3 m long instead of 6 m, because URP lights an object with four lamps at most on the phone.
- Aim for about 150 draw calls in view, or say what can be reached and why.
- Self-test: walk the whole route, follow lines of sight to the rock in every direction, and check that nothing they reach is hidden.

Result, estimated outside Unity for High and one eye, landscape phone, without particles and interface:

| Place, looking ahead | Draw calls before | after | Triangles before | after |
|---|---|---|---|---|
| Start, z -8 | 1,315 | 111 | 191,967 | 55,873 |
| Second straight, z 14 | 1,173 | 182 | 207,138 | 101,321 |
| Middle of the left bend, z 36 | 1,172 | 228 | 223,562 | 126,792 |
| Middle of the last bend, z 60 | 313 | 139 | 80,917 | 64,079 |
| Before the junction, z 84 | 104 | 44 | 28,520 | 33,396 |
| Mean of 324 views | 780 | 118 | 138,001 | 69,026 |
| Worst of 324 views | 2,230 | 364 | 321,086 | 215,531 |

About 150 is reached in most views, but not on the long straight and across the bends. Five to eight sections are in sight there, and each needs one draw call per material: four for every 3 m of rock, up to nine for the conveyor and about fifteen for everything else. Further savings need fewer materials, not fewer objects. T3 should therefore put new small objects through `SectionMerger`, register them with `TunnelView`, and share materials.

### T3: textures, materials and instancing

- Procedural textures: extend the generators in `CmvrCaveKit` through new functions. Rock strata, wet floor, rust, scratched paint, dust. Give each surface height-based normals and smoothness. Hide repetition with a second, larger pattern. Generate at load time, 1024 pixels at most in High and 512 in Low, and measure the added load time.
- PBR materials: clear coat paint on the mine car, signs and lift; glass on lamps, gauges and the cabinet window; chrome or polished steel on rail tops, gauge rims and lift fittings. Everything needs dirt and wear, because this is a working mine. Rock and coal get no clear coat.
- Clear coat needs the URP Complex Lit shader. Do not add Complex Lit to Always Included Shaders, because it compiles every variant and makes the build very slow. Write an Editor menu that creates small reference materials with only the needed features, and copy those at runtime. If one is missing, fall back to URP Lit.
- Reflections: chrome and glass need something to reflect. Use the existing generated reflection setup, plus one or two small reflection probes rendered once. No real-time probes.
- GPU instancing: use it for repeated small objects such as bolts, sleepers, clamps, and rib stones, through `Graphics.RenderMeshInstanced`. With the SRP Batcher on, `enableInstancing` on a material does nothing by itself. Compare with static batching and keep the faster choice for each group. Give the draw call estimate before and after. Split batches by tunnel section so that hidden bends are not drawn.

Result, estimated outside Unity for High and one eye, without particles and interface. The same views as in T2C:

| View | Draw calls after T2C | After T3 |
|---|---|---|
| Phone upright (0.46), worst view | 281 | 166 |
| All upright shapes up to nearly square (1.1), worst view | 288 | 172 |
| Phone on its side (2.17), worst view, z 34 looking sideways | 364 | 221 |
| Phone on its side, start z -8 | 111 | 62 |
| Phone on its side, bend z 36 | 228 | 136 |
| Phone on its side, refuge bay z 60 | 139 | 78 |
| Phone on its side, junction z 84 | 44 | 30 |

- Steel, bolts, timber, sleepers, rails, pipes, cable and small stones share one texture and one material. Painted parts share a second one, which has the clear coat. `MineFinish` holds the list, `FinishMapper` lays the parts on the texture and `SectionMerger` joins them.
- Merging needs one draw call per section for all these parts. GPU instancing would need one for each kind of part in each section, so it stays only on the moving coal of the conveyor.
- The price is more triangles: 234,000 instead of 216,000 in the worst view, because a joined section is drawn as a whole.
- The clear coat needs `Assets/Resources/MineSim/ClearCoatPaint.mat`, made by **CoalMineVR > VR > Create Mine Finish Materials**. Without it the paint uses URP Lit.
- Two reflection probes of 64 px, at the start and at the lift, take one picture each. High only.
- The textures need about 49 MB on High and 12 MB on Low. The Console shows the time to make them: `[MineSim] Mine surfaces made in ... ms`.
- Only the curved route has the new surfaces. The straight route and AR marker mode keep the old ones. Five signs had text larger than their board and got smaller letters on both routes.

### T4: shadows, depth of field, scroll animation and interface

- Shadow mapping: only the cap lamp casts shadows, and only in High. This needs additional light shadows in the mobile URP asset, which all scenes share. Create a separate URP asset for Scenario 1 High through an Editor menu, and switch to it on entry and back on exit, including when the app returns to the menu early. Shadow distance about 12 m, one shadow light, a 1024 or smaller map. Low uses soft dark contact patches under objects.
- Depth of field: High only, Gaussian mode, and only while the trainee is standing still in front of a decision card, the debrief or an inspected object. Turn it off while walking, in smoke and in AR marker mode. Text, warnings and answer buttons must stay sharp. It needs post-processing and a depth texture, so enable both only for this moment.
- Scroll animation means two things here. In the interface: the debrief is a smooth scrolling list with momentum, soft edges and rows that fade in as they appear. In the mine: slow scrolling water on wet walls and the drain, and drifting dust. The conveyor already scrolls and stays as it is.
- Interface polish: apply the graphite, amber, green and red style of Scenarios 03 to 05 to the HUD, decision cards and debrief. Pair every color with a word or icon. Buttons at least 110 units high. Test the longest texts in portrait and landscape.
- No fast flashing and no camera effect that can cause sickness.

Result of T4:

- Every effect has its own field under **Curved Tunnel Effects** on the `MineSimulationManager`. The straight route and AR marker mode use none of them.
- Shadows need an asset and a quality level. Both are made by **CoalMineVR > VR > Create Mine Shadow Settings**. Without them the scenario runs without shadows.
- Shadows add no draw call to the picture itself. They add a separate pass of 4 draws on average and 9 at most (10 with the emergency beam), with at most 74,000 triangles. The lamp is worn 12 cm above the eyes, so most of a shadow lies hidden behind its object. In rendered test views fewer than 0.4 % of the points changed visibly.
- Depth of field starts behind the furthest text, warning or hazard in the picture, and not at all when that is further than 18 m away. It therefore stays off at the first question when the trainee looks straight along the drift, because the next route sign is about 26 m away.
- Low keeps the T3 mine without contact patches, because Low had to look as it did after T3. The interface and the calmer lamps are the same in High and Low.
- The answer buttons moved down by 36 units on the curved route. The first one used to cover the time bar.
- The debrief blur can only appear after a successful evacuation.

### T5: performance and final check

- Target on the S24 FE: 60 fps. Aim for about 150 draw calls and 300,000 triangles in view, or explain why Scenario 1 cannot reach it and what it reaches.
- Hiding the tunnel sections behind the rock moved to T2C. Check that objects added in T3 and T4 are hidden with their sections too.
- High and Low use the saved `ScenarioQuality` choice. Phones start in Low.
- Check that nothing is left behind after entering and leaving Scenario 1 three times.
- Write `docs/CURVED_TUNNEL_REPORT.md` with what was built, settings, tests, known limits and a phone checklist.

## 6. Report after each milestone

1. Files changed and commit hashes.
2. What was checked outside Unity, with results.
3. Exact steps for the user in Unity: what to run, where to look, what is correct.
4. Files Unity creates that the user must commit, with the exact `git add` command.
5. Anything uncertain or skipped.

Then stop.
