# CoalMineVR — AR Inspection Engine

Pre-shift PPE, hazard signage, and underground fixed-plant inspection subsystem for `ARMode.unity` (Unity `6000.5.10f1`, URP `17.5`, AR Foundation `6.5` + ARCore, ZXing.Net `0.16.11`, New Input System).

---

## 1. Purpose

The AR Inspection Engine extends `ARMode.unity` beyond its original 6-item quiz scanner into a structured pre-shift competency workflow while keeping **Quick Scan** byte-for-byte compatible with the classic 6-item drill.

Trainees enter `ARMode` and select one of three workflows:

1. **Quick Scan** — Classic 6-item AR equipment & signage scan (`HelmetImage`, `MaskImage`, `DangerSignImage`, `RoofSignImage`, `EscapeRouteImage`, `GasDetectorImage`) with hologram calibration and quiz.
2. **Inspection** — Image-tracked pre-shift inspection across all 22 image items (`InspectionCatalog.json`) with seeded physical defects, **Accept (Fit for Use) / Reject (Tag Out)** triage, randomized SOP questions, critical-miss detection, local telemetry logs, and a Pre-Shift Inspection Report.
3. **QR Equipment Scan** — Camera-frame QR decoding (`CMVR1|EQ|<itemId>`) across QR-enabled items (portable PPE + 6 QR-only underground fixed installations) with `ARTrackedImageManager` disabled while QR capture is active.

---

## 2. Architecture

```text
+-----------------------------------------------------------------------------+
|                            ARMode.unity Scene                               |
|                                                                             |
|  ImageTargetHandler (3 hooks)                                               |
|   ├── Start() -----------------> ArInspectionHub.Create(this)               |
|   ├── ProcessTrackedImage(img) -> ArInspectionHub.TryHandleTrackedImage()   |
|   └── HandleBackKey() ---------> ArInspectionHub.TryHandleBack()            |
+------------------------------------+----------------------------------------+
                                     |
                                     v
+-----------------------------------------------------------------------------+
|                        ArInspectionHub (Singleton)                          |
|  - Loads InspectionCatalogLoader.Load() (Resources or persistent override)  |
|  - Manages ArModeSelector (QUICK SCAN | INSPECTION | QR EQUIPMENT SCAN)     |
|  - Coordinates Item Flow Modal (Card -> Decision -> Question -> Result)     |
|  - Enforces 3s image debounce, 2-presentation cap, 2s explanation read lock |
+-------+------------------------+-------------------------+------------------+
        |                        |                         |
        v                        v                         v
+---------------+    +------------------------+    +-------------------------+
| Inspection    |    | QrScannerController    |    | InspectionStorage       |
| Engine        |    | - ARCameraManager      |    | - ar_inspection_log     |
| - Seeded      |    | - Persistent           |    |   .jsonl (2 MB rotate)  |
|   FNV-1a hash |    |   NativeArray<byte>    |    | - ar_inspection_history |
| - Accept/     |    | - Single worker thread |    |   .json (atomic, 200)   |
|   Reject      |    | - ConcurrentQueue      |    +-------------------------+
| - Quiz shuffle|    | - QrDecoder (ZXing)    |
| - Pass/Fail   |    +------------------------+    +-------------------------+
+-------+-------+                                  | BackendSync             |
        |                                          | - EnsureActiveSession   |
        +----------------------------------------->| - LogEvent (AR)         |
                                                   | - SaveAndSyncScore      |
                                                   +-------------------------+
```

---

## 3. File-by-File Inventory

