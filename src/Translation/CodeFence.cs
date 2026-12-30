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
            if (match.Success) opening = match.Groups[1].Value;
            return match.Success;
        }
        if (match.Success && match.Groups[1].Value.StartsWith(opening, StringComparison.Ordinal) && line[match.Length..].Trim().Length == 0)
            opening = null;
        return true;
    }
}
