using System.Globalization;
using Google.Protobuf;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Housing.Infrastructure.Database;

/// <summary>Turns values nobody reads in SQL into protobuf bytes (stored_values.proto) and back.</summary>
internal static class StoredValues
{
    /// <summary>A charge item's meter segments.</summary>
    public static readonly ValueConverter<IReadOnlyList<MeterSegment>, byte[]> MeterSegments =
        new ValueConverter<IReadOnlyList<MeterSegment>, byte[]>(segments => ToBytes(segments), data => ToMeterSegments(data));

    /// <summary>Meter segments are never changed in place, but EF Core compares their contents so a new list with the same segments is no change.</summary>
    public static readonly ValueComparer<IReadOnlyList<MeterSegment>> MeterSegmentsComparer = new ValueComparer<IReadOnlyList<MeterSegment>>(
        (left, right) => left == null ? right == null : right != null && left.SequenceEqual(right),
        segments => segments.Aggregate(0, (hash, segment) => HashCode.Combine(hash, segment)),
        segments => segments.ToList());

    /// <summary>An amount per charge type: a room's own prices.</summary>
    public static readonly ValueConverter<Dictionary<Guid, decimal>, byte[]> AmountsByType =
        new ValueConverter<Dictionary<Guid, decimal>, byte[]>(amounts => ToBytes(amounts), data => ToAmounts(data));

    /// <summary>These dictionaries change in place, so EF Core compares their contents, not the reference.</summary>
    public static readonly ValueComparer<Dictionary<Guid, decimal>> AmountsByTypeComparer = new ValueComparer<Dictionary<Guid, decimal>>(
        (left, right) => left!.Count == right!.Count && !left.Except(right).Any(),
        amounts => amounts.Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value)),
        amounts => new Dictionary<Guid, decimal>(amounts));

    private static byte[] ToBytes(IReadOnlyList<MeterSegment> segments)
    {
        MeterSegmentRows rows = new MeterSegmentRows();
        rows.Segments.AddRange(segments.Select(segment => new MeterSegmentRow
        {
            MeterId = ByteString.CopyFrom(segment.MeterId.ToByteArray()),
            FromReadOn = segment.From.ReadOn.DayNumber,
            FromValue = segment.From.Value,
            ToReadOn = segment.To.ReadOn.DayNumber,
            ToValue = segment.To.Value,
            Deducted = segment.Deducted,
        }));
        return rows.ToByteArray();
    }

    private static List<MeterSegment> ToMeterSegments(byte[] data) =>
        MeterSegmentRows.Parser.ParseFrom(data).Segments
            .Select(row => new MeterSegment(
                new Guid(row.MeterId.Span),
                new MeterReading(DateOnly.FromDayNumber(row.FromReadOn), row.FromValue),
                new MeterReading(DateOnly.FromDayNumber(row.ToReadOn), row.ToValue),
                row.Deducted))
            .ToList();

    private static byte[] ToBytes(Dictionary<Guid, decimal> amounts)
    {
        AmountRows rows = new AmountRows();
        rows.Rows.AddRange(amounts.Select(pair => new AmountRow
        {
            ChargeTypeId = ByteString.CopyFrom(pair.Key.ToByteArray()),
            Amount = pair.Value.ToString(CultureInfo.InvariantCulture),
        }));
        return rows.ToByteArray();
    }

    private static Dictionary<Guid, decimal> ToAmounts(byte[] data) =>
        AmountRows.Parser.ParseFrom(data).Rows
            .ToDictionary(row => new Guid(row.ChargeTypeId.Span), row => decimal.Parse(row.Amount, CultureInfo.InvariantCulture));
}
