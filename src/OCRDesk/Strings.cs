using System.Globalization;

namespace OCRDesk;

/// <summary>
/// 画面・コマンドライン・エラーに出すメッセージ。Windows の表示言語が日本語なら日本語、それ以外は英語。
/// 環境変数 OCRDESK_LANG に ja / en を指定すると、表示言語に関係なくその言語にする（動作確認用）。
/// 英語と日本語を必ず対で書くため、1 か所にまとめている。
/// </summary>
public static class Strings
{
    public static bool IsJapanese { get; } = DetectJapanese();

    private static bool DetectJapanese()
    {
        string? forced = Environment.GetEnvironmentVariable("OCRDESK_LANG")?.Trim().ToLowerInvariant();
        if (forced is "ja" or "en") return forced == "ja";
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";
    }

    private static string T(string en, string ja) => IsJapanese ? ja : en;

    // ---- メインウィンドウ ----------------------------------------------------------------
    public static string OpenButton => T("Open…", "開く…");
    public static string OpenTip => T("Add PNG / JPEG / PDF files (Ctrl+O)", "PNG / JPEG / PDF を追加 (Ctrl+O)");
    public static string RunButton => T("Run OCR", "OCR 実行");
    public static string RerunButton => T("Run again", "再実行");
    public static string RunTip => T("OCR the files that have not been processed (F5)", "未処理のファイルを OCR (F5)");
    public static string CancelButton => T("Cancel", "中止");
    public static string RemoveButton => T("Remove", "削除");
    public static string RemoveTip => T("Remove the selected files from the list (Delete)", "選択したファイルを一覧から外す (Delete)");
    public static string ClearButton => T("Clear all", "すべてクリア");
    public static string CopyButton => T("Copy", "コピー");
    public static string CopyTip => T("Copy the result to the clipboard", "結果をクリップボードへ");
    public static string SaveButton => T("Save…", "保存…");
    public static string SaveTip => T("Save the result as a text file (Ctrl+S)", "結果をテキストファイルに保存 (Ctrl+S)");
    public static string SettingsButton => T("Settings…", "設定…");
    public static string SettingsTip => T("Python path and other settings", "Python のパスなど");
    public static string EngineLabel => T("Engine:", "エンジン:");
    public static string PdfDpiLabel => T("PDF resolution:", "PDF 解像度:");
    public static string FilesGroup => T("Files", "ファイル");
    public static string PreviewGroup => T("Preview", "プレビュー");
    public static string ResultGroup => T("OCR result (editable)", "OCR 結果（編集できます）");
    public static string Checking => T("Checking…", "確認中…");
    public static string StatusReady => T("Open files, or drag and drop them here.", "ファイルを開くか、ここへドラッグ＆ドロップしてください。");
    public static string StatusCheckingEngines => T("Checking the OCR engines…", "OCR エンジンを確認しています…");
    public static string StatusCancelling => T("Cancelling…", "中止しています…");
    public static string StatusClosingAfterCancel => T("Cancelling, then closing…", "中止してから閉じます…");
    public static string EngineUnavailableSuffix(string name) => T($"{name} (unavailable)", $"{name}（利用不可）");
    public static string StatusUsingEngine(string name, string detail) => T($"Using {name} ({detail}).", $"{name}（{detail}）を使用します。");
    public static string StatusEngineUnavailable(string name, string detail) => T($"{name} is not available: {detail}", $"{name} は使えません: {detail}");
    public static string StatusConfigUnreadable(string error) =>
        T($"Could not read the settings file, so default settings are in use (settings will not be saved): {error}",
          $"設定ファイルを読めなかったので既定値で動いています（設定は保存しません）: {error}");
    public static string StatusConfigSaveFailed(string error) => T($"Could not save the settings: {error}", $"設定を保存できませんでした: {error}");
    public static string StatusPreviewFailed(string error) => T($"Cannot show the preview: {error}", $"プレビューできません: {error}");
    public static string StatusReading(string file, int page, int pages, int overall, int total) =>
        T($"{file}  reading page {page} of {pages}… (overall {overall} of {total})",
          $"{file}  {page} / {pages} ページを読み取り中…（全体 {overall} / {total}）");
    public static string Seconds(double seconds) => T($"{seconds:0.0} s", $"{seconds:0.0} 秒");
    public static string StatusCancelled(int done, int total, string elapsed) =>
        T($"Cancelled ({done} of {total} pages processed, {elapsed}).", $"中止しました（{done} / {total} ページ処理済み、{elapsed}）。");
    public static string StatusDoneWithErrors(int total, int failed, string elapsed) =>
        T($"Done. {failed} of {total} pages had errors ({elapsed}).", $"完了しました。{total} ページ中 {failed} ページでエラーがありました（{elapsed}）。");
    public static string StatusDone(int total, string elapsed) =>
        T($"Done. Read {total} page{(total == 1 ? "" : "s")} ({elapsed}).", $"完了しました。{total} ページを読み取りました（{elapsed}）。");
    public static string StatusCopiedSelection => T("Copied the selection.", "選択部分をコピーしました。");
    public static string StatusCopiedAll => T("Copied the whole result.", "結果をすべてコピーしました。");
    public static string StatusCopyFailed(string error) => T($"Could not copy: {error}", $"コピーできませんでした: {error}");
    public static string StatusSaved(string path) => T($"Saved: {path}", $"保存しました: {path}");

