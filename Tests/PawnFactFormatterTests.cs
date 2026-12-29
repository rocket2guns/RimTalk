using RimTalk.Data;
using Xunit;

namespace RimTalk.Tests;

public class PawnFactFormatterTests
{
    [Fact]
    public void Format_NullOrEmpty_ReturnsEmptyString()
    {
        Assert.Equal("", PawnFactFormatter.Format("Vasquez", null));
        Assert.Equal("", PawnFactFormatter.Format("Vasquez", new List<PawnFact>()));
    }

    [Fact]
    public void Format_KnownAndPrivate_PrintsBothHeadings()
    {
        var facts = new List<PawnFact>
        {
            new("Lost her squad at Hill 40 and will not talk about it.", false),
            new("Served as a sergeant before the crash.", true),
        };

        Assert.Equal(
            "Background facts (let these shape behaviour; do not recite them):\n" +
            "Known to others:\n" +
            "- Served as a sergeant before the crash.\n" +
            "Private to Vasquez (others do not know these and must not mention or act on them):\n" +
            "- Lost her squad at Hill 40 and will not talk about it.",
            PawnFactFormatter.Format("Vasquez", facts));
    }

    [Fact]
    public void Format_KnownOnly_OmitsPrivateHeading()
    {
        var text = PawnFactFormatter.Format("Vasquez", new List<PawnFact> { new("A", true) });
        Assert.Equal("Background facts (let these shape behaviour; do not recite them):\nKnown to others:\n- A", text);
    }

    [Fact]
    public void Format_PrivateOnly_OmitsKnownHeading()
    {
        var text = PawnFactFormatter.Format("Vasquez", new List<PawnFact> { new("B", false) });
        Assert.Equal("Background facts (let these shape behaviour; do not recite them):\nPrivate to Vasquez (others do not know these and must not mention or act on them):\n- B", text);
    }

    [Fact]
    public void Format_OnlyBlankFacts_ReturnsEmptyString()
    {
        Assert.Equal("", PawnFactFormatter.Format("Vasquez", new List<PawnFact> { new("   ", true), new(null, false) }));
    }

    [Fact]
    public void Sanitize_CollapsesWhitespaceRuns()
    {
        var result = PawnFactFormatter.Sanitize(new List<PawnFact> { new("  first\r\nsecond\tthird  ", true) });
        Assert.Single(result);
        Assert.Equal("first second third", result[0].Text);
        Assert.True(result[0].Known);
    }

    [Fact]
    public void Sanitize_TruncatesAndCaps()
    {
        var input = new List<PawnFact> { new(new string('x', 250), false), new("  ", true) };
        for (var i = 0; i < 14; i++) input.Add(new PawnFact("fact " + i, true));

        var result = PawnFactFormatter.Sanitize(input);

        Assert.Equal(12, result.Count);
        Assert.Equal(200, result[0].Text.Length);
        Assert.Equal("fact 0", result[1].Text);
        Assert.Equal("fact 10", result[11].Text);
    }

    [Fact]
    public void Sanitize_ReturnsNewFactsAndLeavesInputAlone()
    {
        var original = new PawnFact("  keep  ", true);
        var result = PawnFactFormatter.Sanitize(new List<PawnFact> { original });
        Assert.NotSame(original, result[0]);
        Assert.Equal("  keep  ", original.Text);
        Assert.Empty(PawnFactFormatter.Sanitize(null));
    }

    [Fact]
    public void Sanitize_DoesNotSplitSurrogatePairs()
    {
        var input = new List<PawnFact> { new(new string('x', 199) + "\U0001F600", true) };
        Assert.Equal(new string('x', 199), PawnFactFormatter.Sanitize(input)[0].Text);
    }

    [Fact]
    public void Sanitize_DropsCharactersXmlCannotHold()
    {
        var result = PawnFactFormatter.Sanitize(new List<PawnFact> { new("a\u0001b\uFFFFc\uFFFEd\uD83De\uDE00f", true) });
        Assert.Equal("abcdef", result[0].Text);
    }

    [Fact]
    public void Sanitize_KeepsValidSurrogatePairs()
    {
        var result = PawnFactFormatter.Sanitize(new List<PawnFact> { new("ok \uD83D\uDE00 done", true) });
        Assert.Equal("ok \uD83D\uDE00 done", result[0].Text);
    }

    [Fact]
    public void Sanitize_SkipsNullEntries()
    {
        var result = PawnFactFormatter.Sanitize(new List<PawnFact> { null, new("kept", false) });
        Assert.Single(result);
        Assert.Equal("kept", result[0].Text);
    }

    [Fact]
    public void Sanitize_IsStableWhenTheCutLandsAfterASpace()
    {
        var text = new string('x', 199) + " tail";
        var once = PawnFactFormatter.Sanitize(new List<PawnFact> { new(text, true) });
        var twice = PawnFactFormatter.Sanitize(once);
        Assert.Equal(new string('x', 199), once[0].Text);
        Assert.Equal(once[0].Text, twice[0].Text);
    }
}
