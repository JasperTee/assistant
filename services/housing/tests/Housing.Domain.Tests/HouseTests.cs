using Housing.Domain.Models;

namespace Housing.Domain.Tests;

// fake people and numbers only
public class HouseTests
{
    private const decimal Price = 3_500m;
    private static readonly Tenant TenantA = new(Guid.NewGuid(), "Tenant A");
    private static readonly Tenant TenantB = new(Guid.NewGuid(), "Tenant B");

    private static House NewHouse()
    {
        var house = new House(Guid.NewGuid(), "Test house", new Owner(Guid.NewGuid(), "Owner"));
        house.AddRoom("P1", "Room 1");
        house.AddRoom("P2", "Room 2");
        return house;
    }

    [Fact]
    public void CalculateMonthlyElectricity_OneTenantAllMonth_ChargesUsageTimesPrice()
    {
        var house = NewHouse();
        house.MoveIn("P2", TenantA, new DateOnly(2026, 10, 1), 980, 3_000_000m, 3_000_000m);
        house.RecordMonthlyReading("P2", new DateOnly(2026, 11, 30), 1_042);

        var bill = house.CalculateMonthlyElectricity(2026, 11, Price);

        var charge = Assert.Single(bill.Charges);
        Assert.Equal("P2", charge.RoomId);
        Assert.Same(TenantA, charge.Tenant);
        Assert.Equal(62, charge.UsedKwh);
        Assert.Equal(217_000m, charge.AmountVnd);
    }

    [Theory]
    [InlineData(115, 3_500, 402_000)] // 402,500 halfway: goes to the even thousand
    [InlineData(3, 500, 2_000)]       // 1,500 halfway: goes to 2,000
    [InlineData(5, 500, 2_000)]       // 2,500 halfway: goes to 2,000
    [InlineData(1, 3_400, 3_000)]     // 3,400: nearest is 3,000
    [InlineData(1, 3_600, 4_000)]     // 3,600: nearest is 4,000
    [InlineData(0, 3_500, 0)]
    public void Charge_RoundsToNearestThousandHalfToEven(int usedKwh, int pricePerKwhVnd, int expectedVnd)
    {
        Assert.Equal(expectedVnd, ElectricityPricing.Charge(usedKwh, pricePerKwhVnd));
    }

    [Fact]
    public void MoveOut_ChargesLeavingTenantUpToMoveOutReading()
    {
        var house = NewHouse();
        house.MoveIn("P2", TenantA, new DateOnly(2026, 10, 1), 900, 3_000_000m, 3_000_000m);
        house.RecordMonthlyReading("P2", new DateOnly(2026, 10, 31), 980);

        var charge = house.MoveOut("P2", new DateOnly(2026, 11, 15), 1_010, Price);

        Assert.Same(TenantA, charge.Tenant);
        Assert.Equal(30, charge.UsedKwh);
        Assert.Equal(105_000m, charge.AmountVnd);
        Assert.Null(house.Rooms[1].CurrentLease);
        Assert.Equal(new DateOnly(2026, 11, 15), house.Rooms[1].Leases[0].EndOn);
    }

    [Fact]
    public void CalculateMonthlyElectricity_TenantChangesMidMonth_EachPaysOwnReadings()
    {
        var house = NewHouse();
        house.MoveIn("P2", TenantA, new DateOnly(2026, 10, 1), 900, 3_000_000m, 3_000_000m);
        house.RecordMonthlyReading("P2", new DateOnly(2026, 10, 31), 980);
        house.MoveOut("P2", new DateOnly(2026, 11, 15), 1_010, Price);
        house.MoveIn("P2", TenantB, new DateOnly(2026, 11, 15), 1_010, 3_200_000m, 3_200_000m);
        house.RecordMonthlyReading("P2", new DateOnly(2026, 11, 30), 1_042);

        var bill = house.CalculateMonthlyElectricity(2026, 11, Price);

        Assert.Collection(
            bill.Charges,
            first =>
            {
                Assert.Same(TenantA, first.Tenant);
                Assert.Equal(30, first.UsedKwh);
            },
            second =>
            {
                Assert.Same(TenantB, second.Tenant);
                Assert.Equal(32, second.UsedKwh);
                Assert.Equal(112_000m, second.AmountVnd);
            });
    }

