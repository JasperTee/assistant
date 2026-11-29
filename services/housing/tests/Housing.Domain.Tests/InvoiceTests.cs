namespace Housing.Domain.Tests;

// fake people, places and prices only; November 2026 has 30 days, December 31
public class InvoiceTests
{
    private const decimal Rent = 3_000_000m;

    private sealed class Setup
    {
        public Setup(RentTiming rentTiming = RentTiming.InAdvance, FirstInvoice firstInvoice = FirstInvoice.IssueAtOnce)
        {
            Area = new Area(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, rentTiming, 5, firstInvoice);
            Electricity = Area.AddChargeItem("Electricity", ChargeMethod.Metered, 3_500m, "kWh");
            Water = Area.AddChargeItem("Water", ChargeMethod.PerPerson, 100_000m, prorateByDays: true);
            Internet = Area.AddChargeItem("Internet", ChargeMethod.PerRoom, 100_000m);
            Room = Area.AddRoom("Room 1");
            Meter = Area.AddMeter(Electricity.Id, new DateOnly(2026, 11, 1), 1_000);
            Room.AttachMeter(Meter);
        }

        public Area Area { get; }

        public ChargeItem Electricity { get; }

        public ChargeItem Water { get; }

        public ChargeItem Internet { get; }

        public Room Room { get; }

        public Meter Meter { get; }

        public Lease SignLease(DateOnly startOn, int residents = 2)
        {
            var lease = Room.SignLease(new Tenant(Guid.CreateVersion7(), "Tenant A", "0900000000"), startOn, startOn.AddYears(1), Rent, Rent);
            for (var number = 1; number <= residents; number++)
            {
                Room.MoveIn(new Tenant(Guid.CreateVersion7(), $"Resident {number}"));
            }

            return lease;
        }
    }

    private static InvoiceLine RentLine(Invoice invoice, int month) =>
        Assert.Single(invoice.Lines, line => line.Kind == LineKind.Rent && line.Month!.Value.Month == month);

    private static InvoiceLine ChargeLine(Invoice invoice, ChargeItem item) =>
        Assert.Single(invoice.Lines, line => line.ChargeItemId == item.Id);

    [Fact]
    public void CreateInvoice_InAdvanceMidMonthMoveIn_ProratedRentAndNoMeterNeeded()
    {
        var setup = new Setup();
        setup.Meter.Record(new DateOnly(2026, 11, 16), 1_030);
        var lease = setup.SignLease(new DateOnly(2026, 11, 16));

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
        Assert.Equal(1_500_000m, RentLine(invoice, 11).AmountVnd);       // 15 of 30 days
        Assert.Equal(100_000m, ChargeLine(invoice, setup.Water).AmountVnd); // 2 people × 100k × 15/30
        Assert.Equal(100_000m, ChargeLine(invoice, setup.Internet).AmountVnd); // whole month, not prorated
        Assert.DoesNotContain(invoice.Lines, line => line.ChargeItemId == setup.Electricity.Id);
        Assert.Equal(1_700_000m, invoice.TotalVnd);
    }

    [Fact]
    public void CreateInvoice_InAdvanceSecondMonth_FullMonthPlusLastMonthsMeter()
    {
        var setup = new Setup();
        setup.Meter.Record(new DateOnly(2026, 11, 16), 1_030);
        var lease = setup.SignLease(new DateOnly(2026, 11, 16));
        setup.Room.CreateInvoice(lease, 2026, 11).Issue("2026-11-001", new DateOnly(2026, 11, 16));
        setup.Meter.Record(new DateOnly(2026, 11, 30), 1_145);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 12);

