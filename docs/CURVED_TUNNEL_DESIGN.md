# Curved tunnel design (milestone T0)

This is the T0 study for `docs/CURVED_TUNNEL_PLAN.md`. It contains no code. T1 to T5 should start from the lists below.

I read the code at `origin/main` commit 832f921, the commit the plan was written against. Every line number refers to that commit. "Manager" means `Assets/Scripts/MineSimulationManager.cs`. Nothing here was run in Unity. Numbers marked "calculated" come from small scripts outside the project; numbers marked "estimated" come from counting the build loops.

## 1. Read this first

### 1.1 The branch is missing 43 commits

`feature/curved-tunnel` was created from an old local `main` (c4275a1). On this branch `CoalConveyor.cs`, `ScenarioQuality.cs`, `Assets/Scripts/Scenarios/` and `docs/VR_POLISH_DESIGN.md` do not exist, and the manager has 6,661 lines against 6,689 at 832f921. T1 cannot start correctly from here.

`origin/main` has to be merged into the branch before T1. I tested the merge without touching the working folder (`git merge-tree`) and it has no conflicts. I did not perform it, because T0 asks for a document only.

### 1.2 Where the plan and the code differ

| Plan says | Code says | Effect |
|---|---|---|
| All Scenario 1 lights have shadows off | `VRMode.unity` has an enabled directional light, intensity 1, soft shadows. `CleanStraySceneObjects` keeps it on purpose (manager 435) | It lights the inside of the mine today, because no mine object casts a shadow. See 5.5 and question 2 |
| About 7 m of rock between the bends | 8.2 m between separate runs (calculated) | None, there is more room |
| The 60 m AR slide limit may be too small | `UpdateARTracking` applies the slide to the rig and resets it to zero every frame (1160 to 1163), so 60 m limits one frame of movement | No change needed |
| Turn the maze and haze with the path | Also needed for lamp lookup, temporary support, brattice, particle boxes and cage | See section 3 |

The seven route points in the plan are correct. The other plan facts I checked match the code.

### 1.3 Route numbers (calculated)

| Section | z from | z to | Shape | Lamps after T2 |
|---|---|---|---|---|
| S1 | -10 | -7 | straight | 0 |
| B1 | -7 | 3.996 | right 90 | 2 |
| S2 | 3.996 | 25.996 | straight, 22 m | 4 |
| B2 | 25.996 | 47.987 | left 180 | 4 |
| S3 | 47.987 | 49.987 | straight, 2 m | 0 |
| B3 | 49.987 | 71.978 | right 180 | 4 |
| S4 | 71.978 | 85.978 | straight, 14 m | 2 |
| J | 85.978 | block | rigid junction | own lights |

`DriftEndZ` becomes 85.978 and `XcutZ` 88.478. The cross-cut runs from world (43.5, 46.0) to (43.5, 10.5) and the lift is at (43.5, 12.8).

Clearance with a half width of 2.9 m: 2.06 m between the cross-cut and B2 at z 38.6, 8.2 m between separate tunnel runs, and at least 11.6 m between the junction block and everything else.

The checks at z 4.3, 6.4, 12.2 and 15.5 are on S2. The self-rescuer cabinet at z 27 is one metre into B2. Its world position is (30.28, -1.91), against (30, -2.0) if the tunnel stayed straight, so it is still visible along S2.

## 2. Objects built in the drift

"Bend" means the vertices follow the curve. "Move" means the object shifts and rotates as a unit. "Special" means it needs its own handling.

`BuildMine` (1835 to 1883) builds everything in this order: drift, cross-cut, rib rubble, services, start area, sounding station, cave-in zone, gas zone, self-rescuer station, junction signs, shaft and cage. Static batching follows at 1870 to 1873, then the conveyor (1876). The bend pass belongs between the shaft and cage and the static batching.

### 2.1 Bend

