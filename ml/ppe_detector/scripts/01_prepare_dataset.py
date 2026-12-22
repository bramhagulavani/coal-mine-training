"""Prepare, validate, deduplicate, remap, and split YOLO datasets into datasets/ppe_merged."""
import argparse
import hashlib
import shutil
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import yaml
from PIL import Image

IMAGE_EXTENSIONS = {".jpg", ".jpeg", ".png", ".bmp", ".webp"}
MIN_BOX_AREA = 0.001  # Drop degenerate boxes below 0.1% image area
COORD_EPS = 0.001     # Reject coordinates strictly outside [-0.001, 1.001]


def load_yaml(path: Path) -> dict:
    with path.open("r", encoding="utf-8") as fh:
        data = yaml.safe_load(fh)
    return data if isinstance(data, dict) else {}


def load_target_classes(target_classes_path: Path, include_negatives: bool) -> List[str]:
    data = load_yaml(target_classes_path)
    classes = list(data.get("classes") or [])
    if include_negatives:
        classes.extend(list(data.get("negative_classes") or []))
    if not classes:
        raise ValueError(f"No classes defined in {target_classes_path}")
    return [str(c) for c in classes]


def parse_source_names(data_yaml: dict) -> Dict[int, str]:
    names = data_yaml.get("names")
    if isinstance(names, dict):
        return {int(k): str(v) for k, v in names.items()}
    if isinstance(names, list):
        return {idx: str(val) for idx, val in enumerate(names)}
    raise ValueError("Source data.yaml must define 'names' as list or dict.")


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as fh:
        for chunk in iter(lambda: fh.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def deterministic_split(content_hash: str, seed: int) -> str:
    digest = hashlib.sha256(f"{seed}:{content_hash}".encode("utf-8")).digest()
    bucket = int.from_bytes(digest[:8], "big") % 100
    if bucket < 80:
        return "train"
    if bucket < 90:
        return "val"
    return "test"


def find_image_and_label_pairs(source_dir: Path) -> List[Tuple[Path, Optional[Path]]]:
    pairs: List[Tuple[Path, Optional[Path]]] = []
    seen_paths = set()
    for p in sorted(source_dir.rglob("*")):
        if not p.is_file() or p.suffix.lower() not in IMAGE_EXTENSIONS:
            continue
        if p in seen_paths:
            continue
        seen_paths.add(p)

        # Standard YOLO sibling mapping: replace 'images' directory segment with 'labels'
        parts = list(p.parts)
        lbl_candidate = None
        for idx in range(len(parts) - 1, -1, -1):
            if parts[idx].lower() == "images":
                lbl_parts = list(parts)
                lbl_parts[idx] = "labels"
                cand = Path(*lbl_parts).with_suffix(".txt")
                if cand.exists():
                    lbl_candidate = cand
                break
        if lbl_candidate is None:
            same_dir = p.with_suffix(".txt")
            if same_dir.exists():
                lbl_candidate = same_dir
        pairs.append((p, lbl_candidate))
    return pairs


def sanitize_and_remap_labels(
    label_path: Optional[Path],
    source_names: Dict[int, str],
    src_to_target: Dict[str, str],
    target_to_idx: Dict[str, int],
    stats: dict,
) -> Tuple[List[str], bool]:
    """Returns (remapped YOLO lines, is_background)."""
    if label_path is None or not label_path.exists():
        stats["background_images"] += 1
        return [], True

    raw_text = label_path.read_text(encoding="utf-8").strip()
    if not raw_text:
        stats["background_images"] += 1
        return [], True

    remapped: List[str] = []
    for line_no, raw_line in enumerate(raw_text.splitlines(), start=1):
        line = raw_line.strip()
        if not line:
            continue
        tokens = line.split()
        if len(tokens) < 5:
            stats["invalid_lines"] += 1
            continue
        try:
            src_id = int(float(tokens[0]))
            cx = float(tokens[1])
            cy = float(tokens[2])
            w = float(tokens[3])
            h = float(tokens[4])
        except ValueError:
            stats["invalid_lines"] += 1
            continue

        if src_id not in source_names:
            stats["unknown_class_ids"] += 1
            continue

        if (
            cx < -COORD_EPS or cx > 1.0 + COORD_EPS or
            cy < -COORD_EPS or cy > 1.0 + COORD_EPS or
            w <= 0.0 or w > 1.0 + COORD_EPS or
            h <= 0.0 or h > 1.0 + COORD_EPS
        ):
            stats["out_of_range_boxes"] += 1
            continue

        cx = min(1.0, max(0.0, cx))
        cy = min(1.0, max(0.0, cy))
        w = min(1.0, max(0.0, w))
        h = min(1.0, max(0.0, h))

        if w * h < MIN_BOX_AREA:
            stats["degenerate_boxes"] += 1
            continue

        src_name = source_names[src_id]
        tgt_name = src_to_target.get(src_name)
        if tgt_name is None or tgt_name not in target_to_idx:
            stats["unmapped_boxes"] += 1
            continue

        tgt_id = target_to_idx[tgt_name]
        remapped.append(f"{tgt_id} {cx:.6f} {cy:.6f} {w:.6f} {h:.6f}")

    return remapped, len(remapped) == 0


def prepare_datasets(
    sources: List[Tuple[Path, Path]],
    output_dir: Path,
    target_classes_path: Path,
    seed: int = 42,
    include_negatives: bool = False,
) -> dict:
    if not sources:
        raise ValueError("At least one (dataset_dir, mapping_yaml) source pair is required.")

    target_classes = load_target_classes(target_classes_path, include_negatives)
    target_to_idx = {name: idx for idx, name in enumerate(target_classes)}

    if output_dir.exists():
        shutil.rmtree(output_dir)
    for split in ("train", "val", "test"):
        (output_dir / split / "images").mkdir(parents=True, exist_ok=True)
        (output_dir / split / "labels").mkdir(parents=True, exist_ok=True)

    seen_hashes: Dict[str, str] = {}
    split_images = {"train": 0, "val": 0, "test": 0}
    class_counts = {
        split: {name: 0 for name in target_classes}
        for split in ("train", "val", "test")
    }
    stats = {
        "total_scanned_images": 0,
        "kept_images": 0,
        "duplicate_images_skipped": 0,
        "corrupt_images_skipped": 0,
        "background_images": 0,
        "invalid_lines": 0,
        "unknown_class_ids": 0,
        "out_of_range_boxes": 0,
        "degenerate_boxes": 0,
        "unmapped_boxes": 0,
    }
    dataset_records = []

    for src_dir, map_path in sources:
        data_yaml_path = src_dir / "data.yaml"
        if not data_yaml_path.exists():
            raise FileNotFoundError(f"Missing data.yaml in dataset folder: {src_dir}")

        src_data_yaml = load_yaml(data_yaml_path)
        src_names = parse_source_names(src_data_yaml)
        map_yaml = load_yaml(map_path)

        src_to_target: Dict[str, str] = {}
        for k, v in (map_yaml.get("mapping") or {}).items():
            src_to_target[str(k)] = str(v)
        if include_negatives:
            for k, v in (map_yaml.get("negative_mapping") or {}).items():
                src_to_target[str(k)] = str(v)

        dataset_records.append({
            "name": map_yaml.get("dataset_name", src_dir.name),
            "path": str(src_dir),
            "mapping": str(map_path),
            "license": map_yaml.get("license", "VERIFY SOURCE LICENSE"),
            "notes": map_yaml.get("notes", ""),
        })

        pairs = find_image_and_label_pairs(src_dir)
        for img_path, lbl_path in pairs:
            stats["total_scanned_images"] += 1
            try:
                with Image.open(img_path) as im:
                    im.verify()
            except Exception:
                stats["corrupt_images_skipped"] += 1
                continue

            content_hash = sha256_file(img_path)
            if content_hash in seen_hashes:
                stats["duplicate_images_skipped"] += 1
                continue
            seen_hashes[content_hash] = str(img_path)

            lines, _ = sanitize_and_remap_labels(lbl_path, src_names, src_to_target, target_to_idx, stats)
            split = deterministic_split(content_hash, seed)

            out_stem = f"{content_hash[:12]}_{img_path.stem}"
            out_img = output_dir / split / "images" / f"{out_stem}{img_path.suffix.lower()}"
            out_lbl = output_dir / split / "labels" / f"{out_stem}.txt"

            shutil.copy2(img_path, out_img)
            out_lbl.write_text("\n".join(lines) + ("\n" if lines else ""), encoding="utf-8")

            stats["kept_images"] += 1
            split_images[split] += 1
            for line in lines:
                cid = int(line.split()[0])
                cname = target_classes[cid]
                class_counts[split][cname] += 1

    merged_yaml = {
        "path": str(output_dir.resolve()),
        "train": "train/images",
        "val": "val/images",
        "test": "test/images",
        "names": {idx: name for idx, name in enumerate(target_classes)},
    }
    with (output_dir / "data.yaml").open("w", encoding="utf-8") as fh:
        yaml.safe_dump(merged_yaml, fh, sort_keys=False)

    low_train_warnings = [
        f"WARNING: Class '{cname}' has only {class_counts['train'][cname]} train instance(s) (< 100)."
        for cname in target_classes
        if class_counts["train"][cname] < 100
    ]

    report_lines = [
        "# PPE Dataset Preparation Report",
        "",
        f"- Seed: `{seed}`",
        f"- Output Directory: `{output_dir}`",
        f"- Total Scanned Images: `{stats['total_scanned_images']}`",
        f"- Unique Kept Images: `{stats['kept_images']}`",
        f"- Duplicates Skipped: `{stats['duplicate_images_skipped']}`",
        f"- Corrupt Images Skipped: `{stats['corrupt_images_skipped']}`",
        f"- Background Images (empty/no mapped boxes): `{stats['background_images']}`",
        f"- Dropped Boxes: unmapped=`{stats['unmapped_boxes']}`, degenerate=`{stats['degenerate_boxes']}`, "
        f"out_of_range=`{stats['out_of_range_boxes']}`, unknown_id=`{stats['unknown_class_ids']}`, invalid_lines=`{stats['invalid_lines']}`",
        "",
        "## Source Datasets & Licenses",
        "| Dataset | License | Mapping | Notes |",
        "|---|---|---|---|",
    ]
    for rec in dataset_records:
        report_lines.append(f"| {rec['name']} | {rec['license']} | `{rec['mapping']}` | {rec['notes']} |")

    report_lines.extend([
        "",
        "## Split Image Counts",
        f"- `train`: `{split_images['train']}`",
        f"- `val`: `{split_images['val']}`",
        f"- `test`: `{split_images['test']}`",
        "",
        "## Per-Class Instance Counts",
        "| Class | ID | Train | Val | Test | Total |",
        "|---|---:|---:|---:|---:|---:|",
    ])
    for idx, cname in enumerate(target_classes):
        tr = class_counts["train"][cname]
        va = class_counts["val"][cname]
        te = class_counts["test"][cname]
        report_lines.append(f"| `{cname}` | {idx} | {tr} | {va} | {te} | {tr + va + te} |")

    report_lines.append("")
    if low_train_warnings:
        report_lines.append("## Class Balance Warnings")
        report_lines.extend([f"- {w}" for w in low_train_warnings])
    else:
        report_lines.append("## Class Balance Warnings")
        report_lines.append("- None (all classes have >= 100 train instances).")

    (output_dir / "dataset_report.md").write_text("\n".join(report_lines) + "\n", encoding="utf-8")
    return {
        "stats": stats,
        "split_images": split_images,
        "class_counts": class_counts,
        "target_classes": target_classes,
        "low_train_warnings": low_train_warnings,
    }


def main() -> int:
    root = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description="Prepare merged YOLO dataset for CoalMineVR PPE detector.")
    parser.add_argument("--source", action="append", required=True, help="Path to source YOLO dataset directory.")
    parser.add_argument("--mapping", action="append", required=True, help="Path to mapping YAML corresponding to each --source.")
    parser.add_argument("--output", default=str(root / "datasets" / "ppe_merged"), help="Merged output directory.")
    parser.add_argument("--target-classes", default=str(root / "config" / "target_classes.yaml"), help="Target classes YAML.")
    parser.add_argument("--seed", type=int, default=42, help="Deterministic split seed.")
    parser.add_argument("--include-negatives", action="store_true", help="Include optional negative_classes.")
    args = parser.parse_args()

    if len(args.source) != len(args.mapping):
        raise SystemExit("ERROR: Provide one --mapping for each --source.")

    pairs = [(Path(s), Path(m)) for s, m in zip(args.source, args.mapping)]
    summary = prepare_datasets(
        sources=pairs,
        output_dir=Path(args.output),
        target_classes_path=Path(args.target_classes),
        seed=args.seed,
        include_negatives=args.include_negatives,
    )
    print(f"[OK] Dataset prepared at {args.output}: {summary['split_images']}")
    for warn in summary["low_train_warnings"]:
        print(warn)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
