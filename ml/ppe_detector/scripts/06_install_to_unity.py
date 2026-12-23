"""Install ppe_model.onnx, ppe_model_info.json, and optional parity data into Unity Assets/."""
import argparse
import json
import shutil
from pathlib import Path

import onnxruntime as ort


def main() -> int:
    root = Path(__file__).resolve().parent.parent
    repo_root = root.parent.parent

    parser = argparse.ArgumentParser(description="Install exported ONNX PPE model into Unity Assets/Resources/PpeModel/.")
    parser.add_argument("--onnx", default=str(root / "weights" / "ppe_model.onnx"))
    parser.add_argument("--info", default=str(root / "weights" / "ppe_model_info.json"))
    parser.add_argument("--parity-dir", default=str(root / "test_images"))
    args = parser.parse_args()

    onnx_path = Path(args.onnx)
    info_path = Path(args.info)
    if not onnx_path.exists() or not info_path.exists():
        raise SystemExit("ERROR: ppe_model.onnx and ppe_model_info.json must exist before installing to Unity.")

    info = json.loads(info_path.read_text(encoding="utf-8"))
    classes = list(info.get("classes") or [])
    sess = ort.InferenceSession(str(onnx_path), providers=["CPUExecutionProvider"])
    out_shape = sess.get_outputs()[0].shape

    expected_ch = 4 + len(classes)
    ch_match = len(out_shape) == 3 and (out_shape[1] == expected_ch or out_shape[2] == expected_ch)
    if not ch_match:
        raise SystemExit(
            f"ERROR: Class count mismatch! ppe_model_info.json defines {len(classes)} classes "
            f"(expected 4+nc={expected_ch} channels), but ONNX output shape is {out_shape}."
        )

    unity_model_dir = repo_root / "Assets" / "Resources" / "PpeModel"
    unity_model_dir.mkdir(parents=True, exist_ok=True)
    shutil.copy2(onnx_path, unity_model_dir / "ppe_model.onnx")
    shutil.copy2(info_path, unity_model_dir / "ppe_model_info.json")
    print(f"[Install] Copied ppe_model.onnx + ppe_model_info.json -> {unity_model_dir}")

    parity_src = Path(args.parity_dir)
    if parity_src.exists():
        unity_parity_dir = repo_root / "Assets" / "Editor" / "ArInspection" / "Ppe" / "ParityData"
        unity_parity_dir.mkdir(parents=True, exist_ok=True)
        copied = 0
        # Copy only top-level downscaled parity images and parity_cases.json (skip test_images/originals/)
        for p in sorted(parity_src.iterdir()):
            if p.is_file() and p.suffix.lower() in {".jpg", ".jpeg", ".png", ".bmp", ".json"}:
                shutil.copy2(p, unity_parity_dir / p.name)
                copied += 1
        print(f"[Install] Copied {copied} downscaled parity file(s) (excluding originals/) -> {unity_parity_dir}")

    print("Now open Unity so it imports the model")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
