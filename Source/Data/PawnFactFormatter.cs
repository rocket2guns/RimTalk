using System.Collections.Generic;
using System.Text;

namespace RimTalk.Data;

/// <summary>Cleans up pawn facts and prints them as a block of the pawn's prompt profile.</summary>
public static class PawnFactFormatter
{
    public const int MaxFacts = 12;
    public const int MaxFactLength = 200;

    public static string Format(string pawnName, List<PawnFact> facts)
    {
        if (facts == null || facts.Count == 0) return string.Empty;

        var builder = new StringBuilder();
        AppendSection(builder, "Known to others:", facts, true);
        AppendSection(builder, $"Private to {pawnName} (others do not know these and must not mention or act on them):", facts, false);
        if (builder.Length == 0) return string.Empty;

        return "Background facts (let these shape behaviour; do not recite them):" + builder;
    }

    public static List<PawnFact> Sanitize(List<PawnFact> facts)
    {
        var result = new List<PawnFact>();
        if (facts == null) return result;

        for (var i = 0; i < facts.Count && result.Count < MaxFacts; i++)
        {
            var text = Clean(facts[i]?.Text);
            if (text.Length > 0) result.Add(new PawnFact(text, facts[i].Known));
        }

        return result;
    }

    private static void AppendSection(StringBuilder builder, string heading, List<PawnFact> facts, bool known)
    {
        var headingWritten = false;
        for (var i = 0; i < facts.Count; i++)
        {
            var fact = facts[i];
            if (fact == null || fact.Known != known || string.IsNullOrWhiteSpace(fact.Text)) continue;

            if (!headingWritten)
            {
                builder.Append('\n').Append(heading);
                headingWritten = true;
            }

            builder.Append("\n- ").Append(fact.Text);
        }
    }

    private static string Clean(string text)
    {
        if (text == null) return string.Empty;

        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            var isPair = char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            // The game's save writer throws on these, so one of them would make every save fail.
            if (!isPair && (char.IsControl(c) || char.IsSurrogate(c) || c == '\uFFFE' || c == '\uFFFF')) continue;

            if (pendingSpace) builder.Append(' ');
            pendingSpace = false;
            builder.Append(c);
            if (isPair) builder.Append(text[++i]);
        }

        return Truncate(builder.ToString());
    }

    /// <summary>Cuts text to the fact length limit without splitting a surrogate pair or ending on a space.</summary>
    public static string Truncate(string text)
    {
        if (text.Length <= MaxFactLength) return text;

        // Half a surrogate pair is not valid XML and would break the save.
        var length = char.IsHighSurrogate(text[MaxFactLength - 1]) ? MaxFactLength - 1 : MaxFactLength;
        return text.Substring(0, length).TrimEnd();
    }
}
