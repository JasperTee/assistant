using Google.Protobuf.WellKnownTypes;
using Google.Rpc;
using Grpc.Health.V1;

namespace Housing.Api.Tests;

// fake people, places and numbers only
[Collection("api")]
public class ApiTests(ApiFixture api)
{
    private readonly Rooms.RoomsClient _rooms = new Rooms.RoomsClient(api.Channel);
    private readonly Invoices.InvoicesClient _invoices = new Invoices.InvoicesClient(api.Channel);
    private readonly People.PeopleClient _people = new People.PeopleClient(api.Channel);
    private readonly Billing.BillingClient _billing = new Billing.BillingClient(api.Channel);
    private readonly Tenancy.TenancyClient _tenancy = new Tenancy.TenancyClient(api.Channel);
    private readonly Queries.QueriesClient _queries = new Queries.QueriesClient(api.Channel);

    [Fact]
    public async Task Health_WithTheDatabaseUp_IsServing()
    {
        HealthCheckResponse health = await new Health.HealthClient(api.Channel).CheckAsync(new HealthCheckRequest());

        Assert.Equal(HealthCheckResponse.Types.ServingStatus.Serving, health.Status);
    }

    [Fact]
    public async Task Call_WithoutTheOwnerHeader_IsUnauthenticated()
    {
        RpcException refused = await Assert.ThrowsAsync<RpcException>(async () => await _queries.ListAreasAsync(new Empty()));

        Assert.Equal(StatusCode.Unauthenticated, refused.StatusCode);
    }

