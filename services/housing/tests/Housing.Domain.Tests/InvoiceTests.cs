namespace Housing.Domain.Tests;

// fake people, places and prices only. The collection day is the 5th, so the November period runs 5/11 to 4/12 (30 days)
// and the December period 5/12 to 4/1 (31 days).
public class InvoiceTests
{
    private const decimal RentPrice = 3_000_000m;

    // 20/11 to 4/12 is 15 of the November period's 30 days: half a period
    private static readonly DateOnly MoveInDay = new DateOnly(2026, 11, 20);
    private static readonly DateOnly LastDayOfNovemberPeriod = new DateOnly(2026, 12, 4);

    private sealed class Setup
    {
        public Setup()
        {
            Area = Fake.Area();
            Rent = Area.ChargeTypes.Single(type => type.Id == Area.RentTypeId);
            Electricity = Area.AddChargeType("Electricity", ChargeMethod.Metered, 3_500m, "kWh");
            Water = Area.AddChargeType("Water", ChargeMethod.PerPerson, 100_000m);
            Internet = Area.AddChargeType("Internet", ChargeMethod.PerRoom, 100_000m);
            Deposit = Area.ChargeTypes.Single(type => type.Id == Area.DepositTypeId);
            Papers = Area.AddChargeType("Papers", ChargeMethod.Manual, 200_000m);
            Penalty = Area.ChargeTypes.Single(type => type.Name == "Late payment");
            Repair = Area.AddChargeType("Repair", ChargeMethod.Manual, unitPrice: null);
            Room = Area.AddRoom("Room 1");
            Fake.Sign(Room, new DateOnly(2026, 11, 20), rent: RentPrice);
            Meter = Room.AddMeter(Electricity.Id, new DateOnly(2026, 11, 1), 1_000);
        }

        public Area Area { get; }

        public ChargeType Rent { get; }

        public ChargeType Electricity { get; }

        public ChargeType Water { get; }

        public ChargeType Internet { get; }

        public ChargeType Deposit { get; }

        public ChargeType Papers { get; }

        public ChargeType Penalty { get; }

        public ChargeType Repair { get; }

        public Room Room { get; }

        public Meter Meter { get; }

        // residents move in on the move-in day, when the meter is read, and the move-in invoice is made
        public Invoice MoveIn(int residents = 2)
        {
            Meter.Record(MoveInDay, 1_030);
            for (int number = 1; number <= residents; number++)
            {
                Fake.Tenant($"Resident {number}", withPhone: false).MoveIn(Room);
            }

            return Room.CreateInvoice(2026, 11, MoveInDay);
        }

        // the move-in invoice is issued, the meter is read at the end of the period, and the December invoice is made
        public Invoice December()
        {
            MoveIn().Issue("2026-11-001", MoveInDay);
            Meter.Record(LastDayOfNovemberPeriod, 1_110);
            return Room.CreateInvoice(2026, 12);
        }
    }

    private static Charge ChargeLine(Invoice invoice, ChargeType type) =>
        Assert.Single(invoice.Items, line => line.ChargeTypeId == type.Id);

    [Fact]
    public void CreateInvoice_MoveIn_PeriodChargesFromTheMoveInDayPlusDepositAndPapers()
    {
        Setup setup = new Setup();
        setup.Room.AddCharge(setup.Deposit.Id, RentPrice, MoveInDay);
        setup.Room.AddCharge(setup.Papers.Id, amount: null, MoveInDay);

        Invoice invoice = setup.MoveIn();

        Charge rent = ChargeLine(invoice, setup.Rent);
        Assert.Equal(MoveInDay, rent.StartOn);
        Assert.Equal(LastDayOfNovemberPeriod, rent.EndOn);
        Assert.Equal(1_500_000m, rent.Amount);                               // half the period
        Assert.Equal(100_000m, ChargeLine(invoice, setup.Water).Amount);     // 2 residents, half the period
        Assert.Equal(50_000m, ChargeLine(invoice, setup.Internet).Amount);
        Assert.Equal(4_850_000m, invoice.Total);                             // + deposit 3,000,000 + papers 200,000
        Charge electricity = ChargeLine(invoice, setup.Electricity);
        Assert.Equal(0m, electricity.Amount);           // nothing used yet: the reading on the move-in day is where usage starts
        Assert.Equal(1_030, electricity.MeterSegments![0].From.Value);
    }

