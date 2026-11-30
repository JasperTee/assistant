namespace Housing.Domain.Tests;

// fake places and prices only
public class ExemptionTests
{
    private static Area NewArea() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, 5);

    [Fact]
    public void Exempt_FullThenRemoved()
    {
        Area area = NewArea();
        ChargeType internet = area.AddChargeType("Internet", ChargeMethod.PerRoom, 100_000m);
        Room room = area.AddRoom("Room 1");

        room.Exempt(internet.Id, 100m);
        Assert.Equal(100m, room.Exemptions[internet.Id]);

        room.Exempt(internet.Id, 0m);
        Assert.Empty(room.Exemptions);
    }

    [Fact]
    public void Exempt_Over100Percent_Throws()
    {
        Area area = NewArea();
        ChargeType internet = area.AddChargeType("Internet", ChargeMethod.PerRoom, 100_000m);

        Assert.Throws<ArgumentOutOfRangeException>(() => area.AddRoom("Room 1").Exempt(internet.Id, 101m));
    }

    [Fact]
    public void Exempt_FeeOfAnotherArea_Throws()
    {
        ChargeType otherItem = NewArea().AddChargeType("Internet", ChargeMethod.PerRoom, 100_000m);

        Expect.Rule<InvoiceException>(InvoiceException.ChargeTypeNotFound, () => NewArea().AddRoom("Room 1").Exempt(otherItem.Id, 50m));
    }
}
