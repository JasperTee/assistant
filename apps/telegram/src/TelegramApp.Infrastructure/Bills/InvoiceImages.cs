using SkiaSharp;

namespace TelegramApp.Infrastructure.Bills;

/// <summary>
/// Draws issued invoices as PNG files in a folder of month folders, such as "2026-12/2026-12-001.png" (ADR-49, ADR-52). The image holds
/// no person's name or phone and no bank details, so it is kept unencrypted.
/// </summary>
/// <param name="folder">The folder of invoice images.</param>
public sealed class InvoiceImages(string folder) : IInvoiceImages
{
    private const int Width = 900;
    private const int Margin = 48;
    private const float TitleSize = 34;
    private const float TextSize = 24;
    private const float Spacing = 1.5f;

    // the container has no system fonts but this one, which has every letter of Vietnamese; elsewhere the system's font
    private static readonly string[] Fonts = ["/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"];

    /// <inheritdoc/>
    public async Task<SavedImage> SaveAsync(string number, IReadOnlyList<string> lines, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentNullException.ThrowIfNull(lines);
        string month = number.Contains('-', StringComparison.Ordinal) ? number[..number.LastIndexOf('-')] : number;
        string fileName = $"{number}.png";
        string monthFolder = Path.Combine(folder, month);
        Directory.CreateDirectory(monthFolder);
        string fullPath = Path.Combine(monthFolder, fileName);
        await File.WriteAllBytesAsync(fullPath, Draw(lines), cancellationToken);
        return new SavedImage(fileName, month, fullPath);
    }

    // the first line large, a rule under it, the others wrapped to the width, the last one (the total) large again
    internal static byte[] Draw(IReadOnlyList<string> lines)
    {
        using SKTypeface typeface = Typeface();
        using SKFont title = new SKFont(typeface, TitleSize) { Embolden = true };
        using SKFont text = new SKFont(typeface, TextSize);
        List<(string Text, SKFont Font)> rows = [];
        for (int index = 0; index < lines.Count; index++)
        {
            SKFont font = index == 0 || index == lines.Count - 1 ? title : text;
            rows.AddRange(Wrap(lines[index], font).Select(row => (row, font)));
        }

        float height = (2 * Margin) + rows.Sum(row => row.Font.Size * Spacing) + TextSize;
        using SKBitmap bitmap = new SKBitmap(Width, (int)Math.Ceiling(height));
        using SKCanvas canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using SKPaint ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        float y = Margin;
        bool ruled = false;
        foreach ((string row, SKFont font) in rows)
        {
            if (!ruled && font != title)
            {
                canvas.DrawLine(Margin, y, Width - Margin, y, ink);
                y += TextSize / 2;
                ruled = true;
            }

            y += font.Size * Spacing;
            canvas.DrawText(row, Margin, y - (font.Size * (Spacing - 1)), SKTextAlign.Left, font, ink);
        }

        using SKData png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static SKTypeface Typeface() =>
        Fonts.Where(File.Exists).Select(SKTypeface.FromFile).FirstOrDefault(found => found is not null) ?? SKTypeface.CreateDefault();

    // words that do not fit go to the next row; a word longer than a row stays whole
    private static List<string> Wrap(string line, SKFont font)
    {
        List<string> rows = [];
        string row = string.Empty;
        foreach (string word in line.Split(' '))
        {
            string longer = row.Length == 0 ? word : $"{row} {word}";
            if (row.Length > 0 && font.MeasureText(longer) > Width - (2 * Margin))
            {
                rows.Add(row);
                row = word;
            }
            else
            {
                row = longer;
            }
        }

        rows.Add(row);
        return rows;
    }
}
