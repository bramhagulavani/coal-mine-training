"""Create a tiny synthetic YOLO dataset for testing 01_prepare_dataset.py and smoke tests."""
import random
from pathlib import Path

from PIL import Image, ImageDraw
import yaml


def generate_synthetic_dataset(out_dir: Path, num_images: int = 30, seed: int = 123, duplicate_first: bool = False) -> Path:
    rng = random.Random(seed)
    images_dir = out_dir / "images"
    labels_dir = out_dir / "labels"
    images_dir.mkdir(parents=True, exist_ok=True)
    labels_dir.mkdir(parents=True, exist_ok=True)

    # Source classes matching sh17 subset + an unmapped class 'tool'
    source_names = ["person", "helmet", "safety-vest", "gloves", "shoes", "tool"]
    with (out_dir / "data.yaml").open("w", encoding="utf-8") as fh:
        yaml.safe_dump({"path": str(out_dir), "names": source_names}, fh, sort_keys=False)

    first_img_bytes = None
    for i in range(num_images):
        w, h = 320, 240
        bg = (rng.randint(20, 200), rng.randint(20, 200), rng.randint(20, 200))
        img = Image.new("RGB", (w, h), bg)
        draw = ImageDraw.Draw(img)

        lines = []
        if i == num_images - 1:
            # One background image with no boxes
            pass
        else:
            # Person box + helmet + vest + unmapped tool + one degenerate tiny box on i==0
            cx, cy, bw, bh = 0.5, 0.55, 0.35, 0.70
            draw.rectangle([w * (cx - bw / 2), h * (cy - bh / 2), w * (cx + bw / 2), h * (cy + bh / 2)], outline=(255, 255, 255), width=2)
            lines.append(f"0 {cx:.6f} {cy:.6f} {bw:.6f} {bh:.6f}")

            if i % 2 == 0:
                lines.append("1 0.500000 0.250000 0.140000 0.120000")
            if i % 3 == 0:
                lines.append("2 0.500000 0.450000 0.240000 0.250000")
            if i % 4 == 0:
                lines.append("5 0.150000 0.800000 0.100000 0.100000")  # unmapped 'tool'
            if i == 1:
                lines.append("1 0.200000 0.200000 0.003000 0.004000")  # < 2 px at 320x240 (0.96x0.96 px) -> degenerate
            if i == 3:
                lines.append("5 0.100000 0.100000 0.002000 0.002000")  # tiny unmapped 'tool' -> must count as unmapped only

        img_path = images_dir / f"syn_{i:03d}.png"
        if duplicate_first and i == 2 and first_img_bytes is not None:
            img_path.write_bytes(first_img_bytes)
        else:
            img.save(img_path)
            if i == 0:
                first_img_bytes = img_path.read_bytes()

        (labels_dir / f"syn_{i:03d}.txt").write_text("\n".join(lines) + ("\n" if lines else ""), encoding="utf-8")

    return out_dir
