namespace Housing.Domain.Tests;

// fake people, places and prices only; November 2026 has 30 days, December 31
public class InvoiceTests
{
    private const decimal Rent = 3_000_000m;

    private sealed class Setup
    {
        public Setup(FirstInvoice firstInvoice = FirstInvoice.IssueAtOnce)
        {
            Area = Fake.Area(firstInvoice);
            Electricity = Area.AddFee("Electricity", FeeMethod.Metered, 3_500m, "kWh");
            Water = Area.AddFee("Water", FeeMethod.PerPerson, 100_000m);
            Internet = Area.AddFee("Internet", FeeMethod.PerRoom, 100_000m);
            Room = Area.AddRoom("Room 1");
            Meter = Area.AddMeter(Electricity.Id, new DateOnly(2026, 11, 1), 1_000);
            Room.AttachMeter(Meter);
        }

        public Area Area { get; }

        public Fee Electricity { get; }

        public Fee Water { get; }

        public Fee Internet { get; }

        public Room Room { get; }

        public Meter Meter { get; }

        public Lease SignLease(DateOnly startOn, int residents = 2)
        {
            var lease = Fake.Sign(Room, startOn, rent: Rent);
            for (var number = 1; number <= residents; number++)
            {
                Fake.Tenant($"Resident {number}", withPhone: false).MoveIn(Room);
            }

            return lease;
        }
    }

    private static ChargeItem RentLine(Invoice invoice, int month) =>
        Assert.Single(invoice.Items, line => line.FeeId is null && line.CoversMonth!.Value.Month == month);

    private static ChargeItem ChargeLine(Invoice invoice, Fee item) =>
        Assert.Single(invoice.Items, line => line.FeeId == item.Id);

    [Fact]
    public void CreateInvoice_MidMonthMoveIn_ProratedRentAndNoMeterNeeded()
    {
        var setup = new Setup();
        setup.Meter.Record(new DateOnly(2026, 11, 16), 1_030);
        var lease = setup.SignLease(new DateOnly(2026, 11, 16));

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
        Assert.Equal(1_500_000m, RentLine(invoice, 11).Amount);       // 15 of 30 days
        Assert.Equal(200_000m, ChargeLine(invoice, setup.Water).Amount); // 2 people × 100k, whole month
        Assert.Equal(100_000m, ChargeLine(invoice, setup.Internet).Amount); // whole month
        Assert.DoesNotContain(invoice.Items, line => line.FeeId == setup.Electricity.Id);
        Assert.Equal(1_800_000m, invoice.Total);
    }

    [Fact]
    public void CreateInvoice_MovedInAfterTheStartDay_RentFromTheMoveInDay()
    {
        var setup = new Setup();
        var lease = Fake.Sign(setup.Room, new DateOnly(2026, 11, 1), rent: Rent, movedInOn: new DateOnly(2026, 11, 16));

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        Assert.Equal(15, RentLine(invoice, 11).Days);
        Assert.Equal(1_500_000m, RentLine(invoice, 11).Amount);
    }

