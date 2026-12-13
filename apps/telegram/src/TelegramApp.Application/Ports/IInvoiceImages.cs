namespace TelegramApp.Application.Ports;

/// <summary>The images of issued invoices (ADR-49, ADR-52): drawn from their lines, saved in the app's folder of invoice images.</summary>
public interface IInvoiceImages
{
    /// <summary>Draw an issued invoice as a PNG and save it; the same number again replaces the file.</summary>
    /// <param name="number">The invoice's number, such as "2026-12-001".</param>
    /// <param name="lines">What it says, in the owner's language: the area's name first, then line by line, the total last.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>Where it is.</returns>
    Task<SavedImage> SaveAsync(string number, IReadOnlyList<string> lines, CancellationToken cancellationToken);
}

/// <summary>Where an invoice's image is saved.</summary>
/// <param name="FileName">The file's name, such as "2026-12-001.png".</param>
/// <param name="Path">Its folder inside the folder of invoice images, such as "2026-12".</param>
/// <param name="FullPath">The whole path on this machine, to send it.</param>
public sealed record SavedImage(string FileName, string Path, string FullPath);
