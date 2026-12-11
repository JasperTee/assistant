namespace Housing.Domain.Tests;

// a house whose electricity meter also counts the annex behind it; fake numbers only
public class MeterBehindTests
{
    private static readonly DateOnly Nov5 = new DateOnly(2026, 11, 5);
    private static readonly DateOnly Dec4 = new DateOnly(2026, 12, 4);
    private static readonly DateOnly Jan4 = new DateOnly(2027, 1, 4);

    private readonly Area _area = Fake.Area();
    private readonly ChargeType _electricity;
    private readonly Room _house;
    private readonly Room _annex;
    private readonly Meter _main;
    private readonly Meter _behind;

    public MeterBehindTests()
    {
        _electricity = _area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_000m, "kWh");
        _house = Let("N069", 5_000_000m);
        _annex = Let("F057", 3_000_000m);
        _main = _house.AddMeter(_electricity.Id, Nov5, 17_774);
        _behind = _annex.AddMeter(_electricity.Id, Nov5, 13_683);
        _annex.PutMeterBehind(_behind.Id, _house);
    }

    private Room Let(string code, decimal rent)
    {
        Room room = _area.AddRoom(code, code);
        Fake.Sign(room, new DateOnly(2026, 11, 1), rent: rent);
        Fake.Tenant().MoveIn(room);
        return room;
    }

    private Charge Electricity(Invoice invoice) => Assert.Single(invoice.Items, item => item.ChargeTypeId == _electricity.Id);

    private static void RuleFor(HousingError error, Meter meter, Action action) =>
        Assert.Equal([meter.Id], ((InvoiceException)Expect.Rule<InvoiceException>(error, action)).MeterIds);

    [Fact]
    public void CreateInvoice_MeterBehind_TakesItsUsageOffTheMainRoomOnly()
    {
        _main.Record(Dec4, 18_397);
        _behind.Record(Dec4, 13_883);

        Charge house = Electricity(_house.CreateInvoice(2026, 12));
        Charge annex = Electricity(_annex.CreateInvoice(2026, 12));

        Assert.Equal((423m, 1_269_000m), (house.Quantity, house.Amount)); // 623 - 200
        Assert.Equal((200m, 600_000m), (annex.Quantity, annex.Amount));
        Assert.Equal((Nov5, Dec4), (house.StartOn, house.EndOn));
        Assert.Equal(
            [new MeterSegment(_main.Id, new MeterReading(Nov5, 17_774), new MeterReading(Dec4, 18_397)),
                new MeterSegment(_behind.Id, new MeterReading(Nov5, 13_683), new MeterReading(Dec4, 13_883), Deducted: true)],
            house.MeterSegments);
        Assert.False(Assert.Single(annex.MeterSegments!).Deducted);
    }

    [Fact]
    public void CreateInvoice_NextMonth_TakesOffOnlyTheNewUsage()
    {
        _main.Record(Dec4, 18_397);
        _behind.Record(Dec4, 13_883);
        _house.CreateInvoice(2026, 12).Issue("2026-12-001", Dec4);
        // read once more on the same day, after the bill: the 5 kWh are the next month's on both meters
        _main.Record(Dec4, 18_402);
        _behind.Record(Dec4, 13_888);
        _main.Record(Jan4, 18_497);
        _behind.Record(Jan4, 13_913);

        Assert.Equal(70m, Electricity(_house.CreateInvoice(2027, 1)).Quantity); // 100 - 30
    }

    [Fact]
    public void CreateInvoice_MeterBehindNotReadOnTheSameDay_Throws()
    {
        _main.Record(Dec4, 18_397);
        _behind.Record(new DateOnly(2026, 12, 3), 13_883);

        RuleFor(InvoiceException.MissingReading, _behind, () => _house.CreateInvoice(2026, 12));
    }

    [Fact]
    public void CreateInvoice_MeterBehindReadAgainLater_StopsAtTheMainMetersDay()
    {
        _main.Record(Dec4, 18_397);
        _behind.Record(Dec4, 13_883);
        _behind.Record(new DateOnly(2026, 12, 10), 13_950);

        Assert.Equal(423m, Electricity(_house.CreateInvoice(2026, 12)).Quantity);
    }

    [Fact]
    public void CreateInvoice_MeterBehindInstalledAfterTheMainMetersDay_IsLeftForTheNextMonth()
    {
        _main.Record(Dec4, 18_397);
        _behind.Record(Dec4, 13_883);
        Room shed = _area.AddRoom("F2", "F2");
        Meter later = shed.AddMeter(_electricity.Id, new DateOnly(2026, 12, 10), 0);
        shed.PutMeterBehind(later.Id, _house);

        Assert.Equal(423m, Electricity(_house.CreateInvoice(2026, 12)).Quantity);
    }

    [Fact]
    public void CreateInvoice_MoreBehindThanOnTheMain_Throws()
    {
        _main.Record(Dec4, 17_800);
        _behind.Record(Dec4, 13_883);

        RuleFor(InvoiceException.MoreUsedBehind, _behind, () => _house.CreateInvoice(2026, 12));
    }

    [Fact]
    public void CreateInvoice_EverythingUsedBehind_BillsNothing()
    {
        _main.Record(Dec4, 17_974);
        _behind.Record(Dec4, 13_883);

        Assert.Equal(0m, Electricity(_house.CreateInvoice(2026, 12)).Amount);
    }

    [Fact]
    public void CreateInvoice_MoveIn_NeedsTheMeterBehindOnThatDayAndStartsFromIt()
    {
        DateOnly movedIn = new DateOnly(2026, 11, 20);
        _main.Record(movedIn, 18_000);
        RuleFor(InvoiceException.MissingReading, _behind, () => _house.CreateInvoice(2026, 11, movedIn));
        _behind.Record(movedIn, 13_783);

        Invoice moveIn = _house.CreateInvoice(2026, 11, movedIn);
        Assert.Equal(0m, Electricity(moveIn).Amount);
        moveIn.Issue("2026-11-001", movedIn);
        _main.Record(Dec4, 18_397);
        _behind.Record(Dec4, 13_883);

        Assert.Equal(297m, Electricity(_house.CreateInvoice(2026, 12)).Quantity); // 397 - 100 since the move-in
    }

    [Fact]
    public void CreateInvoice_BothMetersReplacedInTheMonth_TakesOffWhatBothCounted()
    {
        DateOnly swap = new DateOnly(2026, 11, 20);
        _house.ReplaceMeter(_main.Id, swap, 18_074, 0).Record(Dec4, 323);
        _annex.ReplaceMeter(_behind.Id, new DateOnly(2026, 11, 25), 13_783, 50).Record(Dec4, 150);

        Assert.Equal(423m, Electricity(_house.CreateInvoice(2026, 12)).Quantity); // 300 + 323 - 100 - 100
    }

    [Fact]
    public void CreateInvoice_MeterBehindTakenOutInAnEarlierMonth_IsNotCountedAgain()
    {
        Meter second = _annex.ReplaceMeter(_behind.Id, Dec4, 13_883, 0);
        _main.Record(Dec4, 18_397);
        _house.CreateInvoice(2026, 12).Issue("2026-12-001", Dec4);
        _main.Record(Jan4, 18_497);
        second.Record(Jan4, 30);

        Charge january = Electricity(_house.CreateInvoice(2027, 1));

        Assert.Equal(70m, january.Quantity);
        Assert.Equal([_main.Id, second.Id], january.MeterSegments!.Select(segment => segment.MeterId));
    }

    [Fact]
    public void CreateInvoice_MonthVoidedAndMadeAgain_IsTheSame()
    {
        _main.Record(Dec4, 18_397);
        _behind.Record(Dec4, 13_883);
        Invoice wrong = _house.CreateInvoice(2026, 12);
        wrong.Issue("2026-12-001", Dec4);
        wrong.Void("wrong note");
        _main.Record(Jan4, 18_497);
        _behind.Record(Jan4, 13_913);

        Assert.Equal(423m, Electricity(_house.CreateInvoice(2026, 12)).Quantity);
    }

    [Fact]
    public void CreateInvoice_AMeterOfAnotherType_IsNotTakenOff()
    {
        ChargeType water = _area.AddChargeType("WATER", "Water", ChargeMethod.Metered, 15_000m, "m3");
        _house.AddMeter(water.Id, Nov5, 10).Record(Dec4, 15);
        _main.Record(Dec4, 18_397);
        _behind.Record(Dec4, 13_883);

        Assert.Equal(5m, Assert.Single(_house.CreateInvoice(2026, 12).Items, item => item.ChargeTypeId == water.Id).Quantity);
    }

    [Fact]
    public void PutMeterBehind_NoneAnyMore_TheMainRoomPaysItsWholeMeter()
    {
        _annex.PutMeterBehind(_behind.Id, main: null);
        _main.Record(Dec4, 18_397);

        Assert.Equal(623m, Electricity(_house.CreateInvoice(2026, 12)).Quantity);
    }

    [Fact]
    public void PutMeterBehind_ItselfOrNoMeterOrASecondLevel_Throws()
    {
        Room third = Let("N3", 1_000_000m);
        RuleFor(InvoiceException.MeterCannotBeBehind, _behind, () => _annex.PutMeterBehind(_behind.Id, third)); // no meter there
        Meter meter = third.AddMeter(_electricity.Id, Nov5, 0);
        RuleFor(InvoiceException.MeterCannotBeBehind, meter, () => third.PutMeterBehind(meter.Id, third));      // itself
        RuleFor(InvoiceException.MeterCannotBeBehind, meter, () => third.PutMeterBehind(meter.Id, _annex));     // the annex is behind the house
        RuleFor(InvoiceException.MeterCannotBeBehind, _main, () => _house.PutMeterBehind(_main.Id, third));     // the annex is behind this one

        Assert.Equal(_house.Id, _behind.BehindRoomId);
        Assert.Null(_main.BehindRoomId);
        Assert.Null(meter.BehindRoomId);
    }

    [Fact]
    public void RemoveLastReading_OfAMeterBehindOnTheMainRoomsInvoice_Throws()
    {
        _main.Record(Dec4, 18_397);
        _behind.Record(Dec4, 13_883);
        Invoice draft = _house.CreateInvoice(2026, 12);

        RuleFor(InvoiceException.ReadingNotRemovable, _behind, () => _annex.RemoveLastReading(_behind.Id));
        RuleFor(InvoiceException.MeterBilled, _behind, () => _annex.RemoveMeter(_behind.Id));

        _house.RemoveDraft(draft.Id);
        _annex.RemoveLastReading(_behind.Id);
        Assert.Single(_behind.Readings);
    }

    [Fact]
    public void Remove_RoomWithAMeterStillBehind_Throws()
    {
        Room shed = _area.AddRoom("F2", "F2");
        Meter meter = shed.AddMeter(_electricity.Id, Nov5, 0);
        shed.PutMeterBehind(meter.Id, _house);

        Expect.Rule<InvoiceException>(InvoiceException.MeterStillBehind, () => shed.Remove(Dec4));
        shed.PutMeterBehind(meter.Id, main: null);
        shed.Remove(Dec4);

        Assert.Equal(Dec4, shed.RemovedOn);
    }
}