    [Fact]
    public void CreateInvoice_RoomWithoutAPriceForAPerRoomType_Throws()
    {
        Setup setup = new Setup();
        Room room2 = setup.Area.AddRoom("Room 2"); // no rent set, and Rent has no area price

        Expect.Rule<InvoiceException>(InvoiceException.PriceMissing, () => room2.CreateInvoice(2026, 12));
    }

    [Fact]
    public void CreateInvoice_MoveInWithoutAReadingThatDay_Throws()
    {
        Setup setup = new Setup();

        HousingException error = Expect.Rule<InvoiceException>(InvoiceException.MissingReading, () => setup.Room.CreateInvoice(2026, 11, MoveInDay));
        Assert.Equal([setup.Meter.Id], ((InvoiceException)error).MeterIds);
    }

    [Fact]
    public void CreateInvoice_MoveInDayOutsideThePeriod_Throws()
    {
        Setup setup = new Setup();

        Expect.Rule<InvoiceException>(InvoiceException.MoveInOutsidePeriod,
            () => setup.Room.CreateInvoice(2026, 11, new DateOnly(2026, 11, 4)));
    }

    [Fact]
    public void CreateInvoice_NextPeriod_FullRentFeesAndUsageSinceTheMoveIn()
    {
        Setup setup = new Setup();

        Invoice december = setup.December();

        Assert.Equal(RentPrice, ChargeLine(december, setup.Rent).Amount);
        Assert.Equal(new DateOnly(2026, 12, 5), ChargeLine(december, setup.Rent).StartOn);
        Assert.Equal(200_000m, ChargeLine(december, setup.Water).Amount);     // 2 residents
        Assert.Equal(100_000m, ChargeLine(december, setup.Internet).Amount);
        Charge electricity = ChargeLine(december, setup.Electricity);
        Assert.Equal(80m, electricity.Quantity);                              // 1,030 on the move-in day to 1,110
        Assert.Equal(280_000m, electricity.Amount);
        Assert.Equal(3_580_000m, december.Total);
    }

    [Fact]
    public void CreateInvoice_NoReadingSinceTheLastInvoice_Throws()
    {
        Setup setup = new Setup();
        setup.MoveIn().Issue("2026-11-001", MoveInDay);

        HousingException error = Expect.Rule<InvoiceException>(InvoiceException.MissingReading, () => setup.Room.CreateInvoice(2026, 12));
        Assert.Equal([setup.Meter.Id], ((InvoiceException)error).MeterIds);
    }

    [Fact]
    public void CreateInvoice_PeriodAlreadyIssued_BillsOnlyNewUsageAndTheTab()
    {
        Setup setup = new Setup();
        setup.December().Issue("2026-12-001", new DateOnly(2026, 12, 5));
        setup.Meter.Record(new DateOnly(2026, 12, 31), 1_150);
        Charge repair = setup.Room.AddCharge(setup.Repair.Id, 500_000m, new DateOnly(2026, 12, 31), "Broken window");

        Invoice final = setup.Room.CreateInvoice(2026, 12);

        Assert.DoesNotContain(final.Items, line => line.ChargeTypeId == setup.Rent.Id);
        Assert.DoesNotContain(final.Items, line => line.ChargeTypeId == setup.Water.Id);
        Assert.Equal(40m, ChargeLine(final, setup.Electricity).Quantity);
        Assert.Contains(final.Items, line => line.Id == repair.Id);
    }