| Object | Built in | Where | What it needs |
|---|---|---|---|
| `IntakeDriftShell` | `BuildDrift` 1908 | whole drift | Rings every 0.25 m, fine enough. One mesh with 4 submeshes; split it by section (5.5) |
| `WestCoalSeam` | `BuildDrift` | x -2.37, z -7, 3.08 m long | Lies in B1. Shared mesh from Resources, so bend a copy |
| `EastCoalFace` | `BuildDrift` | x 2.36, z -4, 3.08 m long | Same. If left rigid, its ends stick 0.26 m into the tunnel |
| `ShedCoalPlates` | `BuildDrift` | x 1.89, z -4, 2.31 m long | Same |
| `WeldMeshLagging` | `BuildDrift` | sheets of 3 m | Rows every 0.5 m, exactly at the plan's limit. One mesh shared by all sheets, so each bay in a bend needs a copy |
| `Ballast` | `CmvrCaveKit.Railway` | whole drift | Rows every 0.35 m, fine enough |
| `RailL`, `RailR` | `CmvrCaveKit.Railway` | whole drift | Only 2 rings, and both rails share one mesh. Each needs its own subdivided mesh |
| `ArmouredCable` | `BuildServices` 2059 | x 2.08 | Pieces of 0.25 m, fine enough |
| `AirMain`, `WaterMain` | `BuildServices` | x -2.02 and -2.04 | Segments of 1.5 m, needs subdivision |
| `VentDuct` | `BuildServices` | x -1.45, z -9.5 to 16 | Segments of 1.5 m, passes through B1, needs subdivision |

The largest gap between a chord and the arc is 0.006 m with 0.5 m steps and 0.21 m with 3 m steps. The 0.5 m limit in the plan is right.

At the shell wall (x 2.8 m) the outside of a bend is stretched to 1.40 times its length and the inside is compressed to 0.60. The rock texture will show this. It can be corrected in T3 if it is visible.

The conveyor and the lifeline are the two long objects that need no bending. The conveyor is on S2, and the lifeline is in the junction block.

### 2.2 Move

| Object | Built in | Where | Note |
|---|---|---|---|
| Arches with foot plates, splices, clamps, crown wedges | `BuildDrift` | every 3 m from -8.5 | 15 today, 32 at the new length. The wedge is 0.16 m from the arch, so use the arch z for all parts |
| Rock bolts | `BuildDrift` | 4 per bay | |
| Sleepers | `Railway` | every 0.65 m | 68 today, 147 after |
| Fishplates and bolts | `Railway` | every 9 m | Group by joint |
| Roof lamps with glands, end plates, guards, rail, chains, lens, halo and light | `BuildDrift` | every 6 m from -7, x 0.9, y 3.04 | 7 today, 16 after. One group per lamp |
| `RibSpall` rocks | `DressRibToes` 1976 | 4 per 3.7 m | |
| Cable hangers, insulators, brackets | `BuildServices` | every 2 m, x 2.08 | |
| Pipe flanges, brackets, saddles | `BuildServices` | both mains | |
| Duct collars, straps, bands | `BuildServices` | on the duct | |
| Gauges | `BuildServices` | z -6.0 and 21.6 | One group each. The first is in B1 |
| Valves | `BuildServices` | z 8.2 and 30.2 | One group each. The second is in B2 |
| Distance markers | `BuildDistanceMarkers` 2087 | z 0, 10, 20, 30, x 2.16 | Text, so rigid. Extend the row to 90 m |
| Entry sign, PPE sign, DGMS board | `BuildStartArea` 2098 | z -9.6, -6.5, -3 | Text, so rigid. The last two are in B1 |
| `MineCar` | `BuildStartArea` | centre z -4.6, 2.6 m long | One rigid unit in B1. On a 7 m radius the wheels are 0.035 m and the ends 0.12 m off the curve, which is acceptable |
| `BarrierTape`, `StopBoard` | `BuildSoundingStation` 2165 | z 4.65 | On S2 |
| `LooseStrataSlab`, leaning prop, cap, split, `SlabDust` | `BuildSoundingStation` | z 6.4 to 7.12 | On S2. `SlabDust` is a particle box and needs the heading |
| 30 fall boulders, 4 slabs, `rubbleTargets` | `BuildCaveInZone` 2223 | z 10 to 14.4 | On S2 |
| Brattice frame, cloth, tag | `BuildGasZone` 2289 | z 19.5 | On S2. The cloth is animated (3.4) |
| Warning beacons | `BuildGasZone` | z 9.5, 17.5, 24, 31 | One group each; base is static, dome and light are not. The last is in B2 |
| Sparks | `BuildGasZone` | z 20 | On S2 |
| Rescuer direction sign, "9 m" | `BuildGasZone` | z 18 | Text. The distance is still true along the path |
| Self-rescuer cabinet, shelves, canisters, latches, handle, LEDs, sign, light, halo, collider | `BuildSelfRescuerStation` 2339 | (2.0, 1.25, 27) | One rigid group about z 27. Its parts sit under two parents. Moving them one by one would stretch the sides from 0.43 to 0.55 m |

