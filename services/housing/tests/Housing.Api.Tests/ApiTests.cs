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