### Runtime (`Assets/Scripts/ArInspection/`, namespace `CoalMineVR.ArInspection`)
| File | Responsibility |
|---|---|
| `InspectionCatalog.cs` | Serializable `JsonUtility` schema classes, deterministic name normalization, and non-throwing loader (`persistentDataPath/inspection_catalog.json` override -> `Resources/InspectionCatalog.json`). |
| `InspectionModels.cs` | Session enums (`ArScanMode`, `ItemFlowStep`, `ItemDecision`), active presentation model, per-item log record, session report summary, and history file wrapper. |
| `InspectionEngine.cs` | Deterministic FNV-1a defect seeding (`seed + itemId + presentationCount`), decision scoring, unshown quiz variant cycling, Fisher-Yates option shuffle, 2-presentation cap, and PASS/FAIL evaluation. |
| `InspectionStorage.cs` | Append-only `ar_inspection_log.jsonl` with 2 MB rotation to `ar_inspection_log.1.jsonl`, and atomic write for `ar_inspection_history.json` (cap 200, `.corrupt` recovery). |
| `InspectionStrings.cs` | Centralized UI strings, badges, prompts, and toast messages for localization readiness. |
| `InspectionUiFactory.cs` | Procedural uGUI + TMP widgets (`1080x1920`, `matchWidthOrHeight = 0.5`), safe-area sizing, `>= 120 px` touch targets, and New Input System `EventSystem` helper. |
| `ArModeSelector.cs` | 3-card mode selector, `CMVR_ArMode` last-used highlight badge, catalog-unavailable graceful fallback (disables Inspection & QR while leaving Quick Scan enabled), and `BACK` to Main Menu. |
| `InspectionReportScreen.cs` | Pre-Shift Inspection Report screen showing verdict banner, score/items KPIs, named critical misses, false rejects, scrollable item list, `DONE`, and `MAIN MENU`. |
| `ArInspectionHub.cs` | Main coordinator attached by `ImageTargetHandler` hooks; routes tracked images/QR triggers, runs the step flow UI, manages confirm dialogs, and pushes end-of-session telemetry to `BackendSync`. |
| `QrDecoder.cs` | Isolates all `ZXing` calls (`BarcodeReaderGeneric`, `DecodingOptions` with `QR_CODE`, `TryHarder`, `TryInverted`, `RGBLuminanceSource.BitmapFormat.Gray8`) and strict `CMVR1\|EQ\|<itemId>` payload parsing. |
| `QrScannerController.cs` | Acquires `XRCpuImage` into a persistent `NativeArray<byte>` (`Allocator.Persistent`) at ~8 Hz, downscales longest side to `<= 960 px`, dispatches grayscale frames to one worker thread, drains `ConcurrentQueue<string>`, renders viewfinder/scan line/error UI, and disposes native buffers on exit/unload/destroy. |
| `InspectionSimulator.cs` | Editor & Development-build panel (`#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD`) toggled by 3-finger tap, `SIM` corner button, or `F8` to simulate image/QR triggers, override defects, and log session JSON. |

### Editor (`Assets/Editor/ArInspection/`, namespace `CoalMineVR.ArInspection.Editor`)
| File | Responsibility |
|---|---|
| `InspectionCatalogValidator.cs` | Menu `CoalMineVR/AR/Validate Inspection Catalog` — checks schema, regex IDs, trigger coverage, `XRReferenceImageLibrary` matches via `AssetDatabase`, checks/question counts, and settings bounds. |
| `QrSheetExporter.cs` | Menu `CoalMineVR/AR/Export QR Sheet` — uses `ZXing.BarcodeWriterGeneric` (`BitMatrix`, Error Correction Q, Margin 4) + built-in `5x7` bitmap caption font to export `1024x1024` PNGs and `2480x3508` 300-DPI A4 print sheets (2x3) to `<ProjectRoot>/Exports/QR/`. |

### Data, Linker & Existing Hook Host
| File | Purpose |
|---|---|
| `Assets/Resources/InspectionCatalog.json` | Canonical 28-item catalog (22 image items + 6 QR-only items) and scoring settings. |
| `Assets/Plugins/ZXing/link.xml` | IL2CPP linker preservation: `<linker><assembly fullname="zxing.unity" preserve="all"/></linker>`. |
| `Assets/Scripts/ImageTargetHandler.cs` | Only existing C# file edited — contains 3 marked `// [ArInspection hook]` call sites. |
| `.gitignore` | Ignores `Exports/` so exported QR sheets are never committed to Git. |

