param(
    [string]$Python = "python",
    # インストーラーから呼ぶとき用。失敗してもウィンドウをすぐ閉じず、理由を読めるようにする。
    [switch]$PauseOnError
)

$ErrorActionPreference = "Stop"

try {
    # onnxruntime も明示して入れる。OCRDesk は ONNX Runtime で推論するが、RapidOCR 3.10 は
    # onnxruntime を依存として宣言しておらず、rapidocr だけ入れると check で
    # "onnxruntime is not installed." になる。
    & $Python -m pip install "rapidocr>=3.9.0,<4" onnxruntime
    if ($LASTEXITCODE -ne 0) {
        throw "RapidOCR installation failed (exit code $LASTEXITCODE)."
    }

    $rapidOcrCommand = & $Python -c "import os,sysconfig; print(os.path.join(sysconfig.get_path('scripts'), 'rapidocr.exe'))"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $rapidOcrCommand)) {
        throw "rapidocr.exe was not found."
    }

    & $rapidOcrCommand check
    if ($LASTEXITCODE -ne 0) {
        throw "RapidOCR model check failed (exit code $LASTEXITCODE)."
    }

    Write-Host "PP-OCRv6 Small is ready."
}
catch {
    if (-not $PauseOnError) { throw }
    Write-Host ""
    # Windows の表示言語が日本語なら日本語、それ以外は英語で表示する（OCRDesk 本体と同じ）。
    if ($PSUICulture -like "ja*") {
        Write-Host "PP-OCRv6 Small を導入できませんでした: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host "Python 3 とインターネット接続が必要です。OCRDesk は Windows OCR でも使えます（ツールバーの「エンジン」で切り替え）。"
        Read-Host "Enter キーで閉じます"
    }
    else {
        Write-Host "Could not install PP-OCRv6 Small: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host "Python 3 and an internet connection are required. OCRDesk also works with Windows OCR (switch it with Engine on the toolbar)."
        Read-Host "Press Enter to close"
    }
    exit 1
}
