"""Generate parity_cases.json from ml/ppe_detector/test_images/ using onnxruntime.

First downscales originals (archived in test_images/originals/) to max side == input_size
using a fixed PIL.Image.BILINEAR filter so on-device XRCpuImage downscaling is mirrored
and both Python and Unity read the exact same pre-downscaled image files.
"""
import argparse
import json
import shutil
from pathlib import Path
from typing import List

import numpy as np
import onnxruntime as ort
from PIL import Image, ImageOps

IMAGE_EXTS = {".jpg", ".jpeg", ".png", ".bmp"}
DOWNSCALE_METHOD_NAME = "PIL.Image.BILINEAR"


def downscale_to_max_side(src_path: Path, dst_path: Path, max_side: int) -> tuple[int, int, int, int]:
    """Loads original image, applies EXIF orientation if present, downscales long side to max_side with PIL.Image.BILINEAR, and saves dst_path."""
    with Image.open(src_path) as raw_img:
        img = ImageOps.exif_transpose(raw_img).convert("RGB")
        orig_w, orig_h = img.size
        longest = max(orig_w, orig_h)
        if max_side > 0 and longest > max_side:
            scale = max_side / float(longest)
            new_w = max(1, int(round(orig_w * scale)))
            new_h = max(1, int(round(orig_h * scale)))
            resized = img.resize((new_w, new_h), Image.BILINEAR)
        else:
            new_w, new_h = orig_w, orig_h
            resized = img

        if dst_path.suffix.lower() in {".jpg", ".jpeg"}:
            resized.save(dst_path, quality=95, subsampling=0)
        else:
            resized.save(dst_path)
    return orig_w, orig_h, new_w, new_h


def letterbox_rgb_nchw(img: Image.Image, target_size: int):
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


def iou_xyxy(a, b) -> float:
    ix1 = max(a[0], b[0])
    iy1 = max(a[1], b[1])
    ix2 = min(a[2], b[2])
    iy2 = min(a[3], b[3])
    iw = max(0.0, ix2 - ix1)
    ih = max(0.0, iy2 - iy1)
    inter = iw * ih
    area_a = max(0.0, a[2] - a[0]) * max(0.0, a[3] - a[1])
    area_b = max(0.0, b[2] - b[0]) * max(0.0, b[3] - b[1])
    denom = area_a + area_b - inter
    return inter / denom if denom > 0.0 else 0.0


def decode_and_nms(
    out: np.ndarray,
    classes: List[str],
    src_w: int,
    src_h: int,
    scale: float,
    pad_x: float,
    pad_y: float,
    conf_thresh: float = 0.35,
    iou_thresh: float = 0.45,
):
    nc = len(classes)
    ch = 4 + nc
    if out.shape[1] == ch:
        rows = np.transpose(out[0], (1, 0))
    else:
        rows = out[0]

    scores = rows[:, 4:]
    cls_ids = np.argmax(scores, axis=1)
    confs = scores[np.arange(rows.shape[0]), cls_ids]
    keep_mask = confs >= conf_thresh
    candidates = []
    for idx in np.where(keep_mask)[0]:
        cx, cy, w, h = rows[idx, :4]
        x1 = (cx - 0.5 * w - pad_x) / scale
        y1 = (cy - 0.5 * h - pad_y) / scale
        x2 = (cx + 0.5 * w - pad_x) / scale
        y2 = (cy + 0.5 * h - pad_y) / scale
        x1 = float(np.clip(x1, 0.0, src_w))
        y1 = float(np.clip(y1, 0.0, src_h))
        x2 = float(np.clip(x2, 0.0, src_w))
        y2 = float(np.clip(y2, 0.0, src_h))
        if x2 <= x1 or y2 <= y1:
            continue
        cid = int(cls_ids[idx])
        candidates.append((cid, float(confs[idx]), [x1, y1, x2, y2]))

    # Class-aware NMS
    final = []
    for cid in sorted({c[0] for c in candidates}):
        cls_boxes = [c for c in candidates if c[0] == cid]
        cls_boxes.sort(key=lambda item: -item[1])
        suppressed = [False] * len(cls_boxes)
        for i in range(len(cls_boxes)):
            if suppressed[i]:
                continue
            final.append(cls_boxes[i])
            for j in range(i + 1, len(cls_boxes)):
                if not suppressed[j] and iou_xyxy(cls_boxes[i][2], cls_boxes[j][2]) > iou_thresh:
                    suppressed[j] = True

    final.sort(key=lambda item: -item[1])
    return [
        {
            "className": classes[cid],
            "confidence": round(conf, 5),
            "x1": round(box[0], 2),
            "y1": round(box[1], 2),
            "x2": round(box[2], 2),
            "y2": round(box[3], 2),
        }
        for cid, conf, box in final[:50]
    ]


