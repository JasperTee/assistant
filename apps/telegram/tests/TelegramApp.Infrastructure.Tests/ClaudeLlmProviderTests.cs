using System.Text.Json;

namespace TelegramApp.Infrastructure.Tests;

public class ClaudeLlmProviderTests
{
    private static readonly LlmRequest Question = new LlmRequest("Be short.", "Are you up?", [new LlmCommand("show_status", "Show it.")]);

    private static readonly LlmRequest WithInput = new LlmRequest("Be short.", "P1 1315", [new LlmCommand(
        "record_readings", "Save them.", """{"properties":{"readings":{"type":"array","items":{"type":"string"}},"read_on":{"type":"string"}},"required":["readings"]}""")]);

    // an answer of Claude's API with this content
    private static string Answer(string content, string stopReason = "end_turn") => $$$"""
        {"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-5","content":[{{{content}}}],"stop_reason":"{{{stopReason}}}","stop_sequence":null,
         "usage":{"input_tokens":1000,"output_tokens":100,"cache_read_input_tokens":10000,"cache_creation_input_tokens":2000}}
        """;

    // the words come as an object, as text
    private const string Words = """{"type":"text","text":"{\"language\":\"fr\",\"text\":\"Oui.\\n\"}"}""";

    private static async Task<(LlmReply Reply, JsonElement Asked)> AskAsync(string answer, LlmRequest? request = null)
    {
        using FakeServer server = new FakeServer(answer);
        using HttpClient http = new HttpClient(server);
        using ClaudeLlmProvider claude = new ClaudeLlmProvider("made-up-key", http);
        LlmReply reply = await claude.AskAsync(request ?? Question, CancellationToken.None);
        return (reply, Assert.Single(server.Calls).Body);
    }

    [Fact]
    public async Task Ask_AQuestion_SentWithTheInstructionsAndTheCommands()
    {
        (_, JsonElement asked) = await AskAsync(Answer(Words));

        Assert.Equal("claude-opus-5-5", asked.GetProperty("model").GetString());
        Assert.Equal("low", asked.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("Be short.", asked.GetProperty("system")[0].GetProperty("text").GetString());
        Assert.Equal("ephemeral", asked.GetProperty("system")[0].GetProperty("cache_control").GetProperty("type").GetString());
        JsonElement tool = Assert.Single(asked.GetProperty("tools").EnumerateArray());
        Assert.Equal(("show_status", "Show it.", "object"), (
            tool.GetProperty("name").GetString(), tool.GetProperty("description").GetString(), tool.GetProperty("input_schema").GetProperty("type").GetString()));
        Assert.Equal("language", tool.GetProperty("input_schema").GetProperty("required")[0].GetString());
        JsonElement format = asked.GetProperty("output_config").GetProperty("format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        Assert.Equal(["language", "text"], format.GetProperty("schema").GetProperty("required").EnumerateArray().Select(name => name.GetString()));
        JsonElement message = Assert.Single(asked.GetProperty("messages").EnumerateArray());
        Assert.Equal(("user", "Are you up?"), (message.GetProperty("role").GetString(), message.GetProperty("content").GetString()));
        // this model refuses both
        Assert.False(asked.TryGetProperty("tool_choice", out _));
        Assert.False(asked.TryGetProperty("temperature", out _));
    }

    [Fact]
    public async Task Ask_Words_TheTextWithoutTheThinkingAndWhatItCost()
    {
        (LlmReply reply, _) = await AskAsync(Answer("""{"type":"thinking","thinking":"","signature":"s"},""" + Words));

        // 1000 x 4 + 100 x 20 + 10000 x 0.20 + 2000 x 5, for a million
        Assert.Equal(new LlmReply("Oui.", null, "fr", 0.018m), reply);
    }

    [Fact]
    public async Task Ask_ACommand_ItsName()
    {
        (LlmReply reply, _) = await AskAsync(Answer("""{"type":"tool_use","id":"t","name":"show_status","input":{"language":"fr"},"caller":{"type":"direct"}}""", "tool_use"));

        Assert.Equal((null, "show_status", "fr", 0.018m), (reply.Text, reply.Command, reply.Language, reply.Cost));
        Assert.Equal("""{"language":"fr"}""", reply.Input?.GetRawText());
    }

    [Fact]
    public async Task Ask_ACommandWithAnInput_ItsSchemaSentWithTheLanguageAndWhatWasFilledInReturned()
    {
        (LlmReply reply, JsonElement asked) = await AskAsync(
            Answer("""{"type":"tool_use","id":"t","name":"record_readings","input":{"language":"en","readings":["P1 1315"]},"caller":{"type":"direct"}}""", "tool_use"), WithInput);

        JsonElement schema = Assert.Single(asked.GetProperty("tools").EnumerateArray()).GetProperty("input_schema");
        Assert.Equal(["language", "readings", "read_on"], schema.GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.Equal(["language", "readings"], schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal("array", schema.GetProperty("properties").GetProperty("readings").GetProperty("type").GetString());
        Assert.Equal("P1 1315", reply.Input?.GetProperty("readings")[0].GetString());
    }

    [Theory]
    [InlineData("refusal")]
    [InlineData("max_tokens")]
    public async Task Ask_RefusedOrCutShort_NoAnswerButPaidFor(string stopReason)
    {
        (LlmReply reply, _) = await AskAsync(Answer(
            """{"type":"text","text":"I cannot"},{"type":"tool_use","id":"t","name":"show_status","input":{},"caller":{"type":"direct"}}""", stopReason));

        Assert.Equal(new LlmReply(null, null, null, 0.018m), reply);
    }

    [Fact]
    public async Task Ask_WordsThatAreNotTheObject_NoAnswerButPaidFor()
    {
        (LlmReply reply, _) = await AskAsync(Answer("""{"type":"text","text":"Yes."}"""));

        Assert.Equal(new LlmReply(null, null, null, 0.018m), reply);
    }
}
