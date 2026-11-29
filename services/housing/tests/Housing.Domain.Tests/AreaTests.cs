namespace Housing.Domain.Tests;

// fake people, places and numbers only
public class AreaTests
{
    [Fact]
    public void AddRoom_NewName_AddsRoomWithVersion7Id()
    {
        var area = Fake.Area();

        var room = area.AddRoom("Room 1");

        Assert.Same(room, Assert.Single(area.Rooms));
        Assert.Equal(7, room.Id.Version);
    }

    [Fact]
    public void AddRoom_SameNameDifferentCase_Throws()
    {
        var area = Fake.Area();
        area.AddRoom("Room 1");

        Expect.Rule<RoomException>(RoomException.DuplicateRoomName, () => area.AddRoom(" room 1 "));
    }

    [Fact]
    public void FindRoom_IgnoresCaseAndSpaces()
    {
        var area = Fake.Area();
        var room = area.AddRoom("Room 1");

        Assert.Same(room, area.FindRoom("ROOM 1 "));
        Assert.Null(area.FindRoom("Room 2"));
    }

    [Fact]
    public void MoveIn_LeaseHolderNeedNotLiveThere_ResidentsAreSeparate()
    {
        var room = Fake.Area().AddRoom("Room 1");
        Fake.Sign(room, new DateOnly(2026, 1, 1));
        var worker = Fake.Tenant("Worker 1", withPhone: false);

        worker.MoveIn(room);

        Assert.Same(worker, Assert.Single(room.Residents));
        Assert.Equal(room.Id, worker.RoomId);
    }

    [Fact]
    public void MoveIn_PersonLivesInAnotherRoom_Throws()
    {
        var area = Fake.Area();
        var worker = Fake.Tenant("Worker 1");
        worker.MoveIn(area.AddRoom("Room 1"));

        Expect.Rule<RoomException>(RoomException.ResidentLivesElsewhere, () => worker.MoveIn(Fake.Area().AddRoom("Room 9")));
    }

    [Fact]
    public void MoveIn_AfterMovingOut_CanLiveInAnotherRoom()
    {
        var area = Fake.Area();
        var room1 = area.AddRoom("Room 1");
        var room2 = area.AddRoom("Room 2");
        var worker = Fake.Tenant("Worker 1");
        worker.MoveIn(room1);

        worker.MoveOut(room1);
        worker.MoveIn(room2);

        Assert.Empty(room1.Residents);
        Assert.Same(worker, Assert.Single(room2.Residents));
    }

    [Fact]
    public void MoveOut_NotLivingThere_Throws()
    {
        var room = Fake.Area().AddRoom("Room 1");

        Expect.Rule<RoomException>(RoomException.ResidentNotFound, () => Fake.Tenant().MoveOut(room));
    }
}
