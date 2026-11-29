using Housing.Domain.Models;

namespace Housing.Domain.Tests;

// fake places and prices only
public class ExtraChargeTests
{
    private static Area NewArea() =>
        new(Id<Area>.New(), Id<Owner>.New(), "Test Area 1", "1 Test Street", 5, RentTiming.InAdvance, 5, FirstInvoice.IssueAtOnce);

    [Theory]
    [InlineData(402_500, 402_000)] // halfway: goes to the even thousand
    [InlineData(1_500, 2_000)]
    [InlineData(2_500, 2_000)]
    [InlineData(3_400, 3_000)]
    [InlineData(3_600, 4_000)]
    [InlineData(-2_500, -2_000)] // refunds round the same way
    public void Round_NearestThousandHalfToEven(int amount, int expected)
    {
        Assert.Equal(expected, Vnd.Round(amount));
    }

    [Fact]
    public void AddExtraCharge_CodeMultipliesQuantityByPrice()
    {
        var room = NewArea().AddRoom("Room 1");

        var late = room.AddExtraCharge("Late 3 days", 3, 100_000m, new DateOnly(2026, 11, 8));

        Assert.Equal(300_000m, late.AmountVnd);
        Assert.Same(late, Assert.Single(room.ExtraCharges));
    }

    [Fact]
    public void AddExtraCharge_ZeroQuantity_Throws()
    {
        var room = NewArea().AddRoom("Room 1");

        Assert.Throws<ArgumentOutOfRangeException>(() => room.AddExtraCharge("Repair", 0, 100_000m, new DateOnly(2026, 11, 8)));
    }

    [Fact]
    public void Exempt_FullThenRemoved()
    {
        var area = NewArea();
        var internet = area.AddChargeItem("Internet", ChargeMethod.PerRoom, 100_000m);
        var room = area.AddRoom("Room 1");

        room.Exempt(internet.Id, 100m);
        Assert.Equal(100m, room.Exemptions[internet.Id]);

        room.Exempt(internet.Id, 0m);
        Assert.Empty(room.Exemptions);
    }

    [Fact]
    public void Exempt_Over100Percent_Throws()
    {
        var area = NewArea();
        var internet = area.AddChargeItem("Internet", ChargeMethod.PerRoom, 100_000m);

        Assert.Throws<ArgumentOutOfRangeException>(() => area.AddRoom("Room 1").Exempt(internet.Id, 101m));
    }

    [Fact]
    public void Exempt_ChargeItemOfAnotherArea_Throws()
    {
        var otherItem = NewArea().AddChargeItem("Internet", ChargeMethod.PerRoom, 100_000m);

        Assert.Throws<KeyNotFoundException>(() => NewArea().AddRoom("Room 1").Exempt(otherItem.Id, 50m));
    }
}
