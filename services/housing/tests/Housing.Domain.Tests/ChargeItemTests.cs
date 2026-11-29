using Housing.Domain.Models;

namespace Housing.Domain.Tests;

// fake places and prices only
public class ChargeItemTests
{
    private static Area NewArea() =>
        new(Id<Area>.New(), Id<Owner>.New(), "Test Area 1", "1 Test Street", 5, RentTiming.InAdvance, 5, FirstInvoice.IssueAtOnce);

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    public void Area_CollectionDayOutside1To28_Throws(int collectionDay)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Area(Id<Area>.New(), Id<Owner>.New(), "A", "B", collectionDay, RentTiming.InAdvance, 5, FirstInvoice.IssueAtOnce));
    }

    [Fact]
    public void AddChargeItem_NewName_Added()
    {
        var area = NewArea();

        var water = area.AddChargeItem("Water", ChargeMethod.PerPerson, 100_000m, prorateByDays: true);

        Assert.Same(water, Assert.Single(area.ChargeItems));
        Assert.True(water.ProrateByDays);
    }

    [Fact]
    public void AddChargeItem_SameNameDifferentCase_Throws()
    {
        var area = NewArea();
        area.AddChargeItem("Internet", ChargeMethod.PerRoom, 100_000m);

        Assert.Throws<InvalidOperationException>(() => area.AddChargeItem("internet", ChargeMethod.PerRoom, 50_000m));
    }

    [Fact]
    public void AddChargeItem_MeteredWithoutUnit_Throws()
    {
        Assert.Throws<ArgumentException>(() => NewArea().AddChargeItem("Electricity", ChargeMethod.Metered, 3_500m));
    }

    [Fact]
    public void AddChargeItem_MeteredProratedByDays_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => NewArea().AddChargeItem("Electricity", ChargeMethod.Metered, 3_500m, "kWh", prorateByDays: true));
    }

    [Fact]
    public void ChangePrice_NewPriceUsedForCost()
    {
        var electricity = NewArea().AddChargeItem("Electricity", ChargeMethod.Metered, 3_500m, "kWh");

        electricity.ChangePrice(4_000m);

        Assert.Equal(400_000m, electricity.Cost(100));
    }
}