---

## 4. Catalog Schema (`Assets/Resources/InspectionCatalog.json`)

The schema uses flat `UnityEngine.JsonUtility`-compatible objects (no dictionaries, no nullable fields, no top-level JSON array):

```json
{
  "version": 1,
  "settings": {
    "defectRate": 0.3,
    "passPercent": 70,
    "minItemsForPass": 6,
    "inspectionPoints": 40,
    "questionPoints": 60,
    "qrPrefix": "CMVR1",
    "qrKind": "EQ"
  },
  "items": [
    {
      "id": "helmet",
      "title": "Safety Helmet",
      "category": "PPE",
      "description": "Industrial miners safety helmet with suspension cradle and chin strap.",
      "imageName": "Helmetimage",
      "qrEnabled": true,
      "reviewed": true,
      "checks": [
        {
          "label": "Outer shell surface",
          "okText": "Smooth HDPE shell with no visible cracks or deep gouges.",
          "defectText": "Visible hairline crack along the side brim above the ear slot."
        },
        {
          "label": "Internal suspension harness",
          "okText": "Headband and crown straps are intact and evenly tensioned.",
          "defectText": "Broken suspension clip leaving the shell resting against the skull."
        }
      ],
      "questions": [
        {
          "prompt": "Why is a miner's safety helmet mandatory underground?",
          "options": [
            "For rockfall & impact protection",
            "Only for fashion & team color"
          ],
          "correctIndex": 0,
          "explanation": "A helmet absorbs overhead impact energy and protects against falling rock and low clearance bumps."
        }
      ]
    }
  ]
}
```

### Pass/Fail Settings Note (`passPercent = 70`)
- `settings.passPercent` is set to `70` to match `BackendSync.SaveAndSyncScore()` (`passMark = 0.7f`).
- In-app report grading enforces **all three conditions**:
  1. `itemsInspected >= minItemsForPass` (`6`)
  2. `percent >= passPercent` (`70%`)
  3. Zero critical misses (`criticalMissTitles.Count == 0`, i.e., no defective item accepted as fit for use)
- The **authoritative in-app verdict** (`Verdict=PASS` / `Verdict=FAIL` with exact item count, score, critical misses, false rejects, and failure reasons) is always written to `BackendSync.LogEvent("inspection", "summary", ...)`.

---

## 5. How to Add a New Item

### Option A — Image-Based + QR Item
1. Place a high-contrast, matte, non-repetitive reference texture under `Assets/ARImages/`.
2. Open `Assets/MyImageLibrary.asset` (`XRReferenceImageLibrary`) in the Unity Inspector:
   - Click **Add Image**, assign your texture, enable **Specify Size**, and enter real-world physical print width in meters.
   - Aim for an **ARCore Quality Score >= 75** (avoid large uniform regions, glare, or repeating patterns; verify with `arcoreimg` / Unity Inspector warnings).
   - Note the exact **Name** field of the library entry (for example `New_Pump_Valve`).
3. Add a new object under `"items"` in `Assets/Resources/InspectionCatalog.json`:
   - Set `"id"` to unique lowercase snake case (`[a-z0-9_]+`).
   - Set `"imageName"` to the **exact** library entry name (`"New_Pump_Valve"`). Note: `InspectionCatalogLoader.NormalizeImageName` removes non-`[a-z0-9]` characters, strips file extensions and trailing `"image"`, and checks exact normalized match before any fallback, so avoid names that collide after normalization.
   - Set `"qrEnabled": true`, `"reviewed": false`, 2–4 qualitative `"checks"`, and at least 2 `"questions"` variants (2–4 options each, avoiding unverified numeric limits).
