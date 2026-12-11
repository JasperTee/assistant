namespace Housing.Domain.Billing.Entities;

/// <summary>
/// One kind of money an area takes, such as rent, electricity, a deposit or a late penalty (ADR-27). Every <see cref="Charge"/> belongs
/// to one, so the owner can always add up what each kind brought in.
/// </summary>
public sealed class ChargeType
{
    private List<RoomKind> _roomKinds = [];

    internal ChargeType(Guid id, string code, string name, ChargeMethod method, decimal? unitPrice, string? unit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (method == ChargeMethod.Metered && string.IsNullOrWhiteSpace(unit))
        {
            throw new InvoiceException(InvoiceException.MeteredTypeNeedsUnit);
        }

        Id = id;
        Code = code;
        Name = name.Trim();
        Method = method;
        Unit = unit?.Trim();
        ChangePrice(unitPrice);
    }

    /// <summary>The type's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The short code the owner and the app use, such as "RENT" or "ELEC"; unique within the area (ADR-41).</summary>
    public string Code { get; private set; }

    /// <summary>The name printed on invoices, such as "Rent" or "Electricity"; each charge keeps the name it was made with.</summary>
    public string Name { get; private set; }

    /// <summary>How the charge is worked out.</summary>
    public ChargeMethod Method { get; }

    /// <summary>
    /// The price per unit (metered), per person (per person) or per room (per room) for one period, or the default amount of a manual
    /// charge. Required for metered and per-person types; a per-room type may leave it to each room, a manual type to each charge.
    /// </summary>
    public decimal? UnitPrice { get; private set; }

    /// <summary>The unit printed for a metered type, such as "kWh"; null for the others.</summary>
    public string? Unit { get; }

    /// <summary>The kinds of room that pay it, or none when every kind does (ADR-60).</summary>
    public IReadOnlyList<RoomKind> RoomKinds => _roomKinds.AsReadOnly();

    /// <summary>Change the name printed on invoices from now on, such as into the owner's language; charges already made keep theirs.</summary>
    /// <param name="name">The new name.</param>
    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }

    // the area checks the code is new in it and is not RENT or DEPOSIT
    internal void ChangeCode(string code) => Code = code;

    // the area checks first that the type can be limited
    internal void LimitTo(IEnumerable<RoomKind> kinds) => _roomKinds = kinds.Distinct().Order().ToList();

    internal bool IsFor(RoomKind kind) => _roomKinds.Count == 0 || _roomKinds.Contains(kind);

    /// <summary>Change the price; it applies from the next invoice, and issued invoices keep the price they used.</summary>
    /// <param name="unitPrice">The new price, or null where the type allows none.</param>
    public void ChangePrice(decimal? unitPrice)
    {
        if (unitPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unitPrice), unitPrice, "A price cannot be negative.");
        }

        if (unitPrice is null && Method is ChargeMethod.Metered or ChargeMethod.PerPerson)
        {
            throw new InvoiceException(InvoiceException.PriceNeeded);
        }

        UnitPrice = unitPrice;
    }
}
