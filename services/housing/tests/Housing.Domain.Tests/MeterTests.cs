namespace Housing.Domain.Tests;

// fake places and numbers only
public class MeterTests
{
    private static readonly DateOnly Nov1 = new DateOnly(2026, 11, 1);

    private static Area NewArea() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, 5);

    private static (Area Area, ChargeType Electricity) AreaWithElectricity()
    {
        Area area = NewArea();
        return (area, area.AddChargeType("Electricity", ChargeMethod.Metered, 3_500m, "kWh"));
    }

    [Fact]
    public void AddMeter_RecordsInstallReading()
    {
        (Area? area, ChargeType? electricity) = AreaWithElectricity();

        Meter meter = area.AddMeter(electricity.Id, Nov1, 1_000);

        Assert.Equal(new MeterReading(Nov1, 1_000), Assert.Single(meter.Readings));
    }

    [Fact]
    public void AddMeter_ItemNotMetered_Throws()
    {
        Area area = NewArea();
        ChargeType internet = area.AddChargeType("Internet", ChargeMethod.PerRoom, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.ChargeTypeNotMetered, () => area.AddMeter(internet.Id, Nov1, 0));
    }

    [Fact]
    public void Record_LowerThanLastReading_Throws()
    {
        (Area? area, ChargeType? electricity) = AreaWithElectricity();
        Meter meter = area.AddMeter(electricity.Id, Nov1, 1_000);

        Expect.Rule<InvoiceException>(InvoiceException.ReadingLowerThanLast, () => meter.Record(new DateOnly(2026, 11, 30), 999));
        Assert.Single(meter.Readings);
    }

    [Fact]
    public void Record_DatedBeforeLastReading_Throws()
    {
        (Area? area, ChargeType? electricity) = AreaWithElectricity();
        Meter meter = area.AddMeter(electricity.Id, Nov1, 1_000);

        Expect.Rule<InvoiceException>(InvoiceException.ReadingBeforeLast, () => meter.Record(new DateOnly(2026, 10, 31), 1_100));
    }

    [Fact]
    public void AttachMeter_SharedMeter_EveryRoomPointsToIt()
    {
        (Area? area, ChargeType? electricity) = AreaWithElectricity();
        Room room1 = area.AddRoom("Room 1");
        Room room2 = area.AddRoom("Room 2");
        Meter shared = area.AddMeter(electricity.Id, Nov1, 0, SplitMode.ByResidents);

        room1.AttachMeter(shared);
        room2.AttachMeter(shared);

        Assert.Same(shared, Assert.Single(room1.Meters));
        Assert.Same(shared, Assert.Single(room2.Meters));
    }

    [Fact]
    public void ReplaceMeter_RetiresOldAndRepointsRooms()
    {
        (Area? area, ChargeType? electricity) = AreaWithElectricity();
        Room room1 = area.AddRoom("Room 1");
        Room room2 = area.AddRoom("Room 2");
        Meter old = area.AddMeter(electricity.Id, Nov1, 1_000);
        room1.AttachMeter(old);
        room2.AttachMeter(old);

        Meter replaced = area.ReplaceMeter(old.Id, new DateOnly(2026, 11, 15), 1_040, 0);

        Assert.False(old.IsInUse);
        Assert.Equal(new MeterReading(new DateOnly(2026, 11, 15), 1_040), old.Readings[^1]);
        Assert.Same(replaced, Assert.Single(room1.Meters));
        Assert.Same(replaced, Assert.Single(room2.Meters));
        Assert.Equal(2, area.Meters.Count);
    }

    [Fact]
    public void Record_RetiredMeter_Throws()
    {
        (Area? area, ChargeType? electricity) = AreaWithElectricity();
        Meter old = area.AddMeter(electricity.Id, Nov1, 1_000);
        area.ReplaceMeter(old.Id, new DateOnly(2026, 11, 15), 1_040, 0);

        Expect.Rule<InvoiceException>(InvoiceException.MeterRetired, () => old.Record(new DateOnly(2026, 11, 30), 1_050));
    }

    [Fact]
    public void AttachMeter_MeterOfAnotherArea_Throws()
    {
        (Area? otherArea, ChargeType? otherElectricity) = AreaWithElectricity();
        Meter otherMeter = otherArea.AddMeter(otherElectricity.Id, Nov1, 0);
        Room room = NewArea().AddRoom("Room 1");

        Expect.Rule<InvoiceException>(InvoiceException.MeterNotFound, () => room.AttachMeter(otherMeter));
    }
}
