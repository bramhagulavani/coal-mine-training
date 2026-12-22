# CoalMineVR — AI-Assisted Pre-Entry PPE Detector (`PPE CHECK`)

On-device object-detection mode inside `ARMode.unity` (Unity `6000.5.10f1`, URP `17.5`, AR Foundation `6.5` + ARCore, Unity Inference Engine / Sentis `com.unity.ai.inference` `2.6.1`, Android ARM64 IL2CPP).

> **Disclaimer:** **AI-assisted training aid. It does not replace a supervisor's check.** This system makes no regulatory compliance claim and must never be treated as a statutory safety sign-off.

---

## 1. Purpose & User Story

A trainee opens **AR Mode**, selects **PPE CHECK**, picks an example PPE profile (for example *Underground entry (example)*), and points the phone rear camera at a colleague (or mirror) standing **2 to 3 m** away with head to boots in view.

On-device inference identifies the subject person and required PPE items (helmet, high-visibility vest, boots, gloves, eyewear), renders live bounding boxes over the AR camera feed, evaluates temporal confirmation windows per item, and produces **PPE VERIFIED** (after continuous hold confirmation) or **NOT CLEARED** (naming missing items on timeout or manual finish). Verdicts are logged locally and sent as an `AR` session telemetry event (`BackendSync.LogEvent`) without storing or uploading any camera frames.

---

## 2. Architecture

```text
+-----------------------------------------------------------------------------+
|                          PPE CHECK Pipeline (On-Device)                     |
|                                                                             |
|  ARCameraManager (XRCpuImage RGBA32)   /   EditorWebcamSource (Editor)      |
|         |  (persistent NativeArray<byte>, maxSide <= inputSize)             |
|         v                                                                   |
|  PpeOrientationController (auto {0, 90, 180, 270} + mirror, PlayerPrefs)    |
|         |                                                                   |
|         v                                                                   |
|  PpePreprocessor (Burst IJobParallelFor -> RGB 0..1, 114/255 pad, NCHW)     |
|         |                                                                   |
|         v                                                                   |
|  PpeInferenceRunner (Unity.InferenceEngine: GPUCompute -> CPU fallback)     |
|         |  (single-in-flight async ReadbackRequest / IsReadbackRequestDone) |
|         v                                                                   |
|  PpeDecoder (preallocated arrays -> [1,4+nc,N] or [1,N,4+nc] -> class NMS)  |
|         |                                                                   |
|         +--> PpeOverlayView (30 pooled boxes, screen "cover" projection)    |
|         |                                                                   |
|         v                                                                   |
|  PpeComplianceEvaluator (largest person -> band check -> sliding window)    |
|         |  (1.5s hold -> CLEARED | timeout/FINISH -> NOT CLEARED)           |
|         v                                                                   |
|  PpeReportScreen + PpeStorage (2MB JSONL + 200 history) + BackendSync event |
+-----------------------------------------------------------------------------+
```

---

## 3. File-by-File Inventory

