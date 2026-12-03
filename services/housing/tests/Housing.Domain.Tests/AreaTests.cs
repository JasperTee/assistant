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
}
