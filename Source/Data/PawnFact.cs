using Verse;

namespace RimTalk.Data;

/// <summary>A durable fact the player wrote about a pawn, either known to others or private to that pawn.</summary>
public class PawnFact : IExposable
{
    public string Text = string.Empty;
    public bool Known;

    public PawnFact()
    {
    }

    public PawnFact(string text, bool known)
    {
        Text = text;
        Known = known;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref Text, "text", string.Empty);
        Scribe_Values.Look(ref Known, "known", false);
    }
}