4. Run **CoalMineVR -> AR -> Validate Inspection Catalog** in the Unity Editor to confirm zero errors and verify the `XRReferenceImageLibrary` lookup.
5. Run **CoalMineVR -> AR -> Export QR Sheet** if the item has `"qrEnabled": true`.

### Option B — QR-Only Item (Fixed Plant / Infrastructure)
1. Follow step 3 above with `"imageName": ""` and `"qrEnabled": true`.
2. QR-only items are skipped by image-recognition modes and inspected via **QR EQUIPMENT SCAN** (or the `InspectionSimulator` in dev builds).
3. Run **CoalMineVR -> AR -> Validate Inspection Catalog** and **Export QR Sheet**.

> **Runtime Field Override:** For quick field testing without rebuilding the APK, place a modified JSON file at `Application.persistentDataPath/inspection_catalog.json`. `InspectionCatalogLoader.Load()` loads the override if present and falls back to `Resources/InspectionCatalog.json`.

---

## 6. QR Tag Printing & Scanning Guide

- **Payload format:** `<qrPrefix>|<qrKind>|<itemId>`, defaulting to `CMVR1|EQ|<itemId>` (e.g., `CMVR1|EQ|helmet`, `CMVR1|EQ|conveyor_pull_cord_switch`).
- **Exporter output:** `<ProjectRoot>/Exports/QR/` contains:
  - `qr_<itemId>.png` (`1024 x 1024` px, QR error correction level `Q`, `>= 4` module quiet zone, item title & payload caption).
  - `A4_QR_Sheet_01.png`, `A4_QR_Sheet_02.png`, ... (`2480 x 3508` px at 300 DPI, 2 columns x 3 rows = 6 tags per sheet, ~6.0 cm square codes with corner cut marks).
- **Printing recommendations:**
  - Minimum physical QR size: **5 cm**; **8–10 cm** is significantly faster and more reliable under dim mine lighting.
  - Print at **100% scale (Do Not Fit to Page)** on **matte paper or laminated matte stock** to eliminate specular glare.
  - Leave the white quiet zone intact when cutting along the gray corner crop marks.
- **Scanning guidance:** Hold the smartphone **15–30 cm** from the tag, flat to the camera lens, and well lit.

---

## 7. Exact Three Edits to `Assets/Scripts/ImageTargetHandler.cs`

`BuildDatabase()` was intentionally **not modified**: Quick Scan stays locked to the 6 classic items, which also prevents `ChecklistDrawer` UI overflow on mobile viewports. Any of the 16 new catalog image targets scanned during Quick Scan is consumed cleanly with a throttled toast (`"This target is used in Inspection mode"`), while unrecognized targets (such as `"Testing"`) fall through unchanged.

### Hook 1 — `Start()`
**Before:**
```csharp
        BuildScannerHUD();
        RefreshHudStats();
    }
```
**After:**
```csharp
        BuildScannerHUD();
        RefreshHudStats();

        // [ArInspection hook]
        CoalMineVR.ArInspection.ArInspectionHub.Create(this);
    }
```

### Hook 2 — `ProcessTrackedImage(ARTrackedImage img)`
**Before:**
```csharp
    void ProcessTrackedImage(ARTrackedImage img)
    {
        string key;
```
**After:**
```csharp
    void ProcessTrackedImage(ARTrackedImage img)
    {
        // [ArInspection hook]
        if (CoalMineVR.ArInspection.ArInspectionHub.TryHandleTrackedImage(img)) return;

        string key;
```

### Hook 3 — `HandleBackKey()`
**Before:**
```csharp
        Keyboard kb = Keyboard.current;                            // Android back button arrives as Escape
        if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;

        if (checklistPanel != null && checklistPanel.activeSelf) { checklistPanel.SetActive(false); return; }
```
**After:**
```csharp
        Keyboard kb = Keyboard.current;                            // Android back button arrives as Escape
        if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;

        // [ArInspection hook]
        if (CoalMineVR.ArInspection.ArInspectionHub.TryHandleBack()) return;

        if (checklistPanel != null && checklistPanel.activeSelf) { checklistPanel.SetActive(false); return; }
```

