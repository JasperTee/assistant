using Housing.Api.Contracts;

namespace TelegramApp.Infrastructure.Tests;

// new leases read back (APP-004, part 4b); fake people and numbers only
public sealed partial class PeopleReadingTests
{
    // lease L-003 for AT1_P1, signed by K2 with K1
    private void TypeLease(DateTime signedOn, string others = "K1") => _file.Type(
        "leases", 2, ("number", "L-003"), ("room", "AT1_P1"), ("tenant", "K2"), ("others", others), ("signed_on", signedOn), ("start_on", signedOn),
        ("contract_end_on", new DateTime(2027, 12, 20)), ("monthly_rent", 2800000), ("deposit", 2000000), ("payment_day", 5));

    // the service before any lease: no lease papers, so no detail comes from an earlier lease
    private void WithoutLeases()
    {
        foreach (TenantLine line in _housing.All.Tenants)
        {
            foreach (Document lease in line.Tenant.Documents.Where(document => document.Lease is not null).ToList())
            {
                line.Tenant.Documents.Remove(lease);
            }
        }

        _housing.All.LeaseRooms.Clear();
    }

    [Fact]
    public async Task Save_ANewLease_TakesItsSignersInFromTheLatestReadingsAndItsRowGetsTheId()
    {
        await WrittenAsync();
        TypeLease(new DateTime(2026, 12, 21));
        _file.Type("residents", 2, ("room", "AT1_P1"), ("tenant", "K2"));
        _file.TypeOwner(("other_contact", "at work")); // so the workbook is left as it is, with the lease's id
        WorkbookCheck check = await CheckAsync();
        Assert.Equal(
            ["Lease L-003: K2, K1 move into AT1_P1 on 2026-12-21, with the deposit 2000000 and the move-in invoice; the meters start at ELEC 1180"], Said(check));

        Assert.Equal(new WorkbookSaved(WorkbookAnswer.OtherSheets, 1), await SaveAsync(check));

        TakeInTenantRequest request = _housing.Request<TakeInTenantRequest>("TakeInTenant");
        Assert.Equal(["TakeInTenant"], _housing.Calls.Select(call => call.Name)); // the resident is moved in by the lease
        Assert.Equal(("AT1_P1", "2026-12-21"), (request.Room, request.MovedInOn));
        Assert.Equal([SecondId, FirstId], request.TenantIds);
        Assert.Equal([("ELEC", "1180")], request.Lines.Select(line => (line.ChargeType, line.Value)));
        NewLease lease = request.Lease;
        Assert.Equal(
            ("L-003", "2026-12-21", "2026-12-21", "2027-12-20", "2800000", "2000000", 5, false),
            (lease.Number, lease.SignedOn, lease.StartOn, lease.ContractEndOn, lease.MonthlyRent, lease.Deposit, lease.PaymentDay, lease.HasMaxOccupants));
        Assert.Equal(("Owner", "A", "001122334455", "0900", "1 River Road"), (lease.Owner.LastName, lease.Owner.FirstName, lease.Owner.IdentityNumber, lease.Owner.Phone, lease.Owner.Address));
        Assert.Equal(("Le", "C", "007766554433", "0922", "4 Hill Road"), (lease.Tenant.LastName, lease.Tenant.FirstName, lease.Tenant.IdentityNumber, lease.Tenant.Phone, lease.Tenant.Address));
        Assert.Equal(_housing.Given[0], _file.Column("leases.id")[2]);
    }

    [Fact]
    public async Task Save_ANewLeaseSignedOnTheDayOfTheLatestReading_SendsNoReadingAgain()
    {
        await WrittenAsync();
        TypeLease(new DateTime(2026, 12, 20), others: "");
        _file.Type("readings", 2, ("room", "AT1_P1"), ("charge_type", "ELEC"), ("read_on", new DateTime(2026, 12, 20)), ("value", 1190));
        WorkbookCheck check = await CheckAsync();
        Assert.Equal("Lease L-003: K2 move into AT1_P1 on 2026-12-20, with the deposit 2000000 and the move-in invoice; the meters start at ELEC 1190", Said(check)[^1]);

        await SaveAsync(check);

        Assert.Equal(["RecordReading", "TakeInTenant"], _housing.Calls.Select(call => call.Name));
        Assert.Empty(_housing.Request<TakeInTenantRequest>("TakeInTenant").Lines);
        Assert.Equal([SecondId], _housing.Request<TakeInTenantRequest>("TakeInTenant").TenantIds);
    }

