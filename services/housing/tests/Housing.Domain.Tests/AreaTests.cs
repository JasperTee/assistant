namespace Housing.Domain.Tests;

// fake people, places and numbers only
public class AreaTests
{
    [Fact]
    public void AddRoom_NewName_AddsRoomWithVersion7Id()
    {
        Area area = Fake.Area();

        Room room = area.AddRoom("P1", "Room 1");

        Assert.Same(room, Assert.Single(area.Rooms));
        Assert.Equal(7, room.Id.Version);
    }

    [Fact]
    public void MoveIn_LeaseHolderNeedNotLiveThere_ResidentsAreSeparate()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("P1", "Room 1");
        Fake.Sign(room, new DateOnly(2026, 1, 1));
        Person worker = Fake.Tenant("Worker 1", withPhone: false);

        ((Tenant)worker).MoveIn(room);

        Assert.Same(worker, Assert.Single(room.Residents));
        Assert.Equal(room.Id, ((Tenant)worker).RoomId);
    }

    [Fact]
    public void MoveIn_PersonLivesInAnotherRoom_Throws()
    {
        Area area = Fake.Area();
        Person worker = Fake.Tenant("Worker 1");
        ((Tenant)worker).MoveIn(area.AddRoom("P1", "Room 1"));

        Expect.Rule<RoomException>(RoomException.ResidentLivesElsewhere, () => ((Tenant)worker).MoveIn(Fake.Area().AddRoom("P9", "Room 9")));
    }

    [Fact]
    public void MoveIn_AfterMovingOut_CanLiveInAnotherRoom()
    {
        Area area = Fake.Area();
        Room room1 = area.AddRoom("P1", "Room 1");
        Room room2 = area.AddRoom("P2", "Room 2");
        Person worker = Fake.Tenant("Worker 1");
        ((Tenant)worker).MoveIn(room1);

        ((Tenant)worker).MoveOut(room1);
        ((Tenant)worker).MoveIn(room2);

        Assert.Empty(room1.Residents);
        Assert.Same(worker, Assert.Single(room2.Residents));
    }

    [Fact]
    public void MoveOut_NotLivingThere_Throws()
    {
        Room room = Fake.Area().AddRoom("P1", "Room 1");

        Expect.Rule<RoomException>(RoomException.ResidentNotFound, () => Fake.Tenant().MoveOut(room));
    }

    [Fact]
    public void MoveOut_LastResidentWithUnpaidInvoice_ThrowsUntilPaid()
    {
        (Room room, _, _) = Fake.RentedRoom();
        Person tenant = Fake.Tenant();
        ((Tenant)tenant).MoveIn(room);
        Invoice invoice = room.CreateInvoice(2026, 11);
        invoice.Issue("2026-11-001", new DateOnly(2026, 11, 5));

        Expect.Rule<RoomException>(RoomException.RoomNotSettled, () => ((Tenant)tenant).MoveOut(room));
        Assert.Same(tenant, Assert.Single(room.Residents));
        Assert.Equal(room.Id, ((Tenant)tenant).RoomId);

        invoice.Pay(invoice.Balance, new DateOnly(2026, 11, 6));
        ((Tenant)tenant).MoveOut(room);

        Assert.Empty(room.Residents);
    }

    [Fact]
    public void MoveOut_LastResidentWithTwoInvoicesThatCancelOut_Throws()
    {
        (Room room, _, ChargeType deposit) = Fake.RentedRoom();
        Person tenant = Fake.Tenant();
        ((Tenant)tenant).MoveIn(room);
        Invoice first = room.CreateInvoice(2026, 11);
        first.Issue("2026-11-001", new DateOnly(2026, 11, 5));
        room.AddCharge(deposit.Id, -first.Total, new DateOnly(2026, 12, 4));
        Invoice second = room.CreateInvoice(2026, 11);
        second.Issue("2026-11-002", new DateOnly(2026, 12, 4));

        Assert.Equal(0m, room.Owed);
        Expect.Rule<RoomException>(RoomException.RoomNotSettled, () => ((Tenant)tenant).MoveOut(room));
    }

    [Fact]
    public void MoveOut_LastResidentWithChargeOnTheTabOrOnADraft_Throws()
    {
        (Room room, _, ChargeType deposit) = Fake.RentedRoom();
        Person tenant = Fake.Tenant();
        ((Tenant)tenant).MoveIn(room);
        Charge charge = room.AddCharge(deposit.Id, 300_000m, new DateOnly(2026, 11, 20));

        Expect.Rule<RoomException>(RoomException.RoomNotSettled, () => ((Tenant)tenant).MoveOut(room));
        room.CreateInvoice(2026, 11);
        Expect.Rule<RoomException>(RoomException.RoomNotSettled, () => ((Tenant)tenant).MoveOut(room));

        room.CancelCharge(charge.Id, "Waived");
        ((Tenant)tenant).MoveOut(room);

        Assert.Empty(room.Residents);
    }

    [Fact]
    public void MoveOut_OnlyADraftOfWorkedOutCharges_MovesOut()
    {
        (Room room, _, _) = Fake.RentedRoom();
        Person tenant = Fake.Tenant();
        ((Tenant)tenant).MoveIn(room);
        room.CreateInvoice(2026, 11);

        ((Tenant)tenant).MoveOut(room);

        Assert.Empty(room.Residents);
    }

    [Fact]
    public void MoveOut_SomeoneStillLivesThere_MovesOutWhateverTheRoomOwes()
    {
        (Room room, _, _) = Fake.RentedRoom();
        Person leaving = Fake.Tenant("B");
        Person staying = Fake.Tenant("C");
        ((Tenant)leaving).MoveIn(room);
        ((Tenant)staying).MoveIn(room);
        room.CreateInvoice(2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 5));

        ((Tenant)leaving).MoveOut(room);

        Assert.Same(staying, Assert.Single(room.Residents));
    }
}
