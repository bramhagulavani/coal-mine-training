"""Train YOLO11 PPE detector with 6 GB VRAM safety fallbacks."""
import argparse
from datetime import datetime
import shutil
from pathlib import Path

import torch
import yaml
from ultralytics import YOLO


def load_yaml(path: Path) -> dict:
    with path.open("r", encoding="utf-8") as fh:
        data = yaml.safe_load(fh)
    return data if isinstance(data, dict) else {}


def main() -> int:
    root = Path(__file__).resolve().parent.parent
    cfg = load_yaml(root / "config" / "train.yaml")

    parser = argparse.ArgumentParser(description="Train CoalMineVR YOLO11 PPE detector.")
    parser.add_argument("--data", default=str(root / "datasets" / "ppe_merged" / "data.yaml"))
    parser.add_argument("--model", default=str(cfg.get("model", "yolo11n.pt")), help="yolo11n.pt or yolo11s.pt")
    parser.add_argument("--imgsz", type=int, default=int(cfg.get("imgsz", 640)))
    parser.add_argument("--epochs", type=int, default=int(cfg.get("epochs", 100)))
    parser.add_argument("--patience", type=int, default=int(cfg.get("patience", 20)))
    parser.add_argument("--batch", type=int, default=int(cfg.get("batch", 16)), help="Default 16; auto falls back to 8 on CUDA OOM.")
    parser.add_argument("--workers", type=int, default=int(cfg.get("workers", 2)), help="Default 2; falls back to 0 on Windows error.")
    parser.add_argument("--device", default="auto", help="auto | 0 | cpu")
    parser.add_argument("--fraction", type=float, default=1.0)
    parser.add_argument("--smoke", action="store_true", help="Quick 1-epoch smoke run (imgsz 320, fraction 0.02).")
    args = parser.parse_args()

    data_path = Path(args.data)
    if not data_path.exists():
        raise SystemExit(f"ERROR: Dataset data.yaml not found at {data_path}")

    epochs = 1 if args.smoke else args.epochs
    imgsz = 320 if args.smoke else args.imgsz
    fraction = 0.02 if args.smoke else args.fraction

    if args.device == "auto":
        device = "0" if torch.cuda.is_available() else "cpu"
    else:
        device = args.device

    stamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    model_stem = Path(args.model).stem
    run_name = f"{stamp}_{model_stem}" + ("_smoke" if args.smoke else "")
    project_dir = root / "runs" / "ppe"
    weights_dir = root / "weights"
    weights_dir.mkdir(parents=True, exist_ok=True)

    batch = args.batch
    workers = args.workers
    batch_fallback = int(cfg.get("batch_fallback", 8))
    workers_fallback = int(cfg.get("workers_fallback", 0))

    model_arg = args.model
    if not Path(model_arg).is_absolute() and ("/" not in model_arg and "\\" not in model_arg):
        model_arg = str(weights_dir / model_arg)

    while True:
        print(f"[Train] model={model_arg} data={data_path} imgsz={imgsz} epochs={epochs} batch={batch} workers={workers} device={device}")
        try:
            yolo = YOLO(model_arg)
            results = yolo.train(
                data=str(data_path),
                imgsz=imgsz,
                epochs=epochs,
                patience=args.patience,
                batch=batch,
                workers=workers,
                device=device,
                fraction=fraction,
                seed=int(cfg.get("seed", 0)),
                deterministic=bool(cfg.get("deterministic", True)),
                hsv_h=float(cfg.get("hsv_h", 0.015)),
                hsv_s=float(cfg.get("hsv_s", 0.7)),
                hsv_v=float(cfg.get("hsv_v", 0.5)),
                degrees=float(cfg.get("degrees", 0.0)),
                translate=float(cfg.get("translate", 0.1)),
                scale=float(cfg.get("scale", 0.5)),
                fliplr=float(cfg.get("fliplr", 0.5)),
                mosaic=float(cfg.get("mosaic", 1.0)),
                mixup=float(cfg.get("mixup", 0.0)),
                close_mosaic=int(cfg.get("close_mosaic", 10)),
                project=str(project_dir),
                name=run_name,
                exist_ok=True,
            )
            break
        except RuntimeError as exc:
            msg = str(exc).lower()
            if "out of memory" in msg and batch > batch_fallback:
                print(f"[Train] CUDA OOM at batch={batch}; retrying with batch={batch_fallback}...")
                if torch.cuda.is_available():
                    torch.cuda.empty_cache()
                batch = batch_fallback
                continue
            if ("worker" in msg or "shared memory" in msg or "paging file" in msg) and workers > workers_fallback:
                print(f"[Train] Worker failure at workers={workers}; retrying with workers={workers_fallback}...")
                workers = workers_fallback
                continue
            raise

    save_dir = Path(getattr(results, "save_dir", project_dir / run_name))
    best_pt = save_dir / "weights" / "best.pt"
    if not best_pt.exists():
        best_pt = save_dir / "weights" / "last.pt"
    if not best_pt.exists():
        raise SystemExit(f"ERROR: Training finished without best.pt or last.pt in {save_dir}")

    dest_pt = weights_dir / "ppe_best.pt"
    shutil.copy2(best_pt, dest_pt)
    print(f"[OK] Saved weights to {dest_pt}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
