namespace Assistant.Tests;

public class ReadInvoiceTests
{
    private readonly RecordingCallInvoker _housing = new RecordingCallInvoker();

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData(RecordingCallInvoker.Number)]
    public async Task Read_NoAccess_DeniedBeforeValidation(string? number)
    {
        ReadInvoice query = new ReadInvoice(new GrpcInvoiceReader(_housing));
        InvoiceAccess?[] denied = [null, new InvoiceAccess(Guid.Empty, true), new InvoiceAccess(Guid.CreateVersion7(), false)];

        foreach (InvoiceAccess? access in denied)
        {
            InvoiceResult result = await query.ReadAsync(access, number, CancellationToken.None);

            Assert.Equal(InvoiceFailure.Denied, Assert.IsType<InvoiceResult.Failed>(result).Reason);
        }

        Assert.Empty(_housing.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    public async Task Read_BlankNumber_NoCall(string? number)
    {
        ReadInvoice query = new ReadInvoice(new GrpcInvoiceReader(_housing));

        InvoiceResult result = await query.ReadAsync(new InvoiceAccess(Guid.CreateVersion7(), true), number, CancellationToken.None);

        Assert.Equal(InvoiceFailure.InvalidInput, Assert.IsType<InvoiceResult.Failed>(result).Reason);
        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task Read_AlreadyCancelled_NoCall()
    {
        ReadInvoice query = new ReadInvoice(new GrpcInvoiceReader(_housing));
        CancellationToken token = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => query.ReadAsync(null, null, token));

        Assert.Empty(_housing.Calls);
    }
}
