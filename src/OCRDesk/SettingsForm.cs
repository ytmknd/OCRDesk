using System.Diagnostics;
using OCRDesk.Engine;

namespace OCRDesk;

/// <summary>Python（PP-OCRv6 Small）のパスを設定するダイアログ。</summary>
public sealed class SettingsForm : Form
{
    private readonly TextBox _python = new() { Dock = DockStyle.Fill };
    private readonly Label _check = new() { Dock = DockStyle.Fill, AutoSize = false, Height = 60, ForeColor = SystemColors.GrayText };
    private readonly Button _checkButton = new() { Text = Strings.CheckButton, AutoSize = true };

    public SettingsForm(string pythonPath, bool writable)
    {
        Text = Strings.SettingsTitle;
        Font = UiFonts.Ui;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(620, 250);
        Padding = new Padding(12);

        _python.Text = pythonPath;

        var browse = new Button { Text = Strings.BrowseButton, AutoSize = true };
        browse.Click += (_, _) => Browse();
        _checkButton.Click += async (_, _) => await CheckAsync();
        _python.TextChanged += (_, _) => _check.Text = string.Empty;

        var pathRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, AutoSize = true };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.Controls.Add(_python, 0, 0);
        pathRow.Controls.Add(browse, 1, 0);
        pathRow.Controls.Add(_checkButton, 2, 0);

        var caption = new Label
        {
            Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 6),
            Text = Strings.SettingsCaption,
        };

        var file = new LinkLabel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 8, 0, 0), Text = Strings.SettingsFileLabel + AppConfigStore.FilePath };
        file.LinkArea = new LinkArea(Strings.SettingsFileLabel.Length, AppConfigStore.FilePath.Length);
        file.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{AppConfigStore.FilePath}\"") { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        };
        if (!writable) _check.Text = Strings.SettingsNotWritable;

        var ok = new Button { Text = Strings.OkButton, DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(90, 0) };
        var cancel = new Button { Text = Strings.CancelDialogButton, DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(90, 0) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(_check);
        Controls.Add(file);
        Controls.Add(pathRow);
        Controls.Add(caption);
        Controls.Add(buttons);
    }

    public string PythonPath => string.IsNullOrWhiteSpace(_python.Text) ? "python" : _python.Text.Trim().Trim('"');

    private void Browse()
    {
        using var dialog = new OpenFileDialog { Title = Strings.SelectPythonTitle, Filter = Strings.SelectPythonFilter };
        string current = PythonPath;
        if (Path.IsPathRooted(current) && Directory.Exists(Path.GetDirectoryName(current)))
            dialog.InitialDirectory = Path.GetDirectoryName(current);
        if (dialog.ShowDialog(this) == DialogResult.OK) _python.Text = dialog.FileName;
    }

    private async Task CheckAsync()
    {
        _checkButton.Enabled = false;
        _check.ForeColor = SystemColors.GrayText;
        _check.Text = Strings.CheckingPython;
        var config = new AppConfig { PpOcrV6SmallPythonPath = PythonPath };
        PpOcrV6SmallAvailability result = await Task.Run(() => PpOcrV6SmallService.GetAvailability(config));
        _check.ForeColor = result.Available ? Color.DarkGreen : Color.Firebrick;
        _check.Text = result.Available
            ? Strings.PythonAvailable(result.Version, result.Command)
            : Strings.PythonUnavailable(result.ErrorMessage);
        _checkButton.Enabled = true;
    }
}
