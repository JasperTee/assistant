using System.Security.Cryptography;
using Grpc.Core;
using Housing.Api.Contracts;

namespace TelegramApp.Infrastructure.Workbook;

/// <summary>
/// The owner's one workbook, in a folder of their own (ADR-62): what they typed is listed and saved in the housing service at their button,
/// and the workbook is brought up to date from the service, never over a change they have not confirmed.
/// </summary>
/// <param name="housing">The calls to the housing service.</param>
/// <param name="owners">The owner's id in the housing service, and their move-in rule.</param>
/// <param name="folder">The folder it is in.</param>
/// <param name="zone">The owner's time zone.</param>
/// <param name="time">The clock.</param>
public sealed class HousingWorkbook(CallInvoker housing, IHousingOwner owners, string folder, TimeZoneInfo zone, TimeProvider time) : IWorkbook
{
    /// <summary>The workbook's file name.</summary>
    public const string FileName = "housing.xlsx";

    /// <summary>The hidden copy of what the app wrote last: it tells a changed code from a removal, and a change on a sheet not read yet.</summary>
    public const string LastWrittenName = ".housing.last.xlsx";

    // Excel keeps this file beside a workbook for as long as it is open
    private const string OpenMark = $"~${FileName}";

    private readonly Queries.QueriesClient _queries = new Queries.QueriesClient(housing);

    // the last list and what was read to make it: the ids the service gives as it is saved go beside the rows they came from
    private (WorkbookCheck Check, WorkbookChanges Changes)? _listed;

    private string Workbook => Path.Combine(folder, FileName);

    private string LastWritten => Path.Combine(folder, LastWrittenName);

    private bool IsOpen => File.Exists(Path.Combine(folder, OpenMark));

    /// <inheritdoc/>
    public async Task<WorkbookCheck> CheckAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(Workbook) || IsOpen)
        {
            return new WorkbookCheck(File.Exists(Workbook) ? WorkbookAnswer.Open : WorkbookAnswer.Missing, [], [], []);
        }

        byte[] before = Fingerprint(Workbook);
        Guid? ownerId = await owners.GetAsync(cancellationToken);
        Everything? all = ownerId is { } id ? await GetEverythingAsync(id, cancellationToken) : null;
        using WorkbookFile file = new WorkbookFile(Workbook);
        using WorkbookFile? last = File.Exists(LastWritten) ? new WorkbookFile(LastWritten) : null;
        bool moveIns = await owners.MoveInsOnAsync(cancellationToken);
        WorkbookChanges changes = new WorkbookChanges(file, last, all, ownerId, Today(), housing, owners, moveIns, zone);
        if (changes.Problems.Count > 0)
        {
            return new WorkbookCheck(WorkbookAnswer.Problems, changes.Problems, [], before);
        }

        if (changes.Changes.Count > 0)
        {
            WorkbookCheck check = new WorkbookCheck(WorkbookAnswer.Changes, [], changes.Changes, before);
            _listed = (check, changes);
            return check;
        }

        return new WorkbookCheck(
            file.HasSameUnread(last) && !changes.Waiting && all is not null ? Write(file, all, before) : WorkbookAnswer.OtherSheets, [], [], before);
    }

    /// <inheritdoc/>
    public async Task<WorkbookSaved> SaveAsync(WorkbookCheck check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (!File.Exists(Workbook) || IsOpen)
        {
            return new WorkbookSaved(File.Exists(Workbook) ? WorkbookAnswer.Open : WorkbookAnswer.Missing, 0);
        }

        byte[] before = Fingerprint(Workbook);
        if (!before.SequenceEqual(check.Fingerprint))
        {
            return new WorkbookSaved(WorkbookAnswer.ChangedSince, 0);
        }

        for (int index = 0; index < check.Changes.Count; index++)
        {
            try
            {
                await check.Changes[index].SaveAsync(cancellationToken);
            }
            catch (RpcException refused) when (!cancellationToken.IsCancellationRequested)
            {
                return new WorkbookSaved(WorkbookAnswer.Refused, index, refused.Status.Detail);
            }
        }

        Guid? ownerId = await owners.GetAsync(cancellationToken);
        using WorkbookFile file = new WorkbookFile(Workbook);
        using WorkbookFile? last = File.Exists(LastWritten) ? new WorkbookFile(LastWritten) : null;
        WorkbookChanges? listed = _listed is { } pair && ReferenceEquals(pair.Check, check) ? pair.Changes : null;
        foreach ((string sheet, int row, string given) in listed?.Given ?? [])
        {
            file.SetCell(sheet, row, "id", given);
        }

        if (ownerId is not { } id || listed is null || listed.Waiting || !file.HasSameUnread(last))
        {
            // the ids at least, or what was saved from their rows would be saved again next time
            return new WorkbookSaved(listed?.Given.Count > 0 ? Keep(file, before, WorkbookAnswer.OtherSheets) : WorkbookAnswer.OtherSheets, check.Changes.Count);
        }

        return new WorkbookSaved(Write(file, await GetEverythingAsync(id, cancellationToken), before), check.Changes.Count);
    }

    private static byte[] Fingerprint(string path) => SHA256.HashData(File.ReadAllBytes(path));

    private static void MakePrivate(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private async Task<Everything> GetEverythingAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await _queries.GetEverythingAsync(new Google.Protobuf.WellKnownTypes.Empty(), new Metadata { { "owner-id", ownerId.ToString() } }, cancellationToken: cancellationToken);

    private DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);

    // show in the workbook what the service keeps: the sheets the owner edits row by row in place, the others again whole
    private WorkbookAnswer Write(WorkbookFile file, Everything all, byte[] before)
    {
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

        WorkbookAnswer answer = Keep(file, before, WorkbookAnswer.Written);
        if (answer == WorkbookAnswer.Written)
        {
            File.Copy(Workbook, LastWritten, overwrite: true);
            MakePrivate(LastWritten);
        }

        return answer;
    }

    // save the workbook in its place, unless the owner opened or changed it meanwhile
    private WorkbookAnswer Keep(WorkbookFile file, byte[] before, WorkbookAnswer done)
    {
        // a name that ends in .xlsx, or the library does not know the format
        string made = Path.Combine(folder, ".housing.new.xlsx");
        file.SaveAs(made);
        MakePrivate(made);
        if (IsOpen)
        {
            File.Delete(made);
            return WorkbookAnswer.Open;
        }

        if (!Fingerprint(Workbook).SequenceEqual(before))
        {
            File.Delete(made);
            return WorkbookAnswer.ChangedSince;
        }

        // the workbook before its copy: if the app stops between the two, the copy is the older one and no change of the owner looks undone
        File.Move(made, Workbook, overwrite: true);
        return done;
    }
}