    public static string OpenDialogTitle => T("Select files to OCR", "OCR するファイルを選択");
    public static string OpenDialogFilter => T(
        "Supported files (*.png;*.jpg;*.jpeg;*.pdf)|*.png;*.jpg;*.jpeg;*.pdf|Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg|PDF (*.pdf)|*.pdf",
        "対応ファイル (*.png;*.jpg;*.jpeg;*.pdf)|*.png;*.jpg;*.jpeg;*.pdf|画像 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg|PDF (*.pdf)|*.pdf");
    public static string SaveDialogTitle => T("Save OCR result", "OCR 結果を保存");
    public static string SaveDialogFilter => T("Text (*.txt)|*.txt|All files (*.*)|*.*", "テキスト (*.txt)|*.txt|すべてのファイル (*.*)|*.*");
    public static string SaveFailedTitle => T("Could not save", "保存できませんでした");
    public static string AddFailedTitle => T("Files that could not be added", "追加できなかったファイル");
    public static string DiscardEditsPrompt => T("Your edits to the OCR result will be lost. Continue?", "OCR 結果に加えた編集は失われます。続けますか？");

    public static string PageCountSuffix(int pages) => T($" ({pages} pages)", $"（{pages} ページ）");
    public static string ItemPending => T("Pending", "未処理");
    public static string ItemProcessing => T("Processing", "処理中");
    public static string ItemDone => T("Done", "完了");
    public static string ItemPartialError => T("Errors", "一部エラー");
    public static string ItemNoText => T("No text", "文字なし");
    public static string ItemCancelled => T("Cancelled", "中止");

    // ---- 設定ダイアログ ------------------------------------------------------------------
    public static string SettingsTitle => T("OCRDesk Settings", "OCRDesk の設定");
    public static string SettingsCaption => T(
        "python.exe used for PP-OCRv6 Small (with RapidOCR 3.9 or later installed).\nLeave it as \"python\" to use the Python on PATH.",
        "PP-OCRv6 Small で使う Python（RapidOCR 3.9 以上を導入したもの）の python.exe。\nPATH 上の Python を使う場合は「python」のままにします。");
    public static string BrowseButton => T("Browse…", "参照…");
    public static string CheckButton => T("Check", "確認");
    public static string OkButton => "OK";
    public static string CancelDialogButton => T("Cancel", "キャンセル");
    public static string SettingsFileLabel => T("Settings file: ", "設定ファイル: ");
    public static string SettingsNotWritable => T(
        "The settings file could not be read, so changes apply only until OCRDesk is closed (the file is not overwritten).",
        "設定ファイルを読めなかったため、変更はこの起動中だけ有効です（ファイルは書き換えません）。");
    public static string SelectPythonTitle => T("Select python.exe", "python.exe を選択");
    public static string SelectPythonFilter => T("python.exe|python.exe|Programs (*.exe)|*.exe", "python.exe|python.exe|実行ファイル (*.exe)|*.exe");
    public static string CheckingPython => T("Checking…", "確認しています…");
    public static string PythonAvailable(string? version, string? command) =>
        T($"Available (rapidocr {version}): {command}", $"使えます（rapidocr {version}）: {command}");
    public static string PythonUnavailable(string? error) => T($"Not available: {error}", $"使えません: {error}");

    // ---- OCR の結果 ---------------------------------------------------------------------
    public static string PageHeader(int page, int pages) => T($"----- Page {page} of {pages} -----", $"----- {page} / {pages} ページ -----");
    public static string ErrorPrefix => T("Error: ", "エラー: ");
    public static string NoTextFound => T("No text found", "文字が見つかりませんでした");
    public static string EngineNotAvailable => T("The OCR engine is not available", "OCR エンジンが利用できません");
    public static string TimedOut => T("Timed out", "タイムアウトしました");
    public static string NotAvailable => T("Not available", "利用できません");
    public static string NoOcrLanguages => T("No OCR languages are installed", "OCR 言語がインストールされていません");

    // ---- ファイルの読み込み -----------------------------------------------------------------
    public static string FileNotFound => T("File not found.", "ファイルが見つかりません。");
    public static string PdfPasswordProtected => T("Password-protected PDFs cannot be opened.", "パスワードで保護された PDF は開けません。");
    public static string PdfLoadFailed(string error) => T($"Could not read the PDF: {error}", $"PDF を読み込めませんでした: {error}");
    public static string PdfNoPages => T("The PDF has no pages.", "PDF にページがありません。");
    public static string UnsupportedFormat(string ext) => T($"Unsupported format: {ext}", $"対応していない形式です: {ext}");
    public static string UnsupportedFormatShort => T("Unsupported format", "対応していない形式です");
    public static string ImageLoadFailed => T("Could not read the image (it is damaged or in an unsupported format).", "画像を読み込めませんでした（壊れているか未対応の形式です）。");

