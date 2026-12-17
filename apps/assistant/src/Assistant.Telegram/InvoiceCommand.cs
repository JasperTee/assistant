using Assistant.Application.Housing;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Assistant.Telegram;

/// <summary>Handles private messages after the host authenticates Telegram and resolves the owner's access.</summary>
public sealed class InvoiceCommand
{
    private readonly long _ownerId;
    private readonly InvoiceAccess? _access;
    private readonly ReadInvoice _query;

    public InvoiceCommand(long ownerId, InvoiceAccess? access, ReadInvoice query)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ownerId);
        _ownerId = ownerId;
        _access = access;
        _query = query;
    }

    public async Task<InvoiceReply?> HandleAsync(Update update, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(update);
        if (update.Message is not
            {
                Chat: { Type: ChatType.Private } chat,
                From: { IsBot: false } sender,
                SenderChat: null,
                SenderBusinessBot: null,
                BusinessConnectionId: null,
                ViaBot: null,
                GuestQueryId: null,
                IsFromOffline: false,
                ForwardOrigin: null,
                IsAutomaticForward: false,
                EditDate: null,
                Caption: null,
                Type: MessageType.Text,
                Text: string text,
            } || sender.Id != _ownerId || chat.Id != _ownerId)
        {
            return null;
        }

        string[] parts = text.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts[0] != "/invoice")
        {
            return null;
        }

        if (parts.Length != 2)
        {
            return new InvoiceReply(_ownerId, InvoiceText.Usage);
        }

        InvoiceResult result = await _query.ReadAsync(_access, parts[1], cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        string? reply = InvoiceText.Render(result);
        return reply is null ? null : new InvoiceReply(_ownerId, reply);
    }
}
