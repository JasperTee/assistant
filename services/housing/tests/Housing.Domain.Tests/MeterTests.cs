namespace Housing.Domain.Tests;

// fake places and numbers only
public class MeterTests
{
    private static readonly DateOnly Nov1 = new(2026, 11, 1);

    private static Area NewArea() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, RentTiming.InAdvance, 5, FirstInvoice.IssueAtOnce);

    private static (Area Area, ChargeItem Electricity) AreaWithElectricity()
    {
        var area = NewArea();
        return (area, area.AddChargeItem("Electricity", ChargeMethod.Metered, 3_500m, "kWh"));
    }

    [Fact]
    public void AddMeter_RecordsInstallReading()
    {
        var (area, electricity) = AreaWithElectricity();

        var meter = area.AddMeter(electricity.Id, Nov1, 1_000);

        Assert.Equal(new MeterReading(Nov1, 1_000), Assert.Single(meter.Readings));
    }

    [Fact]
    public void AddMeter_ItemNotMetered_Throws()
    {
        var area = NewArea();
        var internet = area.AddChargeItem("Internet", ChargeMethod.PerRoom, 100_000m);

        Expect.Rule<InvoiceException>(HousingErrorCode.ChargeNotMetered, () => area.AddMeter(internet.Id, Nov1, 0));
    }

    [Fact]
    public void Record_LowerThanLastReading_Throws()
    {
        var (area, electricity) = AreaWithElectricity();
        var meter = area.AddMeter(electricity.Id, Nov1, 1_000);

        Expect.Rule<InvoiceException>(HousingErrorCode.ReadingLowerThanLast, () => meter.Record(new DateOnly(2026, 11, 30), 999));
        Assert.Single(meter.Readings);
    }

    [Fact]
    public void Record_DatedBeforeLastReading_Throws()
    {
        var (area, electricity) = AreaWithElectricity();
        var meter = area.AddMeter(electricity.Id, Nov1, 1_000);

        Expect.Rule<InvoiceException>(HousingErrorCode.ReadingBeforeLast, () => meter.Record(new DateOnly(2026, 10, 31), 1_100));
    }

    [Fact]
    public void AttachMeter_SharedMeter_EveryRoomPointsToIt()
    {
        var (area, electricity) = AreaWithElectricity();
        var room1 = area.AddRoom("Room 1");
        var room2 = area.AddRoom("Room 2");
        var shared = area.AddMeter(electricity.Id, Nov1, 0, SplitMode.ByResidents);

        room1.AttachMeter(shared);
        room2.AttachMeter(shared);

        Assert.Same(shared, Assert.Single(room1.Meters));
        Assert.Same(shared, Assert.Single(room2.Meters));
    }

    [Fact]
    public void ReplaceMeter_RetiresOldAndRepointsRooms()
    {
        var (area, electricity) = AreaWithElectricity();
        var room1 = area.AddRoom("Room 1");
        var room2 = area.AddRoom("Room 2");
        var old = area.AddMeter(electricity.Id, Nov1, 1_000);
        room1.AttachMeter(old);
        room2.AttachMeter(old);

        var replaced = area.ReplaceMeter(old.Id, new DateOnly(2026, 11, 15), 1_040, 0);

        Assert.False(old.IsInUse);
        Assert.Equal(new MeterReading(new DateOnly(2026, 11, 15), 1_040), old.Readings[^1]);
        Assert.Same(replaced, Assert.Single(room1.Meters));
        Assert.Same(replaced, Assert.Single(room2.Meters));
        Assert.Equal(2, area.Meters.Count);
    }

    [Fact]
    public void Record_RetiredMeter_Throws()
    {
        var (area, electricity) = AreaWithElectricity();
        var old = area.AddMeter(electricity.Id, Nov1, 1_000);
        area.ReplaceMeter(old.Id, new DateOnly(2026, 11, 15), 1_040, 0);

        Expect.Rule<InvoiceException>(HousingErrorCode.MeterRetired, () => old.Record(new DateOnly(2026, 11, 30), 1_050));
    }

    [Fact]
    public void AttachMeter_MeterOfAnotherArea_Throws()
    {
        var (otherArea, otherElectricity) = AreaWithElectricity();
        var otherMeter = otherArea.AddMeter(otherElectricity.Id, Nov1, 0);
        var room = NewArea().AddRoom("Room 1");

        Expect.Rule<InvoiceException>(HousingErrorCode.MeterNotFound, () => room.AttachMeter(otherMeter));
    }
}
