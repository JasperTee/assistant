using System.Security.Cryptography;
using Grpc.Core;
using Housing.Api.Contracts;

namespace TelegramApp.Infrastructure.Workbook;

/// <summary>
/// The owner's one workbook, in a folder of their own (ADR-62): brought up to date from the housing service, and never written over a change
/// the owner has not confirmed.
/// </summary>
/// <param name="housing">The housing service's questions.</param>
/// <param name="folder">The folder it is in.</param>
/// <param name="zone">The owner's time zone.</param>
public sealed class HousingWorkbook(Queries.QueriesClient housing, string folder, TimeZoneInfo zone)
{
    /// <summary>The workbook's file name.</summary>
    public const string FileName = "housing.xlsx";

    /// <summary>The hidden copy of what the app wrote last: a difference from it is the owner's change.</summary>
    public const string LastWrittenName = ".housing.last.xlsx";

    // Excel keeps this file beside a workbook for as long as it is open
    private const string OpenMark = $"~${FileName}";

    private string Workbook => Path.Combine(folder, FileName);

    private string LastWritten => Path.Combine(folder, LastWrittenName);

    private bool IsOpen => File.Exists(Path.Combine(folder, OpenMark));

    /// <summary>Show in the workbook what the housing service keeps for the owner.</summary>
    /// <param name="ownerId">The owner's id in the housing service.</param>
    /// <param name="cancellationToken">Stops it; the workbook is then as it was.</param>
    /// <returns>Whether it was written, or why not.</returns>
    public async Task<WorkbookState> UpdateAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        if (!File.Exists(Workbook))
        {
            return WorkbookState.Missing;
        }

        if (IsOpen)
        {
            return WorkbookState.Open;
        }

        byte[] before = Fingerprint(Workbook);
        using WorkbookFile file = new WorkbookFile(Workbook);
        if (IsChanged(file, before))
        {
            return WorkbookState.Changed;
        }

        Everything all = await housing.GetEverythingAsync(
            new Google.Protobuf.WellKnownTypes.Empty(), new Metadata { { "owner-id", ownerId.ToString() } }, cancellationToken: cancellationToken);
        WorkbookRows rows = new WorkbookRows(all, file.Word, file.TenantCodes(), zone);
        file.WriteOwner(rows.Owner());
        foreach (string sheet in SheetKeys.Edited.Keys)
        {
            file.Update(sheet, rows.Of(sheet));
        }

        foreach (string sheet in SheetKeys.Shown)
        {
            file.Rewrite(sheet, rows.Of(sheet));
        }

        return Replace(file, before);
    }

    private static byte[] Fingerprint(string path) => SHA256.HashData(File.ReadAllBytes(path));

    private static void MakePrivate(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    // saving in Excel changes the file even when the owner changed nothing, so its content is compared
    private bool IsChanged(WorkbookFile file, byte[] fingerprint)
    {
        if (!File.Exists(LastWritten))
        {
            return !file.HasSameContent(null);
        }

        if (fingerprint.SequenceEqual(Fingerprint(LastWritten)))
        {
            return false;
        }

        using WorkbookFile last = new WorkbookFile(LastWritten);
        return !file.HasSameContent(last);
    }

    private WorkbookState Replace(WorkbookFile file, byte[] before)
    {
        // a name that ends in .xlsx, or the library does not know the format
        string made = Path.Combine(folder, ".housing.new.xlsx");
        file.SaveAs(made);
        MakePrivate(made);
        if (IsOpen)
        {
            File.Delete(made);
            return WorkbookState.Open;
        }

        if (!Fingerprint(Workbook).SequenceEqual(before))
        {
            File.Delete(made);
            return WorkbookState.Changed;
        }

        // the workbook first: if the app stops between the two, the copy is the older one and no change of the owner looks undone
        File.Move(made, Workbook, overwrite: true);
        File.Copy(Workbook, LastWritten, overwrite: true);
        MakePrivate(LastWritten);
        return WorkbookState.Written;
    }
}