### 2.3 Special

| Object | Where | Handling |
|---|---|---|
| `DriftFloorCollider` | whole drift | One flat box. Replace with one box per straight and a curved mesh collider or short overlapping boxes in the bends |
| 12 loose rocks with rigid bodies | z 13.6 to 16.8 | On S2. Place them before physics starts, on the new floor collider |
| `CaveInDust` | z 13 | Particle box simulated in world space, needs heading 90 |
| `RoofGrit` | z 15.5 | Square emitter; position only |
| `GasHaze` | z 15.5 to 31.5, 4.2 x 2.4 x 16 m | 5.5 m of it lies in B2. Split into one box on S2 and two or three short ones in B2, sharing the particle count by length |
| Coal conveyor | z 8 to 24.5, x 1.15 to 2.0 | Everything inside uses local space. Only the root moves: position from the path at z 8, heading 90 |
| Junction block | z above `DriftEndZ` | One rigid move. Contains `BuildCrossCut` (floors, shell, pillars, 9 timber sets, girders), `BuildJunctionSignage` (signs, barricade, old fall, return smoke, lifeline, glow signs) and `BuildShaftAndCage` (42 m shaft, guides, 4 shaft lights, landing, cage, gate, rope, lamp) |
| Dust motes, cap lamp | on the camera | Follow the camera, no change |

`ReturnSmoke` in the junction block is a world-space particle box and needs the block heading as well.

### 2.4 How T2 should decide what one object is

Several containers sit at the origin and hold children with absolute mine coordinates: `envRoot`, `staticRoot`, `StrataSoundingStation`, `BarrierTape`, `CaveInZone`, `GasZone`, `SelfRescuerStation`, `JunctionSignage` and `MineCar`. Their own pivot says nothing about where they are in the tunnel. If the bend pass used it, the whole group would land at z 0.

I suggest a "rigid group" scope: the build code opens a group with a z value, and everything created until it closes moves about that z. It is needed for lamps, gauges, valves, beacons, the cabinet, the mine car and the junction block. Everything else can use its own pivot.

Bent meshes must be copies. The source meshes from Resources and the cached kit meshes are shared, and must never be changed or destroyed. The copies go into `runtimeAssets`, which `OnDestroy` already cleans.

## 3. Places that mix mine space and world space

### 3.1 The helpers

| Function | Line | Change |
|---|---|---|
| `MineToWorld` | 1179 | Through `MinePath`, then `envRoot` in AR |
| `MineToWorldRot` | 1185 | Has no z, so it cannot know the heading. Needs a z parameter |
| `WorldToMine` | 1191 | Needs the previous z as a hint |
| `Place` | 1199 | Sets position only. Needs a version that also sets rotation |
| `SetARLogicalPosition` | 1207 | Plain write to `basePos` in mine space, called only by the cage ride. No conversion needed, but update the hint |

