using System.Text;
using RimTalk.Client.OpenAI;
using Xunit;

namespace RimTalk.Tests;

public class OpenAIStreamHandlerTests
{
    private static string Chunk(string content) =>
        "data: {\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"created\":1767000000,\"model\":\"some-model\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"" + content + "\"},\"finish_reason\":null}]}\n\n";

    private const string Finish =
        "data: {\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"created\":1767000000,\"model\":\"some-model\",\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n";

    private const string UsageLine =
        "data: {\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"created\":1767000000,\"model\":\"some-model\",\"choices\":[],\"usage\":{\"prompt_tokens\":800,\"completion_tokens\":40,\"total_tokens\":840}}\n\n";

    private static void Feed(OpenAIStreamHandler handler, string stream, int pieceSize)
    {
        var bytes = Encoding.UTF8.GetBytes(stream);
        for (var offset = 0; offset < bytes.Length; offset += pieceSize)
        {
            var piece = bytes.AsSpan(offset, Math.Min(pieceSize, bytes.Length - offset)).ToArray();
            handler.FeedBytes(piece, piece.Length);
        }
        handler.Flush();
    }

    [Theory]
    [InlineData(4096)]
    [InlineData(37)]
    [InlineData(1)]
    public void A_stream_yields_its_text_tokens_and_envelope_however_it_is_split(int pieceSize)
    {
        var received = new List<string>();
        var handler = new OpenAIStreamHandler(received.Add);
        var stream = Chunk("{\\\"name\\\":\\\"Ann\\\",") + Chunk("\\\"text\\\":\\\"Caf\u00e9 \u4f60\u597d\\\"}") + Chunk("\\n") + Finish + UsageLine + "data: [DONE]\n\n";

        Feed(handler, stream, pieceSize);

        Assert.Equal("{\"name\":\"Ann\",\"text\":\"Caf\u00e9 \u4f60\u597d\"}\n", handler.GetFullText());
        Assert.Equal(["{\"name\":\"Ann\",", "\"text\":\"Caf\u00e9 \u4f60\u597d\"}", "\n"], received);
        Assert.Equal(840, handler.GetTotalTokens());
        Assert.Null(handler.DetectedError);
        Assert.Equal(stream, handler.GetAllReceivedText());
        var raw = handler.GetRawJson();
        Assert.Contains("\"id\":\"chatcmpl-1\"", raw);
        Assert.Contains("\"model\":\"some-model\"", raw);
        Assert.Contains("\"finish_reason\":\"stop\"", raw);
        Assert.Contains("\"total_tokens\":840", raw);
    }

    [Fact]
    public void An_error_chunk_is_reported()
    {
        var handler = new OpenAIStreamHandler(_ => { });

        Feed(handler, "data: {\"error\":{\"message\":\"Rate limit reached\",\"type\":\"rate_limit_error\"}}\n\n", 4096);

        Assert.Equal("Rate limit reached", handler.DetectedError);
        Assert.Equal("", handler.GetFullText());
    }

    [Fact]
    public void A_code_fence_delta_is_still_dropped_from_the_text()
    {
        var handler = new OpenAIStreamHandler(_ => { });

        Feed(handler, Chunk("```json") + Chunk("{\\\"name\\\":\\\"Ann\\\"}") + Chunk("```"), 4096);

        Assert.Equal("{\"name\":\"Ann\"}", handler.GetFullText());
    }

    [Fact]
    public void Ordinary_chunks_do_not_go_through_the_serializer()
    {
        var handler = new OpenAIStreamHandler(_ => { });
        var warm = Encoding.UTF8.GetBytes(Chunk(" warm"));
        for (var i = 0; i < 50; i++) handler.FeedBytes(warm, warm.Length);
        var chunk = Encoding.UTF8.GetBytes(Chunk(" word"));

        const int chunks = 200;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < chunks; i++) handler.FeedBytes(chunk, chunk.Length);
        var perChunk = (GC.GetAllocatedBytesForCurrentThread() - before) / chunks;

        Assert.True(perChunk < 4096, $"{perChunk} bytes per chunk; the serializer path costs about 19,000");
    }
}

public class OpenAIStreamHandlerFramingTests
{
    [Theory]
    [InlineData(4096)]
    [InlineData(5)]
    [InlineData(1)]
    public void Carriage_returns_comments_and_event_lines_are_tolerated(int pieceSize)
    {
        var handler = new OpenAIStreamHandler(_ => { });
        const string stream =
            ": keep-alive\r\n\r\n" +
            "event: message\r\n" +
            "data: {\"id\":\"c\",\"choices\":[{\"delta\":{\"content\":\"Caf\u00e9\"}}]}\r\n\r\n" +
            "data: {\"id\":\"c\",\"choices\":[{\"delta\":{\"content\":\" \u4f60\u597d\"}}]}\r\n\r\n" +
            "data: [DONE]\r\n\r\n";
        var bytes = Encoding.UTF8.GetBytes(stream);

        for (var offset = 0; offset < bytes.Length; offset += pieceSize)
        {
            var piece = bytes.AsSpan(offset, Math.Min(pieceSize, bytes.Length - offset)).ToArray();
            handler.FeedBytes(piece, piece.Length);
        }
        handler.Flush();

        Assert.Equal("Caf\u00e9 \u4f60\u597d", handler.GetFullText());
        Assert.Equal(stream, handler.GetAllReceivedText());
        Assert.Null(handler.DetectedError);
    }

    [Fact]
    public void A_final_line_without_a_newline_is_processed_on_flush()
    {
        var handler = new OpenAIStreamHandler(_ => { });
        var bytes = Encoding.UTF8.GetBytes("data: {\"choices\":[{\"delta\":{\"content\":\"tail\"}}]}");

        handler.FeedBytes(bytes, bytes.Length);
        Assert.Equal("", handler.GetFullText());

        handler.Flush();
        Assert.Equal("tail", handler.GetFullText());
    }
}
