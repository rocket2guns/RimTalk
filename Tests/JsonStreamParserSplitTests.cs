using RimTalk.Util;
using Xunit;

namespace RimTalk.Tests;

public class JsonStreamParserSplitTests
{
    private const string Reply =
        "```json\n" +
        "{\"name\":\"Ann\",\"text\":\"A brace } in speech, and a {pair}.\"}\n" +
        "{\"name\":\"Bo\",\"text\":\"She said \\\"no\\\" twice.\"}\n" +
        "stray } text\n" +
        "{\"name\":\"Cy\",\"text\":\"Last line\"}\n" +
        "```";

    private static List<string> Parse(int pieceSize)
    {
        var parser = new JsonStreamParser<TestDialogueItem>();
        var spoken = new List<string>();
        for (var offset = 0; offset < Reply.Length; offset += pieceSize)
        {
            var piece = Reply.Substring(offset, Math.Min(pieceSize, Reply.Length - offset));
            foreach (var item in parser.Parse(piece)) spoken.Add(item.name + ": " + item.text);
        }
        return spoken;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(16)]
    [InlineData(64)]
    public void Splitting_a_reply_differently_yields_the_same_lines(int pieceSize)
    {
        var whole = Parse(Reply.Length);

        Assert.Equal(3, whole.Count);
        Assert.Equal(whole, Parse(pieceSize));
    }

    [Fact]
    public void Deltas_without_a_closing_brace_do_not_copy_the_pending_text()
    {
        var parser = new JsonStreamParser<TestDialogueItem>();
        parser.Parse("{\"name\":\"Ann\",\"text\":\"" + new string('a', 4000));
        const string delta = " more words";

        const int deltas = 200;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < deltas; i++) parser.Parse(delta);
        var perDelta = (GC.GetAllocatedBytesForCurrentThread() - before) / deltas;

        Assert.True(perDelta < 512, $"{perDelta} bytes per delta; copying the pending text costs over 8,000");
        Assert.Single(parser.Parse("\"}"));
    }
}
