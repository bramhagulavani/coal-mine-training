param(
    [Parameter(Mandatory=$true)][string[]]$Source,
    [Parameter(Mandatory=$true)][string[]]$Mapping,
    [string]$Model = "yolo11n.pt",
    [int]$ImgSz = 640,
    [int]$Epochs = 100
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Py = Join-Path $Root ".venv\Scripts\python.exe"
if (-not (Test-Path $Py)) {
    throw "Venv python missing at $Py. Create with: py -3.12 -m venv ml/ppe_detector/.venv"
}

& $Py (Join-Path $PSScriptRoot "00_check_env.py")
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$prepArgs = @()
for ($i = 0; $i -lt $Source.Length; $i++) {
    $prepArgs += "--source", $Source[$i], "--mapping", $Mapping[$i]
}
& $Py (Join-Path $PSScriptRoot "01_prepare_dataset.py") @prepArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& $Py (Join-Path $PSScriptRoot "02_train.py") --model $Model --imgsz $ImgSz --epochs $Epochs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& $Py (Join-Path $PSScriptRoot "03_evaluate.py") --imgsz $ImgSz
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& $Py (Join-Path $PSScriptRoot "04_export_onnx.py") --imgsz $ImgSz
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[OK] Pipeline finished. Run 06_install_to_unity.py next."