### Unity Runtime (`Assets/Scripts/ArInspection/Ppe/`, namespace `CoalMineVR.ArInspection.Ppe`)
| File | Responsibility |
|---|---|
| `PpeStrings.cs` | Basic-Latin UI copy, guidance banners, status badges, and disclaimers. |
| `PpeConfig.cs` | `JsonUtility`-compatible loader/validator for `Resources/PpeConfig.json` (+ `persistentDataPath/ppe_config.json`) and `Resources/PpeModel/ppe_model_info.json`. |
| `PpeGeometry.cs` | Letterbox math, `{0,90,180,270}` + mirror round-trips, screen `"cover"` mapping, IoU. |
| `PpeDecoder.cs` | Zero-alloc YOLO decoder handling both `[1,4+nc,N]` and `[1,N,4+nc]` shapes + class-aware NMS (`IoU 0.45`, max 50). |
| `PpeCompliance.cs` | Deterministic state machine: largest-person subject, region & vertical-band check, negative-class suppression, sliding-window hysteresis, continuous hold, timeout. |
| `PpeFrameSource.cs` | `ArCpuImageSource` (`ARCameraManager` + `XRCpuImage` RGBA32 into persistent `NativeArray<byte>`) and `EditorWebcamSource` (`#if UNITY_EDITOR`). |
| `PpePreprocessor.cs` | Burst `IJobParallelFor` rotated/mirrored bilinear letterbox RGB `[0..1]` NCHW writer (`114/255` padding). |
| `PpeInferenceRunner.cs` | Isolates ALL `Unity.InferenceEngine` APIs (`ModelAsset`, `ModelLoader.Load`, `Worker` `GPUCompute` -> `CPU`, `ReadbackRequest`/`IsReadbackRequestDone`, disposal). |
| `PpeOrientation.cs` | Auto-calibration across `{0,90,180,270}` (3 s window, 25% margin, 10 s timeout, `CMVR_PpeRot_<orientation>` caching, moving-camera re-verify) + dev `ROT`/`MIR` override. |
| `PpeOverlayView.cs` | 30 pooled screen-space outline boxes with cover projection and cached labels. |
| `PpeReportScreen.cs` | Final `PPE VERIFIED` / `NOT CLEARED` verdict screen, confirmed/missing list, `DEMO MODEL` tag, `RETRY`, `DONE`, `MAIN MENU`. |
| `PpeStorage.cs` | Rotating `ppe_check_log.jsonl` (2 MB) + atomic `ppe_check_history.json` (200 entries, `.corrupt` recovery). |
| `PpeModeController.cs` | Scene orchestrator wiring source, orientation, inference, UI, storage, and `BackendSync.LogEvent`. |
| `PpeSimulator.cs` | `#if UNITY_EDITOR || DEVELOPMENT_BUILD` scripted scenario player (`AllPresent`, `MissingHelmet`, `Flicker`, `TwoPeople`, `NoPerson`, `Timeout`, `RAW`, snapshot JSON). |

### Unity Editor (`Assets/Editor/ArInspection/Ppe/`, namespace `CoalMineVR.ArInspection.Ppe.Editor`)
| File | Menu / Purpose |
|---|---|
| `PpeConfigValidator.cs` | `CoalMineVR/AR/PPE/Validate Config And Model` — checks config schema, `ModelLoader` probe shapes, class alignment, bootstrap flag. |
| `PpeSelfTest.cs` | `CoalMineVR/AR/PPE/Run Logic Self-Test` — pure-logic unit test suite with fake clock. |
| `PpeParityTest.cs` | `CoalMineVR/AR/PPE/Run Parity Test` — runs C# `PpePreprocessor` + `PpeInferenceRunner` (CPU) + `PpeDecoder` against Python `parity_cases.json`. |

### Config, Integration & Python Pipeline
| Path | Purpose |
|---|---|
| `Assets/Resources/PpeConfig.json` | Global thresholds, `ppeTypes[]`, and `reviewed: false` example profiles (`underground_entry`, `basic`, `demo_person_only`). |
| `Assets/Scripts/ArInspection/InspectionModels.cs` | Additive `ArScanMode.Ppe = 4` (`// [PPE]`). |
| `Assets/Scripts/ArInspection/ArModeSelector.cs` | Additive 4th card `PPE CHECK`, `CMVR_ArMode = 4` (`ArScanMode.Ppe`) persistence, availability gating (`// [PPE]`). |
| `Assets/Scripts/ArInspection/ArInspectionHub.cs` | Additive `PpeModeController` / `PpeSimulator` lifecycle, tracked-image gating, Back key integration (`// [PPE]`). |
| `ml/ppe_detector/` | Self-contained Python 3.12 dataset prep, YOLO11 training, evaluation, ONNX export, parity generator, Unity installer, and pytest suite. |

---

## 4. Python Pipeline Step by Step (Windows PowerShell)

1. **Create Python 3.12 venv & install CUDA PyTorch:**
   ```powershell
   py -3.12 -m venv ml\ppe_detector\.venv
   .\ml\ppe_detector\.venv\Scripts\pip.exe install torch torchvision --index-url https://download.pytorch.org/whl/cu128
   .\ml\ppe_detector\.venv\Scripts\pip.exe install -r ml\ppe_detector\requirements.txt
   ```
