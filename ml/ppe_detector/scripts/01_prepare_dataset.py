"""Prepare, validate, deduplicate, remap, and split YOLO datasets into datasets/ppe_merged."""
import argparse
import hashlib
import math
import shutil
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import yaml
from PIL import Image

IMAGE_EXTENSIONS = {".jpg", ".jpeg", ".png", ".bmp", ".webp"}
DEFAULT_MIN_SIDE_PX = 2.0  # Drop boxes with original-image width or height < min_side_px
COORD_EPS = 0.001          # Reject coordinates strictly outside [-0.001, 1.001]

DROP_REASONS_ALL = (
    "unmapped",
    "degenerate_too_small",
    "degenerate_non_positive",
    "out_of_range",
    "invalid_numbers",
)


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


def _inc_nested(bucket: Dict[str, Dict[str, int]], key: str, reason: str) -> None:
    if key not in bucket:
        bucket[key] = {r: 0 for r in DROP_REASONS_ALL}
        bucket[key]["kept"] = 0
    if reason not in bucket[key]:
        bucket[key][reason] = 0
    bucket[key][reason] += 1


def sanitize_and_remap_labels(
    label_path: Optional[Path],
    img_width: int,
    img_height: int,
    min_side_px: float,
    source_names: Dict[int, str],
    src_to_target: Dict[str, str],
    target_to_idx: Dict[str, int],
    stats: dict,
    source_class_stats: Dict[str, Dict[str, int]],
    mapped_class_stats: Dict[str, Dict[str, int]],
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
    for raw_line in raw_text.splitlines():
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
            stats["invalid_numbers"] += 1
            stats["invalid_lines"] += 1
            continue

        if src_id not in source_names:
            stats["unknown_class_ids"] += 1
            continue

        src_name = source_names[src_id]
        tgt_name = src_to_target.get(src_name)

        # Count intentional unmapped classes BEFORE degenerate checks so ignored classes
        # (for example forklift or no_*) never inflate degenerate drop counts.
        if tgt_name is None or tgt_name not in target_to_idx:
            stats["unmapped_boxes"] += 1
            _inc_nested(source_class_stats, src_name, "unmapped")
            continue

        if not (math.isfinite(cx) and math.isfinite(cy) and math.isfinite(w) and math.isfinite(h)):
            stats["invalid_numbers"] += 1
            _inc_nested(source_class_stats, src_name, "invalid_numbers")
            _inc_nested(mapped_class_stats, tgt_name, "invalid_numbers")
            continue

        if w <= 0.0 or h <= 0.0:
            stats["degenerate_non_positive"] += 1
            stats["degenerate_boxes"] += 1
            _inc_nested(source_class_stats, src_name, "degenerate_non_positive")
            _inc_nested(mapped_class_stats, tgt_name, "degenerate_non_positive")
            continue

        if (
            cx < -COORD_EPS or cx > 1.0 + COORD_EPS or
            cy < -COORD_EPS or cy > 1.0 + COORD_EPS or
            w > 1.0 + COORD_EPS or h > 1.0 + COORD_EPS
        ):
            stats["out_of_range_boxes"] += 1
            _inc_nested(source_class_stats, src_name, "out_of_range")
            _inc_nested(mapped_class_stats, tgt_name, "out_of_range")
            continue

        cx = min(1.0, max(0.0, cx))
        cy = min(1.0, max(0.0, cy))
        w = min(1.0, max(0.0, w))
        h = min(1.0, max(0.0, h))

        px_w = w * img_width
        px_h = h * img_height
        if px_w < min_side_px or px_h < min_side_px:
            stats["degenerate_too_small"] += 1
            stats["degenerate_boxes"] += 1
            _inc_nested(source_class_stats, src_name, "degenerate_too_small")
            _inc_nested(mapped_class_stats, tgt_name, "degenerate_too_small")
            continue

        tgt_id = target_to_idx[tgt_name]
        remapped.append(f"{tgt_id} {cx:.6f} {cy:.6f} {w:.6f} {h:.6f}")
        _inc_nested(source_class_stats, src_name, "kept")
        _inc_nested(mapped_class_stats, tgt_name, "kept")

    return remapped, len(remapped) == 0


def prepare_datasets(
    sources: List[Tuple[Path, Path]],
    output_dir: Path,
    target_classes_path: Path,
    seed: int = 42,
    include_negatives: bool = False,
    min_side_px: float = DEFAULT_MIN_SIDE_PX,
    overwrite: bool = False,
) -> dict:
    if not sources:
        raise ValueError("At least one (dataset_dir, mapping_yaml) source pair is required.")
    if min_side_px < 0.0:
        raise ValueError("--min-side-px must be >= 0.")

    target_classes = load_target_classes(target_classes_path, include_negatives)
    target_to_idx = {name: idx for idx, name in enumerate(target_classes)}

    if output_dir.exists():
        if any(output_dir.iterdir()):
            if not overwrite:
                raise FileExistsError(
                    f"Output directory '{output_dir}' already exists and is non-empty. Pass --overwrite to replace it."
                )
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
        "invalid_numbers": 0,
        "unknown_class_ids": 0,
        "out_of_range_boxes": 0,
        "degenerate_boxes": 0,
        "degenerate_too_small": 0,
        "degenerate_non_positive": 0,
        "unmapped_boxes": 0,
    }
    source_class_stats: Dict[str, Dict[str, int]] = {}
    mapped_class_stats: Dict[str, Dict[str, int]] = {
        cname: {**{r: 0 for r in DROP_REASONS_ALL}, "kept": 0}
        for cname in target_classes
    }
    dataset_records = []

    for src_dir, map_path in sources:
        data_yaml_path = src_dir / "data.yaml"
        if not data_yaml_path.exists():
            raise FileNotFoundError(f"Missing data.yaml in dataset folder: {src_dir}")

        src_data_yaml = load_yaml(data_yaml_path)
        src_names = parse_source_names(src_data_yaml)
        for sname in src_names.values():
            if sname not in source_class_stats:
                source_class_stats[sname] = {**{r: 0 for r in DROP_REASONS_ALL}, "kept": 0}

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
                    img_w, img_h = im.size
                    im.verify()
            except Exception:
                stats["corrupt_images_skipped"] += 1
                continue

            if img_w <= 0 or img_h <= 0:
                stats["corrupt_images_skipped"] += 1
                continue

            content_hash = sha256_file(img_path)
            if content_hash in seen_hashes:
                stats["duplicate_images_skipped"] += 1
                continue
            seen_hashes[content_hash] = str(img_path)

            lines, _ = sanitize_and_remap_labels(
                lbl_path,
                img_w,
                img_h,
                min_side_px,
                src_names,
                src_to_target,
                target_to_idx,
                stats,
                source_class_stats,
                mapped_class_stats,
            )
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

    min_side_display = int(min_side_px) if float(min_side_px).is_integer() else min_side_px
    report_lines = [
        "# PPE Dataset Preparation Report",
        "",
        f"- Seed: `{seed}`",
        f"- Min Side Threshold (px): `{min_side_display}` (drops boxes with width or height `< {min_side_display} px` in original image resolution, or normalized width/height `<= 0`)",
        f"- Output Directory: `{output_dir}`",
        f"- Total Scanned Images: `{stats['total_scanned_images']}`",
        f"- Unique Kept Images: `{stats['kept_images']}`",
        f"- Duplicates Skipped: `{stats['duplicate_images_skipped']}`",
        f"- Corrupt Images Skipped: `{stats['corrupt_images_skipped']}`",
        f"- Background Images (empty/no mapped boxes): `{stats['background_images']}`",
        f"- Dropped Boxes (Mapped): degenerate_total=`{stats['degenerate_boxes']}` "
        f"(too_small=`{stats['degenerate_too_small']}`, non_positive=`{stats['degenerate_non_positive']}`), "
        f"out_of_range=`{stats['out_of_range_boxes']}`, invalid_numbers=`{stats['invalid_numbers']}`",
        f"- Dropped Boxes (Other): unmapped=`{stats['unmapped_boxes']}`, unknown_id=`{stats['unknown_class_ids']}`, invalid_lines=`{stats['invalid_lines']}`",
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

    report_lines.extend([
        "",
        "## Source Class Breakdown (Kept vs Dropped by Reason)",
        "| Source Class | Kept | Unmapped | Degenerate (<min-side-px) | Non-Positive (<=0) | Out of Range | Invalid Numbers |",
        "|---|---:|---:|---:|---:|---:|---:|",
    ])
    for sname in sorted(source_class_stats.keys()):
        sc = source_class_stats[sname]
        report_lines.append(
            f"| `{sname}` | {sc.get('kept', 0)} | {sc.get('unmapped', 0)} | {sc.get('degenerate_too_small', 0)} | "
            f"{sc.get('degenerate_non_positive', 0)} | {sc.get('out_of_range', 0)} | {sc.get('invalid_numbers', 0)} |"
        )

    report_lines.extend([
        "",
        "## Mapped Target Class Drop Summary",
        "| Target Class | Kept | Degenerate (<min-side-px) | Non-Positive (<=0) | Out of Range | Invalid Numbers |",
        "|---|---:|---:|---:|---:|---:|",
    ])
    for cname in target_classes:
        mc = mapped_class_stats[cname]
        report_lines.append(
            f"| `{cname}` | {mc.get('kept', 0)} | {mc.get('degenerate_too_small', 0)} | "
            f"{mc.get('degenerate_non_positive', 0)} | {mc.get('out_of_range', 0)} | {mc.get('invalid_numbers', 0)} |"
        )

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
        "source_class_stats": source_class_stats,
        "mapped_class_stats": mapped_class_stats,
        "target_classes": target_classes,
        "low_train_warnings": low_train_warnings,
        "min_side_px": min_side_px,
    }


def main() -> int:
    root = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description="Prepare merged YOLO dataset for CoalMineVR PPE detector.")
    parser.add_argument("--source", action="append", required=True, help="Path to source YOLO dataset directory.")
    parser.add_argument("--mapping", action="append", required=True, help="Path to mapping YAML corresponding to each --source.")
    parser.add_argument("--output", default=str(root / "datasets" / "ppe_merged"), help="Merged output directory.")
    parser.add_argument("--target-classes", default=str(root / "config" / "target_classes.yaml"), help="Target classes YAML.")
    parser.add_argument("--seed", type=int, default=42, help="Deterministic split seed.")
    parser.add_argument("--min-side-px", type=float, default=DEFAULT_MIN_SIDE_PX, help="Minimum box width/height in original pixels (default 2).")
    parser.add_argument("--include-negatives", action="store_true", help="Include optional negative_classes.")
    parser.add_argument("--overwrite", action="store_true", help="Overwrite existing non-empty output directory.")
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
        min_side_px=args.min_side_px,
        overwrite=args.overwrite,
    )
    print(f"[OK] Dataset prepared at {args.output} (min_side_px={args.min_side_px}): {summary['split_images']}")
    for warn in summary["low_train_warnings"]:
        print(warn)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