    [Fact]
    public void CalculateMonthlyElectricity_EmptyRoomUsedPower_OwnerPays()
    {
        var house = NewHouse();
        house.MoveIn("P1", TenantA, new DateOnly(2026, 10, 1), 1_000, 3_000_000m, 3_000_000m);
        house.MoveOut("P1", new DateOnly(2026, 11, 5), 1_050, Price);
        house.MoveIn("P1", TenantB, new DateOnly(2026, 11, 20), 1_060, 3_000_000m, 3_000_000m);

        var bill = house.CalculateMonthlyElectricity(2026, 11, Price);

        var emptyRoom = Assert.Single(bill.Charges, charge => charge.Tenant is null);
        Assert.Equal(10, emptyRoom.UsedKwh);
        Assert.Equal(175_000m, bill.TenantsTotalVnd); // only Tenant A's 50 kWh
    }

    [Fact]
    public void CalculateMonthlyElectricity_EmptyRoomUsedNothing_NoLine()
    {
        var house = NewHouse();
        house.MoveIn("P1", TenantA, new DateOnly(2026, 10, 1), 1_000, 3_000_000m, 3_000_000m);
        house.MoveOut("P1", new DateOnly(2026, 11, 5), 1_050, Price);
        house.MoveIn("P1", TenantB, new DateOnly(2026, 11, 5), 1_050, 3_000_000m, 3_000_000m);

        var bill = house.CalculateMonthlyElectricity(2026, 11, Price);

        Assert.DoesNotContain(bill.Charges, charge => charge.Tenant is null);
    }

    [Fact]
    public void RecordMonthlyReading_LowerThanLastReading_Throws()
    {
        var house = NewHouse();
        house.MoveIn("P1", TenantA, new DateOnly(2026, 10, 1), 1_000, 3_000_000m, 3_000_000m);

        Assert.Throws<ArgumentException>(() => house.RecordMonthlyReading("P1", new DateOnly(2026, 10, 31), 999));
        Assert.Single(house.Rooms[0].MeterReadings); // nothing was recorded
    }

    [Fact]
    public void RecordMonthlyReading_DatedBeforeLastReading_Throws()
    {
        var house = NewHouse();
        house.MoveIn("P1", TenantA, new DateOnly(2026, 10, 1), 1_000, 3_000_000m, 3_000_000m);

        Assert.Throws<ArgumentException>(() => house.RecordMonthlyReading("P1", new DateOnly(2026, 9, 30), 1_100));
    }

    [Fact]
    public void MoveIn_RoomAlreadyLet_Throws()
    {
        var house = NewHouse();
        house.MoveIn("P1", TenantA, new DateOnly(2026, 10, 1), 1_000, 3_000_000m, 3_000_000m);

        Assert.Throws<InvalidOperationException>(
            () => house.MoveIn("P1", TenantB, new DateOnly(2026, 10, 2), 1_001, 3_000_000m, 3_000_000m));
    }

    [Fact]
    public void MoveOut_EmptyRoom_Throws()
    {
        var house = NewHouse();

        Assert.Throws<InvalidOperationException>(() => house.MoveOut("P1", new DateOnly(2026, 10, 1), 1_000, Price));
    }

    [Fact]
    public void AddRoom_ExistingId_Throws()
    {
        var house = NewHouse();

        Assert.Throws<InvalidOperationException>(() => house.AddRoom("P1", "Another room"));
    }

    [Fact]
    public void RecordMonthlyReading_UnknownRoom_Throws()
    {
        var house = NewHouse();

        Assert.Throws<KeyNotFoundException>(() => house.RecordMonthlyReading("P9", new DateOnly(2026, 10, 1), 1));
    }
}