---

## 8. Persistence Formats (`Application.persistentDataPath`)

### Item Event Log — `ar_inspection_log.jsonl`
Appended once per completed item result. Rotated to `ar_inspection_log.1.jsonl` (overwriting any older `.1` file) whenever size exceeds `2 MB`.

```json
{"timestamp":"2026-12-18T11:42:10Z","traineeId":"EMP-1042","sessionId":"INS-20261218-114002-7A9C","itemId":"self_rescuer_breathing_unit","trigger":"image","defectPresent":true,"decision":"REJECT","decisionCorrect":true,"critical":false,"questionVariant":0,"answerIndex":1,"answerCorrect":true,"points":100}
```

### Session History — `ar_inspection_history.json`
Written atomically via `.tmp` write + replace (`File.Replace` / move fallback), newest entry last, capped at `200` sessions. Corrupt files are renamed with a `.corrupt` suffix before starting a clean history file.

```json
{
  "sessions": [
    {
      "sessionId": "INS-20261218-114002-7A9C",
      "traineeId": "EMP-1042",
      "mode": "INSPECTION",
      "startedUtc": "2026-12-18T11:40:02Z",
      "endedUtc": "2026-12-18T11:46:31Z",
      "seed": 48291034,
      "itemsInspected": 6,
      "earnedPoints": 500,
      "possiblePoints": 600,
      "percent": 83,
      "passed": true,
      "criticalMissCount": 0,
      "falseRejectCount": 1
    }
  ]
}
```

---

## 9. Backend Integration (`BackendSync`)

- **Mode stays `"AR"`:** `ArInspectionHub` never emits non-standard mode strings (`"INSPECTION"` / `"QR"` remain internal telemetry labels).
- **Session Lifecycle:** Starting either `INSPECTION` or `QR EQUIPMENT SCAN` calls:
  ```csharp
  sync.EnsureActiveSession("AR_PPE_INSPECTION", "AR", "AR Equipment Inspection");
  ```
  This guarantees a fresh backend session even if the trainee runs multiple inspections back-to-back during the same scene visit (since `SaveAndSyncScore()` closes the previous `BackendSync` session).
- **End-of-Session Reporting (once per session, offline-safe inside `try/catch`):**
  1. `LogEvent("inspection", "critical_miss", itemTitle, ..., "warning", 0)` for each defective item mistakenly accepted.
  2. `LogEvent("inspection", "summary", "Pre-Shift Inspection PASS|FAIL", ..., info|warning, earnedPoints)` recording the authoritative in-app verdict, mode, item count vs minimum, percentage, critical misses, false rejects, and failure reasons.
  3. `SaveAndSyncScore(earnedPoints, possiblePoints)` called at most once per inspection session.
- **Important Dashboard vs App Nuance:** On the Trainer Dashboard, the top-level `passed` boolean written by `BackendSync.SaveAndSyncScore` evaluates `percentage >= 70%` (`passMark = 0.7f`). Therefore, if a trainee scores `>= 70%` overall while committing a **critical miss** or inspecting fewer than `6` items, the in-app Pre-Shift Report and the `inspection/summary` `LogEvent` mark the inspection **FAIL**, whereas the legacy dashboard `passed` column may show true unless the summary event / PDF detail is inspected.

---

## 10. Safety Officer Review Queue (`"reviewed": false`)

The 6 classic items (`helmet`, `mask`, `danger_sign`, `roof_sign`, `escape_route`, `gas_detector`) preserve the original quiz wording and carry `"reviewed": true`. All **22 new items** below carry `"reviewed": false` and use qualitative wording with zero invented numeric regulations; a qualified safety officer must review checks, prompts, options, and explanations before production certification:

