using System.Text.Json;
using Assistant.Domain.Assistants.Context;
using Assistant.Domain.Assistants.Replies;
using Assistant.Infrastructure.Mcp;

namespace Assistant.Infrastructure.Llm;

public sealed class ClaudeLlmProvider(HttpClient http, string model, string apiKey, McpToolCatalog catalog, TimeSpan? timeout = null)
    : LlmProvider(http, model, apiKey, catalog, timeout)
{
    protected override string Endpoint => "https://api.anthropic.com/v1/messages";

    protected override void Authenticate(HttpRequestMessage request, string key)
    {
        request.Headers.Add("x-api-key", key);
        request.Headers.Add("anthropic-version", "2023-06-01");
    }

    protected override object Build(AgentContext context, IReadOnlyList<AgentReply> replies)
    {
        List<object> messages = context.Messages.Select(m => (object)new { role = Role(m.Actor), content = m.Content }).ToList();
        foreach ((JsonElement response, List<Outcome> results) in Replay(context, replies))
        {
            messages.Add(new { role = "assistant", content = response });
            messages.Add(new
            {
                role = "user",
                content = results.Select(r => new { type = "tool_result", tool_use_id = r.RemoteId, content = r.Content, is_error = r.Failed }),
            });
        }

        return new
        {
            model = Model,
            max_tokens = 4096,
            system = Instructions(context),
            messages,
            tools = Tools(context).Select(t => new { name = t.Name, input_schema = t.Schema }),
        };
    }

    protected override void Parse(AgentContext context, JsonElement response, Guid id, List<AgentReply> blocks)
    {
        if (Optional(response, "stop_reason") is string reason && reason is not ("end_turn" or "tool_use" or "stop_sequence"))
        {
            throw new RunnerException(RunnerException.InvalidReply);
        }

        JsonElement content = response.GetProperty("content");
        foreach (JsonElement item in content.EnumerateArray())
        {
            switch (Required(item, "type"))
            {
                case "text":
                    blocks.Add(new TextBlock(id, Required(item, "text")));
                    break;
                case "tool_use":
                    blocks.Add(Tool(context, id, content, Required(item, "id"), Required(item, "name"), item.GetProperty("input"), blocks));
                    break;
                case "thinking":
                case "redacted_thinking":
                    // keep signed blocks private for replay
                    break;
                default:
                    throw new RunnerException(RunnerException.InvalidReply);
            }
        }
    }
}