    [Fact]
    public async Task Save_ANewLeaseInARoomWithARetiredMeter_StartsOnlyTheMetersInUse()
    {
        _housing.All.Rooms[0].Meters.Add(new Meter
        {
            ChargeType = "ELEC",
            InstalledOn = "2026-01-05",
            RetiredOn = "2026-11-05",
            Readings = { Reading("2026-01-05", 10), Reading("2026-11-05", 900) },
        });
        await WrittenAsync();
        TypeLease(new DateTime(2026, 12, 21));
        WorkbookCheck check = await CheckAsync();

        await SaveAsync(check);

        Assert.Equal([("ELEC", "1180")], _housing.Request<TakeInTenantRequest>("TakeInTenant").Lines.Select(line => (line.ChargeType, line.Value)));
    }

    [Fact]
    public async Task Check_ANewLeaseSignedBeforeTheLatestReading_IsAProblem()
    {
        await WrittenAsync();
        TypeLease(new DateTime(2026, 12, 19));

        Assert.Equal(
            ["leases, row 7: room AT1_P1, ELEC was last read on 2026-12-20, after the lease was signed. Fix the signing day or remove that reading."],
            Said(await CheckAsync()));
    }

    [Fact]
    public async Task Save_TheFirstLeasesBeforeTheRuleIsOn_RecordedAsTheyAreWithTheOwnersTypedDetailsThenTheResidents()
    {
        WithoutLeases();
        _owner.MoveInsOn = false;
        await WrittenAsync();
        _file.TypeOwner(("identity_number", "001122334455"), ("address", "1 River Road"), ("phone", "0900"));
        TypeLease(new DateTime(2026, 12, 19), others: "");
        _file.Type("residents", 2, ("room", "AT1_P1"), ("tenant", "K2"));
        _file.Type("tenants", 1, ("identity_number", "007766554433"), ("address", "4 Hill Road"), ("phone", "0922"), ("birth_date", new DateTime(1992, 3, 4)));
        _file.TypeOwner(("other_contact", "at work")); // so the workbook is left as it is, with the lease's id
        WorkbookCheck check = await CheckAsync();
        Assert.Equal(["The owner's Owner's phone: 0900", "Tenant K2, phone: 0922", "Lease L-003: K2 signed for AT1_P1, recorded as it is", "Tenant K2 moves into AT1_P1"], Said(check));

        Assert.Equal(WorkbookAnswer.OtherSheets, (await SaveAsync(check)).Answer);

        Assert.Equal(["AddDocument", "AddDocument", "SignLease", "MoveTenantIn"], _housing.Calls.Select(call => call.Name));
        SignLeaseRequest request = _housing.Request<SignLeaseRequest>("SignLease");
        Assert.Equal(("AT1_P1", SecondId), (request.Room, Assert.Single(request.TenantIds)));
        Assert.Equal(("001122334455", "1 River Road"), (request.Lease.Owner.IdentityNumber, request.Lease.Owner.Address));
        Assert.Equal(
            ("007766554433", "4 Hill Road", "0922", "1992-03-04"),
            (request.Lease.Tenant.IdentityNumber, request.Lease.Tenant.Address, request.Lease.Tenant.Phone, request.Lease.Tenant.BirthDate));
        Assert.Equal(_housing.Given[^1], _file.Column("leases.id")[2]); // the contacts got ids first
    }

    [Fact]
    public async Task Save_AForgottenOldLeaseWhileTheRuleIsOff_RecordedAsItIsThoughOthersAreKept()
    {
        _owner.MoveInsOn = false;
        await WrittenAsync();
        TypeLease(new DateTime(2025, 12, 21));
        WorkbookCheck check = await CheckAsync();
        Assert.Equal(["Lease L-003: K2, K1 signed for AT1_P1, recorded as it is"], Said(check));

        await SaveAsync(check);

        Assert.Equal(["SignLease"], _housing.Calls.Select(call => call.Name));
        Assert.Equal([SecondId, FirstId], _housing.Request<SignLeaseRequest>("SignLease").TenantIds);
    }