### 16 New Image-Tracked Items (`reviewed: false`)
1. `electrical_hazard_warning` — Electrical Hazard Warning (`Signage`, image: `Electrical_Hazard_Warning`)
2. `explosives_warning` — Explosives Warning (`Hazard`, image: `Explosives_Warning`)
3. `falling_rocks_warning` — Falling Rocks Warning (`Hazard`, image: `Falling_Rocks_Warning`)
4. `fire_extinguisher` — Fire Extinguisher (`Emergency`, image: `Fire_Extinguisher`)
5. `first_aid_kit` — First Aid Kit (`Emergency`, image: `First_Aid_Kit`)
6. `gloves` — Safety Gloves (`PPE`, image: `Gloves`)
7. `hearing_protection` — Hearing Protection (`PPE`, image: `Hearing_Protection`)
8. `lamp_battery_pack` — Lamp Battery Pack (`Equipment`, image: `Lamp_Battery_Pack`)
9. `miners_cap_lamp` — Miner's Cap Lamp (`Equipment`, image: `Miners_Cap_Lamp`)
10. `no_pedestrians_sign` — No Pedestrians Sign (`Signage`, image: `No_Pedestrians_Sign`)
11. `protective_eyewear` — Protective Eyewear (`PPE`, image: `Protective_Eyewear`)
12. `rescue_stretcher` — Rescue Stretcher (`Emergency`, image: `Rescue_Stretcher`)
13. `self_rescuer_breathing_unit` — Self-Rescuer Breathing Unit (`Emergency`, image: `Self_Rescuer_Breathing_Unit`)
14. `two_way_radio` — Two-Way Radio (`Equipment`, image: `Two_Way_Radio`)
15. `vest` — High-Visibility Safety Vest (`PPE`, image: `Vest`)
16. `boots` — Safety Boots (`PPE`, image: `boots`)

### 6 QR-Only Fixed Plant / Infrastructure Items (`reviewed: false`)
17. `conveyor_pull_cord_switch` — Conveyor Pull-Cord Switch (`Equipment`)
18. `ventilation_door` — Ventilation Door (`Equipment`)
19. `electrical_panel_lockout` — Electrical Panel Lockout (`Hazard`)
20. `cap_lamp_charging_rack` — Cap Lamp Charging Rack (`Equipment`)
21. `emergency_exit_marker` — Emergency Exit Marker (`Emergency`)
22. `water_spray_system` — Water Spray System (`Emergency`)

---

## 11. Editor Tools & Simulator Usage

- **Catalog Validator (`CoalMineVR -> AR -> Validate Inspection Catalog`):**
  Reads `Assets/Resources/InspectionCatalog.json` from disk, scans every `XRReferenceImageLibrary` asset in the project via `AssetDatabase`, verifies ID format/uniqueness, checks/questions counts, normalized name collisions, and logs a color-coded Console summary + dialog.
- **QR Sheet Exporter (`CoalMineVR -> AR -> Export QR Sheet`):**
  Generates `qr_<id>.png` (`1024x1024`) and 300-DPI A4 `A4_QR_Sheet_XX.png` sheets inside `<ProjectRoot>/Exports/QR/`.
- **In-Scene Simulator (`InspectionSimulator`, `#if UNITY_EDITOR || DEVELOPMENT_BUILD`):**
  Open via the bottom-left **SIM** button, a **3-finger tap** on device, or **F8** in the Editor. Supports toggling `TRIGGER: IMAGE | QR`, overriding defect state (`AUTO | FORCE ON | FORCE OFF`), triggering any of the 28 catalog items, and printing the current session summary JSON to the Unity Console.

---

## 12. Device Verification Checklist

