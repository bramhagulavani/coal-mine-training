"""Pytest suite for dataset mapping, validation, deduplication, deterministic splits, and reporting."""
import importlib.util
from pathlib import Path

from make_synthetic_dataset import generate_synthetic_dataset

ROOT = Path(__file__).resolve().parent.parent
PREP_SCRIPT = ROOT / "scripts" / "01_prepare_dataset.py"


def load_prepare_module():
    spec = importlib.util.spec_from_file_location("prepare_dataset", str(PREP_SCRIPT))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def test_prepare_dataset_deterministic_dedup_and_validation(tmp_path: Path):
    prep = load_prepare_module()
    src_dir = generate_synthetic_dataset(tmp_path / "raw_ds", num_images=30, seed=7, duplicate_first=True)
    out_a = tmp_path / "merged_a"
    out_b = tmp_path / "merged_b"

    res_a = prep.prepare_datasets(
        sources=[(src_dir, ROOT / "config" / "mappings" / "sh17.yaml")],
        output_dir=out_a,
        target_classes_path=ROOT / "config" / "target_classes.yaml",
        seed=42,
        include_negatives=False,
    )
    res_b = prep.prepare_datasets(
        sources=[(src_dir, ROOT / "config" / "mappings" / "sh17.yaml")],
        output_dir=out_b,
        target_classes_path=ROOT / "config" / "target_classes.yaml",
        seed=42,
        include_negatives=False,
    )

    assert res_a["stats"]["total_scanned_images"] == 30
    assert res_a["stats"]["duplicate_images_skipped"] == 1
    assert res_a["stats"]["kept_images"] == 29
    assert res_a["stats"]["degenerate_boxes"] >= 1
    assert res_a["stats"]["unmapped_boxes"] >= 1
    assert res_a["split_images"] == res_b["split_images"]
    assert res_a["class_counts"] == res_b["class_counts"]
    assert (out_a / "data.yaml").exists()
    report_text = (out_a / "dataset_report.md").read_text(encoding="utf-8")
    assert "SH17" in report_text
    assert "CC BY-NC-SA 4.0" in report_text
    assert "WARNING:" in report_text


def test_invalid_labels_rejected(tmp_path: Path):
    prep = load_prepare_module()
    src_dir = generate_synthetic_dataset(tmp_path / "raw_bad", num_images=5, seed=99)
    # Inject out-of-range and unknown class id into label 0
    bad_lbl = src_dir / "labels" / "syn_000.txt"
    bad_lbl.write_text("0 1.25 0.5 0.2 0.2\n99 0.5 0.5 0.2 0.2\n0 0.5 0.5 0.4 0.6\n", encoding="utf-8")

    res = prep.prepare_datasets(
        sources=[(src_dir, ROOT / "config" / "mappings" / "sh17.yaml")],
        output_dir=tmp_path / "merged_bad",
        target_classes_path=ROOT / "config" / "target_classes.yaml",
        seed=42,
    )
    assert res["stats"]["out_of_range_boxes"] == 1
    assert res["stats"]["unknown_class_ids"] == 1
    assert res["stats"]["kept_images"] == 5