    [Fact]
    public void CreateInvoice_ElectricityAndWaterMeters_OneLineEach()
    {
        Setup setup = new Setup();
        ChargeType meteredWater = setup.Area.AddChargeType("Metered water", ChargeMethod.Metered, 15_000m, "m3");
        Meter waterMeter = setup.Room.AddMeter(meteredWater.Id, new DateOnly(2026, 11, 1), 20);
        waterMeter.Record(MoveInDay, 21);
        setup.MoveIn().Issue("2026-11-001", MoveInDay);
        setup.Meter.Record(LastDayOfNovemberPeriod, 1_110);
        waterMeter.Record(LastDayOfNovemberPeriod, 27);

        Invoice december = setup.Room.CreateInvoice(2026, 12);

        Assert.Equal(80m, ChargeLine(december, setup.Electricity).Quantity);   // 1,030 on the move-in day to 1,110
        Charge water = ChargeLine(december, meteredWater);
        Assert.Equal(6m, water.Quantity);                                      // 21 on the move-in day to 27
        Assert.Equal(90_000m, water.Amount);
    }

    [Fact]
    public void CreateInvoice_MeterReplacedDuringThePeriod_AddsBothMeters()
    {
        Setup setup = new Setup();
        setup.MoveIn().Issue("2026-11-001", MoveInDay);
        Meter replacement = setup.Room.ReplaceMeter(setup.Meter.Id, new DateOnly(2026, 11, 25), 1_070, 0);
        replacement.Record(LastDayOfNovemberPeriod, 60);

        Invoice december = setup.Room.CreateInvoice(2026, 12);

        Charge electricity = ChargeLine(december, setup.Electricity);
        Assert.Equal(100m, electricity.Quantity);       // 40 on the old meter + 60 on the new one
        Assert.Equal(2, electricity.MeterSegments!.Count);
    }

    [Fact]
    public void CreateInvoice_DiscountOnTheTab_IsACreditNextToTheFullCharge()
    {
        Setup setup = new Setup();
        setup.MoveIn().Issue("2026-11-001", MoveInDay);
        setup.Meter.Record(LastDayOfNovemberPeriod, 1_110);

        // a discount is a negative charge the owner adds, not a setting on the room (ADR-33)
        setup.Room.AddCharge(setup.Internet.Id, -50_000m, LastDayOfNovemberPeriod, "half the internet");
        Invoice december = setup.Room.CreateInvoice(2026, 12);

        List<Charge> internet = december.Items.Where(line => line.ChargeTypeId == setup.Internet.Id).ToList();
        Assert.Equal([100_000m, -50_000m], internet.Select(line => line.Amount));
        Assert.Equal(50_000m, internet.Sum(line => line.Amount));
    }

    [Fact]
    public void SetPrice_AfterAnIssuedInvoice_OnlyLaterInvoicesUseIt()
    {
        Setup setup = new Setup();
        Invoice moveIn = setup.MoveIn();
        moveIn.Issue("2026-11-001", MoveInDay);
        setup.Meter.Record(LastDayOfNovemberPeriod, 1_110);

        setup.Room.SetPrice(setup.Internet.Id, 80_000m);
        Invoice december = setup.Room.CreateInvoice(2026, 12);

        Assert.Equal(50_000m, ChargeLine(moveIn, setup.Internet).Amount);    // half a period at the area's 100,000
        Assert.Equal(80_000m, ChargeLine(december, setup.Internet).Amount);
    }

    [Fact]
    public void AddCharge_GoesOnTheNextInvoiceMade()
    {
        Setup setup = new Setup();
        setup.MoveIn().Issue("2026-11-001", MoveInDay);
        Charge late = setup.Room.AddCharge(setup.Penalty.Id, 300_000m, new DateOnly(2026, 11, 28), "3 days late");
        setup.Meter.Record(LastDayOfNovemberPeriod, 1_110);

        Invoice december = setup.Room.CreateInvoice(2026, 12);

        Charge item = Assert.Single(december.Items, item => item.Id == late.Id);
        Assert.Equal("3 days late", item.Note);
        Assert.Equal(new DateOnly(2026, 11, 28), item.AddedOn);
        Assert.Same(late, Assert.Single(setup.Room.Tab)); // still on the tab until issued
        Assert.Equal(ChargeStatus.Draft, late.Status);
        Assert.Equal(december.Id, late.InvoiceId);

        december.Issue("2026-12-001", new DateOnly(2026, 12, 5));

        Assert.Empty(setup.Room.Tab);
        Assert.Equal(ChargeStatus.Issued, late.Status);
    }

