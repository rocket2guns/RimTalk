using System;
using System.Collections.Generic;

namespace RimTalk.Patch;

internal static class NameSetSync
{
    private static readonly List<string> Stale = new();

    /// <summary>Makes known hold exactly the non-null names of items; items whose name was unknown go to appeared, which is only created when there is one.</summary>
    public static void Sync<T>(HashSet<string> known, List<T> items, Func<T, string> nameOf, ref List<T> appeared)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var name = nameOf(items[i]);
            if (name == null || !known.Add(name)) continue;
            (appeared ??= new List<T>()).Add(items[i]);
        }

        Stale.Clear();
        foreach (var name in known)
        {
            if (!Names(items, nameOf, name)) Stale.Add(name);
        }
        for (var i = 0; i < Stale.Count; i++) known.Remove(Stale[i]);
        Stale.Clear();
    }

    private static bool Names<T>(List<T> items, Func<T, string> nameOf, string name)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (nameOf(items[i]) == name) return true;
        }
        return false;
    }
}