        Assert.Equal(Rent, RentLine(invoice, 12).AmountVnd);
        Assert.Equal(200_000m, ChargeLine(invoice, setup.Water).AmountVnd);
        var electricity = ChargeLine(invoice, setup.Electricity);
        Assert.Equal(115m, electricity.Quantity);       // usage starts at the move-in reading, not the install reading
        Assert.Equal(402_500m, electricity.AmountVnd);  // exact, no rounding
    }

    [Fact]
    public void CreateInvoice_LetRoomMeterHasNoNewReading_Throws()
    {
        var setup = new Setup(RentTiming.InArrears);
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));

        var error = Assert.Throws<InvoiceException>(() => setup.Room.CreateInvoice(lease, 2026, 11));

        Assert.Equal(InvoiceException.MissingReading, error.Error);
        Assert.Equal(setup.Meter.Id, Assert.Single(error.MeterIds));
        Assert.Empty(setup.Room.Invoices);
    }

    [Fact]
    public void CreateInvoice_FirstPartMonthOnNextPeriod_BothMonthsOnOneInvoice()
    {
        var setup = new Setup(firstInvoice: FirstInvoice.NextPeriod);
        var lease = setup.SignLease(new DateOnly(2026, 11, 16));
        setup.Meter.Record(new DateOnly(2026, 11, 30), 1_100);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 12);

        Assert.Equal(1_500_000m, RentLine(invoice, 11).AmountVnd);
        Assert.Equal(Rent, RentLine(invoice, 12).AmountVnd);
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
        setup.Room.EndLease(new DateOnly(2026, 12, 10));

        var final = setup.Room.CreateInvoice(lease, 2026, 12);

        var refund = RentLine(final, 12);
        Assert.Equal(-21, refund.Days);                 // lived 10 of 31 days
        Assert.Equal(-2_032_258m, refund.AmountVnd);    // 3,000,000 × 21/31 = 2,032,258.06, to the whole đồng
        Assert.True(ChargeLine(final, setup.Water).AmountVnd < 0);
        Assert.DoesNotContain(final.Lines, line => line.ChargeItemId == setup.Internet.Id); // whole-month item: no refund
        Assert.Equal(30m, ChargeLine(final, setup.Electricity).Quantity);
    }

    [Fact]
    public void CreateInvoice_SharedMeterByResidents_SplitsUsage()
    {
        var setup = new Setup(RentTiming.InArrears);
        var room2 = setup.Area.AddRoom("Room 2");
        var shared = setup.Area.AddMeter(setup.Electricity.Id, new DateOnly(2026, 11, 1), 0, SplitMode.ByResidents);
        setup.Room.AttachMeter(shared);
        room2.AttachMeter(shared);
        var lease = setup.SignLease(new DateOnly(2026, 11, 1), residents: 3);
        room2.MoveIn(new Tenant(Guid.CreateVersion7(), "Resident 4"));
        shared.Record(new DateOnly(2026, 11, 30), 400);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        var electricity = ChargeLine(invoice, setup.Electricity);
        Assert.Equal(300m, electricity.Quantity);       // 3 of 4 residents
        Assert.Equal(1_050_000m, electricity.AmountVnd);
    }

    [Fact]
    public void CreateInvoice_MeterReplacedMidMonth_AddsBothMeters()
    {
        var setup = new Setup(RentTiming.InArrears);
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        var replacement = setup.Area.ReplaceMeter(setup.Meter.Id, new DateOnly(2026, 11, 15), 1_040, 0);
        replacement.Record(new DateOnly(2026, 11, 30), 60);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        var electricity = ChargeLine(invoice, setup.Electricity);
        Assert.Equal(100m, electricity.Quantity);       // 40 on the old meter + 60 on the new one
        Assert.Equal(2, electricity.MeterSegments.Count);
    }

    [Fact]
    public void CreateInvoice_HalfExemption_HalvesTheCharge()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.Exempt(setup.Internet.Id, 50m);

        var invoice = setup.Room.CreateInvoice(lease, 2026, 11);

        Assert.Equal(50_000m, ChargeLine(invoice, setup.Internet).AmountVnd);
    }

    [Fact]
    public void CreateInvoice_Extras_BilledOnceAndBackAfterVoid()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        var late = setup.Room.AddExtraCharge("Late 3 days", 3, 100_000m, new DateOnly(2026, 11, 8));
        var november = setup.Room.CreateInvoice(lease, 2026, 11);
        Assert.Equal(300_000m, Assert.Single(november.Lines, line => line.ExtraChargeId == late.Id).AmountVnd);
        november.Issue("2026-11-001", new DateOnly(2026, 11, 5));
        setup.Meter.Record(new DateOnly(2026, 11, 30), 1_100);

        var december = setup.Room.CreateInvoice(lease, 2026, 12);
        Assert.DoesNotContain(december.Lines, line => line.ExtraChargeId == late.Id);

        november.Void("Wrong meter reading");
        var redo = setup.Room.CreateInvoice(lease, 2026, 11);
        Assert.Contains(redo.Lines, line => line.ExtraChargeId == late.Id);
    }

    [Fact]
    public void CreateInvoice_SameMonthAgain_ReplacesTheDraft()
    {
        var setup = new Setup();
        var lease = setup.SignLease(new DateOnly(2026, 11, 1));
        setup.Room.CreateInvoice(lease, 2026, 11);

        var again = setup.Room.CreateInvoice(lease, 2026, 11);

        Assert.Same(again, Assert.Single(setup.Room.Invoices));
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
