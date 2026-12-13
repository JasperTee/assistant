namespace Housing.Domain.Tests;

// fake places and prices only
public class PaymentTests
{
    private const decimal Rent = 3_000_000m;
    private static readonly DateOnly Nov5 = new DateOnly(2026, 11, 5);

    private static Invoice Issued(Room room, int month)
    {
        Invoice invoice = room.CreateInvoice(2026, month);
        invoice.Issue($"2026-{month}-001", new DateOnly(2026, month, 5));
        return invoice;
    }

    // the November period paid with the deposit, then a final invoice for the same period: a repair, and the deposit given back
    private static Invoice FinalInvoiceGivingTheDepositBack()
    {
        (Room room, ChargeType _, ChargeType deposit) = Fake.RentedRoom(Rent);
        room.AddCharge(deposit.Id, Rent, Nov5);
        Invoice november = Issued(room, 11);
        november.Pay(november.Balance, Nov5);
        room.AddCharge(deposit.Id, -Rent, new DateOnly(2026, 12, 4), "given back at move-out");
        Charge repair = room.AddCharge(deposit.Id, 300_000m, new DateOnly(2026, 12, 4), "broken tap, kept from the deposit");
        Invoice final = room.CreateInvoice(2026, 11);
        final.Issue("2026-11-002", new DateOnly(2026, 12, 4));
        Assert.Equal(300_000m, repair.Amount);
        return final;
    }

    [Fact]
    public void Pay_PartThenRest_BalanceGoesToZero()
    {
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom(Rent);
        Invoice invoice = Issued(room, 11);

        invoice.Pay(2_000_000m, new DateOnly(2026, 11, 8));
        Assert.Equal(1_000_000m, invoice.Balance);
        Assert.False(invoice.IsPaid);

        invoice.Pay(1_000_000m, new DateOnly(2026, 11, 15));
        Assert.True(invoice.IsPaid);
        Assert.Equal(0m, room.Owed);
    }

    [Fact]
    public void Pay_MoreThanBalance_Throws()
    {
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom(Rent);
        Invoice invoice = Issued(room, 11);

        Expect.Rule<InvoiceException>(InvoiceException.PaymentOverBalance, () => invoice.Pay(3_500_000m, new DateOnly(2026, 11, 8)));
    }

    [Fact]
    public void Pay_Draft_Throws()
    {
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom(Rent);
        Invoice draft = room.CreateInvoice(2026, 11);

        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotIssued, () => draft.Pay(1_000m, new DateOnly(2026, 11, 8)));
    }

    [Fact]
    public void Overpayment_AppAddsACredit_NextInvoiceIsLower()
    {
        (Room room, ChargeType rent, ChargeType _) = Fake.RentedRoom(Rent);
        Invoice november = Issued(room, 11);
        november.Pay(Rent, new DateOnly(2026, 11, 8));

        // the app asked the owner, then recorded the extra 500k as a credit on the rent
        room.AddCharge(rent.Id, -500_000m, new DateOnly(2026, 11, 8), "paid 500k more than owed");
        Invoice december = room.CreateInvoice(2026, 12);

        Assert.Equal(Rent - 500_000m, december.Total);
    }

    [Fact]
    public void Void_InvoiceWithPayments_Throws()
    {
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom(Rent);
        Invoice invoice = Issued(room, 11);
        invoice.Pay(1_000_000m, new DateOnly(2026, 11, 8));

        Expect.Rule<InvoiceException>(InvoiceException.InvoiceHasPayments, () => invoice.Void("Wrong amount"));
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
    }

    [Fact]
    public void Pay_FinalInvoiceGivingTheDepositBack_OwnerPaysTheTenantBack()
    {
        Invoice final = FinalInvoiceGivingTheDepositBack();
        Assert.Equal(-2_700_000m, final.Total);   // 300,000 repair - 3,000,000 deposit

        Payment back = final.Pay(-2_700_000m, new DateOnly(2026, 12, 5));

        Assert.Equal(-2_700_000m, back.Amount);
        Assert.True(final.IsPaid);
    }

    [Fact]
    public void Pay_TheWrongWay_Throws()
    {
        Invoice final = FinalInvoiceGivingTheDepositBack();
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom(Rent);
        Invoice owed = Issued(room, 11);

        Expect.Rule<InvoiceException>(InvoiceException.PaymentOverBalance, () => final.Pay(100_000m, new DateOnly(2026, 12, 5)));
        Expect.Rule<InvoiceException>(InvoiceException.PaymentOverBalance, () => owed.Pay(-100_000m, new DateOnly(2026, 12, 5)));
    }

    [Fact]
    public void Pay_BackMoreThanTheTenantIsOwed_Throws()
    {
        Invoice final = FinalInvoiceGivingTheDepositBack();

        Expect.Rule<InvoiceException>(InvoiceException.PaymentOverBalance, () => final.Pay(-3_000_000m, new DateOnly(2026, 12, 5)));
    }

    [Fact]
    public void WriteNote_AfterIssueAndVoid_KeptAndReplaced()
    {
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom(Rent);
        Invoice invoice = Issued(room, 11);

        invoice.WriteNote("Paid in cash to the owner's sister");
        invoice.Void("Wrong rent");
        invoice.WriteNote(" Deposit sent back by bank transfer on 5/1 ");

        Assert.Equal("Deposit sent back by bank transfer on 5/1", invoice.Note);
        invoice.WriteNote(" ");
        Assert.Null(invoice.Note);
    }

    [Fact]
    public void RecordImage_OnlyAnIssuedInvoice_KeptAndReplaced()
    {
        (Room room, ChargeType _, ChargeType _) = Fake.RentedRoom(Rent);
        Invoice draft = room.CreateInvoice(2026, 11);
        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotIssued, () => draft.RecordImage("2026-11-001.png", "2026-11"));
        draft.Issue("2026-11-001", Nov5);

        draft.RecordImage("old.png", "2026-11");
        draft.RecordImage(" 2026-11-001.png ", " 2026-11 ");

        Assert.Equal(("2026-11-001.png", "2026-11"), (draft.ImageFileName, draft.ImagePath));
        Assert.Throws<ArgumentException>(() => draft.RecordImage(" ", "2026-11"));
        draft.Void("Wrong rent");
        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotIssued, () => draft.RecordImage("2026-11-001.png", "2026-11"));
    }
}
