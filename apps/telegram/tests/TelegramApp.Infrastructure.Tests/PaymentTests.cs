using System.Globalization;
using Housing.Api.Contracts;
using TelegramApp.Application;
using TelegramApp.Infrastructure.Bills;

namespace TelegramApp.Infrastructure.Tests;

// payments and who owes what (APP-005, part 3); fake rooms and numbers only
public sealed class PaymentTests
{
    private static readonly DateOnly Today = new DateOnly(2026, 12, 14);

    private readonly FakeHousingService _housing = new FakeHousingService(Saved());
    private readonly HousingBilling _billing;

    public PaymentTests() => _billing = new HousingBilling(_housing, new FakeOwner { Id = Guid.CreateVersion7() });

    // AT1: P3 owes the rest of November, made again after a void so its number is newer, and all of December; the owner owes P1 its
    // deposit back; P2 paid everything; P4 owes December and is owed something back on November
    private static Everything Saved() => new Everything
    {
        Owner = new Person(),
        Areas =
        {
            new Area
            {
                Code = "AT1",
                ChargeTypes =
                {
                    new ChargeType { Code = "RENT", Name = "Rent", Method = ChargeMethod.PerRoom },
                    new ChargeType { Code = "PENALTY", Name = "Penalty", Method = ChargeMethod.Manual },
                },
            },
        },
        Rooms =
        {
            new Room { Code = "AT1_P1", Invoices = { Issued("2026-11-002", 11, "-2720000", "2026-12-09") } },
            new Room { Code = "AT1_P2", Invoices = { Issued("2026-11-001", 11, "0", "2026-11-10") } },
            new Room
            {
                Code = "AT1_P3",
                Invoices =
                {
                    Issued("2026-12-003", 12, "2800000", "2026-12-15"),
                    new Invoice { Number = "2026-12-001", Year = 2026, Month = 12, Status = InvoiceStatus.Voided, Balance = "500", DueOn = "2026-12-10" },
                    Issued("2026-12-007", 11, "1000000", "2026-11-10"),
                    new Invoice { Year = 2027, Month = 1, Status = InvoiceStatus.Draft, Balance = "100" },
                },
            },
            new Room { Code = "AT1_P4", Invoices = { Issued("2026-11-004", 11, "-300000", "2026-11-10"), Issued("2026-12-004", 12, "500000", "2026-12-20") } },
        },
    };

    private static Invoice Issued(string number, int month, string balance, string due) =>
        new Invoice { Number = number, Year = 2026, Month = month, Status = InvoiceStatus.Issued, Balance = balance, DueOn = due };

    private static List<string> English(IEnumerable<Phrase> phrases) =>
        phrases.Select(phrase => string.Format(CultureInfo.InvariantCulture, phrase.English, [.. phrase.Values])).ToList();

    private Task<PaymentPlan> PlanAsync(string room, string amount, string? restAs = null) =>
        _billing.PlanPaymentAsync(new GivenPayment(room, amount, restAs), Today, CancellationToken.None);

    [Fact]
    public async Task Plan_LessThanOwed_TheOldestInvoiceFirst()
    {
        PaymentPlan plan = await PlanAsync(" at1_p3 ", "2000000");

        Assert.Empty(plan.Problems);
        Assert.Equal([new PaymentPart("2026-12-007", 1000000, 1000000), new PaymentPart("2026-12-003", 1000000, 2800000)], plan.Parts);
        Assert.Equal(
            ["AT1_P3 paid 2000000 on 12/14/2026:", "Invoice 2026-12-007: 1000000; balance after it: 0", "Invoice 2026-12-003: 1000000; balance after it: 1800000"],
            English(plan.Lines));
        Assert.Equal(("AT1_P3", Today), (plan.Room, plan.PaidOn));
        Assert.Null(plan.Rest);
    }

    [Fact]
    public async Task Plan_LessThanTheOldest_OnlyThatOne()
    {
        PaymentPlan plan = await PlanAsync("AT1_P3", "500000");

        Assert.Equal([new PaymentPart("2026-12-007", 500000, 1000000)], plan.Parts);
    }

    [Fact]
    public async Task Plan_ARoomOwingAndOwedBack_OnlyWhatItOwes()
    {
        PaymentPlan plan = await PlanAsync("AT1_P4", "500000");

        Assert.Equal([new PaymentPart("2026-12-004", 500000, 500000)], plan.Parts);
        Assert.Empty(plan.Problems);
    }

    [Fact]
    public async Task Plan_PartPaidBack_TheRestStillOwedBack()
    {
        PaymentPlan plan = await PlanAsync("AT1_P1", "-1000000");

        Assert.Equal([new PaymentPart("2026-11-002", -1000000, -2720000)], plan.Parts);
        Assert.Equal("Invoice 2026-11-002: 1000000; balance after it: -1720000", English(plan.Lines)[1]);
    }

    [Fact]
    public async Task Plan_MoreThanOwedWithoutAChargeType_TheOwnerIsAskedWhichOne()
    {
        PaymentPlan plan = await PlanAsync("AT1_P3", "4000000");

        Assert.Equal(["AT1_P3 gets 200000 more than its invoices. Tell me which charge type to put it on the tab as: RENT (Rent), PENALTY (Penalty)."],
            English(plan.Problems));
        Assert.Equal(2, plan.Parts.Count);
    }

