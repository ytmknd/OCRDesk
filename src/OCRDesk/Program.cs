using System.Runtime.InteropServices;
using System.Text;
using OCRDesk.Engine;

namespace OCRDesk;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // オプション付きで起動されたらコマンドライン動作。ファイルだけを渡された場合（exe へのドロップ、
        // 「プログラムから開く」）は GUI を開いてそのファイルを読み込む。
        if (args.Any(a => a.StartsWith("--", StringComparison.Ordinal) || a is "-h" or "/?"))
            return RunCli(args.Where(a => a != "--cli").ToArray());

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args));
        return 0;
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    /// <summary>
    /// OCRDesk.exe [--engine windows|ppocrv6-small] [--dpi 200] [--out result.txt] file1 [file2 ...]
    /// 終了コード: 0 成功 / 1 文字なし / 3 引数エラー / 4 その他のエラー
    /// </summary>
    private static int RunCli(string[] args)
    {
        AttachConsole(-1);
        var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };

        string? engine = null, output = null;
        int? dpi = null;
        var files = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--engine" when i + 1 < args.Length: engine = args[++i]; break;
                case "--dpi" when i + 1 < args.Length && int.TryParse(args[i + 1], out int d): dpi = Math.Clamp(d, 72, 600); i++; break;
                case "--out" when i + 1 < args.Length: output = args[++i]; break;
                case "--help" or "-h" or "/?":
                    stdout.WriteLine("OCRDesk.exe [--engine windows|ppocrv6-small] [--dpi 200] [--out result.txt] <file>...");
                    return 0;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal)) { stderr.WriteLine(Strings.CliUnknownArgument(args[i])); return 3; }
                    files.Add(args[i]);
                    break;
            }
        }
        if (files.Count == 0) { stderr.WriteLine(Strings.CliNoFiles); return 3; }

        try
        {
            AppConfig baseConfig = AppConfigStore.Load(message => stderr.WriteLine(message)).Config;
            var ocr = new DocumentOcr(baseConfig);
            engine ??= baseConfig.OcrEngine;
            int pageDpi = dpi ?? baseConfig.PdfDpi;
            if (engine is not (OcrBackendNames.Windows or OcrBackendNames.PpOcrV6Small)) { stderr.WriteLine(Strings.CliUnknownEngine(engine)); return 3; }
            AppConfig config = ocr.CreateRunConfig(engine);

            var all = new StringBuilder();
            bool anyText = false, anyError = false;
            foreach (string file in files)
            {
                SourceDocument doc;
                try { doc = SourceDocument.OpenAsync(file).GetAwaiter().GetResult(); }
                catch (Exception ex) { stderr.WriteLine($"{file}: {ex.Message}"); anyError = true; continue; }
                var pages = new List<PageOcrResult>();
                for (int p = 0; p < doc.PageCount; p++)
                {
                    PageOcrResult r = ocr.RecognizePageAsync(doc, p, config, pageDpi, CancellationToken.None).GetAwaiter().GetResult();
                    stderr.WriteLine(Strings.CliPageLine(doc.FileName, p + 1, doc.PageCount, r.Success, r.Text.Length, r.ElapsedMilliseconds, r.Message));
                    anyText |= r.Text.Length > 0;
                    anyError |= !r.Success;
                    pages.Add(r);
                }
                all.Append(DocumentOcr.FormatDocument(doc, pages));
            }
            if (output is not null) File.WriteAllText(output, all.ToString(), new UTF8Encoding(false));
            else stdout.Write(all.ToString());
            return anyError ? 4 : anyText ? 0 : 1;
        }
        catch (Exception ex)
        {
            stderr.WriteLine(ex.ToString());
            return 4;
        }
    }
}
