"""Export YOLO11 model to ONNX (opset 15, nms=False) and emit Unity JsonUtility-compatible ppe_model_info.json."""
import argparse
from datetime import datetime, timezone
import json
import math
import shutil
from pathlib import Path
from typing import Dict, List, Optional, Set, Tuple

import numpy as np
import onnx
import onnxruntime as ort
from PIL import Image
import ultralytics
from ultralytics import YOLO


def letterbox_rgb_nchw(img: Image.Image, target_size: int) -> Tuple[np.ndarray, float, float, float]:
    src_w, src_h = img.size
    scale = min(target_size / src_w, target_size / src_h)
    new_w = int(round(src_w * scale))
    new_h = int(round(src_h * scale))
    pad_x = (target_size - new_w) * 0.5
    pad_y = (target_size - new_h) * 0.5

    resized = img.convert("RGB").resize((new_w, new_h), Image.BILINEAR)
    canvas = Image.new("RGB", (target_size, target_size), (114, 114, 114))
    canvas.paste(resized, (int(round(pad_x)), int(round(pad_y))))

    arr = np.asarray(canvas, dtype=np.float32) / 255.0
    nchw = np.transpose(arr, (2, 0, 1))[None, ...]
    return np.ascontiguousarray(nchw), scale, pad_x, pad_y


def decode_top_detections(output: np.ndarray, class_names: List[str], conf_thresh: float = 0.25, top_k: int = 5):
    arr = output
    if arr.ndim != 3 or arr.shape[0] != 1:
        return []
    ch = 4 + len(class_names)
    if arr.shape[1] == ch:
        arr = np.transpose(arr[0], (1, 0))  # [N, 4+nc]
    elif arr.shape[2] == ch:
        arr = arr[0]
    else:
        return []

    scores = arr[:, 4:]
    cls_ids = np.argmax(scores, axis=1)
    confs = scores[np.arange(scores.shape[0]), cls_ids]
    mask = confs >= conf_thresh
    idxs = np.where(mask)[0]
    idxs = idxs[np.argsort(-confs[idxs])[:top_k]]
    out = []
    for i in idxs:
        cid = int(cls_ids[i])
        out.append((class_names[cid], float(confs[i]), [float(v) for v in arr[i, :4]]))
    return out


def verify_onnx(onnx_path: Path, pt_model: YOLO, class_names: List[str], imgsz: int, sample_img_path: Path) -> List[str]:
    model_proto = onnx.load(str(onnx_path))
    onnx.checker.check_model(model_proto)
    ops = sorted({node.op_type for node in model_proto.graph.node})
    print(f"[Export] ONNX ops ({len(ops)}): {ops}")

    sess = ort.InferenceSession(str(onnx_path), providers=["CPUExecutionProvider"])
    in_name = sess.get_inputs()[0].name

    if sample_img_path is not None and sample_img_path.exists():
        pil_img = Image.open(sample_img_path)
    else:
        rng = np.random.default_rng(123)
        pil_img = Image.fromarray(rng.integers(40, 210, size=(480, 640, 3), dtype=np.uint8), mode="RGB")

    nchw, _, _, _ = letterbox_rgb_nchw(pil_img, imgsz)
    out = sess.run(None, {in_name: nchw})[0]

    if np.isnan(out).any() or np.isinf(out).any():
        raise RuntimeError("Exported ONNX output contains NaN or Inf values!")

    expected_ch = 4 + len(class_names)
    if out.ndim != 3 or out.shape[0] != 1 or (out.shape[1] != expected_ch and out.shape[2] != expected_ch):
        raise RuntimeError(f"Unexpected ONNX output shape {out.shape}; expected [1, {expected_ch}, N] or [1, N, {expected_ch}].")

    print(f"[Export] Verified ONNX output shape={list(out.shape)} (NaN/Inf free).")

    # Compare top detections on preprocessed image against PyTorch reference
    onnx_top = decode_top_detections(out, class_names, conf_thresh=0.25, top_k=5)
    pt_res = pt_model.predict(source=np.asarray(pil_img.convert("RGB")), imgsz=imgsz, conf=0.25, verbose=False)
    pt_count = len(pt_res[0].boxes) if pt_res and pt_res[0].boxes is not None else 0
    print(f"[Export] Sanity detections on sample: PyTorch={pt_count}, ONNX(pre-NMS top5)={len(onnx_top)}")
    return ops


def safe_threshold(val, default: float = 0.40) -> float:
    try:
        f = float(val)
    except (TypeError, ValueError):
        return default
    if not math.isfinite(f):
        return default
    return float(min(1.0, max(0.0, round(f, 4))))


