# CoalMineVR: AR interface and full AR check

This file is the instruction set for Claude Code. Work on one milestone per session, the one the user names. Finish it, commit, report and stop.

## 1. Goal

1. The AR part gets the same design as the VR drills (Scenarios 03 to 05): graphite panels, amber accent, green for correct, red for critical, off-white text, metal frames, icons, 3D models and short smooth transitions.
2. Every function of the four AR modes (Quick Scan, Inspection, QR Equipment Scan, PPE Check) is checked, and faults are fixed.

The check comes first. A new design on top of an unknown fault makes the fault harder to find.

## 2. Facts from the code (main at 45a4549)

Verify these before you rely on them.

- `ArModeSelector.cs` builds the menu "AR TRAINING MODES": four flat cards, 208 units high, in a scroll list. On the S24 FE (1080 x 2340) they fill only the upper half of the screen, and each card is mostly empty.
- `InspectionUiFactory.cs` holds the colors and builds the panels, buttons and texts for the selector, Inspection, QR, PPE and the reports. A change there reaches most screens.
- `ImageTargetHandler.cs` builds the Quick Scan interface with its own colors and helpers. It contains three calls marked `[ArInspection hook]`.
- `ArInspectionHub.cs` runs the modes. `QrScannerController.cs` reads QR codes on a worker thread. `Ppe/` holds the detector, with `PpeModeController.cs` as its controller.
- `Scenarios/UI/ScenarioUiKit.cs` has the VR palette: graphite #0B111A, amber #F59E0B, light amber #FBBF24, green #10B981, red #EF4444, off-white #E6EDF5, muted #94A3B8. `ScenarioModels.cs` builds 3D models such as the gas detector and breathing apparatus.
- `InspectionCatalog.json` has 28 items: 20 with a reference image and 8 for QR only. `MyImageLibrary.asset` has 20 images.
- Existing tests: `CoalMineVR/AR/Validate Inspection Catalog`, `AR/PPE/Validate Config And Model`, `AR/PPE/Run Logic Self-Test`, `AR/PPE/Run Parity Test`. The Editor has simulators for Inspection and PPE.
- Documents: `docs/AR_INSPECTION_ENGINE.md`, `docs/PPE_DETECTOR.md`, `docs/VR_POLISH_DESIGN.md`.

## 3. Rules

Git
- Branch `feature/ar-ui`, created from an up-to-date `main`. Commit with explicit paths. Never use `git add .` or `git add -A`. Do not push.
- Never write `.meta`, `.unity`, `.prefab` or `.asset` files by hand.
- The working copy has local changes in `MyImageLibrary.asset`, `MineAnchorMarkerLibrary.asset` and some settings files. Do not stage, revert or overwrite them. In A0, explain what changed in the two image libraries and whether it matters.

Files
- May change: `Assets/Scripts/ArInspection/`, the interface-building parts of `ImageTargetHandler.cs`, and new files under `Assets/Scripts/ArInspection/Ui/` and `Assets/Editor/ArInspection/`.
- In `ImageTargetHandler.cs`, keep the three hooks. Change tracking, scoring or session code only to fix a fault proven in A0.
- `Scenarios/`, `MineSim/`, `MineSimulationManager.cs`, `BlastingSimulationManager.cs`, `MainMenuController.cs`, `BackendSync.cs` and `TrainerDashboard/` stay unchanged. You may call the UI kit and models from `Scenarios/UI/`.

Content
- Do not change questions, answers, checks, points, pass marks, `reviewed` flags, PPE classes, thresholds, profiles or the PPE disclaimer.
- Show a small "Draft content - pending safety review" label for items and PPE profiles whose `reviewed` is false.

Code
- No `UnityEngine.Input`, no `FindObjectOfType` or `FindFirstObjectByType`, no `UnityEditor` in runtime code. No new packages.
- Destroy every texture, sprite, mesh, material and RenderTexture created at runtime. No garbage per frame.
- You cannot run Unity, a camera or a phone. Say what you checked outside Unity, and never report a camera function as working. List it for the user to test.

## 4. Design

Two kinds of screen need two treatments.

Screens without camera (mode menu, reports, dialogs)
- Full VR drill look: beveled metal frame with corner bolts, inset dark screen, soft amber glow, layered depth.
- Mode menu: four large cards that use the whole screen height upright, and two by two sideways. Each card has a slowly turning 3D model, title, one line of description, what the user needs ("printed pictures", "QR sheet", "a second person or a stand for the phone"), and the last result if one is saved. Suggested models: helmet, gas detector, QR tag plate, worker with safety gear.
- Keep one accent for the whole menu (amber). Tell the modes apart by model, icon and title. Green and red stay reserved for correct and wrong.
- Draw the models with their own camera into one RenderTexture. Stop and release it as soon as a mode starts, because the AR camera and the detector need the power.

