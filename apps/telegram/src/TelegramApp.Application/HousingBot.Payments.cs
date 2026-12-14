using System.Text.Json;

namespace TelegramApp.Application;

// payments read back under a Record button, and who owes what (APP-005, part 3)
public sealed partial class HousingBot
{
    private const string PayPrefix = "pay:";

    private static readonly LlmCommand RecordPayment = new LlmCommand(
        "record_payment",
        "Work out a payment a tenant made, or money the owner paid back to a tenant, and read it back with a button to record it.",
        """
        {"properties":{
          "room":{"type":"string","description":"The room's full code from the rooms list."},
          "amount":{"type":"string","description":"The amount in digits only, such as 2000000 for 2 million; negative when the owner paid money back to the tenant."},
          "paid_on":{"type":"string","description":"The day it was paid as yyyy-mm-dd, only when the owner names one."}},
         "required":["room","amount"]}
        """);

    private static readonly LlmCommand PutRestAs = new LlmCommand(
        "put_rest_as",
        "Only right after the app asked which charge type the rest of a payment goes on the tab as: the charge type the owner chose.",
        """
        {"properties":{
          "charge_type":{"type":"string","description":"The charge type code from the rooms list, such as RENT."}},
         "required":["charge_type"]}
        """);

    private static readonly LlmCommand ShowUnpaid = new LlmCommand(
        "show_unpaid",
        "Show who owes what: every invoice not paid in full, or only those past their due day.",
        """
        {"properties":{
          "late_only":{"type":"boolean","description":"True when the owner asks only who is late."}}}
        """);

    // the payment read back under the last button
    private PaymentPlan? _offeredPayment;

    // a payment whose rest waits for the owner to name its charge type: the bot keeps it, the LLM only names the type
    private (GivenPayment Payment, DateOnly PaidOn)? _restAsked;

    // a command about payments, or null for another one
    private async Task<(string Text, (string Label, string Data)? Button)?> PaymentAsync(LlmReply answer, CancellationToken cancellationToken)
    {
        if (answer.Command == RecordPayment.Name && Field(answer.Input, "room") is { } room && Field(answer.Input, "amount") is { } amount
            && ReadOn(Field(answer.Input, "paid_on")) is { } paidOn)
        {
            memory.Remember("App", RecordPayment.Name);
            return await PlanAsync(new GivenPayment(room, amount), paidOn, cancellationToken);
        }

        if (answer.Command == PutRestAs.Name && Field(answer.Input, "charge_type") is { } type)
        {
            memory.Remember("App", PutRestAs.Name);
            return _restAsked is { } asked
                ? await PlanAsync(asked.Payment with { RestAs = type }, asked.PaidOn, cancellationToken)
                : (await words.SayAsync(FixedWords.PaymentOld, cancellationToken), null);
        }

        if (answer.Command == ShowUnpaid.Name)
        {
            memory.Remember("App", ShowUnpaid.Name);
            bool lateOnly = answer.Input is { ValueKind: JsonValueKind.Object } input && input.TryGetProperty("late_only", out JsonElement late)
                && late.ValueKind == JsonValueKind.True;
            IReadOnlyList<Phrase> unpaid = await billing.UnpaidAsync(lateOnly, Today(), cancellationToken);
            return (string.Join('\n', await ListAsync(unpaid, cancellationToken)), null);
        }

        return null;
    }

    private async Task<(string Text, (string Label, string Data)? Button)> PlanAsync(GivenPayment payment, DateOnly paidOn, CancellationToken cancellationToken)
    {
        PaymentPlan plan = await billing.PlanPaymentAsync(payment, paidOn, cancellationToken);
        _restAsked = plan.Problems.Any(problem => problem.English == FixedWords.PaymentRestAsk) ? (payment, paidOn) : null;
        if (_restAsked is not null)
        {
            memory.Remember("App", "asked which charge type the rest of the payment goes on the tab as");
        }

        return await ShowAsync(plan, cancellationToken);
    }

    private async Task<(string Text, (string Label, string Data)? Button)> ShowAsync(PaymentPlan plan, CancellationToken cancellationToken)
    {
        List<string> lines = [];
        if (plan.Lines.Count > 0)
        {
            lines.Add(await words.SayAsync(plan.Lines[0], cancellationToken));
            lines.AddRange(await ListAsync(plan.Lines.Skip(1), cancellationToken));
        }

        foreach (Phrase problem in plan.Problems)
        {
            lines.Add(await words.SayAsync(problem, cancellationToken));
        }

        if (plan.Problems.Count > 0)
        {
            return (string.Join('\n', lines), null);
        }

        lines.Add(await words.SayAsync(FixedWords.PaymentAsk, cancellationToken));
        _offeredPayment = plan;
        return (string.Join('\n', lines), (FixedWords.Record, $"{PayPrefix}{++_offerNumber}"));
    }

    private async Task<string> PayAsync(string pressed, CancellationToken cancellationToken)
    {
        if (_offeredPayment is not { } plan || pressed != $"{PayPrefix}{_offerNumber}")
        {
            return await words.SayAsync(FixedWords.PaymentOld, cancellationToken);
        }

        _offeredPayment = null;
        IReadOnlyList<Phrase> done = await billing.PayAsync(plan, cancellationToken);
        List<string> lines = [await words.SayAsync(done[0], cancellationToken), .. await ListAsync(done.Skip(1), cancellationToken)];
        return string.Join('\n', lines);
    }
}
