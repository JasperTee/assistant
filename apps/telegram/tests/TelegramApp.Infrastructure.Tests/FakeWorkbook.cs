using ClosedXML.Excel;

namespace TelegramApp.Infrastructure.Tests;

// a small workbook in a folder of its own, built like the owner's: headings on row 4, a name on each, the words on a hidden sheet
internal sealed class FakeWorkbook : IDisposable
{
    public const int FirstRow = 5;
    public const int PreparedRows = 3;

    private static readonly Dictionary<string, string> Sheets = new Dictionary<string, string>
    {
        ["areas"] = "code name address collection_day due_days check removed_on",
        ["charge_types"] = "area code name method unit_price unit check room_kinds",
        ["rooms"] = "area code name full_code check removed_on kind",
        ["prices"] = "room charge_type price check",
        ["meters"] = "room charge_type installed_on start_value check retired_on behind",
        ["tenants"] = "code last_name first_name phone zalo email birth_date identity_number address full_name check other_contact id",
        ["leases"] = "number room tenant tenant_name signed_on start_on contract_end_on monthly_rent deposit max_occupants terms others check ended_on end_reason payment_day id",
        ["residents"] = "room tenant full_name moved_in_on check",
        ["readings"] = "room charge_type read_on value previous usage unit_price amount check",
        ["cards"] = "tenant full_name number last_name first_name birth_date sex nationality place_of_origin place_of_residence issued_on expires_on check id",
        ["registrations"] = "tenant full_name identity_number last_name first_name birth_date address start_on expires_on registered_by confirmed_on check id",
        ["invoices"] = "number room year month status issued_on due_on total paid balance moved_in_on note void_reason",
        ["charges"] = "invoice room year month name status start_on end_on added_on meter quantity unit unit_price amount note cancel_reason",
        ["payments"] = "invoice room paid_on amount",
        ["files"] = "document holder content_type size location path saved_at sha256",
        ["history"] = "at command target",
    };

    public FakeWorkbook()
    {
        using XLWorkbook book = new XLWorkbook();
        foreach ((string key, string columns) in Sheets)
        {
            IXLWorksheet sheet = book.AddWorksheet(key);
            int column = 0;
            foreach (string name in columns.Split(' '))
            {
                IXLCell heading = sheet.Cell(FirstRow - 1, ++column);
                heading.Value = name;
                book.DefinedNames.Add($"{key}.{name}", heading.AsRange());
                IXLRange prepared = sheet.Range(FirstRow, column, FirstRow + PreparedRows - 1, column);
                prepared.Style.Fill.BackgroundColor = XLColor.LightGray;
                if (name is "check" or "full_code" or "full_name" or "tenant_name" or "previous" or "usage" || (key == "readings" && name is "unit_price" or "amount"))
                {
                    foreach (IXLCell cell in prepared.Cells())
                    {
                        cell.FormulaA1 = $"A{cell.Address.RowNumber}&\"!\"";
                    }
                }
            }
        }

        IXLWorksheet owner = book.AddWorksheet("owner");
        int row = 0;
        foreach (string name in "last_name first_name phone identity_number address birth_date zalo email other_contact".Split(' '))
        {
            owner.Cell(++row, 1).Value = $"Owner's {name}";
            book.DefinedNames.Add($"owner.{name}", owner.Cell(row, 2).AsRange());
        }

        IXLWorksheet words = book.AddWorksheet("words").Hide();
        string[] known = ["ChargeMethod.Metered=By meter", "InvoiceStatus.Issued=Sent", "RoomKind.House=Whole house", "RoomKind.Room=One room", "Person.Owner=ME", "Document.Lease=Lease paper", "Command.AddRoom=New room", "LocationKind.Server=At home"];
        for (int index = 0; index < known.Length; index++)
        {
            string[] parts = known[index].Split('.', '=');
            words.Cell(index + 1, 1).InsertData(new[] { parts }, transpose: false);
        }

        book.DefinedNames.Add("words", words.Range(1, 1, known.Length, 3));
        book.SaveAs(Path);
    }

    public string Folder { get; } = Directory.CreateTempSubdirectory("workbook-").FullName;

    public string Path => System.IO.Path.Combine(Folder, HousingWorkbook.FileName);

    public void Dispose() => Directory.Delete(Folder, recursive: true);

    /// <summary>Do what the owner does in Excel: open, change, save.</summary>
    public void Edit(Action<XLWorkbook> change)
    {
        using XLWorkbook book = new XLWorkbook(Path);
        change(book);
        book.Save();
    }

    /// <summary>Type in cells as the owner does: a sheet, a row counted from the first, and the values by column name; null empties a cell.</summary>
    public void Type(string sheet, int index, params (string Column, object? Value)[] cells) => Edit(book =>
    {
        foreach ((string column, object? value) in cells)
        {
            IXLCell heading = Heading(book, $"{sheet}.{column}");
            heading.Worksheet.Cell(FirstRow + index, heading.Address.ColumnNumber).Value = value switch
            {
                null => Blank.Value,
                string text => text,
                int number => number,
                double number => number,
                DateTime day => day,
                _ => throw new ArgumentException("Not a cell's value.", nameof(cells)),
            };
        }
    });

    /// <summary>Type the owner's own details.</summary>
    public void TypeOwner(params (string Name, string? Value)[] details) => Edit(book =>
    {
        foreach ((string name, string? value) in details)
        {
            Heading(book, $"owner.{name}").Value = value is null ? Blank.Value : value;
        }
    });

    /// <summary>One of the owner's own details, as text.</summary>
    public string Owner(string name)
    {
        using XLWorkbook book = new XLWorkbook(Path);
        return Heading(book, $"owner.{name}").GetString();
    }

    /// <summary>Take rows away as the owner does, deleting them.</summary>
    public void DeleteRow(string sheet, int index) => Edit(book => book.Worksheet(sheet).Row(FirstRow + index).Delete());

    /// <summary>A column of a sheet from its first row, as text; formulas show as "=...".</summary>
    public List<string> Column(string name, int rows = PreparedRows)
    {
        using XLWorkbook book = new XLWorkbook(Path);
        IXLCell heading = Heading(book, name);
        return Enumerable.Range(FirstRow, rows).Select(row => heading.Worksheet.Cell(row, heading.Address.ColumnNumber))
            .Select(cell => cell.HasFormula ? $"={cell.FormulaA1}" : cell.Value.IsDateTime ? cell.GetDateTime().ToString("yyyy-MM-dd HH:mm", null) : cell.Value.ToString(null)).ToList();
    }

    public static IXLCell Heading(XLWorkbook book, string name) => book.DefinedNames.DefinedName(name).Ranges.First().FirstCell();
}
