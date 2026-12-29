using System;
using System.Collections.Generic;
using HarmonyLib;
using RimTalk.Data;
using RimTalk.Source.Data;
using RimTalk.Util;
using Verse;

namespace RimTalk.Patch;

[HarmonyPatch(typeof(Pawn_HealthTracker))]
[HarmonyPatch(nameof(Pawn_HealthTracker.AddHediff), new Type[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo), typeof(DamageWorker.DamageResult) })]
public static class HediffPatch
{
    public static void Postfix(Pawn_HealthTracker __instance, Pawn ___pawn, Hediff hediff)
    {
        var pawnState = Cache.Get(___pawn);
        if (pawnState != null && hediff.Visible && !pawnState.Hediffs.Contains(hediff))
        {
            RefillVisible(pawnState.Hediffs, ___pawn);
            if (___pawn.IsInDanger(true)) return;

            var prompt = $"{hediff.Part?.Label}-{hediff.LabelCap}";
            pawnState.AddTalkRequest(prompt, talkType: TalkType.Hediff);
        }
    }

    /// <summary>Same result as PawnUtil.GetHediffs, written into the pawn's existing set: this runs on every wound in a fight.</summary>
    private static void RefillVisible(HashSet<Hediff> visible, Pawn pawn)
    {
        visible.Clear();
        var hediffs = pawn?.health?.hediffSet?.hediffs;
        if (hediffs == null) return;
        for (var i = 0; i < hediffs.Count; i++)
        {
            var hediff = hediffs[i];
            if (hediff.Visible) visible.Add(hediff);
        }
    }
}