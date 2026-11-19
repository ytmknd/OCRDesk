# OCRDesk

OCRDesk is a Windows desktop app that turns PNG and JPEG images and PDF documents into text with OCR (C# / WinForms / .NET 10). It can use two OCR engines: PP-OCRv6 Small and Windows OCR. The engine code is in `src\OCRDesk\Engine`.

## Language

OCRDesk shows its user interface and messages in Japanese when the Windows display language is Japanese, and in English otherwise. This applies to the GUI, the command-line output, and error messages. The installer and the PP-OCRv6 Small setup script follow the same rule.

To override the language (for example, for testing), set the environment variable `OCRDESK_LANG` to `ja` or `en`.

All messages are defined in `src\OCRDesk\Strings.cs`, with the English and Japanese text side by side.

## Requirements

- Windows 11 (x64)
- .NET 10 SDK (for building only; the published app and the installer bundle the runtime)
- Optional: Python 3.11–3.14 with RapidOCR 3.9 or later, to use PP-OCRv6 Small (see [Engines](#engines))

## Build and run

```powershell
dotnet build -c Release
src\OCRDesk\bin\Release\net10.0-windows10.0.26100.0\OCRDesk.exe
```

## Usage

- Add files with **Open…** (開く…, Ctrl+O), or drag and drop files or folders onto the window. You can add several files at once.
- Choose the engine and the PDF resolution (150 / 200 / 300 dpi), then click **Run OCR** (OCR 実行, F5). Progress is shown page by page, and **Cancel** (中止) stops the run.
- The result is editable. **Copy** (コピー) copies the selection, or everything if nothing is selected. **Save…** (保存…, Ctrl+S) saves it as UTF-8 text. Double-click a file in the list to jump to its part of the result.
- When every file has been processed, the button becomes **Run again** (再実行). It reads the selected files again with the current settings, or all files if none are selected.

## Engines

| Engine | Notes |
| --- | --- |
| PP-OCRv6 Small | More accurate. Needs Python and RapidOCR; install them with `scripts\install-ppocrv6-small.ps1`. Python starts and loads the models once per page, so each page takes about 5–25 seconds. |
| Windows OCR | Works without extra installation and takes about 1 second per page. It misreads small text and symbols more often. |

To install PP-OCRv6 Small:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\install-ppocrv6-small.ps1
```

If PP-OCRv6 Small is not available, OCRDesk selects Windows OCR automatically.

### How PP-OCRv6 Small is run

- `Engine\Scripts\ppocrv6_small.py` runs RapidOCR with the ONNX Runtime backend.
- The text-line orientation classifier (`Global.use_cls`) is disabled. It sometimes judged horizontal Japanese lines to be upside down, which produced misreadings such as "：0" or "●".
- The script accepts several `--input` / `--output` pairs and loads the models only once for all of them.

### Tall images (such as full-page screenshots)

Before recognition, RapidOCR shrinks images so that the long side is at most 2000 px. A full-page screenshot of a web form (for example 1280×6000 px) would shrink the text to a few pixels and become unreadable.

To avoid this, OCRDesk splits pages taller than 2400 px into strips 1600 px high that overlap by 240 px. It reads each strip, maps the lines back to page coordinates, and drops lines that appear twice in an overlap.

- With PP-OCRv6 Small, all strips of a page are read in a single Python run.
- With Windows OCR, each strip is enlarged 2× first, which reduces misreadings of small text.

### PDF

PDF pages are rendered to images with `Windows.Data.Pdf` and then read with OCR. Text embedded in the PDF is not used. Password-protected PDFs cannot be opened.

## Settings

Settings are stored in `%APPDATA%\OCRDesk\config.json`, which is created on first start.

- Set the Python path with **Settings…** (設定…) at the right end of the toolbar. **Check** (確認) tests whether RapidOCR is available in that Python. Leave it as `python` to use the Python on `PATH`.
- The selected engine and PDF resolution are saved automatically and restored on the next start.
- To change other settings, such as OCR languages (`ocrLanguages`) or replacement rules (`replacements`), edit config.json directly.
- If config.json cannot be read, OCRDesk starts with default settings and does not save settings, so the broken file is not overwritten.
- When OCRDesk falls back to Windows OCR because PP-OCRv6 Small is not available, that choice is not saved.

## Command line

```powershell
OCRDesk.exe --cli [--engine windows|ppocrv6-small] [--dpi 200] [--out result.txt] <file>...
```

Exit codes:

| Code | Meaning |
| --- | --- |
| 0 | Success |
| 1 | No text found |
| 3 | Invalid arguments |
| 4 | At least one page failed |

When `--dpi` is omitted, the PDF resolution from the settings is used. If you pass only files, without any option that starts with `--` (for example by dropping files onto the exe), the GUI opens with those files loaded.

OCRDesk.exe is built as a GUI application. When you start it directly from cmd or PowerShell, the prompt returns before it finishes. Write the result to a file with `--out`. When you need the exit code, wait for the process: use `start /wait OCRDesk.exe --cli ...` in cmd or `Start-Process -Wait -PassThru` in PowerShell.

## Publish

```powershell
dotnet publish src\OCRDesk\OCRDesk.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o artifacts\publish\OCRDesk
```

`artifacts\publish\OCRDesk\OCRDesk.exe` (about 57 MB) is all you need to distribute. It runs on PCs without .NET installed. To use PP-OCRv6 Small, the target PC also needs Python and RapidOCR.

## Installer

Install Inno Setup 7, including its Japanese language file, and run:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
```

The script:

1. Publishes a self-contained build (not single-file) to `artifacts\publish\installer`.
2. Adds the license files of the bundled .NET runtime.
3. Compiles `installer\OCRDesk.iss`.

The installer is written to `artifacts\installer\OCRDesk-Setup-<version>.exe` (about 40 MB). The version comes from `<Version>` in `src\OCRDesk\OCRDesk.csproj`. If Inno Setup is not found automatically, pass the path with `-Iscc <path to ISCC.exe>`.

The build needs about 300 MB of free space on the drive that holds the repository.

The installer:

- Installs for the current user only (no administrator rights needed; the default location is `%LOCALAPPDATA%\Programs\OCRDesk`) and adds a Start menu shortcut.
- Offers optional tasks: a desktop shortcut, an OCRDesk entry in the Explorer **Send to** menu (on by default), and installing PP-OCRv6 Small (needs Python 3 and an internet connection).
- Keeps the settings (`%APPDATA%\OCRDesk\config.json`) when the app is uninstalled.

## License

OCRDesk is licensed under the [MIT License](LICENSE).

The installer and the published app bundle the .NET runtime, which comes with its own license files (see `installer\licenses\THIRD-PARTY-NOTICES.txt`). PP-OCRv6 Small, RapidOCR, and their models are not bundled; they are installed separately and are covered by their own licenses.
