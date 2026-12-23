"""Pytest suite for dataset mapping, validation, deduplication, deterministic splits, small boxes, and zero-instance JSON safety."""
import importlib.util
import json
from pathlib import Path

from PIL import Image
import yaml

from make_synthetic_dataset import generate_synthetic_dataset

ROOT = Path(__file__).resolve().parent.parent
PREP_SCRIPT = ROOT / "scripts" / "01_prepare_dataset.py"
EVAL_SCRIPT = ROOT / "scripts" / "03_evaluate.py"
EXPORT_SCRIPT = ROOT / "scripts" / "04_export_onnx.py"


def load_module(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, str(path))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def test_prepare_dataset_deterministic_dedup_and_validation(tmp_path: Path):
    prep = load_module("prepare_dataset", PREP_SCRIPT)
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
    assert "Min Side Threshold (px): `2`" in report_text
    assert "Source Class Breakdown" in report_text
    assert "Mapped Target Class Drop Summary" in report_text


def test_invalid_labels_rejected(tmp_path: Path):
    prep = load_module("prepare_dataset", PREP_SCRIPT)
    src_dir = generate_synthetic_dataset(tmp_path / "raw_bad", num_images=5, seed=99)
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


def test_small_valid_boxes_kept_and_unmapped_excluded_from_degenerate(tmp_path: Path):
    """3x3 px box at 640x480 (~0.003% area) must be KEPT; 1x3 px (<2 px) dropped; tiny unmapped excluded from degenerate."""
    prep = load_module("prepare_dataset", PREP_SCRIPT)
    raw = tmp_path / "small_ds"
    (raw / "images").mkdir(parents=True)
    (raw / "labels").mkdir(parents=True)
    with (raw / "data.yaml").open("w", encoding="utf-8") as fh:
        yaml.safe_dump({"names": ["helmet", "gloves", "forklift"]}, fh, sort_keys=False)

    Image.new("RGB", (640, 480), (100, 120, 140)).save(raw / "images" / "sample.png")
    # Line 1: helmet 3x3 px at 640x480 (w=3/640, h=3/480) -> KEPT
    # Line 2: gloves 1x3 px at 640x480 (w=1/640 < 2 px) -> DROPPED degenerate_too_small
    # Line 3: forklift (unmapped) 1x1 px -> DROPPED unmapped ONLY, NOT degenerate
    # Line 4: gloves w=0 -> DROPPED degenerate_non_positive
    (raw / "labels" / "sample.txt").write_text(
        f"0 0.5 0.5 {3.0 / 640.0:.6f} {3.0 / 480.0:.6f}\n"
        f"1 0.4 0.4 {1.0 / 640.0:.6f} {3.0 / 480.0:.6f}\n"
        f"2 0.2 0.2 {1.0 / 640.0:.6f} {1.0 / 480.0:.6f}\n"
        f"1 0.3 0.3 0.0 0.1\n",
        encoding="utf-8",
    )

    out = tmp_path / "merged_small"
    res = prep.prepare_datasets(
        sources=[(raw, ROOT / "config" / "mappings" / "construction_ppe.yaml")],
        output_dir=out,
        target_classes_path=ROOT / "config" / "target_classes.yaml",
        seed=42,
        min_side_px=2.0,
    )

    assert res["stats"]["unmapped_boxes"] == 1
    assert res["stats"]["degenerate_too_small"] == 1
    assert res["stats"]["degenerate_non_positive"] == 1
    assert res["stats"]["degenerate_boxes"] == 2
    assert res["source_class_stats"]["forklift"]["unmapped"] == 1
    assert res["source_class_stats"]["forklift"]["degenerate_too_small"] == 0
    assert res["mapped_class_stats"]["helmet"]["kept"] == 1
    assert res["mapped_class_stats"]["gloves"]["degenerate_too_small"] == 1
    assert res["mapped_class_stats"]["gloves"]["degenerate_non_positive"] == 1


def test_zero_instance_classes_json_safety_and_threshold_one():
    ev = load_module("evaluate_mod", EVAL_SCRIPT)
    exp = load_module("export_mod", EXPORT_SCRIPT)

    names = {0: "person", 1: "helmet", 2: "ear_protection", 3: "face_mask"}
    # Simulate NaN/Inf from Ultralytics when ear_protection & face_mask have 0 test instances
    p_arr = [0.91, float("nan"), float("inf"), float("nan")]
    r_arr = [0.88, 0.75, 0.0, float("nan")]
    ap50_arr = [0.90, 0.80, float("nan"), float("nan")]
    ap_arr = [0.65, 0.55, float("nan"), float("nan")]
    nt_per_class = [200, 120, 0, 0]
    raw_thresh = {"person": 0.42, "helmet": 0.38, "ear_protection": float("nan"), "face_mask": 0.40}

    rows, final_thresh = ev.build_evaluation_payload(
        names=names,
        ap_class_idx=[0, 1, 2, 3],
        p_arr=p_arr,
        r_arr=r_arr,
        ap50_arr=ap50_arr,
        ap_arr=ap_arr,
        nt_per_class=nt_per_class,
        raw_thresholds=raw_thresh,
    )

    # Enforces strict JSON (no NaN/Infinity allowed)
    dumped_metrics = json.dumps({"classes": rows}, allow_nan=False)
    dumped_thresh = json.dumps(final_thresh, allow_nan=False)
    assert "NaN" not in dumped_metrics and "Infinity" not in dumped_metrics
    assert "NaN" not in dumped_thresh

    by_name = {r["className"]: r for r in rows}
    for z in ("ear_protection", "face_mask"):
        assert by_name[z]["instances"] == 0
        assert by_name[z]["reliable"] is False
        assert by_name[z]["precision"] == 0.0
        assert by_name[z]["recall"] == 0.0
        assert by_name[z]["mAP50"] == 0.0
        assert by_name[z]["mAP50_95"] == 0.0
        assert by_name[z]["optimalThreshold"] == 1.0
        assert final_thresh[z] == 1.0

    # Ensure 04_export_onnx builds finite threshold entries with 1.0 for 0-instance classes
    entries = exp.build_threshold_entries(
        ["person", "helmet", "ear_protection", "face_mask"],
        final_thresh,
        zero_instance_classes={"ear_protection", "face_mask"},
    )
    dumped_info = json.dumps({"thresholds": entries}, allow_nan=False)
    parsed = json.loads(dumped_info)["thresholds"]
    t_map = {e["className"]: e["value"] for e in parsed}
    assert t_map["ear_protection"] == 1.0
    assert t_map["face_mask"] == 1.0
    assert t_map["helmet"] == 0.38
