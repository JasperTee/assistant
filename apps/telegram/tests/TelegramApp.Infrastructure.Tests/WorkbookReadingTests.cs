using System.Globalization;
using Housing.Api.Contracts;

namespace TelegramApp.Infrastructure.Tests;

// the setup sheets read back (APP-004, part 3); fake people and numbers only
public sealed class WorkbookReadingTests : IDisposable
{
    private static readonly string OwnerId = Guid.CreateVersion7().ToString();

    private readonly FakeWorkbook _file = new FakeWorkbook();
    private readonly FakeHousingService _housing = new FakeHousingService(Saved());
    private readonly FakeOwner _owner = new FakeOwner { Id = Guid.Parse(OwnerId) };
    private readonly HousingWorkbook _workbook;

    public WorkbookReadingTests() => _workbook = new HousingWorkbook(
        _housing, _owner, _file.Folder, TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(7), "test", "test"), new FakeTime());

    public void Dispose() => _file.Dispose();

    private Task<WorkbookCheck> CheckAsync() => _workbook.CheckAsync(CancellationToken.None);

    private static Document Contact(ContactKind kind, string value) =>
        new Document { Id = Guid.CreateVersion7().ToString(), ContactDetail = new ContactDetail { Kind = kind, Value = value } };

    private static Meter Meter(string installedOn, int start, string? behind = null)
    {
        Meter meter = new Meter { ChargeType = "ELEC", InstalledOn = installedOn, Readings = { new MeterReading { ReadOn = installedOn, Value = start } } };
        if (behind is not null)
        {
            meter.Behind = behind;
        }

        return meter;
    }

    // what the service keeps: one area, two charge types, two rooms in use and one removed, an own price, two meters, one behind the other
    private static Everything Saved()
    {
        Room main = new Room { Code = "AT1_P1", Name = "Room P1", Kind = RoomKind.House, Owed = "0", Meters = { Meter("2026-11-05", 1_000) } };
        main.Prices.Add("WATER", "25000");
        return new Everything
        {
            Owner = new Person
            {
                Id = OwnerId,
                LastName = "Owner",
                FirstName = "A",
                Documents = { Contact(ContactKind.Phone, "0911111111"), Contact(ContactKind.Zalo, "0922"), Contact(ContactKind.Email, "a@test") },
            },
            Areas =
            {
                new Area
                {
                    Code = "AT1", Name = "Riverside", Address = "1 River Road", CollectionDay = 5, DueDays = 7,
                    ChargeTypes =
                    {
                        new ChargeType { Code = "ELEC", Name = "Electricity", Method = ChargeMethod.Metered, UnitPrice = "3500.5", Unit = "kWh" },
                        new ChargeType { Code = "WATER", Name = "Water", Method = ChargeMethod.PerPerson, UnitPrice = "30000", RoomKinds = { RoomKind.Room } },
                    },
                },
            },
            Rooms =
            {
                main,
                new Room { Code = "AT1_P2", Name = "Room P2", Kind = RoomKind.Room, Owed = "0", Meters = { Meter("2026-11-05", 50, "AT1_P1") } },
                new Room { Code = "AT1_P9", Name = "Room P9", Kind = RoomKind.Room, Owed = "0", RemovedOn = "2026-10-01" },
            },
        };
    }

    // the English words with their values, as the bot would say them in English
    private static List<string> Said(IEnumerable<Phrase> phrases) => phrases.Select(phrase =>
    {
        string text = phrase.English;
        for (int index = 0; index < phrase.Values.Count; index++)
        {
            string value = phrase.Values[index] switch
            {
                DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                IFormattable other => other.ToString(null, CultureInfo.InvariantCulture),
                object other => other.ToString()!,
            };
            text = text.Replace($"{{{index}}}", value, StringComparison.Ordinal);
        }

        return text;
    }).ToList();

    private static List<string> Said(WorkbookCheck check) => Said(check.Answer == WorkbookAnswer.Problems ? check.Problems : check.Changes.Select(change => change.Line));

    // the workbook as the app writes it from what the service keeps
    private async Task WrittenAsync() => Assert.Equal(WorkbookAnswer.Written, (await CheckAsync()).Answer);

    private void TypeEverything()
    {
        _file.TypeOwner(("last_name", "Owner"), ("first_name", "A"), ("phone", "0911111111"), ("zalo", "0922"));
        _file.Type("areas", 0, ("code", "AT1"), ("name", "Riverside"), ("address", "1 River Road"), ("collection_day", 5), ("due_days", 7));
        _file.Type("charge_types", 0, ("area", "AT1"), ("code", "ELEC"), ("name", "Electricity"), ("method", "By meter"), ("unit_price", 3500.5), ("unit", "kWh"));
        _file.Type("charge_types", 1, ("area", "AT1"), ("code", "WATER"), ("name", "Water"), ("method", "perperson"), ("unit_price", 30000), ("room_kinds", "One room"));
        _file.Type("rooms", 0, ("area", "AT1"), ("code", "P1"), ("name", "Room P1"), ("kind", "Whole house"));
        _file.Type("rooms", 1, ("area", "AT1"), ("code", "P2"), ("name", "Room P2"));
        _file.Type("prices", 0, ("room", "AT1_P1"), ("charge_type", "WATER"), ("price", 25000));
        _file.Type("meters", 0, ("room", "AT1_P1"), ("charge_type", "ELEC"), ("installed_on", new DateTime(2026, 11, 5)), ("start_value", 1000));
        _file.Type("meters", 1, ("room", "AT1_P2"), ("charge_type", "ELEC"), ("installed_on", new DateTime(2026, 11, 5)), ("start_value", 50), ("behind", "AT1_P1"));
    }

    [Fact]
    public async Task Check_NoOwnerYet_TheOwnersSheetFirst()
    {
        _owner.Id = null;
        _file.TypeOwner(("first_name", "A"));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(WorkbookAnswer.Problems, check.Answer);
        Assert.Equal(["owner: please fill in \"Owner's last_name\".", "owner: please fill in \"Owner's phone\"."], Said(check));
        Assert.Null(_housing.AskedFor);
    }

    [Fact]
    public async Task Save_TheFirstTimeWithTheOwnersIdNumber_TheOwnerSavedAndTheNumberWaitsForALease()
    {
        _owner.Id = null;
        _file.TypeOwner(("last_name", "Owner"), ("first_name", "A"), ("phone", "0911111111"), ("identity_number", "001122334455"));
        WorkbookCheck check = await CheckAsync();
        Assert.Equal(["Add the owner Owner A, phone 0911111111"], Said(check));

        Assert.Equal(new WorkbookSaved(WorkbookAnswer.OtherSheets, 1), await _workbook.SaveAsync(check, CancellationToken.None));

        Assert.Equal("001122334455", _file.Owner("identity_number"));
    }

    [Fact]
    public async Task Save_TheFirstTime_TheOwnerFirstThenEachSheetInOrderThenWritten()
    {
        _owner.Id = null;
        TypeEverything();

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(WorkbookAnswer.Changes, check.Answer);
        Assert.Equal(
            [
                "Add the owner Owner A, phone 0911111111",
                "The owner's Owner's zalo: 0922",
                "Area AT1: Riverside, 1 River Road, collection day 5, 7 day(s) to pay",
                "Area AT1, charge ELEC: Electricity, By meter",
                "Area AT1, charge WATER: Water, perperson",
                "Area AT1, charge WATER: only for One room",
                "Room AT1_P1: Room P1, Whole house",
                "Room AT1_P2: Room P2, One room",
                "Room AT1_P1, charge WATER: own price 25000",
                "Room AT1_P1: ELEC meter from 2026-11-05, starting at 1000",
                "Room AT1_P2: ELEC meter from 2026-11-05, starting at 50",
                "Room AT1_P2, ELEC meter: behind the one of room AT1_P1",
            ],
            Said(check));
        Assert.DoesNotContain(check.Changes, change => change.IsRemoval);

        WorkbookSaved saved = await _workbook.SaveAsync(check, CancellationToken.None);

        Assert.Equal(new WorkbookSaved(WorkbookAnswer.Written, 12), saved);
        Assert.Equal(
            ["AddOwner", "AddDocument", "AddArea", "AddChargeType", "AddChargeType", "LimitChargeType", "AddRoom", "AddRoom", "SetRoomPrice", "AddMeter", "AddMeter", "PutMeterBehind"],
            _housing.Calls.Select(call => call.Name));
        Assert.Null(_housing.Calls[0].OwnerId);
        Assert.All(_housing.Calls.Skip(1), call => Assert.Equal(_housing.NewOwnerId.ToString(), call.OwnerId));
        Assert.Equal(_housing.NewOwnerId, _owner.Id);
        AddDocumentRequest zalo = _housing.Request<AddDocumentRequest>("AddDocument");
        Assert.Equal((_housing.NewOwnerId.ToString(), ContactKind.Zalo, "0922"), (zalo.PersonId, zalo.ContactDetail.Kind, zalo.ContactDetail.Value));
        List<AddChargeTypeRequest> types = _housing.Calls.Where(call => call.Name == "AddChargeType").Select(call => (AddChargeTypeRequest)call.Request).ToList();
        Assert.Equal((ChargeMethod.Metered, "3500.5", "kWh"), (types[0].Method, types[0].UnitPrice, types[0].Unit));
        Assert.Equal((ChargeMethod.PerPerson, "30000", false), (types[1].Method, types[1].UnitPrice, types[1].HasUnit));
        Assert.Equal([RoomKind.Room], _housing.Request<LimitChargeTypeRequest>("LimitChargeType").RoomKinds);
        List<AddRoomRequest> rooms = _housing.Calls.Where(call => call.Name == "AddRoom").Select(call => (AddRoomRequest)call.Request).ToList();
        Assert.Equal((RoomKind.House, false), (rooms[0].Kind, rooms[1].HasKind));
        AddMeterRequest meter = _housing.Calls.Where(call => call.Name == "AddMeter").Select(call => (AddMeterRequest)call.Request).First();
        Assert.Equal(("AT1_P1", "ELEC", "2026-11-05", 1_000), (meter.Room, meter.ChargeType, meter.InstalledOn, meter.StartValue));
        Assert.Equal("AT1_P1", _housing.Request<PutMeterBehindRequest>("PutMeterBehind").MainRoom);
        Assert.Equal(new AddAreaRequest { Code = "AT1", Name = "Riverside", Address = "1 River Road", CollectionDay = 5, DueDays = 7 }, _housing.Request<AddAreaRequest>("AddArea"));

        // what the service now keeps is what was typed: nothing more to save
        Assert.Equal(WorkbookAnswer.Written, (await CheckAsync()).Answer);
        Assert.Equal("a@test", _file.Owner("email"));
    }

    [Fact]
    public async Task Check_TheOwnersEdits_RemovalsLastTheLastSheetsFirst()
    {
        await WrittenAsync();
        _file.TypeOwner(("phone", "0933"), ("email", null));
        _file.Type("areas", 0, ("name", "Riverside 1"));
        _file.Type("charge_types", 0, ("unit_price", 4000));
        _file.Type("charge_types", 1, ("unit_price", null), ("room_kinds", null));
        _file.Type("rooms", 1, ("kind", "Whole house"));
        _file.Type("rooms", 0, ("removed_on", new DateTime(2026, 12, 20)));
        _file.Type("prices", 0, ("room", null), ("charge_type", null), ("price", null));
        _file.Type("meters", 1, ("behind", null));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(
            [
                "The owner's Owner's phone: 0933",
                "Area AT1: new name Riverside 1",
                "Area AT1, charge ELEC: price 4000",
                "Area AT1, charge WATER: no set price",
                "Area AT1, charge WATER: for every kind of room",
                "Room AT1_P2: now Whole house",
                "Room AT1_P2, ELEC meter: behind none",
                "Room AT1_P1, from 2026-12-20",
                "The owner's Owner's email a@test",
            ],
            Said(check));
        Assert.Equal([false, false, false, false, false, false, false, true, true], check.Changes.Select(change => change.IsRemoval));

        await _workbook.SaveAsync(check, CancellationToken.None);

        Assert.Equal(
            ["ChangeContact", "RenameArea", "ChangePrice", "ChangePrice", "LimitChargeType", "ChangeRoomKind", "PutMeterBehind", "RemoveRoom", "RemoveDocument"],
            _housing.Calls.Select(call => call.Name));
        Assert.Equal("2026-12-20", _housing.Request<RemoveRoomRequest>("RemoveRoom").RemovedOn);
        Assert.False(_housing.Calls.Where(call => call.Name == "ChangePrice").Select(call => (ChangePriceRequest)call.Request).Last().HasUnitPrice);
        Assert.Empty(_housing.Request<LimitChargeTypeRequest>("LimitChargeType").RoomKinds);
        Assert.False(_housing.Request<PutMeterBehindRequest>("PutMeterBehind").HasMainRoom);
        Assert.All(_housing.Calls, call => Assert.Equal(OwnerId, call.OwnerId));
    }

    [Fact]
    public async Task Check_ARowTakenAway_RemovedOnTheDayOfTheList()
    {
        await WrittenAsync();
        _file.Type("rooms", 1, ("area", null), ("code", null), ("name", null), ("kind", null));
        _file.DeleteRow("meters", 1);

        WorkbookCheck check = await CheckAsync();

        // the owner's day: a clock at 20:00 UTC is the next day seven hours ahead
        Assert.Equal(["Room AT1_P2: ELEC meter installed on 2026-11-05", "Room AT1_P2, from 2026-12-11"], Said(check));
        await _workbook.SaveAsync(check, CancellationToken.None);
        Assert.Equal("2026-12-11", _housing.Request<RemoveRoomRequest>("RemoveRoom").RemovedOn);
        Assert.Equal(("AT1_P2", "ELEC"), (_housing.Request<RemoveMeterRequest>("RemoveMeter").Room, _housing.Request<RemoveMeterRequest>("RemoveMeter").ChargeType));
    }

    [Fact]
    public async Task Check_ASheetEmptied_IsTakenAsAWrongFileAndRemovesNothing()
    {
        await WrittenAsync();
        _file.Edit(book => book.Worksheet("prices").Row(FakeWorkbook.FirstRow).Clear(ClosedXML.Excel.XLClearOptions.Contents));
        _file.TypeOwner(("last_name", null), ("first_name", null), ("phone", null), ("zalo", null), ("email", null));

        Assert.Equal(WorkbookAnswer.Written, (await CheckAsync()).Answer);

        Assert.Empty(_housing.Calls);
        Assert.Equal(["AT1_P1", "", ""], _file.Column("prices.room"));
        Assert.Equal("Owner", _file.Owner("last_name"));
    }

    [Fact]
    public async Task Check_ACodeChangedWhereItStands_IsANewCodeNotARemoval()
    {
        await WrittenAsync();
        _file.Type("areas", 0, ("code", "AT2"));
        _file.Type("rooms", 1, ("code", "P3"));
        _file.Type("meters", 1, ("room", "AT1_P3"));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(["Area AT1: new code AT2", "Room AT1_P2: new code P3"], Said(check));
        await _workbook.SaveAsync(check, CancellationToken.None);
        ChangeRoomCodeRequest room = _housing.Request<ChangeRoomCodeRequest>("ChangeRoomCode");
        Assert.Equal(("AT1_P2", "P3"), (room.Room, room.NewCode));
        Assert.Equal(("AT1", "AT2"), (_housing.Request<ChangeAreaCodeRequest>("ChangeAreaCode").Area, _housing.Request<ChangeAreaCodeRequest>("ChangeAreaCode").NewCode));
    }

    [Fact]
    public async Task Check_ChangedThroughTheChatMeanwhile_NotUndoneAndShown()
    {
        await WrittenAsync();
        _housing.All.Rooms[1].Name = "Corner room";
        _housing.All.Areas[0].ChargeTypes.RemoveAt(1);

        Assert.Equal(WorkbookAnswer.Written, (await CheckAsync()).Answer);

        Assert.Equal(["Room P1", "Corner room", "Room P9"], _file.Column("rooms.name"));
        Assert.Equal(["ELEC", "", ""], _file.Column("charge_types.code"));
        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task Check_ARowEditedInBothPlaces_OnlyTheCellTheOwnerChanged()
    {
        await WrittenAsync();
        _housing.All.Rooms[1].Name = "Corner room";
        _file.Type("rooms", 1, ("kind", "Whole house"));

        Assert.Equal(["Room AT1_P2: now Whole house"], Said(await CheckAsync()));
    }

    [Fact]
    public async Task Check_CellsThatCannotBeSaved_AreProblemsWithTheirPlace()
    {
        await WrittenAsync();
        _file.Type("areas", 0, ("address", "2 River Road"));
        _file.Type("areas", 1, ("code", "BH1"), ("address", "x"));
        _file.Type("charge_types", 2, ("area", "AT1"), ("code", "NET"), ("name", "Internet"), ("method", "By hand"), ("unit_price", "cheap"), ("room_kinds", "One room, Shed"));
        _file.Type("rooms", 3, ("area", "AT1"), ("code", "P1"), ("name", "Again"));
        _file.Type("rooms", 2, ("removed_on", null));
        _file.Type("meters", 0, ("start_value", 999));
        _file.Type("meters", 2, ("room", "AT1_P2"), ("charge_type", "WATER"), ("installed_on", "5/12"), ("start_value", 0));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(WorkbookAnswer.Problems, check.Answer);
        Assert.Equal(
            [
                "areas, row 5, \"address\": this cannot be changed from the workbook yet.",
                "areas, row 6: please fill in \"name\".",
                "areas, row 6: please fill in \"collection_day\".",
                "areas, row 6: please fill in \"due_days\".",
                "charge_types, row 7, \"method\": I do not understand \"By hand\".",
                "charge_types, row 7, \"unit_price\": I do not understand \"cheap\".",
                "charge_types, row 7, \"room_kinds\": I do not understand \"One room, Shed\".",
                "rooms, row 7, \"removed_on\": a removal cannot be undone.",
                "rooms, row 8: the same as row 5.",
                "meters, row 5, \"start_value\": this cannot be changed from the workbook yet.",
                "meters, row 7, \"installed_on\": I do not understand \"5/12\".",
            ],
            Said(check));
        Assert.Empty(check.Changes);
    }

    [Fact]
    public async Task Save_TheServiceRefusesOne_StopsThereAndLeavesTheWorkbook()
    {
        await WrittenAsync();
        _file.Type("areas", 0, ("name", "Riverside 1"));
        _file.Type("rooms", 1, ("kind", "Whole house"));
        _file.Type("rooms", 0, ("name", "Room one"));
        _housing.Refusals["ChangeRoomKind"] = "AT1_P2 cannot be a house.";
        WorkbookCheck check = await CheckAsync();
        byte[] before = await File.ReadAllBytesAsync(_file.Path);

        WorkbookSaved saved = await _workbook.SaveAsync(check, CancellationToken.None);

        Assert.Equal(new WorkbookSaved(WorkbookAnswer.Refused, 2, "AT1_P2 cannot be a house."), saved);
        Assert.Equal(["RenameArea", "RenameRoom", "ChangeRoomKind"], _housing.Calls.Select(call => call.Name));
        Assert.Equal(before, await File.ReadAllBytesAsync(_file.Path));
    }

    [Fact]
    public async Task Save_TheWorkbookChangedOrOpenedSinceTheList_SavesNothing()
    {
        await WrittenAsync();
        _file.Type("areas", 0, ("name", "Riverside 1"));
        WorkbookCheck check = await CheckAsync();
        string mark = Path.Combine(_file.Folder, $"~${HousingWorkbook.FileName}");
        await File.WriteAllTextAsync(mark, "");
        Assert.Equal(WorkbookAnswer.Open, (await _workbook.SaveAsync(check, CancellationToken.None)).Answer);
        File.Delete(mark);

        _file.Type("areas", 0, ("name", "Riverside 2"));

        Assert.Equal(new WorkbookSaved(WorkbookAnswer.ChangedSince, 0), await _workbook.SaveAsync(check, CancellationToken.None));
        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task Save_SheetsNotReadYetChanged_SavedButTheWorkbookLeft()
    {
        await WrittenAsync();
        _file.Type("areas", 0, ("name", "Riverside 1"));
        _file.TypeOwner(("other_contact", "at work"));
        WorkbookCheck check = await CheckAsync();
        byte[] before = await File.ReadAllBytesAsync(_file.Path);

        Assert.Equal(new WorkbookSaved(WorkbookAnswer.OtherSheets, 1), await _workbook.SaveAsync(check, CancellationToken.None));

        Assert.Equal(before, await File.ReadAllBytesAsync(_file.Path));
    }
}