    [Theory]
    [InlineData("rent", null)]
    [InlineData("WATER", "The area of AT1_P3 has no charge type WATER.")]
    public async Task Plan_MoreThanOwedWithAChargeType_TheRestACreditOnTheTab(string restAs, string? problem)
    {
        PaymentPlan plan = await PlanAsync("AT1_P3", "4000000", restAs);

        if (problem is null)
        {
            Assert.Empty(plan.Problems);
            Assert.Equal(("RENT", -200000m), plan.Rest);
            Assert.Equal("200000 beyond the invoices goes on the tab of AT1_P3 as Rent: -200000, for its next invoice.", English(plan.Lines)[^1]);
        }
        else
        {
            Assert.Equal([problem], English(plan.Problems));
            Assert.Null(plan.Rest);
        }
    }

    [Fact]
    public async Task Plan_NothingOwed_TheWholeAmountAsked()
    {
        PaymentPlan plan = await PlanAsync("AT1_P2", "500000");

        Assert.Empty(plan.Parts);
        Assert.Equal(["AT1_P2 paid 500000 on 12/14/2026:"], English(plan.Lines));
        Assert.StartsWith("AT1_P2 gets 500000 more than its invoices.", English(plan.Problems)[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plan_PaidBackToTheTenant_WhatTheOwnerOwes()
    {
        PaymentPlan plan = await PlanAsync("AT1_P1", "-2720000");

        Assert.Empty(plan.Problems);
        Assert.Equal([new PaymentPart("2026-11-002", -2720000, -2720000)], plan.Parts);
        Assert.Equal(["Paid back to AT1_P1: 2720000 on 12/14/2026:", "Invoice 2026-11-002: 2720000; balance after it: 0"], English(plan.Lines));
    }

    [Theory]
    [InlineData("AT1_P3", "2,000,000", "AT1_P3: a payment of 2,000,000 cannot be recorded; send it in digits.")]
    [InlineData("AT1_P3", "0", "AT1_P3: a payment of 0 cannot be recorded; send it in digits.")]
    [InlineData("AT1_P9", "100", "There is no room AT1_P9 in use.")]
    public async Task Plan_ThatCannotBeRead_AProblemAndNothingPlanned(string room, string amount, string problem)
    {
        PaymentPlan plan = await PlanAsync(room, amount);

        Assert.Equal([problem], English(plan.Problems));
        Assert.Empty(plan.Parts);
    }

    [Fact]
    public async Task Pay_AsPlanned_EachInvoicePaidAndTheRestOnTheTab()
    {
        PaymentPlan plan = await PlanAsync("AT1_P3", "4000000", "RENT");

        IReadOnlyList<Phrase> done = await _billing.PayAsync(plan, CancellationToken.None);

        Assert.Equal([("2026-12-007", "1000000", "2026-12-14"), ("2026-12-003", "2800000", "2026-12-14")],
            _housing.Requests<PayRequest>("Pay").Select(request => (request.Number, request.Amount, request.PaidOn)));
        AddChargeRequest rest = _housing.Request<AddChargeRequest>("AddCharge");
        Assert.Equal(("AT1_P3", "RENT", "-200000", "2026-12-14"), (rest.Room, rest.ChargeType, rest.Amount, rest.AddedOn));
        Assert.Equal("Recorded.", English(done)[0]);
        Assert.Equal(English(plan.Lines).Skip(1), English(done).Skip(1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pay_ABalanceChangedOrTheInvoiceGone_NothingRecorded(bool gone)
    {
        PaymentPlan plan = await PlanAsync("AT1_P3", "2000000");
        Invoice december = _housing.All.Rooms[2].Invoices[0];
        if (gone)
        {
            december.Status = InvoiceStatus.Voided;
        }
        else
        {
            december.Balance = "2900000";
        }

        IReadOnlyList<Phrase> done = await _billing.PayAsync(plan, CancellationToken.None);

        Assert.Equal([FixedWords.PaymentChanged], English(done));
        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task Pay_TheServiceRefuses_ItsReason()
    {
        _housing.Refusals["Pay"] = "Only an issued invoice can be paid.";

        IReadOnlyList<Phrase> done = await _billing.PayAsync(await PlanAsync("AT1_P3", "100"), CancellationToken.None);

        Assert.Equal(["The housing service refused, so nothing more was saved. Its reason, in English: Only an issued invoice can be paid."], English(done));
    }

    [Theory]
    [InlineData(false, new[]
    {
        "AT1_P1: invoice 2026-11-002, 2720000 to give back", "AT1_P3: invoice 2026-12-007, 1000000 owed, 34 day(s) late",
        "AT1_P3: invoice 2026-12-003, 2800000 owed, due on 12/15/2026", "AT1_P4: invoice 2026-11-004, 300000 to give back",
        "AT1_P4: invoice 2026-12-004, 500000 owed, due on 12/20/2026", "Owed in all: 4300000",
    })]
    [InlineData(true, new[] { "AT1_P3: invoice 2026-12-007, 1000000 owed, 34 day(s) late", "Owed in all: 1000000" })]
    public async Task Unpaid_EveryInvoiceNotPaidInFull_OrOnlyTheLateOnes(bool lateOnly, string[] expected)
    {
        IReadOnlyList<Phrase> unpaid = await _billing.UnpaidAsync(lateOnly, Today, CancellationToken.None);

        Assert.Equal(expected, English(unpaid));
    }

    [Theory]
    [InlineData(false, FixedWords.NothingUnpaid)]
    [InlineData(true, FixedWords.NothingLate)]
    public async Task Unpaid_NothingOwed_OneLine(bool lateOnly, string expected)
    {
        _housing.All.Rooms.RemoveAt(3);
        _housing.All.Rooms.RemoveAt(2);
        _housing.All.Rooms.RemoveAt(0);

        Assert.Equal([expected], English(await _billing.UnpaidAsync(lateOnly, Today, CancellationToken.None)));
    }
}
