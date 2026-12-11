namespace Housing.Domain.Tests;

// an area where rooms pay water by head and a house by its own meter; fake prices and numbers only
public class RoomKindTests
{
    private static readonly DateOnly Installed = new DateOnly(2026, 11, 5);
    private static readonly DateOnly ReadOn = new DateOnly(2026, 12, 4);

    private readonly Area _area = Fake.Area();
    private readonly ChargeType _electricity;
    private readonly ChargeType _waterByHead;
    private readonly ChargeType _waterByMeter;

    public RoomKindTests()
    {
        _electricity = _area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_000m, "kWh");
        _waterByHead = _area.AddChargeType("WATER", "Water", ChargeMethod.PerPerson, 30_000m);
        _waterByMeter = _area.AddChargeType("WATERM3", "Water", ChargeMethod.Metered, 15_000m, "m3");
        _area.AddChargeType("TRASH", "Trash", ChargeMethod.PerRoom, 20_000m);
        _area.LimitChargeType(_waterByHead.Id, [RoomKind.Room, RoomKind.Kiosk]);
    }

    // let to some people, with an electricity meter read once
    private Room Let(string code, RoomKind kind, decimal rent, int people, int usage)
    {
        Room room = _area.AddRoom(code, code, kind);
        Fake.Sign(room, new DateOnly(2026, 11, 1), rent: rent);
        for (int i = 0; i < people; i++)
        {
            Fake.Tenant().MoveIn(room);
        }

        room.AddMeter(_electricity.Id, Installed, 1_000).Record(ReadOn, 1_000 + usage);
        return room;
    }

    [Fact]
    public void AddRoom_KindNotGiven_IsARoom()
    {
        Assert.Equal(RoomKind.Room, _area.AddRoom("P1", "Room 1").Kind);
    }

    [Fact]
    public void CreateInvoice_TypeLimitedToRooms_BillsTheRoomByHeadAndTheHouseByMeter()
    {
        Room room = Let("P3", RoomKind.Room, 1_200_000m, people: 3, usage: 38);
        Room kiosk = Let("K1", RoomKind.Kiosk, 1_600_000m, people: 2, usage: 119);
        Room house = Let("N1", RoomKind.House, 3_500_000m, people: 4, usage: 332);
        house.AddMeter(_waterByMeter.Id, Installed, 804).Record(ReadOn, 829);

        Assert.Equal(1_424_000m, room.CreateInvoice(2026, 12).Total);   // rent + 38 x 3,000 + 3 people x 30,000 + 20,000
        Assert.Equal(2_037_000m, kiosk.CreateInvoice(2026, 12).Total);  // rent + 119 x 3,000 + 2 people x 30,000 + 20,000
        Invoice bill = house.CreateInvoice(2026, 12);
        Assert.Equal(4_891_000m, bill.Total);                           // rent + 332 x 3,000 + 25 x 15,000 + 20,000
        Assert.DoesNotContain(bill.Items, item => item.ChargeTypeId == _waterByHead.Id);
    }

    [Fact]
    public void LimitChargeType_NoKinds_EveryKindPaysAgain()
    {
        Room house = Let("N1", RoomKind.House, 3_500_000m, people: 4, usage: 0);
        _area.LimitChargeType(_waterByHead.Id, []);

        Assert.Empty(_waterByHead.RoomKinds);
        Assert.Contains(house.CreateInvoice(2026, 12).Items, item => item.ChargeTypeId == _waterByHead.Id);
    }

    [Fact]
    public void LimitChargeType_SameKindTwice_IsKeptOnce()
    {
        _area.LimitChargeType(_waterByHead.Id, [RoomKind.House, RoomKind.Room, RoomKind.House]);

        Assert.Equal([RoomKind.Room, RoomKind.House], _waterByHead.RoomKinds);
    }

    [Theory]
    [InlineData("RENT")]
    [InlineData("DEPOSIT")]
    [InlineData("LATE")]
    [InlineData("ELEC")]
    public void LimitChargeType_RentManualOrMetered_Throws(string code)
    {
        ChargeType type = _area.ChargeTypes.Single(type => type.Code == code);

        Expect.Rule<InvoiceException>(InvoiceException.TypeForEveryKind, () => _area.LimitChargeType(type.Id, [RoomKind.House]));
        Assert.Empty(type.RoomKinds);
    }

    [Fact]
    public void ChangeKind_AfterADraft_TheNextInvoiceHasTheNewKindsCharges()
    {
        Room room = Let("P3", RoomKind.Room, 1_200_000m, people: 3, usage: 38);
        Invoice before = room.CreateInvoice(2026, 12);

        room.ChangeKind(RoomKind.Annex);

        Assert.Equal(1_424_000m, before.Total);
        Assert.Equal(1_334_000m, room.CreateInvoice(2026, 12).Total); // no water by head
    }

    // the only charge missing from the month made again is one the room no longer pays, so nothing is left to bill for it
    [Fact]
    public void ChangeKind_AfterAMonthMadeAgain_DoesNotAskForTheOldKindsCharge()
    {
        Room room = Let("P3", RoomKind.Room, 1_200_000m, people: 3, usage: 38);
        Invoice wrong = room.CreateInvoice(2026, 12);
        wrong.Issue("2026-12-001", ReadOn);
        wrong.Void("wrong kind");
        room.ChangeKind(RoomKind.House);
        room.CreateInvoice(2026, 12).Issue("2026-12-002", ReadOn);
        room.Meters[0].Record(new DateOnly(2027, 1, 4), 1_100);

        Assert.Equal(2027, room.CreateInvoice(2027, 1).Year);
    }

    [Fact]
    public void ChangeKind_RemovedRoom_Throws()
    {
        Room room = _area.AddRoom("P1", "Room 1");
        room.Remove(ReadOn);

        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.ChangeKind(RoomKind.House));
    }
}
