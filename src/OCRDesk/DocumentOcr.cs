using System.Text;
using System.Text.Json;
using OCRDesk.Engine;

namespace OCRDesk;

public sealed record PageOcrResult(int PageIndex, bool Success, string Text, string Message, long ElapsedMilliseconds);

public sealed record EngineStatus(string Key, string DisplayName, bool Available, string Detail);

/// <summary>ScreenOCR の OCR エンジンを文書（ページ全体）向けの設定で呼び出す。</summary>
public sealed class DocumentOcr
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true
    };

    private readonly OcrService _service = new();

    public DocumentOcr(AppConfig baseConfig) => BaseConfig = baseConfig;

    public AppConfig BaseConfig { get; }

    /// <summary>ページ全体を読むための設定。画面の切り抜きより時間がかかるので試行のタイムアウトを延ばす。</summary>
    public AppConfig CreateRunConfig(string engine)
    {
        string json = JsonSerializer.Serialize(BaseConfig, JsonOptions);
        AppConfig config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions)!;
        config.OcrEngine = engine;
        config.AttemptTimeoutMs = 30000;
        config.DebugSaveImages = false;
        config.JoinLines = false;
        config.SortLines = true;
        config.Validate();
        return config;
    }

    public static IReadOnlyList<EngineStatus> GetEngineStatuses(AppConfig config)
    {
        var list = new List<EngineStatus>();
        PpOcrV6SmallAvailability pp = PpOcrV6SmallService.GetAvailability(config);
        list.Add(new EngineStatus(OcrBackendNames.PpOcrV6Small, "PP-OCRv6 Small", pp.Available,
            pp.Available ? $"rapidocr {pp.Version}" : pp.ErrorMessage ?? Strings.NotAvailable));
        IReadOnlyList<OcrLanguageInfo> langs = OcrService.GetAvailableLanguages();
        list.Add(new EngineStatus(OcrBackendNames.Windows, "Windows OCR", langs.Count > 0,
            langs.Count > 0 ? string.Join(", ", langs.Select(x => x.Tag)) : Strings.NoOcrLanguages));
        return list;
    }

    /// <summary>Windows OCR と PP-OCR の入力上限の小さい方。これを超える画像は縮小してから渡す。</summary>
    public static int MaxLongEdge => Math.Min(OcrService.MaxImageDimension, 8000);

    public async Task<PageOcrResult> RecognizePageAsync(SourceDocument document, int pageIndex, AppConfig config, int dpi, CancellationToken cancellationToken)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using Bitmap page = await document.RenderPageAsync(pageIndex, dpi, MaxRenderLongEdge);
            cancellationToken.ThrowIfCancellationRequested();
            using Bitmap fitted = FitWidth(page);
            OcrPipelineResult result = await Task.Run(() => RecognizeTiledAsync(fitted, config, cancellationToken), cancellationToken);
            return result.Failure switch
            {
                OcrFailure.None => new(pageIndex, true, result.Text, string.Empty, timer.ElapsedMilliseconds),
                OcrFailure.NoTextFound => new(pageIndex, true, string.Empty, Strings.NoTextFound, timer.ElapsedMilliseconds),
                OcrFailure.NoRecognizerAvailable => new(pageIndex, false, string.Empty, Strings.EngineNotAvailable, timer.ElapsedMilliseconds),
                OcrFailure.Timeout => new(pageIndex, false, string.Empty, Strings.TimedOut, timer.ElapsedMilliseconds),
                _ => new(pageIndex, false, string.Empty, result.ErrorMessage ?? result.Failure.ToString(), timer.ElapsedMilliseconds),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // 利用者による中止は呼び出し側へ
        }
        catch (OperationCanceledException)
        {
            return new(pageIndex, false, string.Empty, Strings.TimedOut, timer.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            return new(pageIndex, false, string.Empty, ex.Message, timer.ElapsedMilliseconds);
        }
    }

    // ---- 縦長ページの分割読み取り -------------------------------------------------------------
    //
    // PP-OCRv6 Small（RapidOCR）は検出の前に画像の長辺を 2000 px 以下へ縮める。ページ全体の
    // スクリーンショット（1280×6000 px など）をそのまま渡すと文字が 3〜4 px まで潰れて読めなくなる。
    // Windows OCR も長辺 10000 px の上限があり、縦長だと倍率を上げられない。
    // そこで縦に長いページは、重なりを持たせた短冊に切って 1 枚ずつ読み、座標をページ基準に戻してから
    // 重なり部分の重複を除いてつなぎ直す。

    /// <summary>描画（読み込み）時の長辺の上限。縦長の画像は分割して読むので大きめに取る。</summary>
    private const int MaxRenderLongEdge = 40000;

    /// <summary>ページ幅の上限。これより広い画像は全体を縮小する（Windows OCR の上限 10000 px に余裕を持たせる）。</summary>
    private const int MaxPageWidth = 6000;

    /// <summary>短冊 1 枚の高さ。RapidOCR の縮小上限（2000 px）に収まるようにする。</summary>
    private const int TileHeight = 1600;

    /// <summary>短冊どうしの重なり。1 行の高さより十分大きくし、境界で切れた行が必ずどちらかに丸ごと入るようにする。</summary>
    private const int TileOverlap = 240;

    /// <summary>この高さを超えるページは分割する（A4 を 200 dpi で描いた 2339 px までは 1 枚で読む）。</summary>
    private const int TileThreshold = 2400;

    private static Bitmap FitWidth(Bitmap source)
    {
        if (source.Width <= MaxPageWidth) return new Bitmap(source);
        double scale = (double)MaxPageWidth / source.Width;
        var resized = new Bitmap(MaxPageWidth, Math.Max(1, (int)Math.Round(source.Height * scale)), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        resized.SetResolution(96, 96);
        using Graphics g = Graphics.FromImage(resized);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(source, new Rectangle(0, 0, resized.Width, resized.Height));
        return resized;
    }

    private static IReadOnlyList<(int Top, int Height)> PlanTiles(int height)
    {
        if (height <= TileThreshold) return [(0, height)];
        var tiles = new List<(int, int)>();
        int step = TileHeight - TileOverlap;
        for (int top = 0; ; top += step)
        {
            if (top + TileHeight >= height)
            {
                // 最後の短冊は下端に揃え、薄すぎる短冊を作らない
                int lastTop = Math.Max(0, height - TileHeight);
                tiles.Add((lastTop, height - lastTop));
                break;
            }
            tiles.Add((top, TileHeight));
        }
        return tiles;
    }

    private async Task<OcrPipelineResult> RecognizeTiledAsync(Bitmap page, AppConfig config, CancellationToken cancellationToken)
    {
        IReadOnlyList<(int Top, int Height)> tiles = PlanTiles(page.Height);
        if (tiles.Count == 1) return await _service.RecognizeAsync(page, config, 100f, false, cancellationToken);

        bool windows = config.OcrEngine.Equals(OcrBackendNames.Windows, StringComparison.OrdinalIgnoreCase);
        var merged = new List<OcrLineInfo>();
        string? firstError = null;
        OcrFailure firstFailure = OcrFailure.None;
        var timer = System.Diagnostics.Stopwatch.StartNew();

        // Windows OCR は 13 px 前後の小さい文字を誤読しやすい。短冊は長辺 1400 px 以上なので
        // OcrService は等倍から試してしまうため、ここで先に拡大しておく。
        double preScale = windows ? Math.Clamp(Math.Floor(4000.0 / Math.Max(page.Width, TileHeight)), 1, 2) : 1;
        IReadOnlyList<OcrPipelineResult> results = windows
            ? await RecognizeTilesWithWindowsAsync(page, tiles, preScale, config, cancellationToken)
            : await RecognizeTilesWithPpOcrAsync(page, tiles, config, cancellationToken);

        for (int i = 0; i < tiles.Count; i++)
        {
            (int top, int height) = tiles[i];
            OcrPipelineResult r = results[i];
            if (r.Failure is not (OcrFailure.None or OcrFailure.NoTextFound))
            {
                firstFailure = firstFailure == OcrFailure.None ? r.Failure : firstFailure;
                firstError ??= r.ErrorMessage;
                continue;
            }
            // 検出が空で「全体を 1 行として認識」に落ちた結果は、ページの一部では誤読なので使わない
            if (r.SelectedAttempt == "PPv6-rec") continue;

            // Windows OCR の座標は拡大後の画像基準、PP-OCR は元の画像基準。縦書き試行（90 度回転）の
            // 座標はページへ戻せないので、その短冊の行は短冊の中ほどに置き、行の順序だけを保つ。
            bool rotated = r.Attempts.FirstOrDefault(a => a.Name == r.SelectedAttempt)?.Rotated == true;
            double scale = (windows && r.Scale > 0 ? r.Scale : 1.0) * preScale;

            // 重なり部分は、行の中心がどちらの短冊の「持ち分」に入るかで振り分ける。境界は実際の重なりの
            // 中央に置く（最後の短冊は下端に揃えるため、ひとつ前との重なりが TileOverlap より大きい。
            // 固定値で境界を決めると両方の持ち分になる範囲ができ、行が二重に出ていた）。
            float keepFrom = i == 0 ? float.NegativeInfinity : OwnershipBoundary(tiles[i - 1], tiles[i]);
            float keepTo = i == tiles.Count - 1 ? float.PositiveInfinity : OwnershipBoundary(tiles[i], tiles[i + 1]);

            foreach (OcrLineInfo line in r.Lines)
            {
                if (line.Words.Count == 0) continue;
                List<OcrWordInfo> words = line.Words.Select(w => rotated
                    ? new OcrWordInfo(w.Text, new RectF(0, top + height / 2f, 1, 1))
                    : new OcrWordInfo(w.Text, new RectF(
                        (float)(w.Bounds.X / scale), (float)(w.Bounds.Y / scale) + top,
                        (float)(w.Bounds.Width / scale), (float)(w.Bounds.Height / scale)))).ToList();
                float minY = words.Min(w => w.Bounds.Y);
                float maxY = words.Max(w => w.Bounds.Y + w.Bounds.Height);
                float center = (minY + maxY) / 2f;
                if (center < keepFrom || center >= keepTo) continue;
                var candidate = new OcrLineInfo(words);
                if (i > 0 && IsDuplicateNearBoundary(merged, candidate, keepFrom)) continue;
                merged.Add(candidate);
            }
        }

        if (merged.Count == 0)
        {
            OcrFailure failure = firstFailure == OcrFailure.None ? OcrFailure.NoTextFound : firstFailure;
            return new(failure, string.Empty, string.Empty, string.Empty, 1, 0, 0, 0, $"tiles:{tiles.Count}", [], [],
                timer.ElapsedMilliseconds, null, firstError);
        }

        string text = TextPostProcessor.Process(merged, config.TextOptions);
        string raw = string.Join(Environment.NewLine, merged.Select(l => string.Join(" ", l.Words.Select(w => w.Text))));
        return new(OcrFailure.None, text, raw, string.Empty, 1, 0, 0, 0, $"tiles:{tiles.Count}", [], merged,
            timer.ElapsedMilliseconds, null, firstError);
    }

    /// <summary>隣り合う短冊 a（上）と b（下）の重なり [b.Top, a.Top + a.Height) の中央。</summary>
    private static float OwnershipBoundary((int Top, int Height) a, (int Top, int Height) b) =>
        (b.Top + a.Top + a.Height) / 2f;

    /// <summary>
    /// 境界付近の行が、上の短冊ですでに採用済みの行と同じかどうか。境界ぎりぎりの行は、短冊ごとに
    /// 検出枠が数ピクセルずれて両方の持ち分に入ることがあるため、文字列と縦位置で重複を捨てる。
    /// </summary>
    private static bool IsDuplicateNearBoundary(List<OcrLineInfo> accepted, OcrLineInfo candidate, float boundary)
    {
        (float top, float bottom) = VerticalExtent(candidate);
        float lineHeight = Math.Max(1f, bottom - top);
        if (Math.Abs((top + bottom) / 2f - boundary) > lineHeight * 2) return false;
        string text = Normalize(candidate);
        if (text.Length == 0) return false;
        foreach (OcrLineInfo line in accepted)
        {
            (float t, float b) = VerticalExtent(line);
            float overlap = Math.Min(b, bottom) - Math.Max(t, top);
            if (overlap < 0.5f * Math.Min(lineHeight, b - t)) continue;
            string other = Normalize(line);
            if (other.Length > 0 && (other.Contains(text, StringComparison.Ordinal) || text.Contains(other, StringComparison.Ordinal)))
                return true;
        }
        return false;

        static (float Top, float Bottom) VerticalExtent(OcrLineInfo line) =>
            (line.Words.Min(w => w.Bounds.Y), line.Words.Max(w => w.Bounds.Y + w.Bounds.Height));
        static string Normalize(OcrLineInfo line) =>
            new string(string.Concat(line.Words.Select(w => w.Text)).Where(c => !char.IsWhiteSpace(c)).ToArray());
    }

    private async Task<IReadOnlyList<OcrPipelineResult>> RecognizeTilesWithWindowsAsync(
        Bitmap page, IReadOnlyList<(int Top, int Height)> tiles, double preScale, AppConfig config, CancellationToken cancellationToken)
    {
        var results = new List<OcrPipelineResult>(tiles.Count);
        foreach ((int top, int height) in tiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using Bitmap tile = page.Clone(new Rectangle(0, top, page.Width, height), page.PixelFormat);
            using Bitmap input = preScale > 1 ? ImagePreprocessor.Resize(tile, preScale) : new Bitmap(tile);
            results.Add(await _service.RecognizeAsync(input, config, 100f, false, cancellationToken));
        }
        return results;
    }

    /// <summary>PP-OCR は Python の起動とモデルの読み込みが重いので、短冊をまとめて 1 回で読む。</summary>
    private static async Task<IReadOnlyList<OcrPipelineResult>> RecognizeTilesWithPpOcrAsync(
        Bitmap page, IReadOnlyList<(int Top, int Height)> tiles, AppConfig config, CancellationToken cancellationToken)
    {
        var bitmaps = tiles.Select(t => page.Clone(new Rectangle(0, t.Top, page.Width, t.Height), page.PixelFormat)).ToList();
        try { return await new PpOcrV6SmallService().RecognizeManyAsync(bitmaps, config, false, cancellationToken); }
        finally { foreach (Bitmap b in bitmaps) b.Dispose(); }
    }

    public static string FormatDocument(SourceDocument document, IReadOnlyList<PageOcrResult> pages)
    {
        var sb = new StringBuilder();
        sb.Append("===== ").Append(document.FileName).AppendLine(" =====");
        foreach (PageOcrResult page in pages)
        {
            if (document.PageCount > 1)
                sb.AppendLine(Strings.PageHeader(page.PageIndex + 1, document.PageCount));
            if (!string.IsNullOrEmpty(page.Message))
                sb.Append('[').Append(page.Success ? "" : Strings.ErrorPrefix).Append(page.Message).AppendLine("]");
            if (!string.IsNullOrEmpty(page.Text)) sb.AppendLine(page.Text.TrimEnd());
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
