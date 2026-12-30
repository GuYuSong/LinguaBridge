using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// Collects the segments of one text into few requests, because a provider's model takes seconds to answer even a short one.
/// Segments of different messages or chats never share a request.
/// </summary>
internal sealed class ProviderBatch(ModelProfile model, CancellationToken cancel)
{
    /// <summary>For all chats in this process together.</summary>
    const int MaxRequests = 4;
    static readonly SemaphoreSlim Slots = new(MaxRequests), Alone = new(1);

    /// <summary>Small requests that run side by side are faster, unless each one needs a process of its own.</summary>
    readonly (int Segments, int Length) limit = model.Host!.NeedsProcess ? (30, 3000) : (10, 1000);

    sealed record Segment(string Target, string Glossary, string Context, string Text)
    {
        internal readonly TaskCompletionSource<string> Translation = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal object ForModel => Context == "" ? new { Target, Glossary, Text } : (object)new { Target, Glossary, Context, Text };
    }

    readonly List<Segment> waiting = [];

    /// <summary>Ends all requests of this text when one of them has failed, because the whole text has failed then.</summary>
    readonly CancellationTokenSource stopping = CancellationTokenSource.CreateLinkedTokenSource(cancel);
    Exception? failure;

    internal Task<string> Translate(string target, string glossary, string context, string text)
    {
        var segment = new Segment(target, glossary, context, text);
        lock (waiting)
        {
            waiting.Add(segment);
            if (waiting.Count == 1) _ = Collect();
        }
        return segment.Translation.Task;
    }

    async Task Collect()
    {
        await Task.Delay(30); // The other segments of the text are queued right after the first one.
        List<Segment> collected;
        lock (waiting)
        {
            collected = [.. waiting];
            waiting.Clear();
        }
        for (var start = 0; start < collected.Count;)
        {
            var length = 0;
            var segments = collected.Skip(start).Take(limit.Segments)
                .TakeWhile((segment, position) => (length += segment.Text.Length + segment.Glossary.Length) <= limit.Length || position == 0).ToList();
            start += segments.Count;
            _ = Send(segments);
        }
    }

    async Task Send(List<Segment> segments)
    {
        try
        {
            if (await Request(segments)) return;
            // A model gets fewer segments wrong when it sees fewer of them.
            var results = await Task.WhenAll(segments.Chunk((segments.Count + 1) / 2).Select(Request));
            if (results.Contains(false)) throw new BridgeError("所选模型未按翻译格式返回文本");
        }
        catch (Exception error)
        {
            error = Interlocked.CompareExchange(ref failure, error, null) ?? error;
            stopping.Cancel();
            foreach (var segment in segments) segment.Translation.TrySetException(error);
        }
    }

    /// <summary>Returns false if the answer does not have a translation for each segment.</summary>
    async Task<bool> Request(IReadOnlyCollection<Segment> segments)
    {
        var answer = await Ask(Json.Write(new { requests = segments.Select(segment => segment.ForModel) }));
        var translations = (Json.TryParse(WithoutFence(answer.Trim()))?["translations"] as JsonArray)?
            .Select(item => item is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : "").ToList();
        if (translations?.Count != segments.Count || translations.Contains("")) return false;
        foreach (var (segment, translation) in segments.Zip(translations)) segment.Translation.TrySetResult(translation);
        return true;
    }

    async Task<string> Ask(string prompt)
    {
        var query = new ModelQuery(prompt, ModelQuery.TokenLimit);
        await Slots.WaitAsync(stopping.Token);
        var hadCompany = HasCompany;
        try { return await TranslationEngine.Complete(model, query, stopping.Token); }
        catch (ProviderRefusal) when (hadCompany || HasCompany)
        {
            // An account can allow few requests at the same time, or reserve a part of its budget for each. The next try is made alone.
        }
        finally { Slots.Release(); }

        await Alone.WaitAsync(stopping.Token);
        var taken = 0;
        try
        {
            for (; taken < MaxRequests; taken++) await Slots.WaitAsync(stopping.Token);
            return await TranslationEngine.Complete(model, query, stopping.Token);
        }
        finally
        {
            if (taken > 0) Slots.Release(taken);
            Alone.Release();
        }
    }

    /// <summary>Whether other requests are running besides the own one.</summary>
    static bool HasCompany => Slots.CurrentCount < MaxRequests - 1;

    /// <summary>Some models wrap the requested JSON in a Markdown code block.</summary>
    static string WithoutFence(string text)
    {
        const string fence = "```";
        var firstLine = text.IndexOf('\n');
        return text.StartsWith(fence) && text.EndsWith(fence) && firstLine >= fence.Length && firstLine < text.Length - fence.Length
            ? text[(firstLine + 1)..^fence.Length].Trim()
            : text;
    }
}
