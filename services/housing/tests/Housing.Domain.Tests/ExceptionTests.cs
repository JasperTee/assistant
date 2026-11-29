namespace Housing.Domain.Tests;

public class ExceptionTests
{
    [Fact]
    public void RoomException_CodeOutsideItsRange_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RoomException(HousingErrorCode.MissingReading, "Wrong kind"));
    }

    [Fact]
    public void InvoiceException_CodeInItsRange_KeepsCodeAndMeters()
    {
        var meterId = Guid.CreateVersion7();

        var error = new InvoiceException(HousingErrorCode.MissingReading, "Needs a reading", [meterId]);

        Assert.Equal(325, (int)error.Code);
        Assert.Equal(meterId, Assert.Single(error.MeterIds));
    }
}
