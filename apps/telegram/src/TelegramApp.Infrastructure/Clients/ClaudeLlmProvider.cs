using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;

namespace TelegramApp.Infrastructure.Clients;

/// <summary>Claude, by the official library (ADR-06, ADR-58).</summary>
/// <param name="apiKey">The API key; a secret.</param>
/// <param name="http">The HTTP client.</param>
public sealed class ClaudeLlmProvider(string apiKey, HttpClient http) : ILlmProvider, IDisposable
{
    // the model and its prices for a million tokens go together: change them together
    private const string Model = "claude-opus-5-5";
    private const decimal InputPrice = 4m;
    private const decimal OutputPrice = 20m;
    private const decimal CacheReadPrice = 0.20m;
    private const decimal CacheWritePrice = 5m;

    // thinking counts too; the answers are a few sentences
    private const int MostTokens = 4096;

    private static readonly JsonElement Text = JsonSerializer.SerializeToElement(new { type = "string" });
    private static readonly JsonElement Language = JsonSerializer.SerializeToElement(new
    {
        type = "string",
        description = "The language of the answer, as a tag such as fr.",
    });

    // every answer says its language: words come as this object, a command takes the language as its input
    private static readonly JsonOutputFormat Words = new JsonOutputFormat
    {
        Schema = new Dictionary<string, JsonElement>
        {
            ["type"] = JsonSerializer.SerializeToElement("object"),
            ["properties"] = JsonSerializer.SerializeToElement(new { language = Language, text = Text }),
            ["required"] = JsonSerializer.SerializeToElement(new[] { "language", "text" }),
            ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
        },
    };


    private readonly AnthropicClient _claude = new AnthropicClient
    {
        ApiKey = apiKey,
        HttpClient = http,
        Timeout = TimeSpan.FromMinutes(1),
        MaxRetries = 1,
    };

    /// <inheritdoc/>
    public async Task<LlmReply> AskAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        MessageCreateParams asked = new MessageCreateParams
        {
            Model = Model,
            MaxTokens = MostTokens,
            OutputConfig = new OutputConfig { Effort = Effort.Low, Format = Words },
            System = new List<TextBlockParam> { new TextBlockParam { Text = request.Instructions, CacheControl = new CacheControlEphemeral() } },
            Tools = request.Commands
                .Select(command => new ToolUnion(new Tool { Name = command.Name, Description = command.Description, InputSchema = InputOf(command) }))
                .ToList(),
            Messages = [new UserMessageParam { Content = request.Message }],
        };
        Message answer = await _claude.Messages.Create(asked, cancellationToken);

        decimal cost = CostOf(answer.Usage);
        if (answer.StopReason != StopReason.EndTurn && answer.StopReason != StopReason.ToolUse)
        {
            return new LlmReply(null, null, null, cost); // a refusal or an answer cut short is no answer
        }

        if (answer.Content.Select(block => block.Value).OfType<ToolUseBlock>().FirstOrDefault() is { } command)
        {
            return new LlmReply(null, command.Name, Read(command.Input, "language"), cost, JsonSerializer.SerializeToElement(command.Input));
        }

        string said = string.Concat(answer.Content.Select(block => block.Value).OfType<TextBlock>().Select(block => block.Text));
        try
        {
            Dictionary<string, JsonElement> words = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(said) ?? [];
            return new LlmReply(Read(words, "text"), null, Read(words, "language"), cost);
        }
        catch (JsonException)
        {
            return new LlmReply(null, null, null, cost); // no answer, but paid for
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _claude.Dispose();

    // the command's own input, and always the language
    private static InputSchema InputOf(LlmCommand command)
    {
        Dictionary<string, JsonElement> properties = new Dictionary<string, JsonElement> { ["language"] = Language };
        List<string> required = ["language"];
        if (command.Input is { } input)
        {
            using JsonDocument schema = JsonDocument.Parse(input);
            foreach (JsonProperty property in schema.RootElement.GetProperty("properties").EnumerateObject())
            {
                properties[property.Name] = property.Value.Clone();
            }

            if (schema.RootElement.TryGetProperty("required", out JsonElement names))
            {
                required.AddRange(names.EnumerateArray().Select(name => name.GetString()!));
            }
        }

        return new InputSchema { Properties = properties, Required = required };
    }

    private static string? Read(IReadOnlyDictionary<string, JsonElement> answer, string name) =>
        answer.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString()?.Trim() is { Length: > 0 } text ? text : null;

    private static decimal CostOf(Usage usage) =>
        ((usage.InputTokens * InputPrice)
            + (usage.OutputTokens * OutputPrice)
            + ((usage.CacheReadInputTokens ?? 0) * CacheReadPrice)
            + ((usage.CacheCreationInputTokens ?? 0) * CacheWritePrice)) / 1_000_000m;
}