    [Fact]
    public void Void_UnpaidInvoice_CancelsEveryItemAndPutsNothingBack()
    {
        Setup setup = new Setup();
        setup.MoveIn().Issue("2026-11-001", MoveInDay);
        Charge repair = setup.Room.AddCharge(setup.Repair.Id, 500_000m, new DateOnly(2026, 11, 25));
        setup.Meter.Record(LastDayOfNovemberPeriod, 1_110);
        Invoice december = setup.Room.CreateInvoice(2026, 12);
        december.Issue("2026-12-001", new DateOnly(2026, 12, 5));

        december.Void("Wrong meter reading");

        Assert.All(december.Items, item => Assert.Equal(ChargeStatus.Cancelled, item.Status));
        Assert.Equal("Wrong meter reading", repair.CancelReason);
        Assert.Empty(setup.Room.Tab); // the app asks the owner and adds it again
        Invoice again = setup.Room.CreateInvoice(2026, 12);
        Assert.DoesNotContain(again.Items, item => item.Id == repair.Id);
        Assert.Equal(RentPrice, ChargeLine(again, setup.Rent).Amount); // a voided period is billed again
    }

    [Fact]
    public void CancelCharge_OnDraft_LeavesTheDraftAndTheTab()
    {
        Setup setup = new Setup();
        Charge late = setup.Room.AddCharge(setup.Papers.Id, amount: null, MoveInDay);
        Invoice moveIn = setup.MoveIn();
        decimal total = moveIn.Total;

        setup.Room.CancelCharge(late.Id, "Added by mistake");

        Assert.Equal(ChargeStatus.Cancelled, late.Status);
        Assert.Null(late.InvoiceId);
        Assert.Equal(total - 200_000m, moveIn.Total);
        Assert.Empty(setup.Room.Tab);
    }

    [Fact]
    public void CancelCharge_Issued_Throws()
    {
        Setup setup = new Setup();
        Charge papers = setup.Room.AddCharge(setup.Papers.Id, amount: null, MoveInDay);
        setup.MoveIn().Issue("2026-11-001", MoveInDay);

        Expect.Rule<InvoiceException>(InvoiceException.ChargeNotOnTab, () => setup.Room.CancelCharge(papers.Id, "Too late"));
        Assert.Equal(ChargeStatus.Issued, papers.Status);
    }

    [Fact]
    public void CreateInvoice_SamePeriodAgain_ReplacesTheDraft()
    {
        Setup setup = new Setup();
        setup.MoveIn();
        Charge deposit = setup.Room.AddCharge(setup.Deposit.Id, RentPrice, MoveInDay);
        setup.Room.CreateInvoice(2026, 11, MoveInDay);

        Invoice again = setup.Room.CreateInvoice(2026, 11, MoveInDay);

        Assert.Same(again, Assert.Single(setup.Room.Invoices));
        Assert.Contains(again.Items, item => item.Id == deposit.Id);
        Assert.Equal(again.Id, deposit.InvoiceId);
    }

    [Fact]
    public void Issue_SetsNumberAndDueDate_ThenCannotIssueAgain()
    {
        Setup setup = new Setup();
        Invoice invoice = setup.MoveIn();

        invoice.Issue("2026-11-001", MoveInDay);

        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal(new DateOnly(2026, 11, 25), invoice.DueOn); // 5 due days
        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotDraft, () => invoice.Issue("2026-11-002", MoveInDay));
    }

    [Fact]
    public void Void_WithoutReason_Throws()
    {
        Setup setup = new Setup();
        Invoice invoice = setup.MoveIn();
        invoice.Issue("2026-11-001", MoveInDay);

        Assert.Throws<ArgumentException>(() => invoice.Void(" "));
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
    }

    [Fact]
    public void Void_Draft_Throws()
    {
        Setup setup = new Setup();
        Invoice invoice = setup.MoveIn();

        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotIssued, () => invoice.Void("Not needed"));
    }
}