    [Fact]
    public async Task Check_TheFirstLeaseOnceTheRuleIsOn_TakesItsSignersIn()
    {
        WithoutLeases();
        await WrittenAsync();
        _file.TypeOwner(("identity_number", "001122334455"), ("address", "1 River Road"), ("phone", "0900"));
        TypeLease(new DateTime(2026, 12, 21), others: "");
        _file.Type("tenants", 1, ("identity_number", "007766554433"), ("address", "4 Hill Road"), ("phone", "0922"));

        Assert.Equal(
            "Lease L-003: K2 move into AT1_P1 on 2026-12-21, with the deposit 2000000 and the move-in invoice; the meters start at ELEC 1180",
            Said(await CheckAsync())[^1]);
    }

    [Fact]
    public async Task Save_ATenantsCardTypedWithTheirFirstLease_GivesTheLeaseTheirDetails()
    {
        WithoutLeases();
        _owner.MoveInsOn = false;
        await WrittenAsync();
        _file.TypeOwner(("identity_number", "001122334455"), ("address", "1 River Road"), ("phone", "0900"));
        _file.Type("leases", 0, ("number", "L-003"), ("room", "AT1_P2"), ("tenant", "K2"), ("signed_on", new DateTime(2026, 12, 1)), ("start_on", new DateTime(2026, 12, 1)),
            ("contract_end_on", new DateTime(2027, 11, 30)), ("monthly_rent", 2500000), ("deposit", 2500000));
        _file.Type("tenants", 1, ("phone", "0922"), ("address", "4 Hill Road"));
        _file.Type(
            "cards", 1, ("tenant", "K2"), ("number", "007766554433"), ("last_name", "Le"), ("first_name", "C"), ("birth_date", new DateTime(1992, 3, 4)), ("sex", "M"),
            ("nationality", "VN"), ("place_of_origin", "Town"), ("place_of_residence", "4 Hill Road"), ("issued_on", new DateTime(2021, 3, 4)));
        WorkbookCheck check = await CheckAsync();

        Assert.Equal(WorkbookAnswer.Written, (await SaveAsync(check)).Answer);

        LeaseParty tenant = _housing.Request<SignLeaseRequest>("SignLease").Lease.Tenant;
        Assert.Equal(("007766554433", "4 Hill Road", "1992-03-04"), (tenant.IdentityNumber, tenant.Address, tenant.BirthDate));
    }

    [Fact]
    public async Task Check_ANewLeaseMissingWhatItPrints_AProblemForEachDetail()
    {
        WithoutLeases();
        await WrittenAsync();
        _file.Type("leases", 0, ("number", "L-003"), ("room", "AT1_P2"), ("tenant", "K2"), ("signed_on", new DateTime(2026, 12, 1)), ("start_on", new DateTime(2026, 12, 1)),
            ("contract_end_on", new DateTime(2027, 11, 30)), ("monthly_rent", 2500000), ("deposit", 2500000));

        Assert.Equal(
            [
                "leases: lease L-003 needs the \"Owner's identity_number\" of ME.",
                "leases: lease L-003 needs the \"Owner's phone\" of ME.",
                "leases: lease L-003 needs the \"Owner's address\" of ME.",
                "leases: lease L-003 needs the \"identity_number\" of K2.",
                "leases: lease L-003 needs the \"phone\" of K2.",
                "leases: lease L-003 needs the \"address\" of K2.",
            ],
            Said(await CheckAsync()));
    }

    [Fact]
    public async Task Check_ANewLeaseWithItsEndOrAnUnknownSigner_IsAProblem()
    {
        await WrittenAsync();
        TypeLease(new DateTime(2026, 12, 21), others: "K9, ME");
        Assert.Equal(
            ["leases, row 7, \"others\": no tenant has the code \"K9\".", "leases, row 7, \"others\": no tenant has the code \"ME\"."], Said(await CheckAsync()));

        TypeLease(new DateTime(2026, 12, 21));
        _file.Type("leases", 2, ("ended_on", new DateTime(2026, 12, 22)));
        Assert.Equal(["leases, row 7: save the new lease first, then type the day it ended."], Said(await CheckAsync()));
    }

    [Fact]
    public async Task Save_TheOwnersIdDetails_WaitForANewLease()
    {
        await WrittenAsync();
        _file.TypeOwner(("address", "5 New Road"));
        WorkbookCheck check = await CheckAsync();
        Assert.Equal(WorkbookAnswer.OtherSheets, check.Answer);

        TypeLease(new DateTime(2026, 12, 21));
        check = await CheckAsync();
        Assert.Equal(WorkbookAnswer.Written, (await SaveAsync(check)).Answer);

        Assert.Equal("5 New Road", _housing.Request<TakeInTenantRequest>("TakeInTenant").Lease.Owner.Address);
    }
}
