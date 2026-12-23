"""Environment diagnostic check for CoalMineVR PPE detector pipeline."""
import inspect
import platform
import sys

OFFICIAL_PYTORCH_URL = "https://pytorch.org/get-started/locally/"
CUDA_INSTALL_CMD_130 = "pip install torch torchvision --index-url https://download.pytorch.org/whl/cu130"
CUDA_INSTALL_CMD_128 = "pip install torch torchvision --index-url https://download.pytorch.org/whl/cu128"


def check_package(name: str):
    try:
        mod = __import__(name)
        return mod, getattr(mod, "__version__", "unknown")
    except Exception as exc:
        return None, f"NOT INSTALLED ({exc})"


def main() -> int:
    print("=== CoalMineVR PPE Detector Environment Check ===")
    print(f"Python executable : {sys.executable}")
    print(f"Python version    : {sys.version.split()[0]} ({platform.platform()})")

    torch_mod, torch_ver = check_package("torch")
    print(f"PyTorch           : {torch_ver}")

    cuda_ok = False
    is_cpu_wheel = False
    if torch_mod is not None:
        cuda_ok = bool(torch_mod.cuda.is_available())
        is_cpu_wheel = "+cpu" in str(torch_ver).lower()
        print(f"CUDA available    : {cuda_ok}")
        print(f"CUDA runtime ver  : {getattr(torch_mod.version, 'cuda', None)}")
        if cuda_ok:
            count = torch_mod.cuda.device_count()
            print(f"GPU count         : {count}")
            for idx in range(count):
                props = torch_mod.cuda.get_device_properties(idx)
                vram_gb = props.total_memory / (1024 ** 3)
                print(f"  GPU[{idx}]         : {torch_mod.cuda.get_device_name(idx)} ({vram_gb:.2f} GB VRAM)")
    else:
        print("CUDA available    : False (torch missing)")

    ultra_mod, ultra_ver = check_package("ultralytics")
    onnx_mod, onnx_ver = check_package("onnx")
    ort_mod, ort_ver = check_package("onnxruntime")
    _, yaml_ver = check_package("yaml")
    _, pil_ver = check_package("PIL")

    print(f"Ultralytics       : {ultra_ver}")
    print(f"ONNX              : {onnx_ver}")
    print(f"ONNX Runtime      : {ort_ver}")
    if ort_mod is not None:
        print(f"ORT providers     : {ort_mod.get_available_providers()}")
    print(f"PyYAML            : {yaml_ver}")
    print(f"Pillow            : {pil_ver}")

    if ultra_mod is not None:
        try:
            yolo_cls = ultra_mod.YOLO
            print(f"Ultralytics YOLO  : {yolo_cls.__name__} loaded cleanly")
        except Exception as exc:
            print(f"Ultralytics check : WARNING ({exc})")

    if torch_mod is None or not cuda_ok or is_cpu_wheel:
        print("")
        print("[WARNING] CPU-only PyTorch detected or CUDA unavailable.")
        print("CPU training is very slow; install the CUDA wheel for local GPU training or use the Colab section of README.md.")
        print(f"Verify latest selector at: {OFFICIAL_PYTORCH_URL}")
        print("Official Windows CUDA wheel commands:")
        print(f"  {CUDA_INSTALL_CMD_130}")
        print(f"  (or CUDA 12.8) {CUDA_INSTALL_CMD_128}")
        return 1 if torch_mod is None else 0

    print("")
    print("[OK] CUDA GPU environment ready for local training.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