`DriftEndZ` (170) and `XcutZ` (174) are `const`, and 47 other lines use one or both. `curvedTunnel` is an inspector switch, so they must become values set once in `Start`, before `BuildMine`.

For the hint I suggest a search window of about 6 m on each side of the previous z. The two ends of a 180 degree bend are 22 m apart along the path, so the window cannot reach the neighbouring run.

`WorldToMine` is called on 8 lines: 1098 and 1167 (headset), 3832 and 3835 (temporary props), 3942 and 4435 (roof grit), 3951 and 3964 (roof lamps). The props can use `SlabZ` as the hint and the grit can use `basePos.z`.

### 3.2 `basePos` writes

| Line | What | Change |
|---|---|---|
| 581 | Start position (z -8) | None. The start is on S1, where mine and world are equal |
| 1098, 1167 | AR tracking | Hint in `WorldToMine` |
| 3311 | Keys and joystick | See 3.5 |
| 1209, called from 4288 | Cage ride | Stays in mine space |
| 4916, 4920, 4926, 4931, 4935, 4937 | Developer panel jumps | Positions stay in mine space and use `XcutZ`. Reset the hint after a jump |

Line 2358 has a local variable that is also called `basePos`. It belongs to the cabinet and is not the trainee.

### 3.3 `yaw` writes

| Line | What | Change |
|---|---|---|
| 1100, 1173 | AR headset heading | None, already a world heading |
| 3267, 3268 | Q and E keys | None |
| 3371, 3415 | Touch and mouse look | None |
| 3437 to 3443 | Gyro | None, but turn help must work with it |
| 4289 | Camera turn in the cage, to -90 | Add the block heading (90), so the target is world 0 |
| 4916, 4935 | Developer panel, yaw 0 | Add the local heading, giving 90 |
| 4937 | Developer panel, yaw 90 | Add the block heading, giving 180 |

`yaw` should stay the world heading of the camera. Only values written in the code as mine headings get the local heading added. Developer buttons 2 to 4 set no yaw today; on the curve they should set it, or the user will face a wall.

### 3.4 Everything else

| Area | Lines | Finding |
|---|---|---|
| Camera | `SetupCamera` 581, `ApplyCamera` 3538 to 3543 | Uses `basePos` as a world position. Must go through `MineToWorld` |
| Camera after AR | `TeardownARRig` 1276 | Returns to the start, no change |
| Walking limits | `WalkMaxX` 3485, `ClampToWalkable` 3493 | Stay in mine space |
| Phase triggers, gas detector | 3883 to 3929, 4680 | Compare `basePos` only, no change |
| Aim and tap | `UpdateFocus` 3549, `TryInteractAt` 3598 | World rays of 4.5 m or less. Only the slab and cabinet react, so there are no hits across bends |
| Temporary support | `InstallTemporarySupport` 3819 to 3836 | Passes mine coordinates as world positions. Breaks on the curve. `TempHeader` (3823) is already misplaced in AR today |
| Slab near miss, tape drop | 3846 to 3862, 3874 | The slab goes through the helpers, tape is relative |
| Roof grit | 3942, 4435 | Converts the camera position to mine space without a hint. Use `basePos` as the source or pass its z. Rotation does not matter, the emitter is square |
| Roof lights during the fall | 3951, 3964 | Find a lamp's z with `WorldToMine` on its position and no hint. Store each lamp's z at build time |
| Falling boulders | `DropBoulder` 4021 to 4045 | Goes through `MineToWorld`, fine |
| Forces on loose rocks | 3976 | Random world directions, fine |
| Smoke maze | `StartSmokeMaze` 4215 to 4224 | Fixed heading and one world box, see 3.6 |
| Beacon rotation, brattice sway | 4405, 4431 | Use `MineToWorldRot`; each needs its own z |
| Cage | 4326 | `Place` sets position only. Cage rotation must be set at build. The gate is local and works |
| Particles | all | Simulated in world space. Box emitters need a rotation |
| Colliders | all | Two floor boxes, slab, cabinet, conveyor stop, loose rocks. The tunnel walls have none |
| Light culling | `GlowSet` 6375 | A halo hides when its light is disabled. Lamps switched off by distance will lose their halo in the same frame |

