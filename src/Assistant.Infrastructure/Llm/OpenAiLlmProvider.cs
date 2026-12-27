using System.Net.Http.Headers;
using System.Text.Json;
using Assistant.Domain.Assistants.Context;
using Assistant.Domain.Assistants.Replies;
using Assistant.Infrastructure.Mcp;

namespace Assistant.Infrastructure.Llm;

public sealed class OpenAiLlmProvider(HttpClient http, string model, string apiKey, McpToolCatalog catalog, TimeSpan? timeout = null)
    : LlmProvider(http, model, apiKey, catalog, timeout)
{
    protected override string Endpoint => "https://api.openai.com/v1/responses";

    protected override void Authenticate(HttpRequestMessage request, string key) =>
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);

    protected override object Build(AgentContext context, IReadOnlyList<AgentReply> replies)
    {
        List<object> input = context.Messages.Select(m => (object)new { role = Role(m.Actor), content = m.Content }).ToList();
        foreach ((JsonElement response, List<Outcome> results) in Replay(context, replies))
        {
            input.AddRange(response.EnumerateArray().Cast<object>());
            input.AddRange(results.Select(r => new { type = "function_call_output", call_id = r.RemoteId, output = r.Content }));
        }

        return new
        {
            model = Model,
            store = false,
            include = new[] { "reasoning.encrypted_content" },
            instructions = Instructions(context),
            input,
            tools = Tools(context).Select(t => new { type = "function", name = t.Name, parameters = t.Schema, strict = false }),
        };
    }

    protected override void Parse(AgentContext context, JsonElement response, Guid id, List<AgentReply> blocks)
    {
        if (Optional(response, "status") is string status && status != "completed")
        {
            throw new RunnerException(RunnerException.InvalidReply);
        }

        JsonElement output = response.GetProperty("output");
        foreach (JsonElement item in output.EnumerateArray())
        {
            switch (Required(item, "type"))
            {
                case "message":
                    foreach (JsonElement part in item.GetProperty("content").EnumerateArray())
                    {
                        blocks.Add(new TextBlock(id, Required(part, Required(part, "type") == "refusal" ? "refusal" : "text")));
                    }

                    break;
                case "reasoning":
                    foreach (JsonElement part in item.GetProperty("summary").EnumerateArray())
                    {
                        blocks.Add(new ThinkingBlock(id, Required(part, "text")));
                    }

                    break;
                case "function_call":
                    JsonElement arguments = JsonElement.Parse(Required(item, "arguments"), new JsonDocumentOptions { AllowDuplicateProperties = false });
                    blocks.Add(Tool(context, id, output, Required(item, "call_id"), Required(item, "name"), arguments, blocks));
                    break;
                default:
                    throw new RunnerException(RunnerException.InvalidReply);
            }
        }
    }
}
