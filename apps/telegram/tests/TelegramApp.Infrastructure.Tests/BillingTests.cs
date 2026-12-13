using Housing.Api.Contracts;
using TelegramApp.Application;
using TelegramApp.Infrastructure.Bills;

namespace TelegramApp.Infrastructure.Tests;

// the month's bills in chat (APP-005, part 1); fake rooms and numbers only
public sealed class BillingTests
{
    private static readonly DateOnly Today = new DateOnly(2026, 12, 6);

    private readonly FakeHousingService _housing = new FakeHousingService(Saved());
    private readonly FakeOwner _owner = new FakeOwner { Id = Guid.CreateVersion7() };
    private readonly HousingBilling _billing;

    public BillingTests() => _billing = new HousingBilling(_housing, _owner);

    private Room P1 => _housing.All.Rooms[0];

    private Room P2 => _housing.All.Rooms[1];

    // AT1, collected on the 5th: P1 reads ELEC and was issued November; P2 reads ELEC and WATER and has no invoice yet; P3 is removed
    private static Everything Saved() => new Everything
    {
        Owner = new Person(),
        Areas =
        {
            new Area
            {
                Code = "AT1",
                Name = "Area 1",
                CollectionDay = 5,
                DueDays = 5,
                ChargeTypes =
                {
                    new ChargeType { Code = "RENT", Name = "Rent", Method = ChargeMethod.PerRoom },
                    new ChargeType { Code = "ELEC", Name = "Electricity", Method = ChargeMethod.Metered },
                    new ChargeType { Code = "WATER", Name = "Water", Method = ChargeMethod.Metered },
                    new ChargeType { Code = "PENALTY", Name = "Penalty", Method = ChargeMethod.Manual },
                },
            },
        },
        Rooms =
        {
            new Room
            {
                Code = "AT1_P1",
                Meters =
                {
                    new Meter { ChargeType = "ELEC", InstalledOn = "2026-01-05", RetiredOn = "2026-06-05" },
                    new Meter { ChargeType = "ELEC", InstalledOn = "2026-06-05", Readings = { Reading("2026-06-05", 100), Reading("2026-11-05", 1180) } },
                },
                Invoices = { new Invoice { Number = "2026-11-001", Year = 2026, Month = 11, Status = InvoiceStatus.Issued, Total = "100" } },
            },
            new Room
            {
                Code = "AT1_P2",
                Meters =
                {
                    new Meter { ChargeType = "ELEC", InstalledOn = "2026-11-20", Readings = { Reading("2026-11-20", 500) } },
                    new Meter { ChargeType = "WATER", InstalledOn = "2026-11-20", Readings = { Reading("2026-11-20", 10) } },
                },
            },
            new Room { Code = "AT1_P3", RemovedOn = "2026-10-01", Meters = { new Meter { ChargeType = "ELEC", InstalledOn = "2026-01-05" } } },
        },
    };

    private static MeterReading Reading(string day, int value) => new MeterReading { ReadOn = day, Value = value };

    private static Invoice Draft(int month = 12, params Charge[] items)
    {
        Invoice draft = new Invoice { Year = 2026, Month = month, Status = InvoiceStatus.Draft, Total = "2800000" };
        draft.Items.AddRange(items.Length > 0 ? items : [new Charge { Id = "c1", Name = "Rent", Amount = "2800000" }]);
        return draft;
    }

    private static Charge Electricity(int from, int to) => new Charge
    {
        Id = "c2",
        Name = "Electricity",
        Amount = ((to - from) * 3500).ToString(System.Globalization.CultureInfo.InvariantCulture),
        Quantity = (to - from).ToString(System.Globalization.CultureInfo.InvariantCulture),
        Unit = "kWh",
        UnitPrice = "3500",
        MeterSegments = { new MeterSegment { From = Reading("2026-11-05", from), To = Reading("2026-12-05", to) } },
    };

    private static List<string> English(IEnumerable<Phrase> phrases) => phrases.Select(phrase => string.Format(System.Globalization.CultureInfo.InvariantCulture, phrase.English, [.. phrase.Values])).ToList();

