using System;
using System.Collections.Generic;

namespace VoxelEngine.Commands.Arguments;

/// <summary>Free text: the rest of the line, its words joined by single spaces. It completes nothing.</summary>
public sealed class TextArgument : IArgumentType
{
    public bool TakesRest => true;

    public bool TryParse(ReadOnlySpan<string> tokens, CommandSource source, out object value, out string error)
    {
        value = string.Join(' ', tokens);
        error = "";
        return true;
    }

    public void Suggest(CommandSource source, int tokenIndex, string typed, List<Suggestion> into)
    {
    }
}
