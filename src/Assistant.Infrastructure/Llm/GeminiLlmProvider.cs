using System.Text.Json;
using System.Text.Json.Nodes;
using Assistant.Domain.Assistants.Context;
using Assistant.Domain.Assistants.Replies;
using Assistant.Infrastructure.Mcp;

namespace Assistant.Infrastructure.Llm;

public sealed class GeminiLlmProvider(HttpClient http, string model, string apiKey, McpToolCatalog catalog, TimeSpan? timeout = null)
    : LlmProvider(http, model, apiKey, catalog, timeout)
{
    protected override string Endpoint => $"https://generativelanguage.googleapis.com/v1beta/models/{Model}:generateContent";

    protected override void Authenticate(HttpRequestMessage request, string key) => request.Headers.Add("x-goog-api-key", key);

    protected override object Build(AgentContext context, IReadOnlyList<AgentReply> replies)
    {
        List<object> contents = context.Messages.Select(m => (object)new
        {
            role = Role(m.Actor) == "assistant" ? "model" : "user",
            parts = new[] { new { text = m.Content } },
        }).ToList();
        foreach ((JsonElement response, List<Outcome> results) in Replay(context, replies))
        {
            contents.Add(response);
            contents.Add(new { role = "user", parts = results.Select(Result) });
        }

        object[] functions = Tools(context).Select(t => (object)new { name = t.Name, parametersJsonSchema = t.Schema }).ToArray();
        return new
        {
            systemInstruction = new { parts = new[] { new { text = Instructions(context) } } },
            contents,
            tools = functions.Length == 0 ? [] : new[] { new { functionDeclarations = functions } },
        };
    }

    private static object Result(Outcome outcome)
    {
        JsonObject function = new JsonObject
        {
            ["name"] = outcome.Name,
            ["response"] = new JsonObject { [outcome.Failed ? "error" : "output"] = outcome.Content },
        };
        if (outcome.RemoteId is not null)
        {
            function["id"] = outcome.RemoteId;
        }

        return new { functionResponse = function };
    }

    protected override void Parse(AgentContext context, JsonElement response, Guid id, List<AgentReply> blocks)
    {
        JsonElement candidate = response.GetProperty("candidates")[0];
        if (Optional(candidate, "finishReason") is string reason && reason != "STOP")
        {
            throw new RunnerException(RunnerException.InvalidReply);
        }

        JsonElement content = candidate.GetProperty("content");
        foreach (JsonElement part in content.GetProperty("parts").EnumerateArray())
        {
            if (part.TryGetProperty("functionCall", out JsonElement call))
            {
                blocks.Add(Tool(context, id, content, Optional(call, "id"), Required(call, "name"), call.GetProperty("args"), blocks));
            }
            else if (Optional(part, "text") is string text)
            {
                blocks.Add(part.TryGetProperty("thought", out JsonElement thought) && thought.GetBoolean()
                    ? new ThinkingBlock(id, text) : new TextBlock(id, text));
            }
            else if (!part.TryGetProperty("thoughtSignature", out _))
            {
                throw new RunnerException(RunnerException.InvalidReply);
            }
        }
    }
}