    [Fact]
    public void CreateInvoice_SecondMonth_FullMonthPlusLastMonthsMeter()
    {
        var setup = new Setup();
        setup.Meter.Record(new DateOnly(2026, 11, 16), 1_030);
        var lease = setup.SignLease(new DateOnly(2026, 11, 16));
        setup.Room.CreateInvoice(lease, 2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 16));
        setup.Meter.Record(new DateOnly(2026, 11, 30), 1_145);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 12);

        Assert.Equal(Rent, RentLine(invoice, 12).Amount);
        Assert.Equal(200_000m, ChargeLine(invoice, setup.Water).Amount);
        var electricity = ChargeLine(invoice, setup.Electricity);
        Assert.Equal(115m, electricity.Quantity);       // usage starts at the move-in reading, not the install reading
        Assert.Equal(402_500m, electricity.Amount);  // exact, no rounding
    }

    [Fact]
    public void CreateInvoice_LetRoomMeterHasNoNewReading_Throws()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.CreateInvoice(lease, 2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 5));

        var error = Expect.Rule<InvoiceException>(InvoiceException.MissingReading, () => setup.Room.CreateInvoice(lease, 2026, 12));

        Assert.Equal(setup.Meter.Id, Assert.Single(error.MeterIds));
        Assert.Single(setup.Room.Invoices); // no December draft
    }

    [Fact]
    public void CreateInvoice_FirstPartMonthOnNextPeriod_BothMonthsOnOneInvoice()
    {
        var setup = new Setup(firstInvoice: FirstInvoice.NextPeriod);
        var lease = setup.SignLease(new DateOnly(2026, 11, 16));
        setup.Meter.Record(new DateOnly(2026, 11, 30), 1_100);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 12);

        Assert.Equal(1_500_000m, RentLine(invoice, 11).Amount);
        Assert.Equal(Rent, RentLine(invoice, 12).Amount);
    }

    [Fact]
    public void CreateInvoice_MoveOutInMonthPaidInAdvance_RefundsUnlivedDays()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.CreateInvoice(lease, 2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 5));
        setup.Meter.Record(new DateOnly(2026, 11, 30), 1_100);
        setup.Room.CreateInvoice(lease, 2026, 12).Issue("2026-12-001", new DateOnly(2026, 12, 5));
        setup.Meter.Record(new DateOnly(2026, 12, 10), 1_130);
        lease.End(new DateOnly(2026, 12, 10), "The tenant moved out");

        var final = setup.Room.CreateInvoice(lease, 2026, 12);

        var refund = RentLine(final, 12);
        Assert.Equal(-21, refund.Days);                 // lived 10 of 31 days
        Assert.Equal(-3_000_000m * 21 / 31, refund.Amount); // exact: the app rounds for display
        Assert.DoesNotContain(final.Items, line => line.FeeId is not null && line.Amount < 0); // charges are whole months: no refund
        Assert.Equal(30m, ChargeLine(final, setup.Electricity).Quantity);
    }

    [Fact]
    public void CreateInvoice_SharedMeterByResidents_SplitsUsage()
    {
        var setup = new Setup();
        var room2 = setup.Area.AddRoom("Room 2");
        var shared = setup.Area.AddMeter(setup.Electricity.Id, new DateOnly(2026, 11, 1), 0, SplitMode.ByResidents);
        setup.Room.AttachMeter(shared);
        room2.AttachMeter(shared);
        var lease = setup.SignLease(new DateOnly(2026, 11, 1), residents: 3);
        Fake.Tenant("Resident 4", withPhone: false).MoveIn(room2);
        shared.Record(new DateOnly(2026, 11, 30), 400);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        var electricity = ChargeLine(invoice, setup.Electricity);
        Assert.Equal(300m, electricity.Quantity);       // 3 of 4 residents
        Assert.Equal(1_050_000m, electricity.Amount);
    }

    [Fact]
    public void CreateInvoice_MeterReplacedMidMonth_AddsBothMeters()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        var replacement = setup.Area.ReplaceMeter(setup.Meter.Id, new DateOnly(2026, 11, 15), 1_040, 0);
        replacement.Record(new DateOnly(2026, 11, 30), 60);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        var electricity = ChargeLine(invoice, setup.Electricity);
        Assert.Equal(100m, electricity.Quantity);       // 40 on the old meter + 60 on the new one
        Assert.Equal(2, electricity.MeterSegments!.Count);
    }

    [Fact]
    public void CreateInvoice_HalfExemption_HalvesTheCharge()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.Exempt(setup.Internet.Id, 50m);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        Assert.Equal(50_000m, ChargeLine(invoice, setup.Internet).Amount);
    }

    [Fact]
    public void AddCharge_MidMonth_GoesOnNextMonthsInvoiceOnly()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.CreateInvoice(lease, 2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 5));
        var late = setup.Room.AddCharge("Late payment", 300_000m, new DateOnly(2026, 11, 10), "3 days late");
        setup.Meter.Record(new DateOnly(2026, 11, 30), 1_100);

        var december = setup.Room.CreateInvoice(lease, 2026, 12);

        var item = Assert.Single(december.Items, item => item.Id == late.Id);
        Assert.Equal("3 days late", item.Note);
        Assert.Same(late, Assert.Single(setup.Room.Tab)); // still on the tab until issued
        Assert.Equal(ChargeItemStatus.Draft, late.Status);
        Assert.Equal(december.Id, late.InvoiceId);

        december.Issue("2026-12-001", new DateOnly(2026, 12, 5));

        Assert.Empty(setup.Room.Tab);
        Assert.Equal(ChargeItemStatus.Issued, late.Status);
    }

    [Fact]
    public void Void_UnpaidInvoice_CancelsEveryItemAndPutsNothingBack()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.CreateInvoice(lease, 2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 5));
        var repair = setup.Room.AddCharge("Repair", 500_000m, new DateOnly(2026, 11, 20));
        setup.Meter.Record(new DateOnly(2026, 11, 30), 1_100);
        var december = setup.Room.CreateInvoice(lease, 2026, 12);
        december.Issue("2026-12-001", new DateOnly(2026, 12, 5));

        december.Void("Wrong meter reading");

        Assert.All(december.Items, item => Assert.Equal(ChargeItemStatus.Cancelled, item.Status));
        Assert.Equal("Wrong meter reading", repair.CancelReason);
        Assert.Empty(setup.Room.Tab); // the app asks the owner and adds it again
        Assert.DoesNotContain(setup.Room.CreateInvoice(lease, 2026, 12).Items, item => item.Id == repair.Id);
    }

    [Fact]
    public void CancelCharge_OnDraft_LeavesTheDraftAndTheTab()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        var late = setup.Room.AddCharge("Late payment", 300_000m, new DateOnly(2026, 10, 25));
        var november = setup.Room.CreateInvoice(lease, 2026, 11);
        var total = november.Total;

        setup.Room.CancelCharge(late.Id, "Added by mistake");

        Assert.Equal(ChargeItemStatus.Cancelled, late.Status);
        Assert.Equal(total - 300_000m, november.Total);
        Assert.Empty(setup.Room.Tab);
    }

    [Fact]
    public void CancelCharge_Issued_Throws()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        var late = setup.Room.AddCharge("Late payment", 300_000m, new DateOnly(2026, 10, 25));
        setup.Room.CreateInvoice(lease, 2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 5));

        Expect.Rule<InvoiceException>(InvoiceException.ChargeNotOnTab, () => setup.Room.CancelCharge(late.Id, "Too late"));
        Assert.Equal(ChargeItemStatus.Issued, late.Status);
    }

    [Fact]
    public void CreateInvoice_FinalInvoice_TakesEverythingOnTheTab()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.CreateInvoice(lease, 2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 5));
        setup.Meter.Record(new DateOnly(2026, 11, 20), 1_060);
        lease.End(new DateOnly(2026, 11, 20), "The tenant moved out");
        var damage = setup.Room.AddCharge("Broken window", 500_000m, new DateOnly(2026, 11, 20)); // period is December

        var final = setup.Room.CreateInvoice(lease, 2026, 11);

        Assert.Contains(final.Items, item => item.Id == damage.Id);
    }

    [Fact]
    public void CreateInvoice_SameMonthAgain_ReplacesTheDraft()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.CreateInvoice(lease, 2026, 11);

        var late = setup.Room.AddCharge("Late payment", 300_000m, new DateOnly(2026, 10, 25));
        setup.Room.CreateInvoice(lease, 2026, 11);

        var again = setup.Room.CreateInvoice(lease, 2026, 11);

        Assert.Same(again, Assert.Single(setup.Room.Invoices));
        Assert.Contains(again.Items, item => item.Id == late.Id);
        Assert.Equal(again.Id, late.InvoiceId);
    }

    [Fact]
    public void Issue_SetsNumberAndDueDate_ThenCannotIssueAgain()
    {
        var setup = new Setup();
        var invoice = setup.Room.CreateInvoice(setup.SignLease(new DateOnly(2026, 11, 1)), 2026, 11);

        invoice.Issue("2026-11-001", new DateOnly(2026, 11, 5));

        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal(new DateOnly(2026, 11, 10), invoice.DueOn); // 5 due days
        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotDraft, () => invoice.Issue("2026-11-002", new DateOnly(2026, 11, 6)));
    }

    [Fact]
    public void Void_WithoutReason_Throws()
    {
        var setup = new Setup();
        var invoice = setup.Room.CreateInvoice(setup.SignLease(new DateOnly(2026, 11, 1)), 2026, 11);
        invoice.Issue("2026-11-001", new DateOnly(2026, 11, 5));

        Assert.Throws<ArgumentException>(() => invoice.Void(" "));
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
    }

    [Fact]
    public void Void_Draft_Throws()
    {
        var setup = new Setup();
        var invoice = setup.Room.CreateInvoice(setup.SignLease(new DateOnly(2026, 11, 1)), 2026, 11);

        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotIssued, () => invoice.Void("Not needed"));
    }
}
