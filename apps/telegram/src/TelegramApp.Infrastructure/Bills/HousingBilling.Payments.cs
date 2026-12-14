using System.Globalization;
using Grpc.Core;
using Housing.Api.Contracts;
using TelegramApp.Application;

namespace TelegramApp.Infrastructure.Bills;

// payments and who owes what (APP-005, part 3): the app chooses the invoices, oldest first; the service records each payment
public sealed partial class HousingBilling
{
    /// <inheritdoc/>
    public async Task<PaymentPlan> PlanPaymentAsync(GivenPayment payment, DateOnly paidOn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);
        string code = payment.Room.Trim();
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return Refused(code, paidOn, new Phrase(FixedWords.BillNoOwner));
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        if (RoomOf(all, code) is not { } room)
        {
            return Refused(code, paidOn, new Phrase(FixedWords.ProblemNoRoom, code));
        }

        if (!decimal.TryParse(payment.Amount.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount)
            || amount == 0)
        {
            return Refused(room.Code, paidOn, new Phrase(FixedWords.ProblemPayment, room.Code, payment.Amount.Trim()));
        }

        // from the tenant: what the tenant owes; back to the tenant: what the owner owes; oldest first
        List<PaymentPart> parts = [];
        decimal left = amount;
        foreach (Invoice invoice in Unpaid(room).Where(invoice => Math.Sign(Number(invoice.Balance)) == Math.Sign(amount)))
        {
            decimal balance = Number(invoice.Balance);
            decimal part = amount > 0 ? Math.Min(left, balance) : Math.Max(left, balance);
            parts.Add(new PaymentPart(invoice.Number, part, balance));
            left -= part;
            if (left == 0)
            {
                break;
            }
        }

        List<Phrase> lines =
        [
            amount > 0
                ? new Phrase(FixedWords.PaymentHeader, room.Code, amount, paidOn)
                : new Phrase(FixedWords.PaymentBackHeader, room.Code, -amount, paidOn),
            .. parts.Select(part => new Phrase(FixedWords.PaymentPart, part.Number, Math.Abs(part.Amount), part.Before - part.Amount)),
        ];
        if (left == 0)
        {
            return new PaymentPlan([], lines, room.Code, paidOn, parts, null);
        }

        // the rest goes on the tab as the charge type the owner names, each time: a credit when the tenant paid more
        Area area = AreaOf(all, room);
        string? type = payment.RestAs?.Trim().ToUpperInvariant();
        if (area.ChargeTypes.FirstOrDefault(item => item.Code == type) is not { } restType)
        {
            string types = string.Join(", ", area.ChargeTypes.Select(item => $"{item.Code} ({item.Name})"));
            Phrase problem = type is null
                ? new Phrase(FixedWords.PaymentRestAsk, room.Code, Math.Abs(left), types)
                : new Phrase(FixedWords.ProblemNoChargeType, room.Code, type);
            return new PaymentPlan([problem], lines, room.Code, paidOn, parts, null);
        }

        lines.Add(new Phrase(FixedWords.PaymentRest, Math.Abs(left), room.Code, restType.Name, -left));
        return new PaymentPlan([], lines, room.Code, paidOn, parts, (restType.Code, -left));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Phrase>> PayAsync(PaymentPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return [new Phrase(FixedWords.BillNoOwner)];
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        Dictionary<string, decimal> now = all.Rooms.SelectMany(room => room.Invoices).Where(invoice => invoice.HasNumber && invoice.Status == InvoiceStatus.Issued)
            .ToDictionary(invoice => invoice.Number, invoice => Number(invoice.Balance), StringComparer.Ordinal);
        if (plan.Parts.Any(part => !now.TryGetValue(part.Number, out decimal balance) || balance != part.Before))
        {
            return [new Phrase(FixedWords.PaymentChanged)];
        }

        Metadata owner = Owner(ownerId);
        List<Phrase> done = [new Phrase(FixedWords.PaymentRecorded), .. plan.Lines.Skip(1)];
        try
        {
            foreach (PaymentPart part in plan.Parts)
            {
                await _invoices.PayAsync(
                    new PayRequest { Number = part.Number, Amount = part.Amount.ToString(CultureInfo.InvariantCulture), PaidOn = Text(plan.PaidOn) }, owner,
                    cancellationToken: cancellationToken);
            }

            if (plan.Rest is { } rest)
            {
                await _rooms.AddChargeAsync(
                    new AddChargeRequest { Room = plan.Room, ChargeType = rest.Type, Amount = rest.Amount.ToString(CultureInfo.InvariantCulture), AddedOn = Text(plan.PaidOn) },
                    owner, cancellationToken: cancellationToken);
            }
        }
        catch (RpcException refused) when (!cancellationToken.IsCancellationRequested)
        {
            // what was recorded before the refusal stays: the owner sees the balances again with "who owes what"
            return [new Phrase(FixedWords.BillRefused, refused.Status.Detail)];
        }

        return done;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Phrase>> UnpaidAsync(bool lateOnly, DateOnly today, CancellationToken cancellationToken)
    {
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return [new Phrase(FixedWords.BillNoOwner)];
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        List<Phrase> lines = [];
        decimal owed = 0;
        foreach (Room room in all.Rooms.OrderBy(room => room.Code, StringComparer.Ordinal))
        {
            foreach (Invoice invoice in Unpaid(room))
            {
                decimal balance = Number(invoice.Balance);
                DateOnly due = Day(invoice.DueOn);
                bool late = balance > 0 && due < today;
                if (lateOnly && !late)
                {
                    continue;
                }

                owed += Math.Max(balance, 0);
                lines.Add(balance < 0 ? new Phrase(FixedWords.OwedBackLine, room.Code, invoice.Number, -balance)
                    : late ? new Phrase(FixedWords.LateLine, room.Code, invoice.Number, balance, today.DayNumber - due.DayNumber)
                    : new Phrase(FixedWords.UnpaidLine, room.Code, invoice.Number, balance, due));
            }
        }

        if (lines.Count == 0)
        {
            return [new Phrase(lateOnly ? FixedWords.NothingLate : FixedWords.NothingUnpaid)];
        }

        if (owed > 0)
        {
            lines.Add(new Phrase(FixedWords.UnpaidTotal, owed));
        }

        return lines;
    }

    // a room's issued invoices not paid in full, oldest first
    private static IEnumerable<Invoice> Unpaid(Room room) =>
        room.Invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued && Number(invoice.Balance) != 0)
            .OrderBy(invoice => invoice.Year).ThenBy(invoice => invoice.Month).ThenBy(invoice => invoice.Number, StringComparer.Ordinal);

    private static PaymentPlan Refused(string room, DateOnly paidOn, Phrase problem) => new PaymentPlan([problem], [], room, paidOn, [], null);
}