2. **Verify CUDA & packages:** `.\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\00_check_env.py` -> confirms `RTX 4050`, `CUDA available : True`.
3. **Prepare datasets:** Place downloaded YOLO datasets under `ml\ppe_detector\datasets\`, verify each dataset's `data.yaml` against `config\mappings\*.yaml`, and run:
   ```powershell
   .\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\01_prepare_dataset.py --source ml\ppe_detector\datasets\sh17 --mapping ml\ppe_detector\config\mappings\sh17.yaml
   ```
4. **Smoke train & full train:**
   ```powershell
   .\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\02_train.py --smoke
   .\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\02_train.py
   ```
5. **Evaluate & generate F1-optimal thresholds:** `03_evaluate.py` -> writes `reports/metrics.md`, `reports/metrics.json`, `reports/thresholds.json`.
6. **Export ONNX (opset 15, `nms=False`):**
   - Full model: `04_export_onnx.py`
   - Bootstrap COCO test model (`demo_person_only`): `04_export_onnx.py --bootstrap`
7. **Parity cases & install to Unity:** Place 3–5 images in `ml\ppe_detector\test_images\`, run `05_parity_cases.py`, then run `06_install_to_unity.py` (writes `Assets/Resources/PpeModel/` and `Assets/Editor/ArInspection/Ppe/ParityData/`).

See `ml/ppe_detector/README.md` for expected outputs, collecting/labeling custom coal-mine photos (200–500 images), and the Google Colab backup cells.

---

## 5. Unity Setup, Calibration & Thresholds

1. Confirm `com.unity.ai.inference` (`2.6.1`) is installed in Package Manager.
2. Run `06_install_to_unity.py` so `Assets/Resources/PpeModel/ppe_model.onnx` and `ppe_model_info.json` exist, then open Unity to import the ONNX `ModelAsset`.
3. Run the three Editor validation menus in order:
   1. **CoalMineVR -> AR -> PPE -> Validate Config And Model**
   2. **CoalMineVR -> AR -> PPE -> Run Logic Self-Test**
   3. **CoalMineVR -> AR -> PPE -> Run Parity Test** (once test images + `parity_cases.json` are installed)
4. **Adding/editing PPE types & profiles:** Edit `Assets/Resources/PpeConfig.json` (or push `Application.persistentDataPath/ppe_config.json` on device). Every profile is marked `"reviewed": false` until verified by a mine safety officer.
5. **Threshold tuning:** `03_evaluate.py` computes per-class F1 thresholds saved in `ppe_model_info.json`. Effective threshold = `max(PpeConfig.minConf, modelInfoThreshold)` and can be overridden per class via `PpeConfig.thresholdOverrides`.
6. **Orientation Calibration:** First launch on a new `ScreenOrientation` runs a 3 s rotation scan across `{0, 90, 180, 270}` once a person is detected (`conf >= 0.25`, winner needs `>= 25%` lead; 10 s max fallback), caching the result in `PlayerPrefs` (`CMVR_PpeRot_<orientation>`). Dev builds expose **ROT**, **MIR**, and **RAW** buttons in the top bar.

---

## 6. Privacy, Ethics & Licensing

- **On-device privacy:** All camera frames remain in transient memory buffers; **zero images, frames, or person photos are written to disk or sent over the network**. Only check metadata/verdicts (`ppe_check_log.jsonl`, `ppe_check_history.json`, `BackendSync.LogEvent`) are persisted.
- **Safety & regulatory scope:** Profiles are unreviewed examples (`reviewed: false`). Screen footer and report state: *"AI-assisted training aid. It does not replace a supervisor's check."* No statutory certification or compliance is claimed.
- **Ultralytics YOLO license:** Ultralytics code and pretrained weights (`yolo11n.pt`, `yolo11s.pt`) are **AGPL-3.0** (or commercial Ultralytics license). Suitable for academic/research use; requires licensing review before any proprietary or commercial distribution. Apache-2.0 detector architectures are an option for future commercial builds.
- **Dataset licenses (verify at source):**
  - **SH17:** **CC BY-NC-SA 4.0** (non-commercial, share-alike; imagery sourced from Pexels for educational/research use; Zenodo archive is access-restricted). Note `shoes -> boots` approximation.
  - **Ultralytics Construction-PPE:** **AGPL-3.0** (attribution required; auto-downloaded by Ultralytics).
- **Domain Gap Warning:** Public construction/factory PPE datasets lack underground coal mine darkness, dust haze, miner cap lamps, and self-rescuers. Accuracy in underground conditions will remain weak until fine-tuned on your own mine photos, and **cap lamps / self-rescuers cannot be detected** using construction datasets alone.

---

## 7. Device Verification Checklist

1. Enter `ARMode`: confirm **PPE CHECK** appears on the selector; disable/remove `ppe_model` temporarily to verify clean disabled state while Quick Scan / Inspection / QR continue working normally.
2. Start **PPE CHECK** on Samsung Galaxy S24 FE: verify unobstructed rear AR camera feed, disclaimer footer, and profile cycler.
3. Point camera at a person 2–3 m away: verify calibration finishes cleanly and bounding boxes align visually over head, torso, and boots (**verify cover screen projection alignment**).
4. Verify **GPUCompute** backend runs smoothly; confirm offline / `BackendSync.LogEvent` logs event cleanly without altering dashboard quiz/inspection scores (`points = 0`, no `SaveAndSyncScore` call).
5. Exit back / switch to QR Scan / Quick Scan: verify `ARTrackedImageManager` restores properly and no native memory leak warnings appear.

---

## 8. Troubleshooting

| Symptom | Likely Cause | Action |
|---|---|---|
| PPE card disabled | Missing `PpeModel/ppe_model` or `ppe_model_info.json` | Run `04_export_onnx.py` + `06_install_to_unity.py`, open Unity to import `.onnx`, run `Validate Config And Model`. |
| Boxes rotated 90/180/270 deg | Cached wrong rotation or auto-calib timed out | Clear PlayerPrefs or use **ROT** / **MIR** buttons in a Development build to find the right sensor angle. |
| Boxes slightly shifted near edges | AR camera aspect vs viewport `"cover"` crop mismatch | Verify `Screen` vs `ARCameraBackground` fit on S24 FE and check `PpeGeometry.UprightNormRectToScreenCover`. |
| `"Running on CPU: slower"` toast | Vulkan/compute shader unsupported on device driver | Drop `--imgsz 416` during export to speed up CPU inference. |
| Class mismatch error panel | `ppe_model_info.json` classes out of sync with `.onnx` | Re-run `04_export_onnx.py` and `06_install_to_unity.py` together. |
| Zero detections in dark room | Construction-PPE domain gap | Improve illumination or fine-tune with coal-mine imagery (`hsv_v: 0.5`). |
| Import warnings: `MaxPool: Unsupported attribute ceil_mode` and `Resize: Unsupported attribute cubic_coeff_a` | Inference Engine `ONNXNodeWrapper.UnsupportedAttribute` warns whenever these attributes exist on the ONNX node | Harmless for YOLO11: all 3 `MaxPool` nodes use `ceil_mode=0` (matches Sentis default) and both `Resize` nodes use `mode=nearest` (never reads `cubic_coeff_a=-0.75`). Safe to ignore. |

---

## 9. Limitations & Future Work

- **Known limitations:** Rear camera only; no cap-lamp/self-rescuer classes in public datasets; heuristic initial sensor rotation unverified on hardware until S24 FE test; bounding boxes evaluated frame-by-frame without cross-frame ID tracking.
- **Future roadmap:** Front-camera selfie/mirror support, custom annotated cap-lamp & self-rescuer classes, FP16 / INT8 quantization in Inference Engine, in-graph NMS variants, lightweight IOU box tracker for smoother visuals, and Apache-2.0 detector evaluation for commercial licensing.

---

## 10. Changelog

- **v1.0.0 (`feature/ar-ppe-detector`)** — Added complete `ml/ppe_detector/` Python training/export pipeline, `CoalMineVR.ArInspection.Ppe` on-device Unity Inference Engine detector/compliance engine, mode selector & hub integration (`// [PPE]`), dev simulator, and Editor Validator / Logic Self-Test / Parity Test tools.
