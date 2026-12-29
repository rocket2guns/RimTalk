using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimTalk.Data;
using RimTalk.PawnMemory;
using RimTalk.Source.Data;
using RimTalk.Util;
using RimWorld;
using Verse;

namespace RimTalk.Patch;

public static class ThoughtTracker
{
    // Check if thought was already processed, if not mark it as processed
    public static void TryMarkAsProcessed(Pawn pawn, Thought thought)
    {
        if (pawn == null || thought == null || thought.def == null) return;
        if (!Settings.Get().IsThoughtEnabled(thought.def.defName)) return;
        if (pawn.IsEnemy() || pawn.IsInDanger(true) || pawn.IsInCombat()) return;

        var hediff = Hediff_Persona.GetOrAddNew(pawn);

        if (hediff == null) return;

        // Use centralized method from Hediff_Persona
        if (hediff.TryMarkAsSpoken(thought))
        {
            Cache.Get(pawn)?.AddTalkRequest(GetThoughtLabel(thought), pawn, TalkType.Thought);
        }
    }

    public static string GetThoughtLabel(Thought thought)
    {
        if (thought == null) return null;

        float offset;
        try
        {
            offset = thought.MoodOffset();
        }
        catch
        {
            return null; 
        }


        if (offset > 0)
            return $"new good feeling: {thought.LabelCap}";
        if (offset < 0)
            return $"new bad feeling: {thought.LabelCap}";
        return $"new feeling: {thought.LabelCap}";
    }

    public static bool IsThoughtStillActive(Pawn pawn, string thoughtLabel)
    {
        if (pawn?.needs?.mood?.thoughts == null || string.IsNullOrEmpty(thoughtLabel))
            return false;

        // Check memory thoughts
        var memoryThoughts = pawn.needs.mood.thoughts.memories?.Memories;
        if (memoryThoughts != null)
        {
            if (memoryThoughts.Any(m =>
                    m != null && !string.IsNullOrEmpty(m.LabelCap) && thoughtLabel.Contains(m.LabelCap)))
                return true;
        }

        // Check situational thoughts
        var allThoughts = new List<Thought>();
        pawn.needs.mood.thoughts.GetAllMoodThoughts(allThoughts);
        return allThoughts.Any(t =>
            t != null && !string.IsNullOrEmpty(t.LabelCap) && thoughtLabel.Contains(t.LabelCap));
    }
}

// Track active social interactions to suppress transient interaction thoughts from episodic memories
[HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith))]
public static class PatchPawnInteractionsTrackerTryInteractWith
{
    [ThreadStatic]
    private static int _depth;

    public static bool InInteraction => _depth > 0;

    public static void Prefix()
    {
        _depth++;
    }

    public static void Finalizer()
    {
        if (_depth > 0)
        {
            _depth--;
        }
    }
}

// Track memory thoughts when added
[HarmonyPatch(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory))]
[HarmonyPatch([typeof(Thought_Memory), typeof(Pawn)])]
public static class PatchMemoryThoughtHandlerTryGainMemory
{
    static void Postfix(Thought_Memory newThought, Pawn otherPawn)
    {
        if (Current.ProgramState != ProgramState.Playing)
        {
            return;
        }

        if (newThought?.pawn == null)
            return;

        // Record episodic memory toward other pawns
        MemoryHookService.TryRecordThought(newThought, otherPawn);

        // Skip all social thoughts (chitchat, insults, compliments, etc.)
        if (newThought is Thought_MemorySocial)
        {
            return;
        }

        // Only log thoughts with significant mood impact (±3 or more)
        float moodImpact;
        try
        {
            moodImpact = newThought.MoodOffset();
        }
        catch (Exception)
        {
            return; // Skip this thought if another mod has issues
        }

        if (Math.Abs(moodImpact) < 3f)
        {
            return;
        }

        if (moodImpact > 0 && newThought.pawn.InMentalState)
        {
            return;
        }

        ThoughtTracker.TryMarkAsProcessed(newThought.pawn, newThought);
    }
}

// Track situational thoughts by detecting changes
[HarmonyPatch(typeof(ThoughtHandler), nameof(ThoughtHandler.GetDistinctMoodThoughtGroups))]
public static class PatchThoughtHandlerGetDistinctMoodThoughtGroups
{
    // Store last known situational thoughts per pawn
    private static readonly Dictionary<Pawn, HashSet<string>> LastSituationalThoughts = new();
    private static readonly List<Pawn> StalePawns = new();

    private static readonly Func<Thought, string> SituationalName =
        thought => thought is Thought_Situational ? thought.def.defName : null;

    static void Postfix(ThoughtHandler __instance, List<Thought> outThoughts)
    {
        if (Current.ProgramState != ProgramState.Playing)
        {
            return;
        }

        var pawn = __instance.pawn;
        if (pawn == null || !pawn.Spawned)
            return;

        if (!LastSituationalThoughts.TryGetValue(pawn, out var knownThoughts))
        {
            knownThoughts = new HashSet<string>();
            LastSituationalThoughts[pawn] = knownThoughts;
        }

        // Runs on every mood refresh of every spawned pawn, so the set is updated in place.
        List<Thought> newThoughts = null;
        NameSetSync.Sync(knownThoughts, outThoughts, SituationalName, ref newThoughts);
        if (newThoughts == null) return;

        for (var i = 0; i < newThoughts.Count; i++)
        {
            var thought = newThoughts[i];
            try
            {
                if (!(thought.MoodOffset() > 0 && pawn.InMentalState))
                {
                    ThoughtTracker.TryMarkAsProcessed(pawn, thought);
                }
            }
            catch
            {
            }
        }
    }

    /// <summary>Drops pawns that can never refresh their mood again, so the map does not keep discarded raiders and visitors alive for the session.</summary>
    public static void PruneStale()
    {
        StalePawns.Clear();
        foreach (var entry in LastSituationalThoughts)
        {
            if (entry.Key.Destroyed || entry.Key.Dead) StalePawns.Add(entry.Key);
        }
        for (var i = 0; i < StalePawns.Count; i++) LastSituationalThoughts.Remove(StalePawns[i]);
        StalePawns.Clear();
    }

    public static void Clear()
    {
        LastSituationalThoughts.Clear();
    }
}