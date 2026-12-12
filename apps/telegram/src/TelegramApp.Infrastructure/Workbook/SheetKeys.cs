namespace TelegramApp.Infrastructure.Workbook;

/// <summary>The workbook's sheets, by the name their columns start with: "rooms" for "rooms.code".</summary>
internal static class SheetKeys
{
    /// <summary>The sheet of the owner's own details: one named cell for each, not a table.</summary>
    public const string Owner = "owner";

    /// <summary>The sheet of the tenants, whose codes exist only in the workbook.</summary>
    public const string Tenants = "tenants";

    /// <summary>The sheets the owner edits, with the columns that tell one row from another.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Edited { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        ["areas"] = ["code"],
        ["charge_types"] = ["area", "code"],
        ["rooms"] = ["area", "code"],
        ["prices"] = ["room", "charge_type"],
        ["meters"] = ["room", "charge_type", "installed_on"],
        ["readings"] = ["room", "charge_type", "read_on", "value"],
        [Tenants] = ["id"],
        ["leases"] = ["id"],
        ["residents"] = ["room", "tenant"],
        ["cards"] = ["id"],
        ["registrations"] = ["id"],
    };

    /// <summary>The sheets the app reads back today, in the order their changes are saved; the owner's own sheet comes first.</summary>
    public static IReadOnlyList<string> ReadBack { get; } =
        ["areas", "charge_types", "rooms", "prices", "meters", "readings", Tenants, "leases", "residents", "cards", "registrations"];

    /// <summary>The owner's details the app reads back today; the ID details go on their new leases.</summary>
    public static IReadOnlyList<string> OwnerReadBack { get; } = ["last_name", "first_name", "phone", "zalo", "email", "identity_number", "address", "birth_date"];

    /// <summary>The sheets only to look at: written again whole each time.</summary>
    public static IReadOnlyList<string> Shown { get; } = ["invoices", "charges", "payments", "files", "history"];
}
