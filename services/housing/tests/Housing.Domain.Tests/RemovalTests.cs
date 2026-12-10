namespace Housing.Domain.Tests;

// fake people, places and numbers only; whatever can be added can be removed, unless a rule keeps it (ADR-39)
public class RemovalTests
{
    private static readonly DateOnly Nov1 = new DateOnly(2026, 11, 1);
    private static readonly DateOnly Dec4 = new DateOnly(2026, 12, 4);
    private static readonly DateOnly PulledDown = new DateOnly(2027, 1, 15);

    [Fact]
    public void RemoveChargeType_Unused_GoneWithTheRoomsOwnPrice()
    {
        Area area = Fake.Area();
        ChargeType internet = area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, 100_000m);
        Room room = area.AddRoom("P1", "Room 1");
        room.SetPrice(internet.Id, 80_000m);

        area.RemoveChargeType(internet.Id);

        Assert.DoesNotContain(internet, area.ChargeTypes);
        Assert.False(room.Prices.ContainsKey(internet.Id));
        Expect.Rule<InvoiceException>(InvoiceException.ChargeTypeNotFound, () => room.AddCharge(internet.Id, 10_000m, Nov1));
    }

    [Fact]
    public void RemoveChargeType_DefaultPaperwork_Removed()
    {
        Area area = Fake.Area();

        area.RemoveChargeType(Fake.Type(area, "Paperwork").Id);

        Assert.Equal(["RENT", "DEPOSIT", "LATE"], area.ChargeTypes.Select(type => type.Code));
    }

    [Fact]
    public void RemoveOrRecode_RentOrDeposit_ThrowsBecauseLeasesNeedThem()
    {
        Area area = Fake.Area();

        Expect.Rule<InvoiceException>(InvoiceException.LeaseTypeFixed, () => area.RemoveChargeType(Fake.Type(area, "Rent").Id));
        Expect.Rule<InvoiceException>(InvoiceException.LeaseTypeFixed, () => area.ChangeTypeCode(Fake.Type(area, "Deposit").Id, "CAUTION"));
        Assert.Equal(4, area.ChargeTypes.Count);
    }

    [Fact]
    public void RemoveChargeType_MeasuredByAMeterOrWaitingOnATab_Throws()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        ChargeType repair = area.AddChargeType("REPAIR", "Repair", ChargeMethod.Manual, unitPrice: null);
        Room room = area.AddRoom("P1", "Room 1");
        room.AddMeter(electricity.Id, Nov1, 100);
        room.AddCharge(repair.Id, 50_000m, Nov1);

        Expect.Rule<InvoiceException>(InvoiceException.ChargeTypeInUse, () => area.RemoveChargeType(electricity.Id));
        Expect.Rule<InvoiceException>(InvoiceException.ChargeTypeInUse, () => area.RemoveChargeType(repair.Id));
    }

    [Fact]
    public void RemoveChargeType_ChargesAlreadyIssued_KeepTheirName()
    {
        Area area = Fake.Area();
        ChargeType repair = area.AddChargeType("REPAIR", "Repair", ChargeMethod.Manual, unitPrice: null);
        Room room = area.AddRoom("P1", "Room 1");
        Fake.Sign(room, Nov1);
        room.AddCharge(repair.Id, 50_000m, Nov1);
        Invoice invoice = room.CreateInvoice(2026, 11);
        invoice.Issue("2026-11-001", Nov1);

        area.RemoveChargeType(repair.Id);

        Assert.Contains(invoice.Items, item => item.Name == "Repair" && item.ChargeTypeId == repair.Id);
    }

    [Fact]
    public void RemoveArea_RoomInUse_ThrowsUntilTheRoomIsRemoved()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("P1", "Room 1");

        Expect.Rule<RoomException>(RoomException.AreaHasRoomsInUse, () => area.Remove(Dec4));
        room.Remove(Dec4);
        area.Remove(Dec4);

        Assert.Equal(Dec4, area.RemovedOn);
        Expect.Rule<RoomException>(RoomException.AreaRemoved, () => area.AddRoom("P2", "Room 2"));
        Expect.Rule<RoomException>(RoomException.AreaRemoved, () => area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, 100_000m));
    }

    [Fact]
    public void RemovePrice_TheAreasPriceAppliesAgain()
    {
        Area area = Fake.Area();
        ChargeType papers = area.AddChargeType("PAPERS", "Papers", ChargeMethod.Manual, 200_000m);
        Room room = area.AddRoom("P1", "Room 1");
        room.SetPrice(papers.Id, 150_000m);

        room.RemovePrice(papers.Id);

        Assert.Equal(200_000m, room.AddCharge(papers.Id, amount: null, Nov1).Amount);
    }

    [Fact]
    public void RemoveMeter_NotBilled_GoneWithItsReadings()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        Room room = area.AddRoom("P1", "Room 1");
        Meter wrong = room.AddMeter(electricity.Id, Nov1, 100);

        room.RemoveMeter(wrong.Id);

        Assert.Empty(room.Meters);
        Assert.NotNull(room.AddMeter(electricity.Id, Nov1, 200));
    }

    [Fact]
    public void RemoveMeter_UsageOnAnInvoice_Throws()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        Room room = area.AddRoom("P1", "Room 1");
        Fake.Sign(room, Nov1);
        Meter meter = room.AddMeter(electricity.Id, Nov1, 100);
        meter.Record(Dec4, 150);
        room.CreateInvoice(2026, 11);

        Expect.Rule<InvoiceException>(InvoiceException.MeterBilled, () => room.RemoveMeter(meter.Id));
    }

    [Fact]
    public void RemoveLastReading_TypedWrong_TheRightOneCanBeRecorded()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        Room room = area.AddRoom("P1", "Room 1");
        Meter meter = room.AddMeter(electricity.Id, Nov1, 100);
        meter.Record(Dec4, 1_500);

        room.RemoveLastReading(meter.Id);
        meter.Record(Dec4, 150);

        Assert.Equal([100, 150], meter.Readings.Select(reading => reading.Value));
    }

    [Fact]
    public void RemoveLastReading_InstallReadingOrBilledOrRetired_Throws()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        Room room = area.AddRoom("P1", "Room 1");
        Fake.Sign(room, Nov1);
        Meter meter = room.AddMeter(electricity.Id, Nov1, 100);

        Expect.Rule<InvoiceException>(InvoiceException.ReadingNotRemovable, () => room.RemoveLastReading(meter.Id));
        meter.Record(Dec4, 150);
        room.CreateInvoice(2026, 11);
        Expect.Rule<InvoiceException>(InvoiceException.ReadingNotRemovable, () => room.RemoveLastReading(meter.Id));
        Meter replacement = room.ReplaceMeter(meter.Id, new DateOnly(2026, 12, 10), 160, 0);
        Expect.Rule<InvoiceException>(InvoiceException.ReadingNotRemovable, () => room.RemoveLastReading(meter.Id));
        Assert.True(replacement.IsInUse);
    }

    [Fact]
    public void RemoveDraft_TheOwnersChargesGoBackToTheTab()
    {
        (Room room, ChargeType _, ChargeType deposit) = Fake.RentedRoom();
        Charge charge = room.AddCharge(deposit.Id, amount: null, Nov1);
        Invoice draft = room.CreateInvoice(2026, 11);

        room.RemoveDraft(draft.Id);

        Assert.Empty(room.Invoices);
        Assert.Equal(ChargeStatus.OnTab, charge.Status);
        Assert.Null(charge.InvoiceId);
        Assert.Same(charge, Assert.Single(room.Tab));
    }

    [Fact]
    public void RemoveDraft_Issued_Throws()
    {
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom();
        Invoice invoice = room.CreateInvoice(2026, 11);
        invoice.Issue("2026-11-001", Nov1);

        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotDraft, () => room.RemoveDraft(invoice.Id));
    }

    [Fact]
    public void RemovePayment_RecordedByMistake_TheBalanceGoesBackUp()
    {
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom();
        Invoice invoice = room.CreateInvoice(2026, 11);
        invoice.Issue("2026-11-001", Nov1);
        Payment wrong = invoice.Pay(1_000_000m, Nov1);

        invoice.RemovePayment(wrong.Id);

        Assert.Empty(invoice.Payments);
        Assert.Equal(invoice.Total, invoice.Balance);
        Expect.Rule<InvoiceException>(InvoiceException.PaymentNotFound, () => invoice.RemovePayment(wrong.Id));
    }

    [Fact]
    public void RemoveDocument_ASecondPhone_Removed()
    {
        Person tenant = Fake.Tenant();
        Document old = Fake.Contact("0911111111");
        tenant.AddDocument(old);

        tenant.RemoveDocument(old);

        Assert.DoesNotContain(old, tenant.Documents);
        Assert.Empty(old.HolderIds);
    }

    [Fact]
    public void RemoveDocument_TheOwnersLastPhone_Throws()
    {
        Person owner = Fake.Owner();

        Expect.Rule<PersonException>(PersonException.OwnerNeedsPhone, () => owner.RemoveDocument(owner.Documents[0]));
    }

    [Fact]
    public void RemoveDocument_LastPhoneOfATenantOnALeaseInForce_ThrowsUntilTheLeaseEnds()
    {
        Area area = Fake.Area();
        Person tenant = Fake.Tenant();
        Document lease = Fake.Lease(Nov1);
        Fake.Owner().SignLease(area.AddRoom("P1", "Room 1"), [(Tenant)tenant], (Lease)lease);
        Document phone = tenant.Documents.OfType<ContactDetail>().Single();

        Expect.Rule<RoomException>(RoomException.HolderNeedsPhone, () => tenant.RemoveDocument(phone));
        ((Lease)lease).End(Dec4, "The tenant moved out");
        tenant.RemoveDocument(phone);

        Assert.Empty(tenant.Documents.OfType<ContactDetail>());
    }

    [Fact]
    public void RemoveDocument_LeaseInForce_ThrowsUntilItEnds()
    {
        Area area = Fake.Area();
        Person owner = Fake.Owner();
        Person tenant = Fake.Tenant();
        Document lease = Fake.Lease(Nov1);
        ((Owner)owner).SignLease(area.AddRoom("P1", "Room 1"), [(Tenant)tenant], (Lease)lease);

        Expect.Rule<RoomException>(RoomException.LeaseInForce, () => owner.RemoveDocument(lease));
        ((Lease)lease).End(Dec4, "The tenant moved out");
        owner.RemoveDocument(lease);
        tenant.RemoveDocument(lease);

        Assert.Empty(lease.HolderIds);
        Expect.Rule<PersonException>(PersonException.DocumentNotFound, () => owner.RemoveDocument(lease));
    }

    [Fact]
    public void RemoveFile_KnownFile_Removed_UnknownThrows()
    {
        Document contact = Fake.Contact();
        DocumentFile file = new DocumentFile(Guid.CreateVersion7(), "image/jpeg", 1_024, "fake-sha256",
            new FileLocation(LocationKind.Server, "/data/docs/a.jpg", new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero)));
        contact.AddFile(file);

        contact.RemoveFile(file.Id);

        Assert.Empty(contact.Files);
        Expect.Rule<PersonException>(PersonException.FileNotFound, () => contact.RemoveFile(file.Id));
    }

    [Fact]
    public void RemoveTenant_LivesInARoomOrOnALeaseInForce_Throws()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("P1", "Room 1");
        Person tenant = Fake.Tenant();
        Document lease = Fake.Lease(Nov1);
        Fake.Owner().SignLease(room, [(Tenant)tenant], (Lease)lease);
        ((Tenant)tenant).MoveIn(room);

        Expect.Rule<PersonException>(PersonException.TenantLivesInRoom, () => ((Tenant)tenant).Remove());
        ((Tenant)tenant).MoveOut(room);
        Expect.Rule<PersonException>(PersonException.TenantOnLeaseInForce, () => ((Tenant)tenant).Remove());
    }

    [Fact]
    public void RemoveTenant_AfterTheLeaseEnded_TheirPapersGoTheLeaseStaysWithTheOwner()
    {
        Area area = Fake.Area();
        Person owner = Fake.Owner();
        Person tenant = Fake.Tenant();
        Document lease = Fake.Lease(Nov1);
        ((Owner)owner).SignLease(area.AddRoom("P1", "Room 1"), [(Tenant)tenant], (Lease)lease);
        ((Lease)lease).End(Dec4, "The tenant moved out");
        Document phone = tenant.Documents.OfType<ContactDetail>().Single();

        IReadOnlyList<Document> gone = ((Tenant)tenant).Remove();

        Assert.Same(phone, Assert.Single(gone));
        Assert.Empty(tenant.Documents);
        Assert.Equal([owner.Id], lease.HolderIds);
    }

    [Fact]
    public void RemoveOwner_TheirContactsGoWithThem()
    {
        Person owner = Fake.Owner();
        Document phone = owner.Documents[0];

        IReadOnlyList<Document> gone = ((Owner)owner).Remove();

        Assert.Same(phone, Assert.Single(gone));
        Assert.Empty(owner.Documents);
    }

    [Fact]
    public void RemoveRoom_NobodyLivesThere_DropsTheMetersKeepsTheInvoices()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        Room room = area.AddRoom("P5", "Room 5");
        Fake.Sign(room, new DateOnly(2026, 11, 1));
        Meter meter = room.AddMeter(electricity.Id, new DateOnly(2026, 11, 1), 100);
        meter.Record(new DateOnly(2026, 12, 4), 120);
        Invoice invoice = room.CreateInvoice(2026, 11);
        invoice.Issue("2026-11-001", new DateOnly(2026, 12, 5));

        room.Remove(PulledDown);

        Assert.Equal(PulledDown, room.RemovedOn);
        Assert.Empty(room.Meters);
        Assert.Same(invoice, Assert.Single(room.Invoices));
    }

    [Fact]
    public void RemoveRoom_SomeoneLivesThere_Throws()
    {
        Room room = Fake.Area().AddRoom("P5", "Room 5");
        Fake.Tenant().MoveIn(room);

        Expect.Rule<RoomException>(RoomException.RoomHasResidents, () => room.Remove(PulledDown));
        Assert.Null(room.RemovedOn);
    }

    [Fact]
    public void RemoveRoom_Twice_Throws()
    {
        Room room = Fake.Area().AddRoom("P5", "Room 5");
        room.Remove(PulledDown);

        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.Remove(PulledDown));
    }

    [Fact]
    public void RemovedRoom_TakesNothingNew()
    {
        Area area = Fake.Area();
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        ChargeType internet = area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, 100_000m);
        Room room = area.AddRoom("P5", "Room 5");
        room.Remove(PulledDown);

        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => Fake.Tenant().MoveIn(room));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => Fake.Sign(room, PulledDown));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.AddMeter(electricity.Id, PulledDown, 0));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.SetPrice(internet.Id, 80_000m));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.AddCharge(internet.Id, 10_000m, PulledDown));
        Expect.Rule<RoomException>(RoomException.RoomRemoved, () => room.CreateInvoice(2027, 1));
    }
}
