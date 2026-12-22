# CoalMineVR — PPE Detector Training & Export Pipeline

Trains and exports an on-device **YOLO11** (`yolo11n.pt` / `yolo11s.pt`) object detector to `.onnx` for Unity Inference Engine (`com.unity.ai.inference` `2.6.1`) running inside `CoalMineVR` on Android ARM64.

> **Important Scope Notice:** This detector is an **AI-assisted training aid. It does not replace a supervisor's check.** Public PPE datasets come from construction and factory scenes, not dark/dusty underground coal mines, so model accuracy underground will be limited until fine-tuned on domain photos.

---

## 1. Environment Setup (Windows PowerShell + NVIDIA RTX GPU)

This workstation uses Python `3.12` (`py -3.12`) in an isolated virtual environment inside `ml/ppe_detector/.venv`. Never install ML packages into the global Python interpreter.

```powershell
cd C:\Users\Bramha\CoalMineVR
py -3.12 -m venv ml\ppe_detector\.venv
```

Install CUDA-enabled PyTorch **first** from the official PyTorch wheel index (verify the latest CUDA index at <https://pytorch.org/get-started/locally/>). For CUDA 12.8 / 13.0 drivers (`nvidia-smi`):

```powershell
.\ml\ppe_detector\.venv\Scripts\python.exe -m pip install --upgrade pip
.\ml\ppe_detector\.venv\Scripts\pip.exe install torch torchvision --index-url https://download.pytorch.org/whl/cu128
# (Or for CUDA 13.0 wheels: --index-url https://download.pytorch.org/whl/cu130)
.\ml\ppe_detector\.venv\Scripts\pip.exe install -r ml\ppe_detector\requirements.txt
```

Verify CUDA GPU visibility and package versions:

```powershell
.\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\00_check_env.py
```

### Expected Output (`00_check_env.py`)
```text
CUDA available    : True
  GPU[0]         : NVIDIA GeForce RTX 4050 Laptop GPU (6.00 GB VRAM)
[OK] CUDA GPU environment ready for local training.
```

> If `00_check_env.py` reports a `+cpu` PyTorch wheel or `CUDA available : False`, reinstall `torch` and `torchvision` using the `--index-url` command above before training, or use the Colab backup section below.

---

## 2. Prepare Datasets

Place your downloaded YOLO-format datasets (for example **SH17** or **Ultralytics Construction-PPE**) outside Git tracking under `ml/ppe_detector/datasets/<dataset_name>/`. Verify each source `data.yaml` class name against `ml/ppe_detector/config/mappings/*.yaml`.

> **Note:** In `config/mappings/sh17.yaml`, `shoes` is mapped to `boots` as an approximation because SH17 labels footwear as `shoes`; safety shoes are not necessarily underground mining boots.

```powershell
.\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\01_prepare_dataset.py `
  --source ml\ppe_detector\datasets\sh17 `
  --mapping ml\ppe_detector\config\mappings\sh17.yaml `
  --source ml\ppe_detector\datasets\construction_ppe `
  --mapping ml\ppe_detector\config\mappings\construction_ppe.yaml
```

This creates `ml/ppe_detector/datasets/ppe_merged/data.yaml` (deterministic `80/10/10` hash split) and `dataset_report.md` (split counts, class counts, licenses, warnings for classes `< 100` train instances).

---

## 3. Smoke Test & Train (6 GB VRAM Defaults)

Run a quick 1-epoch smoke test (`imgsz=320`, `fraction=0.02`):

```powershell
.\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\02_train.py --smoke
```

Run full training (defaults to `yolo11n.pt`, `imgsz=640`, `epochs=100`, `batch=16` with automatic fallback to `batch=8` on CUDA OOM and `workers=0` fallback on Windows):

```powershell
.\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\02_train.py
# Or larger backbone:
# .\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\02_train.py --model yolo11s.pt
```

Or run the full pipeline (`00` through `04`) with:

```powershell
.\ml\ppe_detector\scripts\run_pipeline.ps1 `
  -Source ml\ppe_detector\datasets\sh17 `
  -Mapping ml\ppe_detector\config\mappings\sh17.yaml
```

---

## 4. Evaluate, Export ONNX & Install into Unity

1. **Evaluate on `test` split** (or `val` fallback) and compute per-class F1 thresholds:
   ```powershell
   .\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\03_evaluate.py
   ```
   Outputs `reports/metrics.json`, `reports/metrics.md`, and `reports/thresholds.json`.

2. **Export ONNX (`opset=15`, `nms=False`, `imgsz=640`)**:
   ```powershell
   .\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\04_export_onnx.py
   ```
   (Or export a bootstrap COCO `yolo11n.pt` model for `demo_person_only`:
   `.\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\04_export_onnx.py --bootstrap`)

3. **Generate Parity Test Cases** (after placing 3–5 images in `ml/ppe_detector/test_images/`):
   ```powershell
   .\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\05_parity_cases.py
   ```

4. **Install into Unity (`Assets/Resources/PpeModel/`)**:
   ```powershell
   .\ml\ppe_detector\.venv\Scripts\python.exe ml\ppe_detector\scripts\06_install_to_unity.py
   ```

---

## 5. Run Synthetic Tests (`pytest`)

```powershell
.\ml\ppe_detector\.venv\Scripts\pytest.exe ml\ppe_detector\tests
```

---

## 6. How to Collect & Label Your Own Coal-Mine Photos

1. **Target volume:** Collect **200–500 photos** representing realistic underground conditions: dim/cap-lamp lighting, coal dust haze, varied worker poses, full-body distance **2 to 4 m** (head to boots visible), and varied camera angles.
2. **Keep test data separated:** Hold out photos captured at different locations or shifts purely for the `test` split so metrics reflect real generalization.
3. **Labeling tools:** Annotate boxes (`person`, `helmet`, `vest`, `gloves`, `boots`, `glasses`, `ear_protection`, `face_mask`, and optionally `cap_lamp` / `self_rescuer` in future versions) using **CVAT**, **Label Studio**, or **Roboflow**, then export in **YOLO format** (`images/`, `labels/`, `data.yaml`).
4. **Add mapping & re-run:** Create a mapping YAML under `config/mappings/` and include it in `01_prepare_dataset.py`.

---

## 7. Google Colab Backup Path (If Local GPU Unavailable)

Create a GPU runtime notebook (`Runtime -> Change runtime type -> T4 GPU`) and run these cells in order:

```python
# Cell 1: Install dependencies
!pip install -q ultralytics onnx onnxruntime onnxslim pyyaml pillow
import torch
print("PyTorch:", torch.__version__, "CUDA:", torch.cuda.is_available())
```

```python
# Cell 2: Upload/mount dataset & config, then train (adjust path to your Drive dataset)
from ultralytics import YOLO
model = YOLO("yolo11n.pt")
model.train(data="/content/ppe_merged/data.yaml", imgsz=640, epochs=100, patience=20, batch=16, hsv_v=0.5)
```

```python
# Cell 3: Export ONNX (opset 15, nms=False) and download best.pt + best.onnx
best = YOLO("runs/detect/train/weights/best.pt")
onnx_path = best.export(format="onnx", imgsz=640, opset=15, simplify=True, dynamic=False, half=False, nms=False)
print("Exported:", onnx_path)
```

Then download `best.pt` to `ml/ppe_detector/weights/ppe_best.pt` on Windows and run `03_evaluate.py`, `04_export_onnx.py`, and `06_install_to_unity.py`.
