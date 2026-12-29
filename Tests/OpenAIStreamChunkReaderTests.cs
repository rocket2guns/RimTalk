using RimTalk.Client.OpenAI;
using RimTalk.Util;
using Xunit;

namespace RimTalk.Tests;

public class OpenAIStreamChunkReaderTests
{
    public static TheoryData<string> WellFormedChunks => new()
    {
        "{\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"created\":1767000000,\"model\":\"m\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\" word\"},\"finish_reason\":null}]}",
        "{\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"created\":1767000000,\"model\":\"m\",\"choices\":[{\"index\":0,\"delta\":{\"role\":\"assistant\",\"content\":\"\"},\"finish_reason\":null}]}",
        "{\"id\":\"chatcmpl-1\",\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}",
        "{\"id\":\"chatcmpl-1\",\"choices\":[],\"usage\":{\"prompt_tokens\":812,\"completion_tokens\":64,\"total_tokens\":876}}",
        "{\"id\":\"chatcmpl-1\",\"choices\":[],\"usage\":{\"prompt_tokens\":812,\"completion_tokens\":64,\"prompt_tokens_details\":{\"cached_tokens\":0}}}",
        "{\"choices\":[null]}",
        "{\"id\":\"gen-1\",\"choices\":[null],\"usage\":null}",
        "{\"choices\":[{}]}",
        "{\"choices\":null}",
        "{}",
        "{\"id\":\"\",\"object\":null,\"model\":null,\"choices\":[{\"delta\":{\"content\":null}}]}",
        "{\"choices\":[{\"index\":0,\"delta\":{\"content\":\"{\\\"name\\\":\\\"Ann\\\",\\\"text\\\":\\\"He said \\\\\\\"hi\\\\\\\"\\\"}\\n\"}}]}",
        "{\"choices\":[{\"delta\":{\"content\":\"tab\\there \\u00e9 \\u4f60\\u597d [x] {y} a:b, c\"}}]}",
        "{\"choices\":[{\"delta\":{\"content\":\"\u201cquoted\u201d and it\u2019s fine\"}}]}",
        "{\"choices\":[{\"delta\":{\"content\":\"first\"}},{\"index\":1,\"delta\":{\"content\":\"second\"},\"finish_reason\":\"length\"}]}",
        "{\"choices\":[{\"delta\":{\"content\":\"x\",\"reasoning_content\":\"thinking\",\"tool_calls\":[{\"id\":\"t\"}]},\"logprobs\":null}],\"system_fingerprint\":\"fp\"}",
        "  {\"choices\" : [ { \"delta\" : { \"content\" : \"spaced\" } } ] }  ",
        "{\"id\":\"chatcmpl-1\",\"error\":null,\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}",
    };

    [Theory]
    [MemberData(nameof(WellFormedChunks))]
    public void A_well_formed_chunk_reads_the_same_as_the_serializer(string json)
    {
        var expected = JsonUtil.DeserializeFromJson<OpenAIStreamChunk>(json);
        var expectedChoice = expected.Choices != null && expected.Choices.Count > 0 ? expected.Choices[0] : null;

        Assert.True(OpenAIStreamChunkReader.TryRead(json, null, null, null, out var fields));

        Assert.Equal(expected.Id, fields.Id);
        Assert.Equal(expected.Object, fields.Object);
        Assert.Equal(expected.Created, fields.Created);
        Assert.Equal(expected.Model, fields.Model);
        Assert.Equal(expectedChoice?.Delta?.Content, fields.Content);
        Assert.Equal(expectedChoice?.FinishReason, fields.FinishReason);
        Assert.Equal(expected.Usage != null, fields.HasUsage);
        Assert.Equal(expected.Usage?.PromptTokens ?? 0, fields.PromptTokens);
        Assert.Equal(expected.Usage?.CompletionTokens ?? 0, fields.CompletionTokens);
        Assert.Equal(expected.Usage?.TotalTokens ?? 0, fields.TotalTokens);
    }

    [Theory]
    [InlineData("{\"error\":{\"message\":\"Rate limit\",\"type\":\"rate_limit_error\",\"code\":\"rate_limit\"}}")]
    [InlineData("{\"error\":\"overloaded\"}")]
    [InlineData("[{\"choices\":[]}]")]
    [InlineData("\"text\"")]
    [InlineData("{\"choices\":[{\"delta\":{\"content\":\"x\"}}]} trailing")]
    [InlineData("{\"choices\":[{\"delta\":{\"content\":\"x\"}}]}{\"choices\":[]}")]
    [InlineData("{\"choices\":[{\"delta\":{\"content\":\"unterminated}}]}")]
    [InlineData("{\"choices\":[{\"delta\":{\"content\":[{\"type\":\"text\",\"text\":\"x\"}]}}]}")]
    [InlineData("{\"choices\":[{\"delta\":\"x\"}]}")]
    [InlineData("{\"choices\":[\"x\"]}")]
    [InlineData("{\"choices\":{}}")]
    [InlineData("{\"id\":7}")]
    [InlineData("{\"created\":\"1767000000\"}")]
    [InlineData("{\"created\":1.5}")]
    [InlineData("{\"created\":null}")]
    [InlineData("{\"usage\":{\"total_tokens\":\"12\"}}")]
    [InlineData("{\"usage\":[]}")]
    [InlineData("{\"choices\":[{\"finish_reason\":3}]}")]
    [InlineData("{\"choices\":[{\"delta\":{\"content\":\"line\nbreak\"}}]}")]
    [InlineData("")]
    [InlineData("not json")]
    public void Anything_else_is_left_to_the_serializer(string json)
    {
        Assert.False(OpenAIStreamChunkReader.TryRead(json, null, null, null, out _));
    }

    [Fact]
    public void Repeated_envelope_strings_are_reused_not_reallocated()
    {
        const string json = "{\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"model\":\"some-model\",\"choices\":[]}";
        Assert.True(OpenAIStreamChunkReader.TryRead(json, null, null, null, out var first));

        Assert.True(OpenAIStreamChunkReader.TryRead(json, first.Id, first.Object, first.Model, out var second));

        Assert.Same(first.Id, second.Id);
        Assert.Same(first.Object, second.Object);
        Assert.Same(first.Model, second.Model);
    }
}
