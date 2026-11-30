namespace Housing.Domain.Tests;

// fake places and prices only
public class ChargeTypeTests
{
    private static Area NewArea() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, 5);

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    public void Area_CollectionDayOutside1To28_Throws(int collectionDay)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Area(Guid.CreateVersion7(), Guid.CreateVersion7(), "A", "B", collectionDay, 5));
    }

    [Fact]
    public void AddChargeType_NewName_Added()
    {
        Area area = NewArea();

        ChargeType water = area.AddChargeType("Water", ChargeMethod.PerPerson, 100_000m);

        Assert.Same(water, Assert.Single(area.ChargeTypes));
    }

    [Fact]
    public void AddChargeType_SameNameDifferentCase_Throws()
    {
        Area area = NewArea();
        area.AddChargeType("Internet", ChargeMethod.PerRoom, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.DuplicateChargeType, () => area.AddChargeType("internet", ChargeMethod.PerRoom, 50_000m));
    }

    [Fact]
    public void AddChargeType_MeteredWithoutUnit_Throws()
    {
        Expect.Rule<InvoiceException>(InvoiceException.MeteredTypeNeedsUnit, () => NewArea().AddChargeType("Electricity", ChargeMethod.Metered, 3_500m));
    }

    [Fact]
    public void AddChargeType_MeteredOrPerPersonWithoutPrice_Throws()
    {
        Expect.Rule<InvoiceException>(InvoiceException.PriceNeeded,
            () => NewArea().AddChargeType("Electricity", ChargeMethod.Metered, unitPrice: null, "kWh"));
        Expect.Rule<InvoiceException>(InvoiceException.PriceNeeded,
            () => NewArea().AddChargeType("Water", ChargeMethod.PerPerson, unitPrice: null));
    }

    [Fact]
    public void AddChargeType_PerRoomOrManualWithoutPrice_Added()
    {
        Area area = NewArea();

        ChargeType rent = area.AddChargeType("Rent", ChargeMethod.PerRoom, unitPrice: null);
        ChargeType deposit = area.AddChargeType("Deposit", ChargeMethod.Manual, unitPrice: null);

        Assert.Null(rent.UnitPrice);
        Assert.Null(deposit.UnitPrice);
    }

    [Fact]
    public void SetPrice_NotPerRoom_Throws()
    {
        Area area = NewArea();
        ChargeType water = area.AddChargeType("Water", ChargeMethod.PerPerson, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.PriceNotPerRoom, () => area.AddRoom("Room 1").SetPrice(water.Id, 50_000m));
    }

    [Fact]
    public void AddCharge_NoAmountAndNoPrice_Throws()
    {
        Area area = NewArea();
        ChargeType penalty = area.AddChargeType("Late payment", ChargeMethod.Manual, unitPrice: null);

        Expect.Rule<InvoiceException>(InvoiceException.AmountNeeded,
            () => area.AddRoom("Room 1").AddCharge(penalty.Id, amount: null, new DateOnly(2026, 11, 20)));
    }

    [Fact]
    public void AddCharge_NoAmount_UsesTheTypesPriceAndName()
    {
        Area area = NewArea();
        ChargeType papers = area.AddChargeType("Papers", ChargeMethod.Manual, 200_000m);

        Charge charge = area.AddRoom("Room 1").AddCharge(papers.Id, amount: null, new DateOnly(2026, 11, 20));

        Assert.Equal(200_000m, charge.Amount);
        Assert.Equal("Papers", charge.Name);
        Assert.Equal(papers.Id, charge.ChargeTypeId);
    }
}
