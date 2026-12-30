namespace LinguaBridge;

/// <summary>Follows fenced Markdown code blocks from line to line.</summary>
internal struct CodeFence
{
    string? opening;

    internal readonly bool IsOpen => opening != null;

    /// <summary>Takes the next line. Returns true when it belongs to a block, including the lines that open and close it.</summary>
    internal bool Accept(string line)
    {
        var match = TextPatterns.Fence.Match(line);
        if (opening == null)
        {
            if (match.Success) opening = match.Groups["signs"].Value;
            return match.Success;
        }
        if (match.Success && !match.Groups["bullet"].Success && match.Groups["signs"].Value.StartsWith(opening, StringComparison.Ordinal)
            && line[match.Length..].Trim().Length == 0)
            opening = null;
        return true;
    }
}
