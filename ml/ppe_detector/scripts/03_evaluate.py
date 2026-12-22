"""Evaluate trained PPE weights on test (or val fallback) and compute F1-optimal thresholds."""
import argparse
import json
from pathlib import Path
from typing import Dict

import numpy as np
import torch
import yaml
from ultralytics import YOLO


def has_split_images(data_yaml_path: Path, split: str) -> bool:
    with data_yaml_path.open("r", encoding="utf-8") as fh:
        cfg = yaml.safe_load(fh) or {}
    rel = cfg.get(split)
    if not rel:
        return False
    base = Path(cfg.get("path", data_yaml_path.parent))
    split_dir = Path(rel) if Path(rel).is_absolute() else (base / rel)
    if not split_dir.exists():
        return False
    return any(p.is_file() for p in split_dir.rglob("*"))


def compute_f1_thresholds(metrics, names: Dict[int, str], default_conf: float = 0.40) -> Dict[str, float]:
    thresholds = {names[i]: default_conf for i in sorted(names.keys())}
    try:
        # Ultralytics Box.curves_results stores [px, py, ...]; locate F1 curve if present
        curves = getattr(metrics.box, "curves_results", None)
        names_list = [names[i] for i in sorted(names.keys())]
        if curves:
            for item in curves:
                # curves_results tuples: (x, y, x_label, y_label)
                if len(item) >= 4 and "F1" in str(item[3]):
                    x_conf = np.asarray(item[0], dtype=float)
                    y_f1 = np.asarray(item[1], dtype=float)
                    if y_f1.ndim == 2 and y_f1.shape[0] == len(names_list):
                        for idx, cname in enumerate(names_list):
                            best_pos = int(np.argmax(y_f1[idx]))
                            thresholds[cname] = round(float(np.clip(x_conf[best_pos], 0.20, 0.85)), 3)
                        return thresholds
    except Exception as exc:
        print(f"[Evaluate] Note: Could not extract F1 curve thresholds ({exc}); using default {default_conf}.")
    return thresholds


def main() -> int:
    root = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description="Evaluate PPE model and compute per-class F1 thresholds.")
    parser.add_argument("--weights", default=str(root / "weights" / "ppe_best.pt"))
    parser.add_argument("--data", default=str(root / "datasets" / "ppe_merged" / "data.yaml"))
    parser.add_argument("--imgsz", type=int, default=640)
    parser.add_argument("--device", default="auto")
    args = parser.parse_args()

    weights_path = Path(args.weights)
    data_path = Path(args.data)
    if not weights_path.exists():
        raise SystemExit(f"ERROR: Weights not found at {weights_path}")
    if not data_path.exists():
        raise SystemExit(f"ERROR: data.yaml not found at {data_path}")

    split = "test"
    fallback_note = ""
    if not has_split_images(data_path, "test"):
        split = "val"
        fallback_note = "Fell back to 'val' split because 'test' split had no images."
        print(f"[Evaluate] {fallback_note}")

    device = ("0" if torch.cuda.is_available() else "cpu") if args.device == "auto" else args.device

    model = YOLO(str(weights_path))
    metrics = model.val(data=str(data_path), split=split, imgsz=args.imgsz, device=device, plots=False)

    names = {int(k): str(v) for k, v in model.names.items()}
    thresholds = compute_f1_thresholds(metrics, names)

    # Extract per-class metrics computed directly by Ultralytics
    box = metrics.box
    ap_class_idx = [int(x) for x in getattr(box, "ap_class_index", [])]
    p_arr = getattr(box, "p", [])
    r_arr = getattr(box, "r", [])
    ap50_arr = getattr(box, "ap50", [])
    ap_arr = getattr(box, "ap", [])
    nt_per_class = getattr(metrics, "nt_per_class", None)

    per_class = []
    idx_to_pos = {cid: pos for pos, cid in enumerate(ap_class_idx)}
    for cid in sorted(names.keys()):
        cname = names[cid]
        pos = idx_to_pos.get(cid)
        inst_count = int(nt_per_class[cid]) if nt_per_class is not None and cid < len(nt_per_class) else 0
        if pos is not None:
            prec = round(float(p_arr[pos]), 4)
            rec = round(float(r_arr[pos]), 4)
            map50 = round(float(ap50_arr[pos]), 4)
            map5095 = round(float(ap_arr[pos]), 4)
        else:
            prec = rec = map50 = map5095 = 0.0

        flags = []
        if inst_count < 30:
            flags.append("unreliable")
        if map50 < 0.5:
            flags.append("weak")

        per_class.append({
            "classId": cid,
            "className": cname,
            "instances": inst_count,
            "precision": prec,
            "recall": rec,
            "mAP50": map50,
            "mAP50_95": map5095,
            "optimalThreshold": thresholds.get(cname, 0.40),
            "flags": flags,
        })

    overall = {
        "split": split,
        "fallbackNote": fallback_note,
        "precision": round(float(getattr(box, "mp", 0.0)), 4),
        "recall": round(float(getattr(box, "mr", 0.0)), 4),
        "mAP50": round(float(getattr(box, "map50", 0.0)), 4),
        "mAP50_95": round(float(getattr(box, "map", 0.0)), 4),
    }

    reports_dir = root / "reports"
    reports_dir.mkdir(parents=True, exist_ok=True)
    (reports_dir / "metrics.json").write_text(
        json.dumps({"overall": overall, "classes": per_class}, indent=2) + "\n", encoding="utf-8"
    )
    (reports_dir / "thresholds.json").write_text(json.dumps(thresholds, indent=2) + "\n", encoding="utf-8")

    md = [
        "# PPE Detector Evaluation Metrics",
        "",
        f"- Split evaluated: `{split}`",
    ]
    if fallback_note:
        md.append(f"- Note: {fallback_note}")
    md.extend([
        f"- Overall mAP50: `{overall['mAP50']}` | mAP50-95: `{overall['mAP50_95']}` | "
        f"Precision: `{overall['precision']}` | Recall: `{overall['recall']}`",
        "",
        "| Class | Instances | Precision | Recall | mAP50 | mAP50-95 | F1 Threshold | Flags |",
        "|---|---:|---:|---:|---:|---:|---:|---|",
    ])
    for row in per_class:
        flag_str = ", ".join(row["flags"]) if row["flags"] else "-"
        md.append(
            f"| `{row['className']}` | {row['instances']} | {row['precision']} | {row['recall']} | "
            f"{row['mAP50']} | {row['mAP50_95']} | {row['optimalThreshold']} | {flag_str} |"
        )

    (reports_dir / "metrics.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    print(f"[OK] Metrics written to {reports_dir / 'metrics.md'} and {reports_dir / 'thresholds.json'}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
