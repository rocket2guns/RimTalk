#if V1_7
using System;
using System.Buffers;
using System.Text;
using System.Text.Json;

namespace RimTalk.Client.OpenAI;

internal struct OpenAIStreamChunkFields
{
    public string Id;
    public string Object;
    public string Model;
    public long Created;
    public string Content;
    public string FinishReason;
    public bool HasUsage;
    public int PromptTokens;
    public int CompletionTokens;
    public int TotalTokens;
}

/// <summary>Reads the fields OpenAIStreamHandler uses from one well-formed stream chunk without building the DTO graph; returns false for anything the serializer path should decide, including every error chunk.</summary>
internal static class OpenAIStreamChunkReader
{
    public static bool TryRead(string json, string knownId, string knownObject, string knownModel,
        out OpenAIStreamChunkFields fields)
    {
        fields = default;
        var utf8 = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(json.Length));
        try
        {
            var length = Encoding.UTF8.GetBytes(json, utf8);
            if (TryRead(utf8.AsSpan(0, length), knownId, knownObject, knownModel, ref fields)) return true;
        }
        catch (JsonException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(utf8);
        }

        fields = default;
        return false;
    }

    private static bool TryRead(ReadOnlySpan<byte> utf8, string knownId, string knownObject, string knownModel,
        ref OpenAIStreamChunkFields fields)
    {
        var reader = new Utf8JsonReader(utf8);
        if (!reader.Read() || reader.TokenType is not JsonTokenType.StartObject) return false;

        while (reader.Read() && reader.TokenType is JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("id"u8))
            {
                if (!TryString(ref reader, knownId, out fields.Id)) return false;
            }
            else if (reader.ValueTextEquals("object"u8))
            {
                if (!TryString(ref reader, knownObject, out fields.Object)) return false;
            }
            else if (reader.ValueTextEquals("model"u8))
            {
                if (!TryString(ref reader, knownModel, out fields.Model)) return false;
            }
            else if (reader.ValueTextEquals("created"u8))
            {
                reader.Read();
                if (reader.TokenType is not JsonTokenType.Number || !reader.TryGetInt64(out fields.Created)) return false;
            }
            else if (reader.ValueTextEquals("choices"u8))
            {
                if (!TryChoices(ref reader, ref fields)) return false;
            }
            else if (reader.ValueTextEquals("usage"u8))
            {
                if (!TryUsage(ref reader, ref fields)) return false;
            }
            else if (reader.ValueTextEquals("error"u8))
            {
                reader.Read();
                if (reader.TokenType is not JsonTokenType.Null) return false;
            }
            else
            {
                reader.Skip();
            }
        }

        // Read throws on anything after the root object, which TryRead turns into false.
        return reader.TokenType is JsonTokenType.EndObject && !reader.Read();
    }

    private static bool TryChoices(ref Utf8JsonReader reader, ref OpenAIStreamChunkFields fields)
    {
        reader.Read();
        if (reader.TokenType is JsonTokenType.Null) return true;
        if (reader.TokenType is not JsonTokenType.StartArray) return false;

        var first = true;
        while (reader.Read() && reader.TokenType is not JsonTokenType.EndArray)
        {
            if (reader.TokenType is JsonTokenType.Null)
            {
                first = false;
                continue;
            }
            if (reader.TokenType is not JsonTokenType.StartObject) return false;

            if (first)
            {
                if (!TryChoice(ref reader, ref fields)) return false;
            }
            else
            {
                reader.Skip();
            }
            first = false;
        }
        return reader.TokenType is JsonTokenType.EndArray;
    }

    private static bool TryChoice(ref Utf8JsonReader reader, ref OpenAIStreamChunkFields fields)
    {
        while (reader.Read() && reader.TokenType is JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("delta"u8))
            {
                reader.Read();
                if (reader.TokenType is JsonTokenType.Null) continue;
                if (reader.TokenType is not JsonTokenType.StartObject) return false;
                if (!TryDelta(ref reader, ref fields)) return false;
            }
            else if (reader.ValueTextEquals("finish_reason"u8))
            {
                if (!TryString(ref reader, null, out fields.FinishReason)) return false;
            }
            else if (reader.ValueTextEquals("index"u8))
            {
                reader.Read();
                if (reader.TokenType is not JsonTokenType.Number || !reader.TryGetInt32(out _)) return false;
            }
            else
            {
                reader.Skip();
            }
        }
        return reader.TokenType is JsonTokenType.EndObject;
    }

    private static bool TryDelta(ref Utf8JsonReader reader, ref OpenAIStreamChunkFields fields)
    {
        while (reader.Read() && reader.TokenType is JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("content"u8))
            {
                if (!TryString(ref reader, null, out fields.Content)) return false;
            }
            else
            {
                reader.Skip();
            }
        }
        return reader.TokenType is JsonTokenType.EndObject;
    }

    private static bool TryUsage(ref Utf8JsonReader reader, ref OpenAIStreamChunkFields fields)
    {
        reader.Read();
        if (reader.TokenType is JsonTokenType.Null) return true;
        if (reader.TokenType is not JsonTokenType.StartObject) return false;

        fields.HasUsage = true;
        while (reader.Read() && reader.TokenType is JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("prompt_tokens"u8))
            {
                if (!TryInt(ref reader, out fields.PromptTokens)) return false;
            }
            else if (reader.ValueTextEquals("completion_tokens"u8))
            {
                if (!TryInt(ref reader, out fields.CompletionTokens)) return false;
            }
            else if (reader.ValueTextEquals("total_tokens"u8))
            {
                if (!TryInt(ref reader, out fields.TotalTokens)) return false;
            }
            else
            {
                reader.Skip();
            }
        }
        return reader.TokenType is JsonTokenType.EndObject;
    }

    private static bool TryInt(ref Utf8JsonReader reader, out int value)
    {
        value = 0;
        reader.Read();
        return reader.TokenType is JsonTokenType.Number && reader.TryGetInt32(out value);
    }

    /// <summary>The id, object and model repeat in every chunk of a reply, so a value equal to the one already held is returned as that same string.</summary>
    private static bool TryString(ref Utf8JsonReader reader, string known, out string value)
    {
        value = null;
        reader.Read();
        if (reader.TokenType is JsonTokenType.Null) return true;
        if (reader.TokenType is not JsonTokenType.String) return false;
        value = known != null && reader.ValueTextEquals(known) ? known : reader.GetString();
        return true;
    }
}
#endif
