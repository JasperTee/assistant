using System.Globalization;
using ClosedXML.Excel;

namespace TelegramApp.Infrastructure.Workbook;

/// <summary>
/// The owner's workbook, opened. Every column and cell the app uses has an English name in it, such as "rooms.code", so the owner can move
/// columns, and the words it shows come from its hidden sheet: the code holds no word of the owner's language (ADR-62).
/// </summary>
internal sealed class WorkbookFile : IDisposable
{
    private readonly XLWorkbook _book;
    private readonly Dictionary<string, IXLCell> _named;
    private readonly Dictionary<string, string> _words;

    /// <summary>Open a workbook.</summary>
    /// <param name="path">The file.</param>
    public WorkbookFile(string path)
    {
        _book = new XLWorkbook(path);
        _named = _book.DefinedNames
            .Where(name => name.Name.Contains('.', StringComparison.Ordinal) && name.Ranges.Count > 0)
            .ToDictionary(name => name.Name, name => name.Ranges.First().FirstCell());
        _words = _book.DefinedNames.DefinedName("words").Ranges.First().Rows()
            .ToDictionary(row => $"{row.Cell(1).GetString()}.{row.Cell(2).GetString()}", row => row.Cell(3).GetString());
    }

    /// <inheritdoc/>
    public void Dispose() => _book.Dispose();

    /// <summary>What the workbook calls a value of a fixed choice, such as "Metered" of "ChargeMethod".</summary>
    /// <param name="kind">The choice.</param>
    /// <param name="value">The value.</param>
    /// <returns>The owner's word, or the value itself when the workbook has none.</returns>
    public string Word(string kind, string value) => _words.GetValueOrDefault($"{kind}.{value}", value);

