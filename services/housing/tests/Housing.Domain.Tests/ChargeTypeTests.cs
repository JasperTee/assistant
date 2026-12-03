namespace Housing.Domain.Tests;

// fake places and prices only
public class ChargeTypeTests
{
    private static Area NewArea() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "AT1", "Test Area 1", "1 Test Street", 5, 5);

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    public void Area_CollectionDayOutside1To28_Throws(int collectionDay)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Area(Guid.CreateVersion7(), Guid.CreateVersion7(), "A", "A", "B", collectionDay, 5));
    }

    [Fact]
    public void AddChargeType_NewName_Added()
    {
        Area area = NewArea();

        ChargeType water = area.AddChargeType("WATER", "Water", ChargeMethod.PerPerson, 100_000m);

        Assert.Same(water, area.ChargeTypes[^1]);
        Assert.Equal(5, area.ChargeTypes.Count);   // after the four defaults
    }

    [Fact]
    public void AddChargeType_SameCodeDifferentCase_Throws()
    {
        Area area = NewArea();
        area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.DuplicateChargeType, () => area.AddChargeType("net", "internet", ChargeMethod.PerRoom, 50_000m));
    }

    [Fact]
    public void AddChargeType_MeteredWithoutUnit_Throws()
    {
        Expect.Rule<InvoiceException>(InvoiceException.MeteredTypeNeedsUnit, () => NewArea().AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m));
    }

    [Fact]
    public void AddChargeType_MeteredOrPerPersonWithoutPrice_Throws()
    {
        Expect.Rule<InvoiceException>(InvoiceException.PriceNeeded,
            () => NewArea().AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, unitPrice: null, "kWh"));
        Expect.Rule<InvoiceException>(InvoiceException.PriceNeeded,
            () => NewArea().AddChargeType("WATER", "Water", ChargeMethod.PerPerson, unitPrice: null));
    }

    [Fact]
    public void AddChargeType_PerRoomOrManualWithoutPrice_Added()
    {
        Area area = NewArea();

        ChargeType internet = area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, unitPrice: null);
        ChargeType repair = area.AddChargeType("REPAIR", "Repair", ChargeMethod.Manual, unitPrice: null);

        Assert.Null(internet.UnitPrice);
        Assert.Null(repair.UnitPrice);
    }

    [Fact]
    public void NewArea_StartsWithTheDefaultTypes()
    {
        Area area = NewArea();

        Assert.Equal(["RENT", "DEPOSIT", "PAPERWORK", "LATE"], area.ChargeTypes.Select(type => type.Code));
        Assert.Equal(["Rent", "Deposit", "Paperwork", "Late payment"], area.ChargeTypes.Select(type => type.Name));
        Assert.Equal([ChargeMethod.PerRoom, ChargeMethod.Manual, ChargeMethod.Manual, ChargeMethod.Manual], area.ChargeTypes.Select(type => type.Method));
        Assert.All(area.ChargeTypes, type => Assert.Null(type.UnitPrice));
    }

    [Fact]
    public void SetPrice_ManualType_BecomesTheRoomsDefaultAmount()
    {
        Area area = NewArea();
        ChargeType repair = area.AddChargeType("REPAIR", "Repair", ChargeMethod.Manual, 100_000m);
        Room room = area.AddRoom("P1", "Room 1");

        room.SetPrice(repair.Id, 150_000m);

        Assert.Equal(150_000m, room.AddCharge(repair.Id, amount: null, new DateOnly(2026, 11, 20)).Amount);
        Assert.Equal(100_000m, area.AddRoom("P2", "Room 2").AddCharge(repair.Id, amount: null, new DateOnly(2026, 11, 20)).Amount);
    }

    [Fact]
    public void SetOrRemovePrice_RentOrDeposit_ThrowsBecauseTheLeaseSetsThem()
    {
        Area area = NewArea();
        Room room = area.AddRoom("P1", "Room 1");

        Expect.Rule<RoomException>(RoomException.PriceFromLease, () => room.SetPrice(Fake.Type(area, "Rent").Id, 3_200_000m));
        Expect.Rule<RoomException>(RoomException.PriceFromLease, () => room.SetPrice(Fake.Type(area, "Deposit").Id, 3_200_000m));
        Expect.Rule<RoomException>(RoomException.PriceFromLease, () => room.RemovePrice(Fake.Type(area, "Rent").Id));
    }

    [Fact]
    public void SetPrice_NotPerRoom_Throws()
    {
        Area area = NewArea();
        ChargeType water = area.AddChargeType("WATER", "Water", ChargeMethod.PerPerson, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.PriceNotPerRoom, () => area.AddRoom("P1", "Room 1").SetPrice(water.Id, 50_000m));
    }

    [Fact]
    public void AddCharge_NoAmountAndNoPrice_Throws()
    {
        Area area = NewArea();
        ChargeType penalty = area.ChargeTypes.Single(type => type.Name == "Late payment");

        Expect.Rule<InvoiceException>(InvoiceException.AmountNeeded,
            () => area.AddRoom("P1", "Room 1").AddCharge(penalty.Id, amount: null, new DateOnly(2026, 11, 20)));
    }

    [Fact]
    public void AddCharge_NoAmount_UsesTheTypesPriceAndName()
    {
        Area area = NewArea();
        ChargeType papers = area.AddChargeType("PAPERS", "Papers", ChargeMethod.Manual, 200_000m);

        Charge charge = area.AddRoom("P1", "Room 1").AddCharge(papers.Id, amount: null, new DateOnly(2026, 11, 20));

        Assert.Equal(200_000m, charge.Amount);
        Assert.Equal("Papers", charge.Name);
        Assert.Equal(papers.Id, charge.ChargeTypeId);
    }
}
