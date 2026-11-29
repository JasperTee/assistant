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
        new(segments => ToBytes(segments), data => ToMeterSegments(data));

    /// <summary>A room's exemptions, percent by fee.</summary>
    public static readonly ValueConverter<Dictionary<Guid, decimal>, byte[]> Exemptions =
        new(exemptions => ToBytes(exemptions), data => ToExemptions(data));

    /// <summary>Exemptions change in place, so EF Core compares their contents, not the reference.</summary>
    public static readonly ValueComparer<Dictionary<Guid, decimal>> ExemptionsComparer = new(
        (left, right) => left!.Count == right!.Count && !left.Except(right).Any(),
        exemptions => exemptions.Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value)),
        exemptions => new Dictionary<Guid, decimal>(exemptions));

    private static byte[] ToBytes(IReadOnlyList<MeterSegment> segments)
    {
        var rows = new MeterSegmentRows();
        rows.Segments.AddRange(segments.Select(segment => new MeterSegmentRow
        {
            MeterId = ByteString.CopyFrom(segment.MeterId.ToByteArray()),
            FromReadOn = segment.From.ReadOn.DayNumber,
            FromValue = segment.From.Value,
            ToReadOn = segment.To.ReadOn.DayNumber,
            ToValue = segment.To.Value,
            Share = segment.Share.ToString(CultureInfo.InvariantCulture),
        }));
        return rows.ToByteArray();
    }

    private static List<MeterSegment> ToMeterSegments(byte[] data) =>
        MeterSegmentRows.Parser.ParseFrom(data).Segments
            .Select(row => new MeterSegment(
                new Guid(row.MeterId.Span),
                new MeterReading(DateOnly.FromDayNumber(row.FromReadOn), row.FromValue),
                new MeterReading(DateOnly.FromDayNumber(row.ToReadOn), row.ToValue),
                decimal.Parse(row.Share, CultureInfo.InvariantCulture)))
            .ToList();

    private static byte[] ToBytes(Dictionary<Guid, decimal> exemptions)
    {
        var rows = new ExemptionRows();
        rows.Exemptions.AddRange(exemptions.Select(pair => new ExemptionRow
        {
            FeeId = ByteString.CopyFrom(pair.Key.ToByteArray()),
            Percent = pair.Value.ToString(CultureInfo.InvariantCulture),
        }));
        return rows.ToByteArray();
    }

    private static Dictionary<Guid, decimal> ToExemptions(byte[] data) =>
        ExemptionRows.Parser.ParseFrom(data).Exemptions
            .ToDictionary(row => new Guid(row.FeeId.Span), row => decimal.Parse(row.Percent, CultureInfo.InvariantCulture));
}