1. **Mode Selector & Back Key:** Enter `ARMode`; confirm `QUICK SCAN`, `INSPECTION`, `QR EQUIPMENT SCAN`, and `BACK` appear; tap Android Back on selector to confirm return to `MainMenu`.
2. **Quick Scan Regression:** Pick `QUICK SCAN`; verify classic HUD, hologram, checklist drawer (6 items, no overflow), scanning the 6 classic targets, scanning any of the 16 new image targets shows the `"This target is used in Inspection mode"` toast, and double-back exits normally.
3. **Image Inspection Flow:** Pick `INSPECTION`; scan a printed target; walk through **Card -> Inspect & Decide -> Safety Question -> Result** (verify Next unlocks after 2 s explanation lock) -> **Finish Inspection**.
4. **Seeded Defect & Critical Miss:** Repeat scans or use dev simulator with `DEFECT: FORCE ON`, intentionally tap **ACCEPT**, verify **CRITICAL MISS** banner, score deduction, and **FAIL** on Pre-Shift Inspection Report even when percentage >= 70%.
5. **Re-Scan Cap & Debounce:** Verify holding the camera on the same target ignores re-triggers for 3 s, and scanning an item more than twice shows `"ALREADY INSPECTED"` without extra points.
6. **QR Scanning (15–30 cm):** Pick `QR EQUIPMENT SCAN`; confirm `ARTrackedImageManager` disables and viewfinder animates; scan printed `CMVR1|EQ|<itemId>` tags (`helmet`, `conveyor_pull_cord_switch`, etc.) and verify an arbitrary third-party QR shows `"Not a CoalMineVR tag"`.
7. **Offline Resilience & Multi-Session:** Disable Wi-Fi/data, complete two back-to-back inspections in a single visit, verify `ar_inspection_log.jsonl` and `ar_inspection_history.json` update cleanly and `BackendSync` queues both sessions without UI errors.
8. **Mode Switch & Scene Exit Memory Safety:** Switch from QR to Inspection and exit scene cleanly; verify no native memory leak warnings (`NativeArray` `Allocator.Persistent` disposed on mode exit, disable, and destroy).

---

## 13. Known Limitations

- **QR Read Range & Lighting:** `XRCpuImage` frames are downscaled to `<= 960 px` at `~8 Hz` for thermal/CPU efficiency; 5–6 cm QR tags typically require `15–30 cm` camera distance and matte, glare-free lighting.
- **Exclusive Image vs QR Pipeline:** `ARTrackedImageManager` is explicitly disabled while `QR EQUIPMENT SCAN` is active to prevent ARCore CPU/tracker contention, so AR image targets do not fire while in QR mode.
- **Content Safety Sign-Off:** The 22 newly authored catalog entries have `"reviewed": false` and await mine safety officer validation before regulatory/production rollout.
- **Backend Dashboard Pass Flag:** As noted in Section 9, `BackendSync.SaveAndSyncScore` marks `passed` at `70%` score threshold while critical-miss / minimum-item failures live in the summary `LogEvent` and PDF report.

---

## 14. Changelog

- **v1.0.0 (`feature/ar-inspection-engine`)** — Added 28-item catalog schema & loader, deterministic defect/quiz inspection engine, rotating JSONL + atomic JSON history persistence, procedural mode selector/HUD/flow/report screens, ZXing QR scanner with persistent `NativeArray<byte>` pipeline, dev simulator, Unity Editor catalog validator & 300-DPI A4 QR sheet exporter, and 3 non-invasive hooks in `ImageTargetHandler.cs`.

---

## 15. PPE Check Mode (`// [PPE]`)

A 4th AR mode (**PPE CHECK** — on-device YOLO11 pre-entry PPE verification using `com.unity.ai.inference`) has been added alongside Quick Scan, Inspection, and QR Scan. See [PPE_DETECTOR.md](PPE_DETECTOR.md) for the complete architecture, Python training/export pipeline, configuration reference, orientation calibration guide, licensing, and device verification checklist.
