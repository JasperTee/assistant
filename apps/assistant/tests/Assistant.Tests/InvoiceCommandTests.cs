using Assistant.Telegram;
using Grpc.Core;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Assistant.Tests;

public class InvoiceCommandTests
{
    private const long OwnerId = 5100000001;
    private const string Command = "/invoice " + RecordingCallInvoker.Number;
    private readonly RecordingCallInvoker _housing = new RecordingCallInvoker();
    private readonly InvoiceAccess _access = new InvoiceAccess(Guid.CreateVersion7(), true);

    private InvoiceCommand CreateCommand(long ownerId, InvoiceAccess? access) =>
        new InvoiceCommand(ownerId, access, new ReadInvoice(new GrpcInvoiceReader(_housing)));

    private static Message PrivateMessage(string text = Command) => new Message
    {
        Chat = new Chat { Id = OwnerId, Type = ChatType.Private },
        From = new User { Id = OwnerId, FirstName = "Owner" },
        Text = text,
    };

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_InvalidOwner_RejectsConfiguration(long ownerId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateCommand(ownerId, _access));
    }

    [Fact]
    public async Task Handle_TrustedOwners_UsesOnlyTheMatchingBindingAndChat()
    {
        using CancellationTokenSource source = new CancellationTokenSource();
        const string Number = "2026-12-000000000123456789";
        _housing.Reply.Number = Number;

        foreach (long ownerId in new[] { OwnerId, OwnerId + 1 })
        {
            InvoiceAccess access = new InvoiceAccess(Guid.CreateVersion7(), true);
            InvoiceCommand command = CreateCommand(ownerId, access);
            Message message = PrivateMessage($"  /invoice\t  {Number} \n");
            message.Chat.Id = ownerId;
            message.From!.Id = ownerId;

            InvoiceReply? reply = await command.HandleAsync(new Update { Message = message }, source.Token);

            Assert.NotNull(reply);
            Assert.Equal(ownerId, reply.ChatId);
            (Housing.Api.Contracts.GetInvoiceRequest request, CallOptions options) = Assert.Single(_housing.Calls);
            Assert.Equal(Number, request.Number);
            Assert.Equal(source.Token, options.CancellationToken);
            Metadata.Entry header = Assert.Single(options.Headers!);
            Assert.Equal("owner-id", header.Key);
            Assert.Equal(access.HousingOwnerId.ToString("D"), header.Value);
            _housing.Calls.Clear();
        }
    }

    [Fact]
    public async Task Handle_ChatChangesDuringDispatch_ReplyStaysWithVerifiedOwner()
    {
        Message message = PrivateMessage();
        InvoiceCommand command = CreateCommand(OwnerId, _access);
        _housing.OnDispatch = () => message.Chat.Id++;

        InvoiceReply? reply = await command.HandleAsync(new Update { Message = message }, CancellationToken.None);

        Assert.NotNull(reply);
        Assert.Equal(OwnerId, reply.ChatId);
    }

    [Fact]
    public async Task Handle_UnsupportedUpdate_IgnoresWithoutCallingHousing()
    {
        InvoiceCommand command = CreateCommand(OwnerId, _access);
        Update[] updates =
        [
            new Update(),
            new Update { ChannelPost = PrivateMessage() },
            new Update { EditedMessage = PrivateMessage() },
            new Update { BusinessMessage = PrivateMessage() },
            new Update { CallbackQuery = new CallbackQuery { Message = PrivateMessage(), Data = Command } },
        ];

        foreach (Update update in updates)
        {
            Assert.Null(await command.HandleAsync(update, CancellationToken.None));
        }

        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task Handle_IndirectOrUntrustedMessage_IgnoresWithoutCallingHousing()
    {
        InvoiceCommand command = CreateCommand(OwnerId, _access);
        Action<Message>[] changes =
        [
            message => message.Chat.Id++,
            message => message.Chat.Type = ChatType.Group,
            message => message.Chat.Type = ChatType.Supergroup,
            message => message.Chat.Type = ChatType.Channel,
            message => message.From!.Id++,
            message => message.From!.IsBot = true,
            message => message.From = null,
            message => message.SenderChat = message.Chat,
            message => message.ViaBot = new User { IsBot = true, FirstName = "Bot" },
            message => message.SenderBusinessBot = new User { IsBot = true, FirstName = "Bot" },
            message => message.BusinessConnectionId = "connection",
            message => message.GuestQueryId = "guest",
            message => message.IsFromOffline = true,
            message => message.EditDate = DateTime.UnixEpoch,
            message => message.ForwardOrigin = new MessageOriginHiddenUser { SenderUserName = "Sender" },
            message => message.IsAutomaticForward = true,
            message => { message.Caption = message.Text; message.Text = null; },
        ];

        foreach (Action<Message> change in changes)
        {
            Message message = PrivateMessage();
            change(message);

            Assert.Null(await command.HandleAsync(new Update { Message = message }, CancellationToken.None));
        }

        Assert.Empty(_housing.Calls);
    }

    [Fact]
    public async Task Handle_AccessDenied_SilentWithoutCallingHousing()
    {
        InvoiceAccess?[] bindings = [null, new InvoiceAccess(Guid.Empty, true), _access with { CanReadInvoices = false }];
        foreach (InvoiceAccess? binding in bindings)
        {
            InvoiceCommand command = CreateCommand(OwnerId, binding);

            Assert.Null(await command.HandleAsync(new Update { Message = PrivateMessage() }, CancellationToken.None));
        }

        Assert.Empty(_housing.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \t ")]
    [InlineData("/Invoice 2026-12-001")]
    [InlineData("/invoice@bot 2026-12-001")]
    [InlineData("/invoices 2026-12-001")]
    [InlineData("please /invoice 2026-12-001")]
    [InlineData("/invoice\u200b 2026-12-001")]
    public async Task Handle_UnrelatedText_NoReplyOrQuery(string text)
    {
        InvoiceCommand command = CreateCommand(OwnerId, _access);

        Assert.Null(await command.HandleAsync(new Update { Message = PrivateMessage(text) }, CancellationToken.None));
        Assert.Empty(_housing.Calls);
    }

    [Theory]
    [InlineData("/invoice")]
    [InlineData(" /invoice  \n")]
    [InlineData(Command + " owner-id=other")]
    [InlineData(Command + "\n/invoice 2026-12-002")]
    public async Task Handle_WrongArgumentCount_UsageOnly(string text)
    {
        InvoiceCommand command = CreateCommand(OwnerId, _access);

        InvoiceReply? reply = await command.HandleAsync(new Update { Message = PrivateMessage(text) }, CancellationToken.None);

        Assert.Equal(new InvoiceReply(OwnerId, "Use /invoice followed by one invoice number."), reply);
        Assert.Empty(_housing.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_CancellationBeforeOrDuringDispatch_PropagatesWithoutReply(bool before)
    {
        using CancellationTokenSource source = new CancellationTokenSource();
        InvoiceCommand command = CreateCommand(OwnerId, _access);
        if (before)
        {
            source.Cancel();
        }
        else
        {
            _housing.OnDispatch = source.Cancel;
        }

        OperationCanceledException error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => command.HandleAsync(new Update { Message = PrivateMessage() }, source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(before ? 0 : 1, _housing.Calls.Count);
    }
}
