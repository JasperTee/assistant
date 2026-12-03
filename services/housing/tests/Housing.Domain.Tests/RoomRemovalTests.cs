namespace Housing.Domain.Tests;

// fake people, places and numbers only
public class RoomRemovalTests
{
    private static readonly DateOnly PulledDown = new DateOnly(2027, 1, 15);

    [Fact]
    public void Remove_NobodyLivesThere_DropsTheMetersKeepsTheInvoices()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        Room room = area.AddRoom("P5", "Room 5");
        Fake.Sign(room, new DateOnly(2026, 11, 1));
        Meter meter = room.AddMeter(electricity.Id, new DateOnly(2026, 11, 1), 100);
        meter.Record(new DateOnly(2026, 12, 4), 120);
        Invoice invoice = room.CreateInvoice(2026, 11);

        room.Remove(PulledDown);

        Assert.Equal(PulledDown, room.RemovedOn);
        Assert.Empty(room.Meters);
        Assert.Same(invoice, Assert.Single(room.Invoices));
    }

    [Fact]
    public void Remove_SomeoneLivesThere_Throws()
    {
        Room room = Fake.Area().AddRoom("P5", "Room 5");
        Fake.Tenant().MoveIn(room);

        Expect.Rule<RoomException>(RoomException.RoomHasResidents, () => room.Remove(PulledDown));
        Assert.Null(room.RemovedOn);
    }

    [Fact]
    public void Remove_Twice_Throws()
    {
        Room room = Fake.Area().AddRoom("P5", "Room 5");
        room.Remove(PulledDown);

        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.Remove(PulledDown));
    }

    [Fact]
    public void RemovedRoom_TakesNothingNew()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        ChargeType internet = area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, 100_000m);
        Room room = area.AddRoom("P5", "Room 5");
        room.Remove(PulledDown);

        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => Fake.Tenant().MoveIn(room));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => Fake.Sign(room, PulledDown));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.AddMeter(electricity.Id, PulledDown, 0));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.SetPrice(internet.Id, 80_000m));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.AddCharge(internet.Id, 10_000m, PulledDown));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.CreateInvoice(2027, 1));
    }
}
