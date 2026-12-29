using Xunit;
using RimTalk.Patch;

namespace RimTalk.Tests;

public class NameSetSyncTests
{
    private static readonly Func<string, string> Identity = name => name;

    private static List<string> Sync(HashSet<string> known, params string[] items)
    {
        List<string> appeared = null;
        NameSetSync.Sync(known, items.ToList(), Identity, ref appeared);
        return appeared;
    }

    [Fact]
    public void FirstSync_ReportsEveryName()
    {
        var known = new HashSet<string>();

        var appeared = Sync(known, "Cold", "Hungry");

        Assert.Equal(["Cold", "Hungry"], appeared);
        Assert.True(known.SetEquals(["Cold", "Hungry"]));
    }

    [Fact]
    public void UnchangedNames_ReportNothingAndAllocateNoList()
    {
        var known = new HashSet<string> { "Cold", "Hungry" };

        var appeared = Sync(known, "Hungry", "Cold");

        Assert.Null(appeared);
        Assert.True(known.SetEquals(["Cold", "Hungry"]));
    }

    [Fact]
    public void MissingName_IsForgottenSoItCanAppearAgain()
    {
        var known = new HashSet<string> { "Cold", "Hungry" };

        Assert.Null(Sync(known, "Cold"));
        Assert.True(known.SetEquals(["Cold"]));

        Assert.Equal(["Hungry"], Sync(known, "Cold", "Hungry"));
    }

    [Fact]
    public void NullNames_AreSkipped()
    {
        var known = new HashSet<string>();

        var appeared = Sync(known, null, "Cold", null);

        Assert.Equal(["Cold"], appeared);
        Assert.True(known.SetEquals(["Cold"]));
    }

    [Fact]
    public void RepeatedName_IsReportedOnce()
    {
        var known = new HashSet<string>();

        var appeared = Sync(known, "Cold", "Cold");

        Assert.Equal(["Cold"], appeared);
    }

    [Fact]
    public void StaleName_IsDroppedEvenWhenCountsMatch()
    {
        var known = new HashSet<string> { "Cold", "Hungry" };

        Assert.Null(Sync(known, "Cold", "Cold"));
        Assert.True(known.SetEquals(["Cold"]));
    }

    [Fact]
    public void EmptyItems_ClearKnown()
    {
        var known = new HashSet<string> { "Cold" };

        Assert.Null(Sync(known));
        Assert.Empty(known);
    }

    [Fact]
    public void SteadyState_DoesNotAllocate()
    {
        var known = new HashSet<string>();
        var items = new List<string> { "Cold", "Hungry", "Tired" };
        List<string> appeared = null;
        NameSetSync.Sync(known, items, Identity, ref appeared);
        appeared = null;
        NameSetSync.Sync(known, items, Identity, ref appeared);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            NameSetSync.Sync(known, items, Identity, ref appeared);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Null(appeared);
        Assert.Equal(0, allocated);
    }
}