def build_threshold_entries(
    model_classes: List[str],
    threshold_map: Dict[str, float],
    zero_instance_classes: Optional[Set[str]] = None,
) -> List[dict]:
    zeros = zero_instance_classes or set()
    entries = []
    for cname in model_classes:
        if cname in zeros:
            val = 1.0
        else:
            val = safe_threshold(threshold_map.get(cname, 0.40), 0.40)
        entries.append({"className": cname, "value": val})
    return entries


def main() -> int:
    root = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description="Export YOLO11 model to ONNX and build ppe_model_info.json.")
    parser.add_argument("--weights", default=str(root / "weights" / "ppe_best.pt"))
    parser.add_argument("--bootstrap", action="store_true", help="Export stock yolo11n.pt (COCO) with isBootstrap=true for demo_person_only.")
    parser.add_argument("--imgsz", type=int, default=640)
    parser.add_argument("--opset", type=int, default=15)
    parser.add_argument("--out", default=str(root / "weights" / "ppe_model.onnx"))
    parser.add_argument("--sample-image", default="", help="Optional test image for ONNX parity check.")
    args = parser.parse_args()

    weights_path = (root / "weights" / "yolo11n.pt") if args.bootstrap else Path(args.weights)
    if not args.bootstrap and not weights_path.exists():
        raise SystemExit(f"ERROR: Trained weights not found at {weights_path}. Use --bootstrap for stock yolo11n.pt.")

    out_onnx = Path(args.out)
    out_onnx.parent.mkdir(parents=True, exist_ok=True)
    weights_path.parent.mkdir(parents=True, exist_ok=True)

    model = YOLO(str(weights_path))
    ordered_ids = sorted(int(k) for k in model.names.keys())
    model_classes = [str(model.names[i]) for i in ordered_ids]

    exported_path_str = model.export(
        format="onnx",
        imgsz=args.imgsz,
        opset=args.opset,
        simplify=True,
        dynamic=False,
        half=False,
        nms=False,
    )
    exported_path = Path(exported_path_str)
    if exported_path.resolve() != out_onnx.resolve():
        shutil.copy2(exported_path, out_onnx)

    sample_path = Path(args.sample_image) if args.sample_image else None
    if sample_path is None:
        test_imgs = sorted((root / "test_images").glob("*.*"))
        if test_imgs:
            sample_path = test_imgs[0]

    verify_onnx(out_onnx, model, model_classes, args.imgsz, sample_path)

    # Load per-class thresholds & zero-instance flags if available (never allow NaN/Inf in Unity JSON)
    threshold_map = {}
    thresh_file = root / "reports" / "thresholds.json"
    if not args.bootstrap and thresh_file.exists():
        threshold_map = json.loads(thresh_file.read_text(encoding="utf-8"))

    zero_instance_classes: Set[str] = set()
    metrics_summary = ""
    metrics_file = root / "reports" / "metrics.json"
    if not args.bootstrap and metrics_file.exists():
        mdata = json.loads(metrics_file.read_text(encoding="utf-8"))
        for crow in mdata.get("classes", []):
            if int(crow.get("instances", 0)) <= 0 and crow.get("className"):
                zero_instance_classes.add(str(crow["className"]))
        ov = mdata.get("overall", {})
        map50 = safe_threshold(ov.get("mAP50", 0.0), 0.0)
        map5095 = safe_threshold(ov.get("mAP50_95", 0.0), 0.0)
        metrics_summary = f"split={ov.get('split', '?')} mAP50={map50} mAP50-95={map5095}"

    threshold_entries = build_threshold_entries(model_classes, threshold_map, zero_instance_classes)

    ds_report_path = root / "datasets" / "ppe_merged" / "dataset_report.md"
    info = {
        "modelFile": out_onnx.stem,
        "inputSize": int(args.imgsz),
        "classes": model_classes,
        "thresholds": threshold_entries,
        "isBootstrap": bool(args.bootstrap),
        "opset": int(args.opset),
        "ultralyticsVersion": str(getattr(ultralytics, "__version__", "unknown")),
        "exportedAtUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "datasetReport": str(ds_report_path) if (not args.bootstrap and ds_report_path.exists()) else "",
        "metricsSummary": metrics_summary,
    }

    info_path = out_onnx.parent / "ppe_model_info.json"
    info_path.write_text(json.dumps(info, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    print(f"[OK] Exported {out_onnx} and {info_path} ({len(model_classes)} classes, isBootstrap={args.bootstrap})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