    // ---- コマンドライン -------------------------------------------------------------------
    public static string CliUnknownArgument(string arg) => T($"Unknown argument: {arg}", $"不明な引数: {arg}");
    public static string CliNoFiles => T("Specify one or more files.", "ファイルを指定してください。");
    public static string CliUnknownEngine(string engine) => T($"Unknown engine: {engine}", $"不明なエンジン: {engine}");
    public static string CliPageLine(string file, int page, int pages, bool ok, int chars, long ms, string message) =>
        T($"{file} p{page}/{pages}: {(ok ? "OK" : "NG")} {chars} chars {ms}ms {message}",
          $"{file} p{page}/{pages}: {(ok ? "OK" : "NG")} {chars}文字 {ms}ms {message}");

    // ---- 設定ファイル ---------------------------------------------------------------------
    public static string InvalidRegexDisabled(string pattern, string error) =>
        T($"Disabled an invalid replacement regular expression: {pattern} ({error})", $"不正な置換正規表現を無効化しました: {pattern} ({error})");
    public static string InvalidEngineReset(string engine) =>
        T($"Reset an invalid OCR engine to the default: {engine}", $"不正な OCR エンジンを既定値へ戻しました: {engine}");
    public static string ConfigUnreadable(string error) =>
        T($"Could not read the settings file. Starting with default settings: {error}", $"設定ファイルを読めませんでした。既定値で起動します: {error}");

    // ---- OCR エンジン（内部） ---------------------------------------------------------------
    public static string MergeDisabledSingleLanguage => T("Merging is disabled because only one OCR language is available", "利用可能な OCR 言語が 1 つのため統合を無効化しました");
    public static string MergeDisabledBySettings => T("Merging is disabled in the settings", "設定で統合が無効化されています");
    public static string PpOcrSingleRun => T("PP-OCRv6 Small only", "PP-OCRv6 Small 単独実行");
    public static string ResourceMissing(string name) => T($"Embedded resource not found: {name}", $"埋め込みリソース {name} が見つかりません。");
    public static string JoyoKanjiCountInvalid(int expected, int length, int distinct) =>
        T($"The Joyo kanji list must contain {expected} unique characters (characters: {length}, unique: {distinct}).",
          $"常用漢字表は重複なしの {expected} 字でなければなりません（文字数 {length}、異なり数 {distinct}）。");
    public static string EnglishLexiconTooSmall(int count, int minimum) =>
        T($"The English word list is too small ({count} words; at least {minimum} are required).",
          $"英単語辞書が少なすぎます（{count} 語。最低 {minimum} 語が必要です）。");

    // ---- PP-OCRv6 Small -----------------------------------------------------------------
    public static string PythonStartFailed => T("Could not start Python.", "Python を起動できませんでした。");
    public static string PythonStartFailedWith(string error) => T($"Could not start Python: {error}", $"Python を起動できませんでした: {error}");
    public static string PythonNotFound(string path) => T($"Python not found: {path}", $"Python が見つかりません: {path}");
    public static string RapidOcrCheckTimedOut => T("Checking RapidOCR timed out.", "RapidOCR の確認がタイムアウトしました。");
    public static string RapidOcrMissing(string details) => T($"RapidOCR 3.9 or later is not installed: {details}", $"RapidOCR 3.9 以上がありません: {details}");
    public static string RapidOcrTooOld(string detected) => T($"RapidOCR 3.9 or later is required (found: {detected}).", $"RapidOCR 3.9 以上が必要です（検出: {detected}）。");
    public static string PpOcrStartFailed => T("Could not start PP-OCRv6 Small.", "PP-OCRv6 Small を起動できませんでした。");
    public static string PpOcrStartFailedWith(string error) => T($"Could not start PP-OCRv6 Small: {error}", $"PP-OCRv6 Small を起動できませんでした: {error}");
    public static string PpOcrTimedOut(long ms) => T($"PP-OCRv6 Small did not finish within {ms} ms.", $"PP-OCRv6 Small が {ms} ms 以内に完了しませんでした。");
    public static string ExitCode(int code) => T($"exit code {code}", $"終了コード {code}");
    public static string PpOcrRunFailed(string details) => T($"PP-OCRv6 Small failed: {details}", $"PP-OCRv6 Small の実行に失敗しました: {details}");
    public static string PpOcrNoJson => T("No JSON result was produced.", "JSON 結果が生成されませんでした。");
    public static string PpOcrResultMissing(string details) => T($"Could not get the PP-OCRv6 Small result: {details}", $"PP-OCRv6 Small の結果を取得できませんでした: {details}");
    public static string PpOcrJsonInvalid(string error) => T($"Could not parse the PP-OCRv6 Small JSON result: {error}", $"PP-OCRv6 Small の JSON 結果を解析できませんでした: {error}");
    public static string PpOcrJsonNoLines => T("The \"lines\" array is missing.", "lines 配列がありません。");
    public static string PpOcrScriptMissing => T("The PP-OCRv6 Small script was not found.", "PP-OCRv6 Small 実行スクリプトが見つかりません。");
}
