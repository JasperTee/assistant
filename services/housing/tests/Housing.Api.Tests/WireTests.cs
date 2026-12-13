using Housing.Api.Wire;

namespace Housing.Api.Tests;

public class WireTests
{
    [Fact]
    public void Enums_EveryDomainValue_HasTheSameContractValueAndBack()
    {
        AssertSame<Housing.Domain.Billing.Enums.ChargeMethod, ChargeMethod>();
        AssertSame<Housing.Domain.Billing.Enums.ChargeStatus, ChargeStatus>();
        AssertSame<Housing.Domain.Billing.Enums.InvoiceStatus, InvoiceStatus>();
        AssertSame<Housing.Domain.People.Enums.ContactKind, ContactKind>();
        AssertSame<Housing.Domain.People.Enums.LocationKind, LocationKind>();
    }

    [Fact]
    public void UnsetEnum_IsAnArgumentMistake()
    {
        ArgumentException mistake = Assert.Throws<ArgumentException>(() => ChargeMethod.Unspecified.Same<Housing.Domain.Billing.Enums.ChargeMethod>("method"));

        Assert.Equal("method", mistake.ParamName);
    }

    [Theory]
    [InlineData("1500000", 1_500_000)]
    [InlineData("-3500.5", -3_500.5)]
    public void Amount_PlainNumber_IsRead(string text, decimal expected) => Assert.Equal(expected, text.Amount("amount"));

    [Theory]
    [InlineData("1,500,000")]
    [InlineData("1.500.000")]
    [InlineData("")]
    public void Amount_WithSeparatorsOrEmpty_IsAMistake(string text) => Assert.Throws<ArgumentException>(() => text.Amount("amount"));

    [Fact]
    public void Amount_IsWrittenWithoutTrailingZeros() => Assert.Equal(("280000", "-3500.5"), ((80m * 3500.0m).Text(), (-3500.50m).Text()));

    [Fact]
    public void Day_OnlyTheIsoForm_IsRead()
    {
        Assert.Equal(new DateOnly(2026, 12, 5), "2026-12-05".Day("read_on"));
        Assert.Throws<ArgumentException>(() => "05/12/2026".Day("read_on"));
    }

    [Fact]
    public void Purge_TheFilesAndTheInvoiceImages_BothSent()
    {
        Contracts.PurgeResult message = new Housing.Application.Workflows.Purge(1, 0, 0, 0, 0, ["/data/docs/lease.pdf"], ["2026-11/2026-11-001.png"]).ToMessage();

        Assert.Equal(["/data/docs/lease.pdf"], message.Files);
        Assert.Equal(["2026-11/2026-11-001.png"], message.InvoiceImages);
    }

    private static void AssertSame<TDomain, TContract>()
        where TDomain : struct, Enum
        where TContract : struct, Enum
    {
        foreach (TDomain value in Enum.GetValues<TDomain>())
        {
            TContract contract = value.Same<TContract>();
            Assert.Equal(value, contract.Same<TDomain>("value"));
        }
    }
}
