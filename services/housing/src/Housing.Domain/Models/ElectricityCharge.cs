namespace Housing.Domain.Models;

/// <summary>The electricity used between two readings of one room, and who pays for it.</summary>
/// <param name="RoomId">The room, such as "P1".</param>
/// <param name="Tenant">The tenant who pays; null when the room was empty and the owner pays (ADR-09).</param>
/// <param name="From">The reading the usage starts at.</param>
/// <param name="To">The reading the usage ends at.</param>
/// <param name="UsedKwh">To minus From, in kWh.</param>
/// <param name="AmountVnd">UsedKwh times the price, rounded to the nearest 1,000 VND, halfway to even.</param>
public sealed record ElectricityCharge(
    string RoomId,
    Tenant? Tenant,
    MeterReading From,
    MeterReading To,
    int UsedKwh,
    decimal AmountVnd);
