using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;
using WinColor = Windows.UI.Color;

namespace OCRDesk;

public enum DocumentKind { Image, Pdf }

/// <summary>OCR 対象の 1 ファイル。画像は 1 ページ、PDF はページ数ぶん。</summary>
public sealed class SourceDocument
{
    private readonly PdfDocument? _pdf;

    private SourceDocument(string path, DocumentKind kind, int pageCount, PdfDocument? pdf)
    {
        Path = path;
        Kind = kind;
        PageCount = pageCount;
        _pdf = pdf;
    }

    public string Path { get; }
    public string FileName => System.IO.Path.GetFileName(Path);
    public DocumentKind Kind { get; }
    public int PageCount { get; }

    public static readonly string[] SupportedExtensions = [".png", ".jpg", ".jpeg", ".pdf"];

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>ファイルを開く。PDF の場合はページ数を得るために文書を読み込んでおく。</summary>
    public static async Task<SourceDocument> OpenAsync(string path)
    {
        string full = System.IO.Path.GetFullPath(path);
        if (!File.Exists(full)) throw new FileNotFoundException(Strings.FileNotFound, full);
        string ext = System.IO.Path.GetExtension(full);
        if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            PdfDocument pdf;
            try
            {
                StorageFile file = await StorageFile.GetFileFromPathAsync(full);
                pdf = await PdfDocument.LoadFromFileAsync(file);
            }
            catch (Exception ex) when (ex.HResult == unchecked((int)0x8007052B))
            {
                throw new InvalidDataException(Strings.PdfPasswordProtected, ex);
            }
            catch (Exception ex) when (ex is not FileNotFoundException)
            {
                throw new InvalidDataException(Strings.PdfLoadFailed(ex.Message), ex);
            }
            if (pdf.PageCount == 0) throw new InvalidDataException(Strings.PdfNoPages);
            return new SourceDocument(full, DocumentKind.Pdf, checked((int)pdf.PageCount), pdf);
        }
        if (!IsSupported(full)) throw new NotSupportedException(Strings.UnsupportedFormat(ext));
        return new SourceDocument(full, DocumentKind.Image, 1, null);
    }

    /// <summary>
    /// ページを画像として取り出す。呼び出し側が Dispose する独立した Bitmap を返す
    /// （プレビュー用と OCR 用で同じ Bitmap を共有しないこと）。
    /// </summary>
    /// <param name="dpi">PDF の描画解像度。画像ファイルでは無視する。</param>
    /// <param name="maxLongEdge">長辺の上限（px）。超える場合は縮小する。</param>
    public async Task<Bitmap> RenderPageAsync(int pageIndex, int dpi, int maxLongEdge)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, PageCount);
        Bitmap bitmap = Kind == DocumentKind.Pdf
            ? await RenderPdfPageAsync(pageIndex, dpi, maxLongEdge)
            : LoadImage(Path);
        return FitWithin(bitmap, maxLongEdge);
    }

    private async Task<Bitmap> RenderPdfPageAsync(int pageIndex, int dpi, int maxLongEdge)
    {
        using PdfPage page = _pdf!.GetPage((uint)pageIndex);
        // page.Size は 96 DPI 基準の DIP 単位。
        double scale = Math.Max(dpi, 36) / 96.0;
        double width = page.Size.Width * scale;
        double height = page.Size.Height * scale;
        double longEdge = Math.Max(width, height);
        if (longEdge > maxLongEdge)
        {
            double shrink = maxLongEdge / longEdge;
            width *= shrink;
            height *= shrink;
        }
        var options = new PdfPageRenderOptions
        {
            DestinationWidth = (uint)Math.Max(1, Math.Round(width)),
            DestinationHeight = (uint)Math.Max(1, Math.Round(height)),
            BackgroundColor = WinColor.FromArgb(255, 255, 255, 255),
        };
        using var stream = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(stream, options);
        using Stream managed = stream.AsStreamForRead();
        using var buffer = new MemoryStream();
        await managed.CopyToAsync(buffer);
        buffer.Position = 0;
        using var image = Image.FromStream(buffer);
        return Flatten(image);
    }

    /// <summary>PNG / JPEG を読み込む。ファイルをロックしないよう一度メモリへ写し、EXIF の向きを反映する。</summary>
    private static Bitmap LoadImage(string path)
    {
        using var buffer = new MemoryStream(File.ReadAllBytes(path));
        Image image;
        try { image = Image.FromStream(buffer); }
        catch (ArgumentException ex) { throw new InvalidDataException(Strings.ImageLoadFailed, ex); }
        using (image)
        {
            ApplyExifOrientation(image);
            return Flatten(image);
        }
    }

    private static void ApplyExifOrientation(Image image)
    {
        const int OrientationId = 0x0112;
        if (!image.PropertyIdList.Contains(OrientationId)) return;
        PropertyItem? item = image.GetPropertyItem(OrientationId);
        if (item?.Value is not { Length: >= 2 } value) return;
        int orientation = BitConverter.ToUInt16(value, 0);
        RotateFlipType? flip = orientation switch
        {
            2 => RotateFlipType.RotateNoneFlipX,
            3 => RotateFlipType.Rotate180FlipNone,
            4 => RotateFlipType.Rotate180FlipX,
            5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone,
            7 => RotateFlipType.Rotate270FlipX,
            8 => RotateFlipType.Rotate270FlipNone,
            _ => null,
        };
        if (flip is { } type) image.RotateFlip(type);
    }

    /// <summary>
    /// 32bpp の独立した Bitmap に白背景で描き写す。透過 PNG の透明部分が黒として OCR に渡るのを防ぎ、
    /// 元ストリームへの依存も切る。
    /// </summary>
    private static Bitmap Flatten(Image image)
    {
        var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        bitmap.SetResolution(96, 96);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        var rect = new Rectangle(0, 0, image.Width, image.Height);
        g.DrawImage(image, rect, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
        return bitmap;
    }

    private static Bitmap FitWithin(Bitmap source, int maxLongEdge)
    {
        int longEdge = Math.Max(source.Width, source.Height);
        if (longEdge <= maxLongEdge) return source;
        double scale = (double)maxLongEdge / longEdge;
        int w = Math.Max(1, (int)Math.Round(source.Width * scale));
        int h = Math.Max(1, (int)Math.Round(source.Height * scale));
        var resized = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        resized.SetResolution(96, 96);
        using (Graphics g = Graphics.FromImage(resized))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.White);
            g.DrawImage(source, new Rectangle(0, 0, w, h));
        }
        source.Dispose();
        return resized;
    }

}
