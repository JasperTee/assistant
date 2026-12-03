namespace Housing.Domain.Tests;

// fake places and numbers only
public class MeterTests
{
    private static readonly DateOnly Nov1 = new DateOnly(2026, 11, 1);

    // a room in an area that charges electricity and water by meter
    private static (Room Room, ChargeType Electricity, ChargeType Water) RoomWithMeteredTypes()
    {
        Area area = new Area(Guid.CreateVersion7(), Guid.CreateVersion7(), "AT1", "Test Area 1", "1 Test Street", 5, 5);
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        ChargeType water = area.AddChargeType("WATER", "Water", ChargeMethod.Metered, 15_000m, "m3");
        return (area.AddRoom("P1", "Room 1"), electricity, water);
    }

    [Fact]
    public void AddMeter_RecordsInstallReading()
    {
        (Room room, ChargeType electricity, ChargeType _) = RoomWithMeteredTypes();

        Meter meter = room.AddMeter(electricity.Id, Nov1, 1_000);

        Assert.Equal(new MeterReading(Nov1, 1_000), Assert.Single(meter.Readings));
        Assert.Same(meter, Assert.Single(room.Meters));
    }

    [Fact]
    public void AddMeter_ElectricityAndWater_OneMeterEach()
    {
        (Room room, ChargeType electricity, ChargeType water) = RoomWithMeteredTypes();

        room.AddMeter(electricity.Id, Nov1, 1_000);
        room.AddMeter(water.Id, Nov1, 20);

        Assert.Equal(2, room.Meters.Count);
    }

    [Fact]
    public void AddMeter_SecondMeterInUseForTheSameType_Throws()
    {
        (Room room, ChargeType electricity, ChargeType _) = RoomWithMeteredTypes();
        room.AddMeter(electricity.Id, Nov1, 1_000);

        Expect.Rule<InvoiceException>(InvoiceException.MeterAlreadyInUse, () => room.AddMeter(electricity.Id, Nov1, 0));
    }

    [Fact]
    public void AddMeter_TypeNotMetered_Throws()
    {
        Area area = new Area(Guid.CreateVersion7(), Guid.CreateVersion7(), "AT1", "Test Area 1", "1 Test Street", 5, 5);
        ChargeType internet = area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.ChargeTypeNotMetered, () => area.AddRoom("P1", "Room 1").AddMeter(internet.Id, Nov1, 0));
    }

    [Fact]
    public void Record_LowerThanLastReading_Throws()
    {
        (Room room, ChargeType electricity, ChargeType _) = RoomWithMeteredTypes();
        Meter meter = room.AddMeter(electricity.Id, Nov1, 1_000);

        Expect.Rule<InvoiceException>(InvoiceException.ReadingLowerThanLast, () => meter.Record(new DateOnly(2026, 11, 30), 999));
        Assert.Single(meter.Readings);
    }

    [Fact]
    public void Record_DatedBeforeLastReading_Throws()
    {
        (Room room, ChargeType electricity, ChargeType _) = RoomWithMeteredTypes();
        Meter meter = room.AddMeter(electricity.Id, Nov1, 1_000);

        Expect.Rule<InvoiceException>(InvoiceException.ReadingBeforeLast, () => meter.Record(new DateOnly(2026, 10, 31), 1_100));
    }

    [Fact]
    public void ReplaceMeter_RetiresTheOldOneAndInstallsANewOne()
    {
        (Room room, ChargeType electricity, ChargeType _) = RoomWithMeteredTypes();
        Meter old = room.AddMeter(electricity.Id, Nov1, 1_000);

        Meter replaced = room.ReplaceMeter(old.Id, new DateOnly(2026, 11, 15), 1_040, 0);

        Assert.False(old.IsInUse);
        Assert.Equal(new MeterReading(new DateOnly(2026, 11, 15), 1_040), old.Readings[^1]);
        Assert.True(replaced.IsInUse);
        Assert.Equal([old, replaced], room.Meters);
    }

    [Fact]
    public void Record_RetiredMeter_Throws()
    {
        (Room room, ChargeType electricity, ChargeType _) = RoomWithMeteredTypes();
        Meter old = room.AddMeter(electricity.Id, Nov1, 1_000);
        room.ReplaceMeter(old.Id, new DateOnly(2026, 11, 15), 1_040, 0);

        Expect.Rule<InvoiceException>(InvoiceException.MeterRetired, () => old.Record(new DateOnly(2026, 11, 30), 1_050));
    }

    [Fact]
    public void ReplaceMeter_MeterOfAnotherRoom_Throws()
    {
        (Room room, ChargeType electricity, ChargeType _) = RoomWithMeteredTypes();
        (Room other, ChargeType otherElectricity, ChargeType _) = RoomWithMeteredTypes();
        Meter otherMeter = other.AddMeter(otherElectricity.Id, Nov1, 0);
        room.AddMeter(electricity.Id, Nov1, 0);

        Expect.Rule<InvoiceException>(InvoiceException.MeterNotFound, () => room.ReplaceMeter(otherMeter.Id, new DateOnly(2026, 11, 15), 10, 0));
    }

    [Fact]
    public void ForgetReadingsBefore_KeepsTheNewestOlderOneAsTheStart()
    {
        (Room room, ChargeType electricity, ChargeType _) = RoomWithMeteredTypes();
        Meter meter = room.AddMeter(electricity.Id, Nov1, 100);
        meter.Record(new DateOnly(2026, 12, 4), 190);
        meter.Record(new DateOnly(2027, 1, 4), 260);
        meter.Record(new DateOnly(2029, 1, 4), 900);

        meter.ForgetReadingsBefore(new DateOnly(2027, 1, 1));
        meter.ForgetReadingsBefore(new DateOnly(2027, 1, 1));

        Assert.Equal([190, 260, 900], meter.Readings.Select(reading => reading.Value));
    }
}