Screens over the live camera (scanning, item card, PPE overlay)
- Keep the camera picture free. Use slim plates in the same colors, frames and icons at the top and bottom, never a large 3D frame over the view.
- No blur, no real-time lights and no 3D interface objects while the detector or QR reader runs.
- Text stays readable over bright and dark backgrounds.

Everywhere
- Pair every color with a word or icon. Touch areas at least 120 units. Text at least 26 units high for body text at the 1080 reference width.
- Transitions 0.2 to 0.3 seconds, no fast flashing. Buttons react at once.
- Upright and sideways, safe area and camera cut-out respected. No text cut off with the longest texts from the catalog and PPE configuration.
- One theme file for AR colors, sizes and sprites. Quick Scan uses it too, so no screen keeps its own palette.

## 5. Milestones

### A0: check every AR function and fix faults (no redesign)

Read all AR code and both AR documents. Write `docs/AR_CHECK_REPORT.md` with a table: function, expected behavior, how you checked it, result (works in test, fault, needs phone). Trace every path in the code, including errors and leaving at a bad moment.

Menu
- Each card starts its mode; "LAST USED" shows the right card after each mode and after a restart; the back button works; cards become unavailable with a clear reason when the catalog or model is missing.

Quick Scan
- All 6 pictures are recognised by name (compare names in code and library, including upper and lower case), 3D object and question appear, answer, timeout, repeat scan, checklist, completion, score, and return to menu.

Inspection
- All 20 pictures map to one catalog item. Card, checks, accept or reject, question, timer, result, next item, summary, pass and fail, 3-second repeat lock, two-presentation limit, and leaving in the middle.

QR Equipment Scan
- Valid tag, foreign QR code, unknown item, repeated tag, torn or missing camera frame, pause and return, leaving during a scan, worker thread stops. All 28 items can be opened by QR.

PPE Check
- Start, person found and lost, every item state, hold time, verified, not cleared, 60-second timeout, retry, profile change, rotation, app pause, exit, missing model, and GPU failure falling back to CPU. Boxes, orientation and mirroring follow the existing parity tests.

Shared
- Changing between all modes in every order, five times: camera, image tracking and frame reading must recover each time.
- Camera permission refused or withdrawn: clear message and a way back, no black screen.
- Android back button on every screen.
- Records on the phone and events to the dashboard: right mode, score and trainee, no double session, and no AR session marked as abandoned after a completed Inspection, QR or PPE run. Check the path from PPE Check to the main menu carefully.
- Session handling, a likely fault: `ImageTargetHandler.Start` opens a dashboard session as soon as the AR scene loads, before a mode is chosen. `ArInspectionHub.LoadMainMenu` returns to the menu without ending or abandoning it, so opening AR and leaving, or running only a PPE Check, may leave a session open. Trace what `BackendSync` does with it. Report the cause and propose a fix, then wait for the user's answer, because it changes saved data.
- All four modes report as "AR_PPE_INSPECTION". Say what the dashboard can and cannot tell apart, and suggest an improvement. Do not change it without an answer.
- Offline use, then sending later.
- Leaks and errors after leaving: look for the earlier `MissingReferenceException` on leaving PPE Check and the "Leak Detected: Persistent" message.

Fix proven faults with small separate commits, each naming the fault. Ask before a fix that changes scoring or saved data. Add `CoalMineVR/AR/Run AR Self-Test` for everything that can be tested without a camera.

### A1: theme and mode menu

- Create the AR theme and the new mode menu from section 4.
- Restyle the shared factory so that existing screens stay usable in between.
- Add `CoalMineVR/AR/Preview AR Screens`, which shows every AR screen with sample data, upright and sideways, and a button "Check all text" like the one for the VR drills.
- Draw pictures of the menu upright and sideways at 1080 x 2340 and check them.

### A2: all other AR screens

- Inspection: scanning HUD, item card, checks, question, result, summary.
- QR: viewfinder, status messages, errors.
- Quick Scan: HUD, question panel, checklist, completion.
- PPE Check: top plate, detection boxes, item list, verdict, report, error panel. Detection boxes and labels stay clear and fast.
- Answer and result screens look like those of the VR drills.
- Behavior stays exactly as it was after A0. Run every test again.

### A3: final check

- Repeat the A0 table against the new interface and update `docs/AR_CHECK_REPORT.md`.
- Compare cost before and after: draw calls of the interface, memory of textures, work per frame. PPE Check must not become slower.
- Update `docs/AR_INSPECTION_ENGINE.md` and `docs/PPE_DETECTOR.md` where they are out of date.
- Write a phone checklist for the S24 FE that covers every function marked "needs phone": what to print or prepare, what to tap, what is correct. Order it so that one person can finish in about 30 minutes.

## 6. Report after each milestone

1. Commits and files.
2. Faults found, fixed and still open.
3. What was checked outside Unity, with results.
4. Exact steps for the user in Unity and on the phone.
5. Files Unity creates, with the exact `git add` command.
6. Anything uncertain.

Then stop.
