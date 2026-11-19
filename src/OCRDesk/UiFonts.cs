namespace OCRDesk;

/// <summary>表示言語に合わせたフォント。入っていないフォントを指定すると Microsoft Sans Serif に置き換わるので、有無を確かめて選ぶ。</summary>
internal static class UiFonts
{
    /// <summary>画面全体のフォント。日本語では Yu Gothic UI、英語ではシステムの既定（Segoe UI）。</summary>
    public static Font Ui { get; } = Strings.IsJapanese && IsInstalled("Yu Gothic UI")
        ? new Font("Yu Gothic UI", 9.5f)
        : SystemFonts.MessageBoxFont ?? Control.DefaultFont;

    /// <summary>OCR 結果のフォント。言語に関係なく日本語を含みうるので、日本語の字形がきれいなものを優先する。</summary>
    public static Font Result { get; } = new(FirstInstalled("BIZ UDGothic", "Yu Gothic UI", "Meiryo UI", "Segoe UI"), 11f);

    private static string FirstInstalled(params string[] names) =>
        names.FirstOrDefault(IsInstalled) ?? Control.DefaultFont.FontFamily.Name;

    private static bool IsInstalled(string name)
    {
        using var font = new Font(name, 9f);
        return font.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
    }
}