    [Fact]
    public async Task TakeInTenant_ThroughTheContracts_LetsTheRoomAndMakesTheMoveInDraft()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);

        TakenIn takenIn = await _tenancy.TakeInTenantAsync(
            new TakeInTenantRequest
            {
                Room = "AT1_P1",
                MovedInOn = "2026-11-20",
                Newcomers = { new Newcomer { LastName = "Tenant", FirstName = "B", Phone = "0900000002" } },
                Lease = Lease("L-001"),
                Lines = { new BillLine { ChargeType = "ELEC", Value = "1000" } },
            },
            owner);
        RoomOverview room = await _queries.GetRoomAsync(new GetRoomRequest { Room = "AT1_P1" }, owner);

        // rent from 20/11 to 4/12 = 15 of 30 days of 3000000, plus the deposit; the meter marks the move-in day
        Assert.Equal((InvoiceStatus.Draft, "4500000"), (takenIn.Draft.Status, takenIn.Draft.Total));
        Assert.Equal("L-001", takenIn.Lease.Lease.Number);
        Person tenant = Assert.Single(takenIn.Tenants);
        Assert.Equal(tenant.Id, Assert.Single(room.Room.Residents).Id);
        Assert.Equal("3000000", room.Lease.Lease.MonthlyRent);
        Assert.Equal("3000000", room.Room.Prices["RENT"]);
        Assert.Equal(["2026-11-01 1000", "2026-11-20 1000"], Assert.Single(room.Room.Meters).Readings.Select(reading => $"{reading.ReadOn} {reading.Value}"));
        Assert.Equal("4500000", Assert.Single(room.Room.Invoices).Total);
    }

    [Fact]
    public async Task GetRoom_OfAnotherOwner_IsNotFoundWithTheRule()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        Metadata other = await AddOwnerAsync();

        RpcException missing = await Assert.ThrowsAsync<RpcException>(
            async () => await _queries.GetRoomAsync(new GetRoomRequest { Room = "AT1_P1" }, other));

        Assert.Equal(StatusCode.NotFound, missing.StatusCode);
        ErrorInfo info = Assert.IsType<ErrorInfo>(missing.GetRpcStatus()!.GetDetail<ErrorInfo>());
        Assert.Equal(("108", "housing"), (info.Reason, info.Domain));
    }

    [Fact]
    public async Task BillArea_ForARoomWithNoLease_ListsTheProblemAndChangesNothing()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);

        RpcException refused = await Assert.ThrowsAsync<RpcException>(async () => await _billing.BillAreaAsync(
            new BillAreaRequest
            {
                Area = "AT1",
                Year = 2026,
                Month = 12,
                ReadOn = "2026-12-04",
                Rooms = { new RoomLines { Room = "P1", Lines = { new BillLine { ChargeType = "ELEC", Value = "1100" } } } },
            },
            owner));

        Assert.Equal(StatusCode.FailedPrecondition, refused.StatusCode);
        Google.Rpc.Status status = refused.GetRpcStatus()!;
        Assert.Equal("401", status.GetDetail<ErrorInfo>()!.Reason);
        PreconditionFailure.Types.Violation problem = Assert.Single(status.GetDetail<PreconditionFailure>()!.Violations);
        Assert.Equal(("403", "AT1_P1"), (problem.Type, problem.Subject));
        RoomOverview room = await _queries.GetRoomAsync(new GetRoomRequest { Room = "AT1_P1" }, owner);
        Assert.Single(Assert.Single(room.Room.Meters).Readings);
    }

    [Fact]
    public async Task Call_WithABadDay_IsAnInvalidArgumentNamingTheField()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);

        RpcException refused = await Assert.ThrowsAsync<RpcException>(async () => await _invoices.RecordReadingAsync(
            new RecordReadingRequest { Room = "AT1_P1", ChargeType = "ELEC", ReadOn = "04/12/2026", Value = 1100 }, owner));

        Assert.Equal(StatusCode.InvalidArgument, refused.StatusCode);
        Assert.Contains("read_on", refused.Status.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pay_TheWholeBalanceSeveralTimesAtOnce_TakesOnlyOne()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        await TakeInAsync(owner, "AT1_P1", "L-001", "B");
        Invoice issued = await _invoices.IssueInvoiceAsync(new IssueInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 11, IssuedOn = "2026-11-20" }, owner);

        // each call checks the balance before it pays; without one call at a time per owner, several would pass
        Task<Payment>[] payments = Enumerable.Range(0, 5)
            .Select(_ => _invoices.PayAsync(new PayRequest { Number = issued.Number, Amount = issued.Total, PaidOn = "2026-11-21" }, owner).ResponseAsync)
            .ToArray();
        List<string> outcomes = [];
        foreach (Task<Payment> payment in payments)
        {
            try
            {
                await payment;
                outcomes.Add("paid");
            }
            catch (RpcException refused)
            {
                outcomes.Add(refused.GetRpcStatus()!.GetDetail<ErrorInfo>()!.Reason);
            }
        }

        // 306: more than the balance
        Assert.Equal(["306", "306", "306", "306", "paid"], outcomes.Order());
        RoomOverview room = await _queries.GetRoomAsync(new GetRoomRequest { Room = "AT1_P1" }, owner);
        Assert.Equal("0", Assert.Single(room.Room.Invoices).Balance);
    }

    [Fact]
    public async Task IssueInvoice_ForTwoRoomsAtOnce_GivesEachItsOwnNumber()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        await _rooms.AddRoomAsync(new AddRoomRequest { Area = "AT1", Code = "P2", Name = "Room 2" }, owner);
        await _invoices.AddMeterAsync(new AddMeterRequest { Room = "AT1_P2", ChargeType = "ELEC", InstalledOn = "2026-11-01", StartValue = 500 }, owner);
        await TakeInAsync(owner, "AT1_P1", "L-001", "B");
        await TakeInAsync(owner, "AT1_P2", "L-002", "C", "500");

        // both count the numbers already given in November before either saves
        string[] rooms = ["AT1_P1", "AT1_P2"];
        Invoice[] issued = await Task.WhenAll(rooms.Select(room =>
            _invoices.IssueInvoiceAsync(new IssueInvoiceRequest { Room = room, Year = 2026, Month = 11, IssuedOn = "2026-11-20" }, owner).ResponseAsync));

        Assert.Equal(["2026-11-001", "2026-11-002"], issued.Select(invoice => invoice.Number).Order());
    }

    [Fact]
    public async Task GetRoom_WithAVoidedInvoice_ListsOnlyTheOthers()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        await TakeInAsync(owner, "AT1_P1", "L-001", "B");
        Invoice issued = await _invoices.IssueInvoiceAsync(new IssueInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 11, IssuedOn = "2026-11-20" }, owner);

        await _invoices.VoidInvoiceAsync(new VoidInvoiceRequest { Number = issued.Number, Reason = "wrong" }, owner);
        RoomOverview overview = await _queries.GetRoomAsync(new GetRoomRequest { Room = "AT1_P1" }, owner);

        Assert.Empty(overview.Room.Invoices);
    }

    [Fact]
    public async Task RecordImage_ThroughTheContract_ShownOnTheInvoice()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        await TakeInAsync(owner, "AT1_P1", "L-001", "B");
        Invoice issued = await _invoices.IssueInvoiceAsync(new IssueInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 11, IssuedOn = "2026-11-20" }, owner);

        await _invoices.RecordImageAsync(new RecordImageRequest { Number = issued.Number, FileName = $"{issued.Number}.png", Path = "2026-11" }, owner);
        Invoice shown = await _queries.GetInvoiceAsync(new GetInvoiceRequest { Number = issued.Number }, owner);

        Assert.Equal(($"{issued.Number}.png", "2026-11"), (shown.ImageFileName, shown.ImagePath));
    }

    [Fact]
    public async Task GetEverything_AfterARoomsWholeLife_LeavesNothingOut()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        await _invoices.AddChargeTypeAsync(new AddChargeTypeRequest { Area = "AT1", Code = "REPAIR", Name = "Repair", Method = ChargeMethod.Manual }, owner);
        await TakeInAsync(owner, "AT1_P1", "L-001", "B");
        await _invoices.IssueInvoiceAsync(new IssueInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 11, IssuedOn = "2026-11-20" }, owner);
        await _invoices.VoidInvoiceAsync(new VoidInvoiceRequest { Number = "2026-11-001", Reason = "wrong rent" }, owner);
        await _invoices.CreateInvoiceAsync(new CreateInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 11, MovedInOn = "2026-11-20" }, owner);
        Invoice again = await _invoices.IssueInvoiceAsync(new IssueInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 11, IssuedOn = "2026-11-21" }, owner);
        await _invoices.PayAsync(new PayRequest { Number = again.Number, Amount = again.Total, PaidOn = "2026-11-22" }, owner);
        Charge repair = await _rooms.AddChargeAsync(new AddChargeRequest { Room = "AT1_P1", ChargeType = "REPAIR", Amount = "100000", AddedOn = "2026-11-25" }, owner);
        await _rooms.CancelChargeAsync(new CancelChargeRequest { Room = "AT1_P1", ChargeId = repair.Id, Reason = "not broken" }, owner);
        await _tenancy.PrepareMoveOutAsync(
            new PrepareMoveOutRequest { Room = "AT1_P1", LastDay = "2026-12-04", Lines = { new BillLine { ChargeType = "ELEC", Value = "1100" } } }, owner);
        await _tenancy.MoveOutAsync(new MoveOutRequest { Room = "AT1_P1", LastDay = "2026-12-04", Reason = "moved away" }, owner);
        await _rooms.AddRoomAsync(new AddRoomRequest { Area = "AT1", Code = "P2", Name = "Room 2" }, owner);
        await _rooms.RemoveRoomAsync(new RemoveRoomRequest { Room = "AT1_P2", RemovedOn = "2026-12-05" }, owner);
        await _rooms.AddAreaAsync(new AddAreaRequest { Code = "AT2", Name = "Riverside 2", Address = "2 River Road", CollectionDay = 1, DueDays = 7 }, owner);
        await _rooms.RemoveAreaAsync(new RemoveAreaRequest { Area = "AT2", RemovedOn = "2026-12-06" }, owner);
        await SetUpAreaAsync(await AddOwnerAsync());

        Everything all = await _queries.GetEverythingAsync(new Empty(), owner);

        Assert.Equal(("Owner", "A"), (all.Owner.LastName, all.Owner.FirstName));
        Assert.Equal("0900000001", Assert.Single(all.Owner.Documents, document => document.ContactDetail is not null).ContactDetail.Value);
        Assert.Equal(["AT1 ", "AT2 2026-12-06"], all.Areas.Select(area => $"{area.Code} {area.RemovedOn}"));
        Assert.Equal(["AT1_P1 ", "AT1_P2 2026-12-05"], all.Rooms.Select(room => $"{room.Code} {room.RemovedOn}"));
        Room first = all.Rooms[0];
        Assert.Equal(["2026-11-01 1000", "2026-11-20 1000", "2026-12-04 1100"], Assert.Single(first.Meters).Readings.Select(reading => $"{reading.ReadOn} {reading.Value}"));
        // the move-in invoice made again, the final one, then the voided one
        Assert.Equal(
            ["2026-11-002 Issued 2026-11-20", "2026-11-003 Issued ", "2026-11-001 Voided 2026-11-20"],
            first.Invoices.OrderBy(invoice => invoice.Status).ThenBy(invoice => invoice.Number).Select(invoice => $"{invoice.Number} {invoice.Status} {invoice.MovedInOn}"));
        Assert.Equal([1, 1, 0], first.Invoices.OrderBy(invoice => invoice.Status).ThenBy(invoice => invoice.Number).Select(invoice => invoice.Payments.Count));
        Charge cancelled = Assert.Single(first.Cancelled);
        Assert.Equal((repair.Id, "100000", "not broken"), (cancelled.Id, cancelled.Amount, cancelled.CancelReason));
        TenantLine tenant = Assert.Single(all.Tenants);
        Assert.Equal((false, "B"), (tenant.HasRoom, tenant.Tenant.FirstName));
        Document lease = Assert.Single(all.Owner.Documents, document => document.Lease is not null);
        Assert.Equal(("2026-12-04", "moved away"), (lease.Lease.EndedOn, lease.Lease.EndReason));
        Assert.Contains(tenant.Tenant.Documents, document => document.Id == lease.Id);
        Assert.Equal("AT1_P1", Assert.Single(all.LeaseRooms, pair => pair.Key == lease.Id).Value);
    }

    [Fact]
    public async Task RoomKinds_ThroughTheContract_AreShownOnRoomsAndChargeTypes()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        await _rooms.AddRoomAsync(new AddRoomRequest { Area = "AT1", Code = "N1", Name = "House 1", Kind = RoomKind.House }, owner);
        await _invoices.AddChargeTypeAsync(new AddChargeTypeRequest { Area = "AT1", Code = "WATER", Name = "Water", Method = ChargeMethod.PerPerson, UnitPrice = "30000" }, owner);
        await _invoices.LimitChargeTypeAsync(new LimitChargeTypeRequest { Area = "AT1", ChargeType = "WATER", RoomKinds = { RoomKind.Room, RoomKind.Kiosk } }, owner);
        await _rooms.ChangeRoomKindAsync(new ChangeRoomKindRequest { Room = "AT1_P1", Kind = RoomKind.Annex }, owner);
        RpcException unset = await Assert.ThrowsAsync<RpcException>(
            async () => await _rooms.ChangeRoomKindAsync(new ChangeRoomKindRequest { Room = "AT1_P1" }, owner));

        Everything all = await _queries.GetEverythingAsync(new Empty(), owner);

        Assert.Equal(StatusCode.InvalidArgument, unset.StatusCode);
        Assert.Equal(["AT1_N1 House", "AT1_P1 Annex"], all.Rooms.Select(room => $"{room.Code} {room.Kind}"));
        Assert.Equal([RoomKind.Room, RoomKind.Kiosk], Assert.Single(all.Areas[0].ChargeTypes, type => type.Code == "WATER").RoomKinds);
        Assert.Empty(Assert.Single(all.Areas[0].ChargeTypes, type => type.Code == "ELEC").RoomKinds);
    }

    [Fact]
    public async Task PutMeterBehind_ThroughTheContract_ShowsTheMainRoomAndTheUsageTakenOff()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        await _rooms.AddRoomAsync(new AddRoomRequest { Area = "AT1", Code = "F1", Name = "Annex 1", Kind = RoomKind.Annex }, owner);
        await _invoices.AddMeterAsync(new AddMeterRequest { Room = "AT1_F1", ChargeType = "ELEC", InstalledOn = "2026-11-20", StartValue = 0 }, owner);
        await _invoices.PutMeterBehindAsync(new PutMeterBehindRequest { Room = "AT1_F1", ChargeType = "ELEC", MainRoom = "AT1_P1" }, owner);
        await TakeInAsync(owner, "AT1_P1", "L-001", "B");
        await _invoices.IssueInvoiceAsync(new IssueInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 11, IssuedOn = "2026-11-20" }, owner);
        await _invoices.RecordReadingAsync(new RecordReadingRequest { Room = "AT1_F1", ChargeType = "ELEC", ReadOn = "2026-12-04", Value = 40 }, owner);
        await _invoices.RecordReadingAsync(new RecordReadingRequest { Room = "AT1_P1", ChargeType = "ELEC", ReadOn = "2026-12-04", Value = 1100 }, owner);

        Invoice december = await _invoices.CreateInvoiceAsync(new CreateInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 12 }, owner);
        Everything all = await _queries.GetEverythingAsync(new Empty(), owner);
        await _invoices.PutMeterBehindAsync(new PutMeterBehindRequest { Room = "AT1_F1", ChargeType = "ELEC" }, owner);
        Everything apart = await _queries.GetEverythingAsync(new Empty(), owner);

        Charge electricity = Assert.Single(december.Items, item => item.HasUnit);
        Assert.Equal(("60", "210000"), (electricity.Quantity, electricity.Amount));
        Assert.Equal(["1000 1100 False", "0 40 True"], electricity.MeterSegments.Select(segment => $"{segment.From.Value} {segment.To.Value} {segment.Deducted}"));
        Assert.Equal(["AT1_F1 AT1_P1", "AT1_P1 "], all.Rooms.Select(room => $"{room.Code} {Assert.Single(room.Meters).Behind}"));
        Assert.All(apart.Rooms, room => Assert.False(Assert.Single(room.Meters).HasBehind));
    }

    [Fact]
    public async Task GetEverything_History_NamesWhatTheAppKnowsByCode()
    {
        Metadata owner = await AddOwnerAsync();
        await SetUpAreaAsync(owner);
        await TakeInAsync(owner, "AT1_P1", "L-001", "B");
        Invoice issued = await _invoices.IssueInvoiceAsync(new IssueInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 11, IssuedOn = "2026-11-20" }, owner);
        await _invoices.RecordReadingAsync(new RecordReadingRequest { Room = "AT1_P1", ChargeType = "ELEC", ReadOn = "2026-12-04", Value = 1100 }, owner);
        await _invoices.CreateInvoiceAsync(new CreateInvoiceRequest { Room = "AT1_P1", Year = 2026, Month = 12 }, owner);

        Everything all = await _queries.GetEverythingAsync(new Empty(), owner);

        Assert.Equal(
            [
                $"AddOwner {all.Owner.Id}", "AddArea AT1", "AddChargeType AT1 ELEC", "AddRoom AT1_P1", "AddMeter AT1_P1 ELEC", "TakeInTenant AT1_P1",
                $"IssueInvoice {issued.Number}", "RecordReading AT1_P1 ELEC", "CreateInvoice AT1_P1",
            ],
            all.History.Select(line => $"{line.Command} {line.Target}"));
        Assert.Equal(all.History.Select(line => line.At.ToDateTimeOffset()).Order(), all.History.Select(line => line.At.ToDateTimeOffset()));
        Assert.Empty(Assert.Single(all.Rooms).Residents);
        Assert.Equal("AT1_P1", Assert.Single(all.Tenants).Room);
    }

    [Fact]
    public async Task GetEverything_ForAnUnknownOwner_IsNotFound()
    {
        Metadata nobody = new Metadata { { OwnerHeader.Name, Guid.CreateVersion7().ToString() } };

        RpcException missing = await Assert.ThrowsAsync<RpcException>(async () => await _queries.GetEverythingAsync(new Empty(), nobody));

        Assert.Equal(StatusCode.NotFound, missing.StatusCode);
    }

    private async Task TakeInAsync(Metadata owner, string room, string leaseNumber, string tenant, string reading = "1000") =>
        await _tenancy.TakeInTenantAsync(
            new TakeInTenantRequest
            {
                Room = room,
                MovedInOn = "2026-11-20",
                Newcomers = { new Newcomer { LastName = "Tenant", FirstName = tenant, Phone = "0900000002" } },
                Lease = Lease(leaseNumber),
                Lines = { new BillLine { ChargeType = "ELEC", Value = reading } },
            },
            owner);

    private static NewLease Lease(string number)
    {
        LeaseParty landlord = new LeaseParty { LastName = "Owner", FirstName = "A", IdentityNumber = "001", Phone = "0900000001", Address = "1 Main Street" };
        LeaseParty renter = new LeaseParty { LastName = "Tenant", FirstName = "B", IdentityNumber = "002", Phone = "0900000002", Address = "2 Side Street" };
        return new NewLease
        {
            Number = number,
            SignedOn = "2026-11-18",
            Owner = landlord,
            Tenant = renter,
            StartOn = "2026-11-20",
            ContractEndOn = "2027-11-19",
            MonthlyRent = "3000000",
            Deposit = "3000000",
        };
    }

    private async Task<Metadata> AddOwnerAsync()
    {
        Person owner = await _people.AddOwnerAsync(new AddOwnerRequest { LastName = "Owner", FirstName = "A", Phone = "0900000001" });
        return new Metadata { { OwnerHeader.Name, owner.Id } };
    }

    // area AT1 (collection day 5) with metered electricity and room P1, whose meter starts at 1000 on 1/11
    private async Task SetUpAreaAsync(Metadata owner)
    {
        await _rooms.AddAreaAsync(new AddAreaRequest { Code = "AT1", Name = "Riverside 1", Address = "1 River Road", CollectionDay = 5, DueDays = 5 }, owner);
        await _invoices.AddChargeTypeAsync(
            new AddChargeTypeRequest { Area = "AT1", Code = "ELEC", Name = "Electricity", Method = ChargeMethod.Metered, UnitPrice = "3500", Unit = "kWh" },
            owner);
        Room room = await _rooms.AddRoomAsync(new AddRoomRequest { Area = "AT1", Code = "P1", Name = "Room 1" }, owner);
        Assert.Equal("AT1_P1", room.Code);
        await _invoices.AddMeterAsync(new AddMeterRequest { Room = "AT1_P1", ChargeType = "ELEC", InstalledOn = "2026-11-01", StartValue = 1000 }, owner);
    }
}
