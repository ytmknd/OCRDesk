using System.Text;
using OCRDesk.Engine;

namespace OCRDesk;

public sealed class MainForm : Form
{
    private enum ItemState { Pending, Processing, Done, PartialError, NoText, Cancelled }

    private sealed class QueueItem(SourceDocument document)
    {
        public SourceDocument Document { get; } = document;
        public List<PageOcrResult>? Results { get; set; }
        public ItemState State { get; set; } = ItemState.Pending;
        public override string ToString()
        {
            string pages = Document.PageCount > 1 ? Strings.PageCountSuffix(Document.PageCount) : string.Empty;
            string state = State switch
            {
                ItemState.Processing => Strings.ItemProcessing,
                ItemState.Done => Strings.ItemDone,
                ItemState.PartialError => Strings.ItemPartialError,
                ItemState.NoText => Strings.ItemNoText,
                ItemState.Cancelled => Strings.ItemCancelled,
                _ => Strings.ItemPending,
            };
            return $"[{state}] {Document.FileName}{pages}";
        }
    }

    private const int PreviewDpi = 110;

    private readonly AppConfig _baseConfig;
    /// <summary>設定ファイルが壊れていて読めなかったときは、利用者のファイルを上書きしないよう保存しない。</summary>
    private readonly bool _configWritable;
    private readonly string? _configError;
    private bool _loadingEngines;
    private readonly DocumentOcr _ocr;
    private IReadOnlyList<EngineStatus> _engines = [];

