using SkiaSharp;
using TelegramApp.Infrastructure.Bills;

namespace TelegramApp.Infrastructure.Tests;

// the images of issued invoices (ADR-49, ADR-52); fake rooms and numbers only
public sealed class InvoiceImagesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"invoices-{Guid.CreateVersion7()}");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task Save_AnInvoice_APngInItsMonthFolderReplacedWhenDrawnAgain()
    {
        InvoiceImages images = new InvoiceImages(_folder);
        string[] lines = ["Area 1", "Room AT1_P1, invoice 2026-12-001", "Issued on 12/6/2026, due on 12/11/2026", "Rent: 2,800,000", "Total: 2,800,000"];

        await images.SaveAsync("2026-12-001", ["old"], CancellationToken.None);
        SavedImage saved = await images.SaveAsync("2026-12-001", lines, CancellationToken.None);

        Assert.Equal(("2026-12-001.png", "2026-12", Path.Combine(_folder, "2026-12", "2026-12-001.png")), (saved.FileName, saved.Path, saved.FullPath));
        Assert.Single(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories));
        using SKBitmap drawn = SKBitmap.Decode(saved.FullPath);
        Assert.Equal(900, drawn.Width);
    }

    [Fact]
    public void Draw_MoreLines_ATallerImage()
    {
        using SKBitmap shorter = SKBitmap.Decode(InvoiceImages.Draw(["Area 1", "Room AT1_P1", "Total: 1"]));
        using SKBitmap longer = SKBitmap.Decode(InvoiceImages.Draw(["Area 1", "Room AT1_P1", "Water: 10", "Rent: 1", "Total: 1"]));
        using SKBitmap wrapped = SKBitmap.Decode(InvoiceImages.Draw(["Area 1", string.Join(' ', Enumerable.Repeat("Electricity", 30)), "Total: 1"]));

        Assert.True(longer.Height > shorter.Height);
        Assert.True(wrapped.Height > shorter.Height);
    }
}