def main() -> int:
    root = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description="Generate Python/ONNX parity cases for Unity ParityTest.")
    parser.add_argument("--onnx", default=str(root / "weights" / "ppe_model.onnx"))
    parser.add_argument("--info", default=str(root / "weights" / "ppe_model_info.json"))
    parser.add_argument("--images-dir", default=str(root / "test_images"))
    parser.add_argument("--out", default=str(root / "test_images" / "parity_cases.json"))
    args = parser.parse_args()

    onnx_path = Path(args.onnx)
    info_path = Path(args.info)
    images_dir = Path(args.images_dir)
    if not onnx_path.exists() or not info_path.exists():
        raise SystemExit("ERROR: ppe_model.onnx and ppe_model_info.json must exist before running parity.")

    info = json.loads(info_path.read_text(encoding="utf-8"))
    classes = list(info["classes"])
    input_size = int(info["inputSize"])

    sess = ort.InferenceSession(str(onnx_path), providers=["CPUExecutionProvider"])
    in_name = sess.get_inputs()[0].name

    images_dir.mkdir(parents=True, exist_ok=True)
    originals_dir = images_dir / "originals"
    originals_dir.mkdir(parents=True, exist_ok=True)

    # Preserve originals in test_images/originals/ cleanly on both initial run and re-runs
    for top_file in sorted(p for p in images_dir.iterdir() if p.is_file() and p.suffix.lower() in IMAGE_EXTS):
        orig_target = originals_dir / top_file.name
        if not orig_target.exists():
            shutil.move(str(top_file), str(orig_target))

    orig_files = sorted(p for p in originals_dir.iterdir() if p.is_file() and p.suffix.lower() in IMAGE_EXTS)
    cases = []
    for orig_path in orig_files:
        parity_img_path = images_dir / orig_path.name
        orig_w, orig_h, ds_w, ds_h = downscale_to_max_side(orig_path, parity_img_path, input_size)

        # Compute Python reference from the exact saved downscaled file that Unity will load
        with Image.open(parity_img_path) as pil_img:
            src_w, src_h = pil_img.size
            nchw, scale, pad_x, pad_y = letterbox_rgb_nchw(pil_img, input_size)
        out = sess.run(None, {in_name: nchw})[0]
        dets = decode_and_nms(out, classes, src_w, src_h, scale, pad_x, pad_y)
        cases.append({
            "imageFile": parity_img_path.name,
            "width": src_w,
            "height": src_h,
            "originalWidth": orig_w,
            "originalHeight": orig_h,
            "inputSize": input_size,
            "detections": dets,
        })
        print(f"[Parity] {parity_img_path.name}: {orig_w}x{orig_h} -> {ds_w}x{ds_h} ({DOWNSCALE_METHOD_NAME}), {len(dets)} detections (conf>=0.35)")

    payload = {
        "inputSize": input_size,
        "confThreshold": 0.35,
        "iouThreshold": 0.45,
        "downscaleMaxSide": input_size,
        "downscaleMethod": DOWNSCALE_METHOD_NAME,
        "cases": cases,
    }
    Path(args.out).write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    print(f"[OK] Wrote {len(cases)} parity case(s) to {args.out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