    /// <summary>The value of a fixed choice the workbook calls by a word: the reverse of <see cref="Word"/>.</summary>
    /// <param name="kind">The choice.</param>
    /// <param name="word">What the owner typed.</param>
    /// <returns>The value, or null when the workbook has no such word.</returns>
    public string? ValueOf(string kind, string word) =>
        _words.Where(pair => pair.Key.StartsWith($"{kind}.", StringComparison.Ordinal) && string.Equals(pair.Value, word.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Key[(kind.Length + 1)..]).FirstOrDefault();

    /// <summary>The rows of a sheet with something typed in them, by their number, each cell as text: a day as "2026-12-05T00:00:00".</summary>
    /// <param name="sheet">The sheet's name.</param>
    /// <returns>The rows.</returns>
    public SortedDictionary<int, IReadOnlyDictionary<string, string>> Rows(string sheet) => Read(sheet);

    /// <summary>The owner's own details as text, by name.</summary>
    /// <returns>The details.</returns>
    public Dictionary<string, string> OwnerDetails() =>
        _named.Where(name => name.Key.StartsWith($"{SheetKeys.Owner}.", StringComparison.Ordinal))
            .ToDictionary(name => name.Key[(SheetKeys.Owner.Length + 1)..], name => name.Value.HasFormula ? string.Empty : ToText(name.Value.Value));

    /// <summary>What the owner sees as the name of a sheet.</summary>
    /// <param name="sheet">The sheet's name, such as "rooms".</param>
    /// <returns>The tab's name.</returns>
    public string Tab(string sheet) => _named.First(name => name.Key.StartsWith($"{sheet}.", StringComparison.Ordinal)).Value.Worksheet.Name;

    /// <summary>What the owner sees as the name of a column, or of one of their own details.</summary>
    /// <param name="sheet">The sheet's name.</param>
    /// <param name="column">The column's name, such as "code".</param>
    /// <returns>Its heading; for the owner's details, the words on its left.</returns>
    public string Heading(string sheet, string column)
    {
        IXLCell cell = _named[$"{sheet}.{column}"];
        return (sheet == SheetKeys.Owner ? cell.CellLeft() : cell).GetString().Trim();
    }

    /// <summary>
    /// Whether what the owner can edit on the sheets the app does not read back yet is the same here as in another workbook (the hidden copy).
    /// </summary>
    /// <param name="other">The other workbook, or null for an empty one.</param>
    /// <returns>True when it is.</returns>
    public bool HasSameUnread(WorkbookFile? other)
    {
        List<string> here = Unread();
        return other is null ? here.Count == 0 : here.SequenceEqual(other.Unread());
    }

    /// <summary>The same text for a value as for a cell that holds it.</summary>
    /// <param name="value">A text, a number or a day.</param>
    /// <returns>The text.</returns>
    public static string TextOf(object? value) => ToText(ToCell(value));

    /// <summary>The code of each tenant in the workbook ("K1"), by their id.</summary>
    /// <returns>The codes.</returns>
    public Dictionary<string, string> TenantCodes()
    {
        Dictionary<string, string> codes = new Dictionary<string, string>();
        foreach (IReadOnlyDictionary<string, string> row in Read(SheetKeys.Tenants).Values)
        {
            if (row["id"].Length > 0 && row["code"].Length > 0)
            {
                codes[row["id"]] = row["code"];
            }
        }

        return codes;
    }

    /// <summary>Write one cell of a row the owner typed, such as the id the service gave to what it saved from it.</summary>
    /// <param name="sheet">The sheet's name.</param>
    /// <param name="row">The row's number.</param>
    /// <param name="column">The column's name.</param>
    /// <param name="value">The value.</param>
    public void SetCell(string sheet, int row, string column, string value) => Cell(_named[$"{sheet}.{column}"], row).Value = value;

    /// <summary>Write the owner's own details.</summary>
    /// <param name="cells">The details by name.</param>
    public void WriteOwner(IReadOnlyDictionary<string, object?> cells)
    {
        foreach ((string column, object? value) in cells)
        {
            _named[$"{SheetKeys.Owner}.{column}"].Value = ToCell(value);
        }
    }

    /// <summary>
    /// Bring a sheet the owner edits up to date: a row is found by its key and changed in place, so the owner's own columns stay beside it;
    /// a new one takes the first empty row, and one that is no longer there is emptied.
    /// </summary>
    /// <param name="sheet">The sheet's name.</param>
    /// <param name="rows">Everything it has to show.</param>
    public void Update(string sheet, IReadOnlyList<SheetRow> rows)
    {
        Dictionary<string, IXLCell> columns = Columns(sheet);
        IReadOnlyList<string> keys = SheetKeys.Edited[sheet];
        SortedDictionary<int, IReadOnlyDictionary<string, string>> written = Read(sheet);
        ILookup<string, int> places = written.ToLookup(row => Key(keys, column => row.Value[column]), row => row.Key);
        HashSet<int> kept = new HashSet<int>();
        List<SheetRow> added = new List<SheetRow>();
        int formatted = LastRow(columns);
        foreach (SheetRow row in rows)
        {
            int place = places[Key(keys, column => ToText(ToCell(row.Cells[column])))].FirstOrDefault(number => !kept.Contains(number));
            if (place == 0)
            {
                added.Add(row);
                continue;
            }

            kept.Add(place);
            Write(columns, place, formatted, row);
        }

        foreach (int gone in written.Keys.Where(number => !kept.Contains(number)))
        {
            Clear(columns, gone);
        }

        int next = FirstRow(columns);
        foreach (SheetRow row in added)
        {
            while (!IsFree(columns, next))
            {
                next++;
            }

            Write(columns, next++, formatted, row);
        }
    }

    /// <summary>Write a sheet the owner only looks at again, from its first row.</summary>
    /// <param name="sheet">The sheet's name.</param>
    /// <param name="rows">Everything it has to show, in order.</param>
    public void Rewrite(string sheet, IReadOnlyList<SheetRow> rows)
    {
        Dictionary<string, IXLCell> columns = Columns(sheet);
        int formatted = LastRow(columns);
        foreach (int number in Read(sheet).Keys)
        {
            Clear(columns, number);
        }

        for (int index = 0; index < rows.Count; index++)
        {
            Write(columns, FirstRow(columns) + index, formatted, rows[index]);
        }
    }

    /// <summary>Save it as a file; Excel works out the formulas when it opens it.</summary>
    /// <param name="path">The file.</param>
    public void SaveAs(string path)
    {
        _book.FullCalculationOnLoad = true;
        _book.SaveAs(path);
    }

    // a sheet or a detail of the owner the app does not read back yet, such as "leases" or "owner.address"
    private static bool IsUnread(string name) => name.StartsWith($"{SheetKeys.Owner}.", StringComparison.Ordinal)
        ? !SheetKeys.OwnerReadBack.Contains(name[(SheetKeys.Owner.Length + 1)..])
        : !SheetKeys.ReadBack.Contains(name);

    private static string Key(IReadOnlyList<string> keys, Func<string, string> valueOf) => string.Join('\n', keys.Select(valueOf));

    private static int FirstRow(Dictionary<string, IXLCell> columns) => columns.Values.First().Address.RowNumber + 1;

    // the last row with a value or a look; the rows after it have neither formulas nor borders
    private static int LastRow(Dictionary<string, IXLCell> columns) =>
        Math.Max(FirstRow(columns), columns.Values.First().Worksheet.LastRowUsed(XLCellsUsedOptions.All)!.RowNumber());

    private static IXLCell Cell(IXLCell heading, int row) => heading.Worksheet.Cell(row, heading.Address.ColumnNumber);

    private static XLCellValue ToCell(object? value) => value switch
    {
        null => Blank.Value,
        string text => text,
        int number => number,
        decimal number => number,
        DateOnly day => day.ToDateTime(TimeOnly.MinValue),
        DateTime moment => moment,
        _ => throw new ArgumentException($"A cell cannot hold a {value.GetType().Name}.", nameof(value)),
    };

    // the same text for a day or a number, whether the app, Excel or the owner wrote it
    private static string ToText(XLCellValue value) => value.Type switch
    {
        XLDataType.Blank => string.Empty,
        XLDataType.DateTime => value.GetDateTime().ToString("s", CultureInfo.InvariantCulture),
        XLDataType.Number => value.GetNumber().ToString("R", CultureInfo.InvariantCulture),
        _ => value.ToString(CultureInfo.InvariantCulture).Trim(),
    };

    private static bool IsFree(Dictionary<string, IXLCell> columns, int row) =>
        columns.Values.First().Worksheet.Row(row).CellsUsed(XLCellsUsedOptions.Contents).All(cell => cell.HasFormula);

    private static void Clear(Dictionary<string, IXLCell> columns, int row)
    {
        foreach (IXLCell heading in columns.Values)
        {
            if (Cell(heading, row) is { HasFormula: false } cell)
            {
                cell.Value = Blank.Value;
            }
        }
    }

    private static void Write(Dictionary<string, IXLCell> columns, int row, int formatted, SheetRow content)
    {
        if (row > formatted)
        {
            // past the prepared rows: the look and the formulas of the first one
            foreach (IXLCell heading in columns.Values)
            {
                Cell(heading, FirstRow(columns)).CopyTo(Cell(heading, row));
            }

            Clear(columns, row);
        }

        foreach ((string column, object? value) in content.Cells)
        {
            Cell(columns[column], row).Value = ToCell(value);
        }
    }

    private Dictionary<string, IXLCell> Columns(string sheet) =>
        _named.Where(name => name.Key.StartsWith($"{sheet}.", StringComparison.Ordinal))
            .ToDictionary(name => name.Key[(sheet.Length + 1)..], name => name.Value);

    // the rows with something typed in them, by their number; a cell with a formula is not typed
    private SortedDictionary<int, IReadOnlyDictionary<string, string>> Read(string sheet)
    {
        Dictionary<string, IXLCell> columns = Columns(sheet);
        SortedDictionary<int, IReadOnlyDictionary<string, string>> rows = new SortedDictionary<int, IReadOnlyDictionary<string, string>>();
        for (int row = FirstRow(columns); row <= LastRow(columns); row++)
        {
            Dictionary<string, string> cells = columns.ToDictionary(
                column => column.Key, column => Cell(column.Value, row) is { HasFormula: false } cell ? ToText(cell.Value) : string.Empty);
            if (cells.Values.Any(text => text.Length > 0))
            {
                rows[row] = cells;
            }
        }

        return rows;
    }

    // what the owner can edit and the app does not read back yet, as text; looks and their own columns do not count, and where a row stands
    // does not matter, so sorting a sheet is no change
    private List<string> Unread() =>
    [
        .. _named.Where(name => name.Key.StartsWith($"{SheetKeys.Owner}.", StringComparison.Ordinal) && IsUnread(name.Key))
            .Select(name => $"{name.Key}={ToText(name.Value.Value)}").Where(text => !text.EndsWith('=')).Order(StringComparer.Ordinal),
        .. SheetKeys.Edited.Keys.Where(IsUnread).SelectMany(sheet => Read(sheet).Values
            .Select(row => $"{sheet}:{string.Join('\n', row.OrderBy(cell => cell.Key, StringComparer.Ordinal).Select(cell => $"{cell.Key}={cell.Value}"))}")
            .Order(StringComparer.Ordinal)),
    ];
}