    private readonly ListBox _fileList = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, SelectionMode = SelectionMode.MultiExtended };
    private readonly PictureBox _preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = SystemColors.ControlDark };
    private readonly TextBox _result = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false,
        Font = UiFonts.Result, AcceptsReturn = true, AcceptsTab = true, MaxLength = 0,
    };
    private readonly ToolStripButton _openButton = new(Strings.OpenButton) { ToolTipText = Strings.OpenTip };
    private readonly ToolStripButton _runButton = new(Strings.RunButton) { ToolTipText = Strings.RunTip, Font = new Font(SystemFonts.MenuFont!, FontStyle.Bold) };
    private readonly ToolStripButton _cancelButton = new(Strings.CancelButton) { Enabled = false };
    private readonly ToolStripButton _removeButton = new(Strings.RemoveButton) { ToolTipText = Strings.RemoveTip };
    private readonly ToolStripButton _clearButton = new(Strings.ClearButton);
    private readonly ToolStripComboBox _engineBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 170 };
    private readonly ToolStripComboBox _dpiBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 80 };
    private readonly ToolStripButton _copyButton = new(Strings.CopyButton) { ToolTipText = Strings.CopyTip };
    private readonly ToolStripButton _saveButton = new(Strings.SaveButton) { ToolTipText = Strings.SaveTip };
    private readonly ToolStripButton _settingsButton = new(Strings.SettingsButton) { ToolTipText = Strings.SettingsTip, Alignment = ToolStripItemAlignment.Right };
    private readonly ToolStripButton _prevPage = new("◀") { Enabled = false };
    private readonly ToolStripLabel _pageLabel = new("");
    private readonly ToolStripButton _nextPage = new("▶") { Enabled = false };
    private readonly ToolStripStatusLabel _status = new(Strings.StatusReady) { TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripProgressBar _progress = new() { Visible = false, Width = 200, Alignment = ToolStripItemAlignment.Right };

    private CancellationTokenSource? _cts;
    private QueueItem? _previewItem;
    private int _previewPage;
    private int _previewVersion;
    private bool _busy;
    private bool _closeRequested;
    private bool _resultEdited;
    private bool _settingResult;

    public MainForm(IEnumerable<string> initialFiles)
    {
        Text = "OCRDesk";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Size = new Size(1280, 820);
        MinimumSize = new Size(800, 500);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        KeyPreview = true;
        Font = UiFonts.Ui;

        ConfigLoadResult loaded = AppConfigStore.Load();
        _baseConfig = loaded.Config;
        _configWritable = !loaded.HadError;
        _configError = loaded.ErrorMessage;
        _ocr = new DocumentOcr(_baseConfig);

        BuildLayout();
        WireEvents();

        _dpiBox.Items.AddRange(["150 dpi", "200 dpi", "300 dpi"]);
        _dpiBox.SelectedIndex = _baseConfig.PdfDpi switch { <= 175 => 0, >= 250 => 2, _ => 1 };
        _engineBox.Items.Add(Strings.Checking);
        _engineBox.SelectedIndex = 0;
        _engineBox.Enabled = false;
        _runButton.Enabled = false;

        Shown += async (_, _) =>
        {
            await LoadEnginesAsync();
            if (_configError is not null)
                _status.Text = Strings.StatusConfigUnreadable(_configError);
            await AddFilesAsync(initialFiles);
        };
    }

    private void BuildLayout()
    {
        var tools = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 2, 6, 2), ImageScalingSize = new Size(16, 16) };
        tools.Items.AddRange([
            _openButton, _removeButton, _clearButton, new ToolStripSeparator(),
            new ToolStripLabel(Strings.EngineLabel), _engineBox, new ToolStripLabel(Strings.PdfDpiLabel), _dpiBox, new ToolStripSeparator(),
            _runButton, _cancelButton, new ToolStripSeparator(),
            _copyButton, _saveButton, _settingsButton,
        ]);

        var previewTools = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Bottom };
        previewTools.Items.AddRange([_prevPage, _pageLabel, _nextPage]);

        var previewPanel = new Panel { Dock = DockStyle.Fill };
        previewPanel.Controls.Add(_preview);
        previewPanel.Controls.Add(previewTools);

        var filesGroup = new GroupBox { Text = Strings.FilesGroup, Dock = DockStyle.Fill, Padding = new Padding(6) };
        filesGroup.Controls.Add(_fileList);
        var previewGroup = new GroupBox { Text = Strings.PreviewGroup, Dock = DockStyle.Fill, Padding = new Padding(6) };
        previewGroup.Controls.Add(previewPanel);
        var resultGroup = new GroupBox { Text = Strings.ResultGroup, Dock = DockStyle.Fill, Padding = new Padding(6) };
        resultGroup.Controls.Add(_result);

        var left = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        left.Panel1.Controls.Add(filesGroup);
        left.Panel2.Controls.Add(previewGroup);

        var main = new SplitContainer { Dock = DockStyle.Fill, Padding = new Padding(6) };
        main.Panel1.Controls.Add(left);
        main.Panel2.Controls.Add(resultGroup);

        var statusStrip = new StatusStrip { LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow };
        statusStrip.Items.AddRange([_status, _progress]);
        // 長いメッセージ（Python のエラーや長いファイル名）でもラベルが溢れて消えないよう、幅を固定して省略表示する
        _status.AutoSize = false;
        _status.TextChanged += (_, _) => _status.ToolTipText = _status.Text;
        void FitStatus()
        {
            int reserved = (_progress.Visible ? _progress.Width + 8 : 0) + 24;
            _status.Width = Math.Max(50, statusStrip.ClientSize.Width - reserved);
        }
        statusStrip.Resize += (_, _) => FitStatus();
        _progress.VisibleChanged += (_, _) => FitStatus();

        Controls.Add(main);
        Controls.Add(tools);
        Controls.Add(statusStrip);

        Load += (_, _) =>
        {
            main.SplitterDistance = (int)(ClientSize.Width * 0.42);
            left.SplitterDistance = (int)(left.Height * 0.32);
        };
    }

    private void WireEvents()
    {
        _openButton.Click += async (_, _) => await OpenFilesAsync();
        _settingsButton.Click += async (_, _) => await OpenSettingsAsync();
        _engineBox.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingEngines) return;
            UpdateEngineStatus();
            // 利用者が選んだときだけ覚える（使えないエンジンからの自動切り替えは保存しない）
            if (SelectedEngine is { } e && e.Key != _baseConfig.OcrEngine) { _baseConfig.OcrEngine = e.Key; SaveConfig(); }
        };
        _dpiBox.SelectedIndexChanged += (_, _) =>
        {
            if (SelectedDpi != _baseConfig.PdfDpi) { _baseConfig.PdfDpi = SelectedDpi; SaveConfig(); }
        };
        _runButton.Click += async (_, _) => await RunAsync();
        _cancelButton.Click += (_, _) => { _cts?.Cancel(); _status.Text = Strings.StatusCancelling; };
        _removeButton.Click += (_, _) => RemoveSelected();
        _clearButton.Click += (_, _) => ClearAll();
        _copyButton.Click += (_, _) => CopyResult();
        _saveButton.Click += (_, _) => SaveResult();
        _prevPage.Click += async (_, _) => await ShowPreviewAsync(_previewItem, _previewPage - 1);
        _nextPage.Click += async (_, _) => await ShowPreviewAsync(_previewItem, _previewPage + 1);
        _fileList.SelectedIndexChanged += async (_, _) =>
        {
            if (_fileList.SelectedItem is QueueItem item && item != _previewItem) await ShowPreviewAsync(item, 0);
        };
        _fileList.DoubleClick += (_, _) => ScrollResultTo(_fileList.SelectedItem as QueueItem);
        _fileList.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };

        DragEnter += (_, e) =>
        {
            e.Effect = !_busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        };
        DragDrop += async (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) await AddFilesAsync(ExpandPaths(paths));
        };
        KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.O) { e.SuppressKeyPress = true; await OpenFilesAsync(); }
            else if (e.Control && e.KeyCode == Keys.S) { e.SuppressKeyPress = true; SaveResult(); }
            else if (e.KeyCode == Keys.F5) { e.SuppressKeyPress = true; await RunAsync(); }
        };
        _result.TextChanged += (_, _) =>
        {
            if (!_settingResult) _resultEdited = true;
            UpdateButtons();
        };
        FormClosing += (_, e) =>
        {
            // 処理中に閉じると Python（PP-OCR）が残り得るので、中止して処理が抜けてから閉じる
            if (!_busy) return;
            e.Cancel = true;
            _closeRequested = true;
            _cts?.Cancel();
            _status.Text = Strings.StatusClosingAfterCancel;
        };
    }

    private async Task LoadEnginesAsync()
    {
        _loadingEngines = true;
        _engineBox.Enabled = false;
        _runButton.Enabled = false;
        _status.Text = Strings.StatusCheckingEngines;
        _engines = await Task.Run(() => DocumentOcr.GetEngineStatuses(_baseConfig));
        _engineBox.Items.Clear();
        foreach (EngineStatus e in _engines)
            _engineBox.Items.Add(e.Available ? e.DisplayName : Strings.EngineUnavailableSuffix(e.DisplayName));

        int preferred = IndexOfEngine(_baseConfig.OcrEngine);
        if (preferred < 0 || !_engines[preferred].Available) preferred = _engines.ToList().FindIndex(x => x.Available);
        _engineBox.SelectedIndex = Math.Max(0, preferred);
        _engineBox.Enabled = true;
        _engineBox.ToolTipText = string.Join(Environment.NewLine, _engines.Select(e => $"{e.DisplayName}: {e.Detail}"));
        _loadingEngines = false;
        UpdateEngineStatus();
        UpdateButtons();
    }


    private void SaveConfig()
    {
        if (!_configWritable) return;
        try { AppConfigStore.Save(_baseConfig); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status.Text = Strings.StatusConfigSaveFailed(ex.Message);
        }
    }

    private async Task OpenSettingsAsync()
    {
        if (_busy) return;
        using var dialog = new SettingsForm(_baseConfig.PpOcrV6SmallPythonPath, _configWritable);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (dialog.PythonPath == _baseConfig.PpOcrV6SmallPythonPath) return;
        _baseConfig.PpOcrV6SmallPythonPath = dialog.PythonPath;
        SaveConfig();
        await LoadEnginesAsync();
    }

    private int IndexOfEngine(string key) => _engines.ToList().FindIndex(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private EngineStatus? SelectedEngine =>
        _engineBox.SelectedIndex >= 0 && _engineBox.SelectedIndex < _engines.Count ? _engines[_engineBox.SelectedIndex] : null;

    private void UpdateEngineStatus()
    {
        if (SelectedEngine is not { } engine) return;
        _status.Text = engine.Available
            ? Strings.StatusUsingEngine(engine.DisplayName, engine.Detail)
            : Strings.StatusEngineUnavailable(engine.DisplayName, engine.Detail);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool hasPending = _fileList.Items.Cast<QueueItem>().Any(x => x.Results is null);
        _runButton.Enabled = !_busy && SelectedEngine?.Available == true && _fileList.Items.Count > 0;
        _runButton.Text = hasPending || _fileList.Items.Count == 0 ? Strings.RunButton : Strings.RerunButton;
        _cancelButton.Enabled = _busy;
        _openButton.Enabled = _removeButton.Enabled = _clearButton.Enabled = !_busy;
        _engineBox.Enabled = _dpiBox.Enabled = !_busy && !_loadingEngines && _engines.Count > 0;
        _settingsButton.Enabled = !_busy && !_loadingEngines;
        _copyButton.Enabled = _saveButton.Enabled = _result.TextLength > 0;
    }

    private int SelectedDpi => _dpiBox.SelectedIndex switch { 0 => 150, 2 => 300, _ => 200 };

    private async Task OpenFilesAsync()
    {
        if (_busy) return;
        using var dialog = new OpenFileDialog
        {
            Title = Strings.OpenDialogTitle,
            Filter = Strings.OpenDialogFilter,
            Multiselect = true,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) await AddFilesAsync(dialog.FileNames);
    }

    private static IEnumerable<string> ExpandPaths(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            if (Directory.Exists(path))
            {
                foreach (string f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Where(SourceDocument.IsSupported).Order(StringComparer.OrdinalIgnoreCase))
                    yield return f;
            }
            else yield return path;
        }
    }

    private async Task AddFilesAsync(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        QueueItem? first = null;
        foreach (string path in paths)
        {
            if (!SourceDocument.IsSupported(path)) { errors.Add($"{Path.GetFileName(path)}: {Strings.UnsupportedFormatShort}"); continue; }
            string full = Path.GetFullPath(path);
            if (_fileList.Items.Cast<QueueItem>().Any(x => x.Document.Path.Equals(full, StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                SourceDocument doc = await SourceDocument.OpenAsync(full);
                var item = new QueueItem(doc);
                _fileList.Items.Add(item);
                first ??= item;
            }
            catch (Exception ex) { errors.Add($"{Path.GetFileName(path)}: {ex.Message}"); }
        }
        if (first is not null)
        {
            _fileList.ClearSelected();
            _fileList.SelectedItem = first;
        }
        if (errors.Count > 0)
            MessageBox.Show(this, string.Join(Environment.NewLine, errors), Strings.AddFailedTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        UpdateButtons();
    }

    private void RemoveSelected()
    {
        if (_busy || _fileList.SelectedItems.Count == 0 || !ConfirmDiscardEdits()) return;
        foreach (QueueItem item in _fileList.SelectedItems.Cast<QueueItem>().ToList()) _fileList.Items.Remove(item);
        if (_previewItem is not null && !_fileList.Items.Contains(_previewItem)) _ = ShowPreviewAsync(null, 0);
        RebuildResultText();
        UpdateButtons();
    }

    private void ClearAll()
    {
        if (_busy || !ConfirmDiscardEdits()) return;
        _fileList.Items.Clear();
        _ = ShowPreviewAsync(null, 0);
        SetResultText(string.Empty);
        UpdateButtons();
    }

    /// <summary>結果欄を手で直していた場合、作り直す前に確認する。</summary>
    private bool ConfirmDiscardEdits()
    {
        if (!_resultEdited) return true;
        return MessageBox.Show(this, Strings.DiscardEditsPrompt, "OCRDesk",
            MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK;
    }

    private void SetResultText(string text)
    {
        _settingResult = true;
        try { _result.Text = text; }
        finally { _settingResult = false; }
        _resultEdited = false;
    }

    private async Task ShowPreviewAsync(QueueItem? item, int page)
    {
        int version = ++_previewVersion;
        _previewItem = item;
        if (item is null)
        {
            SetPreviewImage(null);
            _pageLabel.Text = string.Empty;
            _prevPage.Enabled = _nextPage.Enabled = false;
            return;
        }
        page = Math.Clamp(page, 0, item.Document.PageCount - 1);
        _previewPage = page;
        _pageLabel.Text = $"{page + 1} / {item.Document.PageCount}";
        _prevPage.Enabled = page > 0;
        _nextPage.Enabled = page < item.Document.PageCount - 1;
        try
        {
            Bitmap image = await item.Document.RenderPageAsync(page, PreviewDpi, 2400);
            if (version != _previewVersion) { image.Dispose(); return; }
            SetPreviewImage(image);
        }
        catch (Exception ex)
        {
            if (version == _previewVersion) { SetPreviewImage(null); _status.Text = Strings.StatusPreviewFailed(ex.Message); }
        }
    }

    private void SetPreviewImage(Image? image)
    {
        Image? old = _preview.Image;
        _preview.Image = image;
        old?.Dispose();
    }

    private async Task RunAsync()
    {
        if (_busy || SelectedEngine is not { Available: true } engine || _fileList.Items.Count == 0) return;
        if (!ConfirmDiscardEdits()) return;

        List<QueueItem> targets = _fileList.Items.Cast<QueueItem>().Where(x => x.Results is null).ToList();
        if (targets.Count == 0)
        {
            // すべて処理済みなら、選択中（なければ全部）を現在の設定でやり直す
            targets = _fileList.SelectedItems.Count > 0 ? _fileList.SelectedItems.Cast<QueueItem>().ToList() : _fileList.Items.Cast<QueueItem>().ToList();
            foreach (QueueItem t in targets) t.Results = null;
        }

        AppConfig config = _ocr.CreateRunConfig(engine.Key);
        int dpi = SelectedDpi;
        int totalPages = targets.Sum(x => x.Document.PageCount);
        int done = 0;
        var timer = System.Diagnostics.Stopwatch.StartNew();

        _busy = true;
        _cts = new CancellationTokenSource();
        _progress.Maximum = Math.Max(1, totalPages);
        _progress.Value = 0;
        _progress.Visible = true;
        UpdateButtons();

        bool cancelled = false;
        int failedPages = 0;
        try
        {
            foreach (QueueItem item in targets)
            {
                var results = new List<PageOcrResult>();
                item.State = ItemState.Processing;
                RefreshItem(item);
                for (int p = 0; p < item.Document.PageCount; p++)
                {
                    _status.Text = Strings.StatusReading(item.Document.FileName, p + 1, item.Document.PageCount, done + 1, totalPages);
                    await ShowPreviewAsync(item, p);
                    PageOcrResult r = await _ocr.RecognizePageAsync(item.Document, p, config, dpi, _cts.Token);
                    results.Add(r);
                    if (!r.Success) failedPages++;
                    done++;
                    _progress.Value = done;
                    item.Results = results; // 途中経過も表示する
                    RebuildResultText();
                }
                item.State = results.Any(x => !x.Success) ? ItemState.PartialError : results.All(x => x.Text.Length == 0) ? ItemState.NoText : ItemState.Done;
                RefreshItem(item);
            }
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            foreach (QueueItem item in targets.Where(x => x.State == ItemState.Processing))
            {
                item.Results = null;
                item.State = ItemState.Cancelled;
                RefreshItem(item);
            }
            RebuildResultText();
        }
        finally
        {
            _busy = false;
            _cts.Dispose();
            _cts = null;
            _progress.Visible = false;
            UpdateButtons();
        }

        if (_closeRequested) { Close(); return; }

        // 処理中はプレビューが処理中のページを追うので、終わったら一覧で選んでいるファイルに戻す
        if (_fileList.SelectedItem is QueueItem selected && selected != _previewItem) await ShowPreviewAsync(selected, 0);

        string elapsed = Strings.Seconds(timer.Elapsed.TotalSeconds);
        _status.Text = cancelled
            ? Strings.StatusCancelled(done, totalPages, elapsed)
            : failedPages > 0
                ? Strings.StatusDoneWithErrors(totalPages, failedPages, elapsed)
                : Strings.StatusDone(totalPages, elapsed);
    }

    private void RefreshItem(QueueItem item)
    {
        int index = _fileList.Items.IndexOf(item);
        if (index >= 0) _fileList.Items[index] = item; // 表示文字列を更新
    }

    private void RebuildResultText()
    {
        var sb = new StringBuilder();
        foreach (QueueItem item in _fileList.Items.Cast<QueueItem>())
            if (item.Results is { } results) sb.Append(DocumentOcr.FormatDocument(item.Document, results));
        SetResultText(sb.ToString().TrimEnd() + (sb.Length > 0 ? Environment.NewLine : string.Empty));
        _result.SelectionStart = _result.TextLength;
        _result.ScrollToCaret();
        UpdateButtons();
    }

    private void ScrollResultTo(QueueItem? item)
    {
        if (item?.Results is null) return;
        int index = _result.Text.IndexOf($"===== {item.Document.FileName} =====", StringComparison.Ordinal);
        if (index < 0) return;
        _result.Focus();
        _result.SelectionStart = index;
        _result.SelectionLength = 0;
        _result.ScrollToCaret();
    }

    private void CopyResult()
    {
        string text = _result.SelectionLength > 0 ? _result.SelectedText : _result.Text;
        if (text.Length == 0) return;
        try
        {
            Clipboard.SetText(text);
            _status.Text = _result.SelectionLength > 0 ? Strings.StatusCopiedSelection : Strings.StatusCopiedAll;
        }
        catch (System.Runtime.InteropServices.ExternalException ex) { _status.Text = Strings.StatusCopyFailed(ex.Message); }
    }

    private void SaveResult()
    {
        if (_result.TextLength == 0) return;
        QueueItem? firstDone = _fileList.Items.Cast<QueueItem>().FirstOrDefault(x => x.Results is not null);
        using var dialog = new SaveFileDialog
        {
            Title = Strings.SaveDialogTitle,
            Filter = Strings.SaveDialogFilter,
            FileName = firstDone is null ? "ocr.txt" : Path.GetFileNameWithoutExtension(firstDone.Document.Path) + "_ocr.txt",
            InitialDirectory = firstDone is null ? null : Path.GetDirectoryName(firstDone.Document.Path),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllText(dialog.FileName, _result.Text, new UTF8Encoding(true));
            _status.Text = Strings.StatusSaved(dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Strings.SaveFailedTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
