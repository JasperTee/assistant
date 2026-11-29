namespace Housing.Domain.Models;

/// <summary>A room for rent, with its own electricity sub-meter. Its leases and readings change only through its methods.</summary>
public sealed class Room
{
    private readonly List<Lease> _leases = [];
    private readonly List<MeterReading> _readings = [];

    internal Room(string id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name;
    }

    /// <summary>The room's short id, such as "P1".</summary>
    public string Id { get; }

    /// <summary>The room's display name, such as "Phòng 1".</summary>
    public string Name { get; }

    /// <summary>Every lease of this room, oldest first.</summary>
    public IReadOnlyList<Lease> Leases => _leases.AsReadOnly();

    /// <summary>Every meter reading of this room, oldest first.</summary>
    public IReadOnlyList<MeterReading> MeterReadings => _readings.AsReadOnly();

    /// <summary>The lease of the tenant living here now, or null if the room is empty.</summary>
    public Lease? CurrentLease => _leases.LastOrDefault(lease => lease.IsActive);

    /// <summary>The latest meter reading, or null if the meter has never been read.</summary>
    public MeterReading? LastReading => _readings.Count == 0 ? null : _readings[^1];

    internal Lease MoveIn(Tenant tenant, DateOnly on, int meterValue, decimal monthlyRentVnd, decimal depositVnd, Guid? contractDocumentId)
    {
        if (CurrentLease is not null)
        {
            throw new InvalidOperationException($"Room {Id} already has a tenant.");
        }

        var lease = new Lease(Guid.NewGuid(), tenant, on, monthlyRentVnd, depositVnd, contractDocumentId);
        AddReading(new MeterReading(on, meterValue, ReadingReason.MoveIn));
        _leases.Add(lease);
        return lease;
    }

    internal ElectricityCharge MoveOut(DateOnly on, int meterValue, decimal pricePerKwhVnd)
    {
        var lease = CurrentLease ?? throw new InvalidOperationException($"Room {Id} has no tenant to move out.");
        var from = LastReading!; // a move-in always records a reading
        var to = new MeterReading(on, meterValue, ReadingReason.MoveOut);
        AddReading(to);
        lease.End(on);
        return Charge(lease.Tenant, from, to, pricePerKwhVnd);
    }

    internal void RecordMonthlyReading(DateOnly on, int meterValue) =>
        AddReading(new MeterReading(on, meterValue, ReadingReason.Monthly));

    internal IEnumerable<ElectricityCharge> ChargesEndingIn(int year, int month, decimal pricePerKwhVnd)
    {
        for (var index = 1; index < _readings.Count; index++)
        {
            var from = _readings[index - 1];
            var to = _readings[index];
            if (to.ReadOn.Year != year || to.ReadOn.Month != month)
            {
                continue;
            }

            var tenant = PayerFrom(from);
            if (tenant is null && to.Value == from.Value)
            {
                continue; // an empty room that used nothing: no line
            }

            yield return Charge(tenant, from, to, pricePerKwhVnd);
        }
    }

    // the input layer checks these first and asks again; this is the last guard (ADR-10)
    private void AddReading(MeterReading reading)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(reading.Value);
        if (LastReading is { } last)
        {
            if (reading.ReadOn < last.ReadOn)
            {
                throw new ArgumentException(
                    $"Room {Id}: a reading on {reading.ReadOn} is before the last one on {last.ReadOn}.", nameof(reading));
            }

            if (reading.Value < last.Value)
            {
                throw new ArgumentException(
                    $"Room {Id}: {reading.Value} is lower than the last reading {last.Value}.", nameof(reading));
            }
        }

        _readings.Add(reading);
    }

    // who pays for the usage that starts at this reading; null means the owner (empty room)
    private Tenant? PayerFrom(MeterReading from) => from.Reason switch
    {
        ReadingReason.MoveOut => null,
        ReadingReason.MoveIn => _leases.Last(lease => lease.StartOn == from.ReadOn).Tenant,
        _ => _leases.LastOrDefault(lease => lease.StartOn <= from.ReadOn && (lease.EndOn is null || lease.EndOn > from.ReadOn))?.Tenant,
    };

    private ElectricityCharge Charge(Tenant? tenant, MeterReading from, MeterReading to, decimal pricePerKwhVnd)
    {
        var usedKwh = to.Value - from.Value;
        return new ElectricityCharge(Id, tenant, from, to, usedKwh, ElectricityPricing.Charge(usedKwh, pricePerKwhVnd));
    }
}
