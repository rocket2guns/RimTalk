using System.Collections.Generic;
using RimTalk.Data;
using Verse;

namespace RimTalk.Prompt;

/// <summary>Collects the prompt entry texts on the main thread at the end of loading and hands them to ScribanParser.WarmUp.</summary>
[StaticConstructorOnStartup]
internal static class PromptWarmUp
{
    static PromptWarmUp()
    {
        var texts = new List<string>
        {
            BuiltInPromptTokens.JsonFormat,
            BuiltInPromptTokens.Context,
            BuiltInPromptTokens.ChatHistory,
            BuiltInPromptTokens.Prompt,
            Constant.DefaultRecentEventsInstruction
        };

        // Presets is read as it stands: GetActivePreset would create and activate defaults as a side effect.
        var presets = PromptManager.Instance.Presets;
        for (var i = 0; i < presets.Count; i++)
        {
            var entries = presets[i]?.Entries;
            if (entries == null) continue;
            for (var e = 0; e < entries.Count; e++)
            {
                var content = entries[e]?.Content;
                if (!string.IsNullOrWhiteSpace(content)) texts.Add(content);
            }
        }

        ScribanParser.WarmUp(texts);
    }
}