All falling-rock physics happens between z 4 and 26, on one straight. Bends add no new physics problem except the floor collider.

### 3.5 Movement and turn help

`HandleInput` (3289 to 3311) adds a world movement straight to `basePos`. The plan's formula (local heading, then divide the forward part by 1 minus curvature times x) is correct for small steps. Converting `basePos` to world, adding the movement and converting back with the hint gives the same result without the approximation, and works when a step crosses from a straight into a bend. I suggest the second for T1, with the plan's formula as the self-test comparison.

At the scene's walking speed (3.2 m/s, the code default is 2.6) the view turns 26 degrees per second on the centre line and 36 on the inside limit. Both are under the 45 degree limit.

### 3.6 Smoke maze

`SmokeMazeController` places boards at -38, +46 and -30 degrees from one escape heading, 3 to 4.5 m from the camera, and clamps them to one world box. The maze runs between z 14.3 and 31, where the tunnel heading changes from 90 to 49 degrees.

One world box around the curved route would cover the whole S shape and would clamp nothing. Without a clamp, boards 4.5 m away land at x 2.8 to 3.7 (up to 4.5 in B2), which is inside rock.

The controller needs an optional provider with two functions: the heading at the trainee, and a clamp of a world point to the local tunnel. It should be asked again for each checkpoint and while the tether moves a board (`BaseHeading` 706, `SpawnNextNode` 715, `UpdateNodeTether` 748). `SetEscapeHeading` and `SetTunnelBounds` stay, so the controller still works alone.

### 3.7 AR marker mode

- `envRoot` is inactive during the marker scan and is anchored by the point (0, 0, -8). The curved route is unchanged there, so anchoring still works. The order is path first, then `envRoot`.
- With the walk multiplier of 3, the straight route needs about 5 x 15 m of real floor and the curved one 14.5 x 12 m. Few rooms are that wide. See question 3.
- The headset is not stopped by walls. A trainee could walk through the 2 m of rock near z 38.6 towards the cross-cut. The hint keeps the logical position in B2, so the drill cannot skip ahead.

### 3.8 Developer panel

`OnGUI` is covered in 3.2 and 3.3. It is forced off in `Start`, although the scene has it on. A jump to the middle of B3 would help the tests in T2.

## 4. Timers while the trainee walks

The added distance is 51.5 m, and all of it lies between the cabinet (z 27) and the junction. That stretch took 2.5 s and will take 18.6 s at 3.2 m/s.

| Timer | Length | Runs while walking | Affected by the new length |
|---|---|---|---|
| Gas exposure (`gasTimer`, `UpdateGas` 4120) | 60 s | Yes, from z 14.3 to 31 | No. Distances up to 31 are unchanged and the trainee cannot pass 31 until the mask is on |
| Smoke maze air (`airRemaining`) | 45 s | Yes, between z 14.3 and 31 | No. It ends by tapping checkpoints |
| Roof fall and other decisions | 30 s and 15 s | No, walking is locked | No |
| Mask reminder (`maskNudgeTimer`) | 10 s | Yes, during the gas phase | No |
| Detector rise | from the gas start | Yes | No. It reaches its final value and stays |
| Hints, messages, fog and smoke fades | up to 16 s | Yes | No, display only |
| Breathing and heartbeat | continuous | Yes | No, sound only |
| Total time (`elapsed`) | counts up | Yes | Yes, longer by about 16 s at 3.2 m/s or 20 s at 2.6 m/s |
| AR marker scan | 60 s | Before walking | No |
| Back button double press | 2 s | Yes | No |

No countdown runs after the escapeway opens, so the longer walk cannot use one up. The oxygen display shows a fixed "~30 MIN" there.

`elapsed` does not change the score. It is shown as escape time, saved as `CMVR_LastTime` and sent as `durationSeconds`, so new sessions will look slower than old ones in the dashboard (question 5).

