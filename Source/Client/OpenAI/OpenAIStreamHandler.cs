using System;
using System.Text;
using RimTalk.Util;

namespace RimTalk.Client.OpenAI;

/// <summary>
/// A custom download handler that processes Server-Sent Events (SSE) streams for OpenAI.
/// </summary>
public class OpenAIStreamHandler(Action<string> onContentReceived)
{
    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private readonly StringBuilder _buffer = new();
    private readonly StringBuilder _fullText = new();
    private readonly StringBuilder _allReceivedData = new();
    private string _id;
    private string _object;
    private long _created;
    private string _model;
    private string _finishReason;
    private Usage _usage;

    public string DetectedError { get; private set; }

    // Called by the HTTP stream reader. Kept as ReceiveData so existing addon patches still apply.
    public bool FeedBytes(byte[] data, int dataLength) => ReceiveData(data, dataLength);

#if V1_7
    /// <summary>Same line handling as the net48 body below, decoding into a pooled buffer and handing ProcessLine one string per line.</summary>
    protected bool ReceiveData(byte[] data, int dataLength)
    {
        if (data == null || dataLength == 0) return false;

        var chars = System.Buffers.ArrayPool<char>.Shared.Rent(_decoder.GetCharCount(data, 0, dataLength, false));
        try
        {
            var decoded = chars.AsSpan(0, _decoder.GetChars(data, 0, dataLength, chars, 0, false));
            _allReceivedData.Append(decoded);

            while (true)
            {
                var lineEnd = decoded.IndexOf('\n');
                if (lineEnd < 0) break;
                var line = decoded[..lineEnd];
                decoded = decoded[(lineEnd + 1)..];

                if (_buffer.Length > 0)
                {
                    _buffer.Append(line);
                    var joined = _buffer.ToString();
                    _buffer.Clear();
                    ProcessLine(joined.Trim());
                }
                else if (!line.IsEmpty)
                {
                    ProcessLine(line.Trim().ToString());
                }
            }

            _buffer.Append(decoded);
        }
        finally
        {
            System.Buffers.ArrayPool<char>.Shared.Return(chars);
        }
        return true;
    }
#else
    protected bool ReceiveData(byte[] data, int dataLength)
    {
        if (data == null || dataLength == 0) return false;

        int charCount = _decoder.GetCharCount(data, 0, dataLength, false);
        char[] chars = new char[charCount];
        _decoder.GetChars(data, 0, dataLength, chars, 0, false);
        string chunk = new string(chars);
        _buffer.Append(chunk);
        _allReceivedData.Append(chunk);
        
        string bufferContent = _buffer.ToString();
        string[] lines = bufferContent.Split(['\n'], StringSplitOptions.RemoveEmptyEntries);

        _buffer.Clear();
        if (!bufferContent.EndsWith("\n"))
        {
            _buffer.Append(lines[lines.Length - 1]);
        }

        int linesToProcess = bufferContent.EndsWith("\n") ? lines.Length : lines.Length - 1;
        for (int i = 0; i < linesToProcess; i++)
        {
            ProcessLine(lines[i].Trim());
        }
        return true;
    }
#endif

    public void Flush()
    {
        if (_buffer.Length > 0)
        {
            ProcessLine(_buffer.ToString().Trim());
            _buffer.Clear();
        }
    }

    private void ProcessLine(string line)
    {
        if (!line.StartsWith("data: ")) return;
        string jsonData = line.Substring(6);

        if (jsonData.Trim() == "[DONE]")
            return;

        try
        {
#if V1_7
            if (TryProcessChunkFields(jsonData)) return;
#endif
            var openAIChunk = JsonUtil.DeserializeFromJson<OpenAIStreamChunk>(jsonData);

            if (openAIChunk?.Error != null)
            {
                DetectedError = openAIChunk.Error.Message;
                return;
            }

            if (!string.IsNullOrEmpty(openAIChunk?.Id))
            {
                _id = openAIChunk.Id;
                _object = openAIChunk.Object;
                _created = openAIChunk.Created;
                _model = openAIChunk.Model;
            }

            if (openAIChunk?.Choices != null && openAIChunk.Choices.Count > 0)
            {
                var choice = openAIChunk.Choices[0];
                var content = choice?.Delta?.Content;
                if (!string.IsNullOrEmpty(content))
                {
                    _fullText.Append(content);
                    onContentReceived?.Invoke(content);
                }

                if (!string.IsNullOrEmpty(choice?.FinishReason))
                {
                    _finishReason = choice.FinishReason;
                }
            }

            if (openAIChunk?.Usage != null)
            {
                _usage = openAIChunk.Usage;
            }
        }
        catch (Exception ex)
        {
            string error = ErrorUtil.ExtractErrorMessage(jsonData);
            if (!string.IsNullOrEmpty(error))
            {
                DetectedError = error;
                return;
            }
            Logger.Warning($"Failed to parse stream chunk: {ex.Message}\nJSON: {jsonData}");
        }
    }

#if V1_7
    /// <summary>Applies an ordinary chunk exactly as the serializer path below would, without the serializer; false sends the chunk down that path.</summary>
    private bool TryProcessChunkFields(string jsonData)
    {
        // JsonUtil.Sanitize strips code fences from the whole chunk, so a fence delta keeps going through it.
        if (jsonData.Contains("```")) return false;
        if (!OpenAIStreamChunkReader.TryRead(jsonData, _id, _object, _model, out var chunk)) return false;

        if (!string.IsNullOrEmpty(chunk.Id))
        {
            _id = chunk.Id;
            _object = chunk.Object;
            _created = chunk.Created;
            _model = chunk.Model;
        }

        if (!string.IsNullOrEmpty(chunk.Content))
        {
            _fullText.Append(chunk.Content);
            onContentReceived?.Invoke(chunk.Content);
        }

        if (!string.IsNullOrEmpty(chunk.FinishReason))
        {
            _finishReason = chunk.FinishReason;
        }

        if (chunk.HasUsage)
        {
            _usage = new Usage
            {
                PromptTokens = chunk.PromptTokens,
                CompletionTokens = chunk.CompletionTokens,
                TotalTokens = chunk.TotalTokens
            };
        }

        return true;
    }
#endif

    public string GetFullText() => _fullText.ToString();
    
    public int GetTotalTokens()
    {
        if (_usage == null) return 0;
        return _usage.TotalTokens > 0 ? _usage.TotalTokens : _usage.PromptTokens + _usage.CompletionTokens;
    }
    public string GetAllReceivedText() => _allReceivedData.ToString();

    public string GetRawJson()
    {
        var response = new OpenAIResponse
        {
            Id = _id,
            Object = _object,
            Created = _created,
            Model = _model,
            Choices =
            [
                new Choice
                {
                    Index = 0,
                    Message = new Message
                    {
                        Role = "assistant",
                        Content = GetFullText()
                    },
                    FinishReason = _finishReason
                }
            ],
            Usage = _usage
        };
        return JsonUtil.SerializeToJson(response);
    }
}