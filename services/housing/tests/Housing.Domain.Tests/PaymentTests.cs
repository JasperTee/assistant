namespace Housing.Domain.Tests;

// fake people, places and prices only
public class PaymentTests
{
    private const decimal Rent = 3_000_000m;

    private static (Room Room, Lease Lease) LetRoom()
    {
        (Room? room, ChargeType _) = Fake.RentedRoom(Rent);
        Document lease = Fake.Sign(room, new DateOnly(2026, 11, 1), new DateOnly(2027, 10, 31), Rent);
        return (room, (Lease)lease);
    }

    private static Invoice Issued(Room room, Lease lease, int month)
    {
        Invoice invoice = room.CreateInvoice(2026, month);
        invoice.Issue($"2026-{month}-001", new DateOnly(2026, month, 5));
        return invoice;
    }

    [Fact]
    public void Pay_PartThenRest_BalanceGoesToZero()
    {
        (Room? room, Lease? lease) = LetRoom();
        Invoice invoice = Issued(room, lease, 11);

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
        (Room? room, Lease? lease) = LetRoom();
        Invoice invoice = Issued(room, lease, 11);

        Expect.Rule<InvoiceException>(InvoiceException.PaymentOverBalance, () => invoice.Pay(3_500_000m, new DateOnly(2026, 11, 8)));
    }

    [Fact]
    public void Pay_Draft_Throws()
    {
        (Room? room, Lease? lease) = LetRoom();
        Invoice draft = room.CreateInvoice(2026, 11);

        Expect.Rule<InvoiceException>(InvoiceException.InvoiceNotIssued, () => draft.Pay(1_000m, new DateOnly(2026, 11, 8)));
    }

    [Fact]
    public void Overpayment_AppAddsACredit_NextInvoiceIsLower()
    {
        (Room? room, ChargeType? rent) = Fake.RentedRoom(Rent);
        Invoice november = room.CreateInvoice(2026, 11);
        november.Issue("2026-11-001", new DateOnly(2026, 11, 5));
        november.Pay(Rent, new DateOnly(2026, 11, 8));

        // the app asked the owner, then recorded the extra 500k as a credit on the rent
        room.AddCharge(rent.Id, -500_000m, new DateOnly(2026, 11, 8), "paid 500k more than owed");
        Invoice december = room.CreateInvoice(2026, 12);

        Assert.Equal(Rent - 500_000m, december.Total);
    }

    [Fact]
    public void Void_InvoiceWithPayments_Throws()
    {
        (Room? room, Lease? lease) = LetRoom();
        Invoice invoice = Issued(room, lease, 11);
        invoice.Pay(1_000_000m, new DateOnly(2026, 11, 8));

        Expect.Rule<InvoiceException>(InvoiceException.InvoiceHasPayments, () => invoice.Void("Wrong amount"));
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
    }

    [Fact]
    public void ReturnDeposit_AfterDepositPaysDebt_RecordsTheRefund()
    {
        (Room? room, Lease? lease) = LetRoom();
        Invoice november = Issued(room, lease, 11);
        november.Pay(2_000_000m, new DateOnly(2026, 11, 8));
        lease.End(new DateOnly(2026, 11, 30), "The tenant moved out");

        // the app pays the 1,000,000 still owed from the deposit, then gives back the rest
        november.Pay(november.Balance, new DateOnly(2026, 11, 30), fromDeposit: true);
        lease.ReturnDeposit(2_000_000m, new DateOnly(2026, 11, 30));

        Assert.True(november.IsPaid);
        Assert.True(november.Payments[^1].FromDeposit);
        Assert.Equal(2_000_000m, lease.DepositReturn!.Amount);
    }

    [Fact]
    public void ReturnDeposit_LeaseStillActive_Throws()
    {
        (Room _, Lease? lease) = LetRoom();

        Expect.Rule<RoomException>(RoomException.LeaseNotEnded, () => lease.ReturnDeposit(Rent, new DateOnly(2026, 11, 30)));
    }

    [Fact]
    public void ReturnDeposit_Twice_Throws()
    {
        (Room _, Lease? lease) = LetRoom();
        lease.End(new DateOnly(2026, 11, 30), "The tenant moved out");
        lease.ReturnDeposit(Rent, new DateOnly(2026, 11, 30));

        Expect.Rule<RoomException>(RoomException.DepositAlreadyReturned, () => lease.ReturnDeposit(0m, new DateOnly(2026, 12, 1)));
    }
}