## 5. The seven graphics items

### 5.1 Starting point

`docs/VR_POLISH_REPORT.md` sets the target of 60 fps, 150 draw calls and 300,000 triangles on the S24 FE. Scenario 1 has never been measured there. Estimated for the drift alone:

| | Today | At the new length |
|---|---|---|
| Objects | 587 | 1,293 |
| Triangles | 87,900 | 190,700 |
| Real-time point and spot lights | 21 | 30 if all lamps stay on |

These are totals built, not what is in view. The trainee will see at most 16.4 m inside a bend, and fog leaves 15 % visibility at 25 m. With sections hidden, the amount in view should be below today's. A phone measurement before T1 is needed to compare against.

### 5.2 Where each item fits

| Item | Milestone | Where | Phone cost | Main risk |
|---|---|---|---|---|
| Procedural geometry | T2 | New `MinePath` and bend pass in `Assets/Scripts/MineSim/` | Load time and memory for copied meshes. None per frame if sections are hidden | Static batching keeps a second copy of each mesh |
| PBR materials | T3 | Copies of reference materials made by an Editor menu | Clear coat adds a second highlight and reflection per pixel. Keep it to small objects | Complex Lit missing in the build; fall back to Lit |
| GPU instancing | T3 | Bolts, sleepers, clamps, rib stones, conveyor coal (90 lumps High, 45 Low) | Should lower CPU time | Loses per-object lights if a batch is long |
| Procedural textures | T3 | New functions in `CmvrCaveKit` | Memory and load time, see 5.4 | Load time in Low |
| Shadow mapping | T4, High | Cap lamp | One extra depth pass over objects within 12 m, 2 to 4 MB for a 1024 map | The scene's directional light, see 5.5 |
| Depth of field | T4, High | Decision cards, debrief, inspected object | A blur at 0.8 render scale, only while standing | The picture changes when post-processing turns on, see 5.6 |
| Scroll animation | T4 | Debrief list, water, dust | Very small | The debrief has to be rebuilt |

### 5.3 PBR materials and instancing

- URP Lit and Complex Lit both support `RenderMeshInstanced`. The particle shader used for the rock shell expects particle data for instancing, so use Lit for instanced objects.
- Clear coat works only in Complex Lit. The shaders always included today are Lit, Unlit, Particles/Lit and Particles/Unlit.
- Static batching leaves separate draw calls when neighbours have different materials. Bolts, sleepers, clamps and rib stones are the best candidates for instancing. Arches are fewer and larger, and may be faster batched. T3 has to compare.
- Make one instanced batch per section and object type. That gives correct culling and correct lights.
- Reflections today come from one 16 pixel generated cube map at 0.55 intensity. It is too coarse for chrome. Two probes rendered once, on S2 and at the lift, are enough.

### 5.4 Procedural textures

An uncompressed 1024 texture with mipmaps takes 5.3 MB, a 512 one 1.3 MB. Five surfaces with colour, normal and smoothness maps are 15 textures: about 80 MB in High and 20 MB in Low. T3 should compress them at load or combine maps. The rock and coal already have image textures up to 2048 pixels (`BandedCoal`, `RoofShale`), so new ones are most useful for floor, rust, paint and dust.

### 5.5 Lights and shadows

- The rock shell is one 45 m mesh and URP allows 4 additional lights per object, so the whole tunnel is lit by 4 lamps at a time. Ballast and rails have the same limit. Splitting by section gives each one its own 4 lights. It will look better and different.
- To stay at 21 lights, switch lamps by distance along the path. Within 20 m of the trainee there are never more than 7 lamps, which equals today's count. Fade the intensity before disabling a lamp so that the halo does not pop.
- There is no visible light through rock between bends. The nearest beacon is 14.0 m from another section and its range is 14 m; all other lights are further away than their range.
- The directional light shines at a fixed world angle. On the curve it lights the left wall more on S2 (0.56) than today (0.32), and moves to the right wall when the tunnel heads back. In T4, if tunnel meshes start casting shadows for the cap lamp, they also block this light and the mine becomes darker at once.
- A second URP asset that is only loaded from Resources would lose its shadow shader variants in the Android build. URP keeps variants for assets listed in the quality levels, in Graphics settings, or included by label or scene reference. T4 needs one of these, which is a project setting changed through an Editor menu. Correction from T4: a label or a scene reference is not enough. The keyword filter of Unity 6 only reads the assets of the quality levels and the default one, so the menu adds a quality level that uses the new asset. The game never selects that level.

