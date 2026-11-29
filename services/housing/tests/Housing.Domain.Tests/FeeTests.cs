namespace Housing.Domain.Tests;

// fake places and prices only
public class FeeTests
{
    private static Area NewArea() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, 5, FirstInvoice.IssueAtOnce);

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    public void Area_CollectionDayOutside1To28_Throws(int collectionDay)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Area(Guid.CreateVersion7(), Guid.CreateVersion7(), "A", "B", collectionDay, 5, FirstInvoice.IssueAtOnce));
    }

    [Fact]
    public void AddFee_NewName_Added()
    {
        var area = NewArea();

        var water = area.AddFee("Water", FeeMethod.PerPerson, 100_000m);

        Assert.Same(water, Assert.Single(area.Fees));
    }

    [Fact]
    public void AddFee_SameNameDifferentCase_Throws()
    {
        var area = NewArea();
        area.AddFee("Internet", FeeMethod.PerRoom, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.DuplicateFee, () => area.AddFee("internet", FeeMethod.PerRoom, 50_000m));
    }

    [Fact]
    public void AddFee_MeteredWithoutUnit_Throws()
    {
        Expect.Rule<InvoiceException>(InvoiceException.MeteredFeeNeedsUnit, () => NewArea().AddFee("Electricity", FeeMethod.Metered, 3_500m));
    }

    [Fact]
    public void ChangePrice_NewPriceUsedForCost()
    {
        var electricity = NewArea().AddFee("Electricity", FeeMethod.Metered, 3_500m, "kWh");

        electricity.ChangePrice(4_000m);

        Assert.Equal(400_000m, electricity.Cost(100));
    }
}