    [Fact]
    public async Task Rooms_ForTheLlm_TheChargeTypesAndTheMetersInUseOfTheRoomsInUse()
    {
        Assert.Equal(
            "AT1 charge types: RENT (Rent), ELEC (Electricity), WATER (Water), PENALTY (Penalty)\nAT1_P1: ELEC\nAT1_P2: ELEC, WATER",
            await _billing.RoomsAsync(CancellationToken.None));

        _owner.Id = null;
        Assert.Equal(string.Empty, await _billing.RoomsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Record_ReadingsOfRoomsWithoutADraft_OneBillForTheMonthAfterTheLastIssuedAndTheDraftsShown()
    {
        _housing.Answers["BillArea"] = _ => new AreaBill { Drafts = { new RoomInvoice { Room = "AT1_P1", Invoice = Draft(12, Electricity(1180, 1315)) } }, NoData = { "AT1_P4" } };

        DraftList list = await _billing.RecordAsync([new GivenReading("at1_p1", "elec", "1315")], Today, CancellationToken.None);

        BillAreaRequest request = _housing.Request<BillAreaRequest>("BillArea");
        Assert.Equal(("AT1", 2026, 12, "2026-12-06"), (request.Area, request.Year, request.Month, request.ReadOn));
        RoomLines room = Assert.Single(request.Rooms);
        Assert.Equal(("P1", "ELEC", "1315"), (room.Room, Assert.Single(room.Lines).ChargeType, room.Lines[0].Value));
        ShownDraft draft = Assert.Single(list.Drafts);
        Assert.Equal(
            ["AT1_P1, invoice for 12/2026, not issued yet:", "Electricity (1180 → 1315): 135 kWh x 3500 = 472500", "Total: 2800000"], English(draft.Lines));
        Assert.Equal(["AT1_P4"], list.Waiting);
        Assert.Empty(list.Problems);
    }

    [Theory]
    [InlineData("2026-12-02", 2026, 12)]
    [InlineData("2026-12-22", 2027, 1)]
    [InlineData("2026-11-29", 2026, 12)]
    public async Task Record_ARoomNeverIssued_ThePeriodStartingOnTheNearestCollectionDay(string readOn, int year, int month)
    {
        await _billing.RecordAsync([new GivenReading("AT1_P2", "WATER", "12")], DateOnly.Parse(readOn, System.Globalization.CultureInfo.InvariantCulture), CancellationToken.None);

        BillAreaRequest request = _housing.Request<BillAreaRequest>("BillArea");
        Assert.Equal((year, month), (request.Year, request.Month));
    }

    [Fact]
    public async Task Record_TwoRoomsOfTheSameAreaAndMonth_OneBill()
    {
        await _billing.RecordAsync([new GivenReading("AT1_P1", "ELEC", "1315"), new GivenReading("AT1_P2", "ELEC", "540"), new GivenReading("AT1_P2", "ELEC", "550")], Today, CancellationToken.None);

        BillAreaRequest bill = _housing.Request<BillAreaRequest>("BillArea");
        Assert.Equal(12, bill.Month);
        Assert.Equal(["P1", "P2"], bill.Rooms.Select(room => room.Room));
        Assert.Equal("550", bill.Rooms[1].Lines.Single().Value); // the last reading given for a meter counts
    }

    [Fact]
    public async Task Record_ReadingsThatCannotBeSaved_EachAProblemAndNothingSaved()
    {
        DraftList list = await _billing.RecordAsync(
            [new GivenReading("AT1_P9", "ELEC", "1"), new GivenReading("AT1_P3", "ELEC", "1"), new GivenReading("AT1_P1", "WATER", "1"), new GivenReading("AT1_P1", "ELEC", "1,315")],
            Today, CancellationToken.None);

        Assert.Equal(
            ["There is no room AT1_P9 in use.", "There is no room AT1_P3 in use.", "AT1_P1 has no WATER meter in use.", "AT1_P1 ELEC: \"1,315\" is not a whole number."],
            English(list.Problems));
        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task Record_ARoomWithADraft_ItsReadingCorrectedAndTheDraftMadeAgain()
    {
        P1.Meters[1].Readings.Add(Reading("2026-12-05", 1351));
        P1.Invoices.Add(Draft(12, Electricity(1180, 1351)));
        _housing.Answers["CreateInvoice"] = _ => Draft(12, Electricity(1180, 1315));

        DraftList list = await _billing.RecordAsync([new GivenReading("AT1_P1", "ELEC", "1315")], Today, CancellationToken.None);

        Assert.Equal(["RemoveDraft", "RemoveLastReading", "RecordReading", "CreateInvoice"], _housing.Calls.Select(call => call.Name));
        Assert.Equal((2026, 12), (_housing.Request<RemoveDraftRequest>("RemoveDraft").Year, _housing.Request<RemoveDraftRequest>("RemoveDraft").Month));
        Assert.Equal(("AT1_P1", "ELEC", "2026-12-06", 1315), (_housing.Request<RecordReadingRequest>("RecordReading").Room, _housing.Request<RecordReadingRequest>("RecordReading").ChargeType,
            _housing.Request<RecordReadingRequest>("RecordReading").ReadOn, _housing.Request<RecordReadingRequest>("RecordReading").Value));
        Assert.False(_housing.Request<CreateInvoiceRequest>("CreateInvoice").HasMovedInOn);
        Assert.Equal("Electricity (1180 → 1315): 135 kWh x 3500 = 472500", English(Assert.Single(list.Drafts).Lines)[1]);
    }

    [Fact]
    public async Task Record_AMoveInDraftWithAMeterNotOnIt_TheReadingAddedAndTheDraftStaysAMoveIn()
    {
        Invoice moveIn = Draft(11);
        moveIn.MovedInOn = "2026-11-20";
        P2.Invoices.Add(moveIn);
        _housing.Answers["CreateInvoice"] = _ => moveIn;

        DraftList list = await _billing.RecordAsync([new GivenReading("AT1_P2", "ELEC", "520")], Today, CancellationToken.None);

        Assert.Equal(["RemoveDraft", "RecordReading", "CreateInvoice"], _housing.Calls.Select(call => call.Name));
        CreateInvoiceRequest again = _housing.Request<CreateInvoiceRequest>("CreateInvoice");
        Assert.Equal((11, "2026-11-20"), (again.Month, again.MovedInOn));
        Assert.Equal("AT1_P2, move-in invoice from 11/20/2026, not issued yet:", string.Format(System.Globalization.CultureInfo.GetCultureInfo("en-US"), list.Drafts[0].Lines[0].English, [.. list.Drafts[0].Lines[0].Values]));
    }

    [Fact]
    public async Task Record_TheServiceRefuses_ItsReasonAndNothingShown()
    {
        _housing.Refusals["BillArea"] = "AT1_P1 has no lease in force.";

        DraftList list = await _billing.RecordAsync([new GivenReading("AT1_P1", "ELEC", "1315")], Today, CancellationToken.None);

        Assert.Equal(["The housing service refused, so nothing more was saved. Its reason, in English: AT1_P1 has no lease in force."], English(list.Problems));
        Assert.Empty(list.Drafts);
    }

    [Fact]
    public async Task Record_BeforeTheOwnerIsSaved_SaveThemFirst()
    {
        _owner.Id = null;

        DraftList list = await _billing.RecordAsync([new GivenReading("AT1_P1", "ELEC", "1315")], Today, CancellationToken.None);

        Assert.Equal([FixedWords.BillNoOwner], list.Problems.Select(problem => problem.English));
        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task AddCharge_ARoomWithoutADraft_PutOnTheTab()
    {
        _housing.Answers["AddCharge"] = _ => new Charge { Name = "Penalty", Amount = "300000" };

        DraftList list = await _billing.AddChargeAsync(new GivenCharge("AT1_P1", "penalty", "300000", " late "), Today, CancellationToken.None);

        AddChargeRequest request = _housing.Request<AddChargeRequest>("AddCharge");
        Assert.Equal(("AT1_P1", "PENALTY", "300000", "2026-12-06", "late"), (request.Room, request.ChargeType, request.Amount, request.AddedOn, request.Note));
        Assert.Equal(["Put on the tab of AT1_P1: Penalty, 300000; it goes on the room's next invoice."], English(list.Done));
        Assert.Equal(["AddCharge"], _housing.Calls.Select(call => call.Name));
    }

    [Fact]
    public async Task AddCharge_ARoomWithADraftAndNoAmount_TheDraftMadeAgainWithIt()
    {
        P1.Invoices.Add(Draft());
        _housing.Answers["CreateInvoice"] = _ => Draft(12, new Charge { Id = "c1", Name = "Rent", Amount = "2800000" }, new Charge { Id = "c3", Name = "Penalty", Amount = "300000", Note = "late" });

        DraftList list = await _billing.AddChargeAsync(new GivenCharge("AT1_P1", "PENALTY", null, null), Today, CancellationToken.None);

        Assert.False(_housing.Request<AddChargeRequest>("AddCharge").HasAmount);
        Assert.Equal((2026, 12), (_housing.Request<CreateInvoiceRequest>("CreateInvoice").Year, _housing.Request<CreateInvoiceRequest>("CreateInvoice").Month));
        Assert.Equal("Penalty (late): 300000", English(Assert.Single(list.Drafts).Lines)[2]);
    }

    [Theory]
    [InlineData("AT1_P9", "PENALTY", "1", "There is no room AT1_P9 in use.")]
    [InlineData("AT1_P1", "GAS", "1", "The area of AT1_P1 has no charge type GAS.")]
    [InlineData("AT1_P1", "PENALTY", "300k", "AT1_P1 PENALTY: \"300k\" is not an amount.")]
    public async Task AddCharge_ThatCannotBeSaved_AProblem(string room, string type, string amount, string expected)
    {
        DraftList list = await _billing.AddChargeAsync(new GivenCharge(room, type, amount, null), Today, CancellationToken.None);

        Assert.Equal([expected], English(list.Problems));
        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task Drafts_EveryRoomsDraft_TheSameFingerprintWhateverTheOrderOfItsItems()
    {
        P1.Invoices.Add(Draft(12, new Charge { Id = "c1", Name = "Rent", Amount = "2800000" }, Electricity(1180, 1315)));
        DraftList first = await _billing.DraftsAsync(CancellationToken.None);
        Charge rent = P1.Invoices[1].Items[0];
        P1.Invoices[1].Items.RemoveAt(0);
        P1.Invoices[1].Items.Add(rent);

        DraftList second = await _billing.DraftsAsync(CancellationToken.None);

        Assert.Equal(first.Drafts[0].Fingerprint, Assert.Single(second.Drafts).Fingerprint);
        P1.Invoices[1].Items[0].Amount = "1";
        Assert.NotEqual(first.Drafts[0].Fingerprint, (await _billing.DraftsAsync(CancellationToken.None)).Drafts[0].Fingerprint);
    }

    [Fact]
    public async Task Issue_TheDraftsAsShown_EachIssuedInRoomOrder()
    {
        P1.Invoices.Add(Draft());
        Invoice moveIn = Draft(11);
        moveIn.MovedInOn = "2026-11-20";
        P2.Invoices.Add(moveIn);
        IReadOnlyList<ShownDraft> shown = (await _billing.DraftsAsync(CancellationToken.None)).Drafts;
        _housing.Answers["IssueInvoice"] = request => new Invoice
        {
            Number = $"2026-12-00{_housing.Calls.Count}",
            Total = "2800000",
            IssuedOn = "2026-12-06",
            DueOn = "2026-12-11",
            Items = { new Charge { Id = "c1", Name = "Rent", Amount = "2800000" } },
        };

        IssuedList issued = await _billing.IssueAsync([.. shown.Reverse()], Today, CancellationToken.None);

        Assert.Equal([("AT1_P1", 12), ("AT1_P2", 11)], _housing.Requests<IssueInvoiceRequest>("IssueInvoice").Select(request => (request.Room, request.Month)));
        Assert.Equal("2026-12-06", _housing.Requests<IssueInvoiceRequest>("IssueInvoice")[0].IssuedOn);
        Assert.Equal(["AT1_P1: invoice 2026-12-001, 2800000, due on 12/11/2026", "AT1_P2: invoice 2026-12-002, 2800000, due on 12/11/2026"],
            issued.Issued.Select(phrase => string.Format(System.Globalization.CultureInfo.GetCultureInfo("en-US"), phrase.English, [.. phrase.Values])));
        Assert.Null(issued.Again);
        Assert.Equal(["2026-12-001", "2026-12-002"], issued.Invoices.Select(invoice => invoice.Number));
        Assert.Equal("Area 1", issued.Invoices[0].Title);
        Assert.Equal(["Room AT1_P1, invoice 2026-12-001", "Issued on 12/06/2026, due on 12/11/2026", "Rent: 2800000", "Total: 2800000"],
            English(issued.Invoices[0].Lines));
    }

    [Theory]
    [InlineData("2026-11-001", "2026-11-001")]
    [InlineData(" at1_p1 ", "2026-12-002")]
    [InlineData("2026-12-001", null)]
    [InlineData("AT1_P2", null)]
    public async Task Invoice_ByNumberOrRoom_AnIssuedOneOnlyTheRoomsLast(string asked, string? expected)
    {
        P1.Invoices[0].IssuedOn = "2026-11-05";
        P1.Invoices[0].DueOn = "2026-11-10";
        P1.Invoices.Add(new Invoice { Number = "2026-12-002", Year = 2026, Month = 12, Status = InvoiceStatus.Issued, Total = "100", IssuedOn = "2026-12-05", DueOn = "2026-12-10" });
        P1.Invoices.Add(new Invoice { Number = "2026-12-001", Year = 2026, Month = 12, Status = InvoiceStatus.Voided, Total = "100", IssuedOn = "2026-12-06", DueOn = "2026-12-11" });
        P2.Invoices.Add(Draft());

        IssuedInvoice? found = await _billing.InvoiceAsync(asked, CancellationToken.None);

        Assert.Equal(expected, found?.Number);
    }

    [Fact]
    public async Task RecordImage_WhereItIs_ToldToTheService()
    {
        await _billing.RecordImageAsync("2026-12-001", new SavedImage("2026-12-001.png", "2026-12", "/invoices/2026-12/2026-12-001.png"), CancellationToken.None);

        RecordImageRequest request = Assert.Single(_housing.Requests<RecordImageRequest>("RecordImage"));
        Assert.Equal(("2026-12-001", "2026-12-001.png", "2026-12"), (request.Number, request.FileName, request.Path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Issue_ADraftChangedOrGone_NothingIssuedAndTheDraftsAsTheyAreNow(bool gone)
    {
        P1.Invoices.Add(Draft());
        P2.Invoices.Add(Draft());
        IReadOnlyList<ShownDraft> shown = (await _billing.DraftsAsync(CancellationToken.None)).Drafts;
        if (gone)
        {
            P2.Invoices.RemoveAt(0);
        }
        else
        {
            P1.Invoices[1].Total = "2900000";
        }

        IssuedList issued = await _billing.IssueAsync(shown, Today, CancellationToken.None);

        Assert.Empty(_housing.Calls);
        Assert.Empty(issued.Issued);
        Assert.Equal(gone ? ["Total: 2800000"] : ["Total: 2900000", "Total: 2800000"], issued.Again!.Drafts.Select(draft => English(draft.Lines)[^1]));
    }

    [Fact]
    public async Task CollectionDay_NobodyLivesInTheArea_NothingToSay()
    {
        _housing.All.Tenants.Add(new TenantLine { Tenant = new Person(), Room = "AT2_P1" });

        Assert.Empty(await _billing.CollectionDayAsync(new DateOnly(2026, 12, 5), CancellationToken.None));
    }

    [Theory]
    [InlineData(5, "Today is collection day in AT1. Send me the meter readings of AT1_P2.")]
    [InlineData(6, null)]
    public async Task CollectionDay_AnAreaCollectedToday_ItsRoomsLivedIn(int day, string? expected)
    {
        _housing.All.Tenants.Add(new TenantLine { Tenant = new Person(), Room = "AT1_P2" });
        _housing.All.Tenants.Add(new TenantLine { Tenant = new Person() });

        IReadOnlyList<Phrase> said = await _billing.CollectionDayAsync(new DateOnly(2026, 12, day), CancellationToken.None);

        Assert.Equal(expected is null ? [] : [expected], English(said));
    }

    [Fact]
    public async Task CollectionDay_OnThe31st_TheLastDayOfAShortMonth()
    {
        _housing.All.Areas[0].CollectionDay = 31;
        _housing.All.Tenants.Add(new TenantLine { Tenant = new Person(), Room = "AT1_P1" });

        Assert.Single(await _billing.CollectionDayAsync(new DateOnly(2027, 2, 28), CancellationToken.None));
    }
}