### 5.6 Depth of field

Gaussian depth of field blurs only what is further away than the focus distance. HUD, cards and debrief are drawn as screen overlays and stay sharp. Signs in the mine will blur if they are behind the focus distance. The smoke overlay is drawn by the camera, which is one more reason to keep the effect off in smoke.

URP requests the depth texture by itself when the effect is active, so the asset setting can stay off. Turning on post-processing also activates the shared profile: bloom 0.25, neutral tone mapping and vignette 0.2. Brightness and colour would jump each time a card opens. T4 needs a separate volume that cancels these three.

### 5.7 Scroll animation

The debrief is a fixed 1000 x 1000 panel with four rows and no scroll area. Text shrinks to fit. It must be rebuilt as a scroll list with a pool or a fixed number of rows. Water and dust can move by texture offset, which costs almost nothing.

### 5.8 The long walk in the dark

After the blackout the roof lamps are off, and the last beacon is at z 31. The trainee then walks 55 m with only the cap lamp (15 m beam) until the junction signs, which are first in line of sight at z 65.7, 24.8 m away. The plan's refuge bay and direction signs help only if they can be seen, so they need reflective or glowing material, or a beacon or two within the 21 light limit.

## 6. Proposed order for T1 and T2

1. Merge `origin/main` and measure Scenario 1 on the phone.
2. T1: `MinePath`, helpers with z and hint, `DriftEndZ` and `XcutZ` as values, movement, camera, turn help, self-test. `curvedTunnel` stays off.
3. T2: rigid groups, junction block, bend pass, floor collider, particle boxes, lamp list with stored z, smoke maze provider, new dressing, then `curvedTunnel` on.

The names `MinePath`, `MineBender`, `PathSection` and `TunnelPath` are free in the project. `docs/Scenario1.md` line 87 says the distance boards run from 10 to 40 m and needs an update after T2.

With `curvedTunnel` on in T1 and the mine still straight, the trainee walks a curve through straight walls. That is expected until T2.

## 7. Open questions

Question 1 needs your answer before T1. For the others I will follow the suggestion unless you decide otherwise.

1. May `origin/main` be merged into this branch before T1? Suggested: yes. It has to happen first.
2. Should the directional light stay on in Scenario 1? Suggested: keep it through T1 and T2 so the look stays comparable, then decide in T4 with pictures of both.
3. Should AR marker mode use the curved route? Suggested: keep the straight tunnel in AR, because the curved one needs about 14.5 x 12 m of floor.
4. Are one or two extra beacons allowed between z 31 and 86? Suggested: yes, within 21 active lights, together with reflective signs.
5. Is it acceptable that new sessions last about 16 to 20 s longer in the dashboard? Suggested: yes, and mention it in the T5 report. Scores are not affected.
6. May T4 change a project setting so that the second URP asset is included in the Android build? Suggested: yes, by the Editor menu, using a label.
7. Should `TempHeader` also be corrected for AR? Suggested: yes. The T1 fix for the curve corrects it anyway.

## 8. Not verified

- Nothing was compiled or run. All runtime behaviour is read from code.
- Object and triangle numbers are estimates from build loops. Draw calls and frame rate of Scenario 1 are unknown.
- The look of the stretched rock texture, the split shell and the changed directional light can only be judged in Unity.
- URP variant behaviour was read in the package source (17.5.0). An Android build has to confirm it.
