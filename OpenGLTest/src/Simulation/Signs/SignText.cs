using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VoxelEngine.Simulation.Signs;

/// <summary>The rules of a sign's writing (GL-free): always <see cref="SignConfig.Lines"/> lines of printable ASCII, which
/// is all the font draws, none longer than <see cref="SignConfig.MaxLineLength"/>.</summary>
public static class SignText
{
    /// <summary><paramref name="lines"/> as a sign keeps them: missing lines blank, extra ones and every character the
    /// font cannot draw dropped, long ones cut and trailing spaces trimmed.</summary>
    public static string[] Clean(IReadOnlyList<string?>? lines)
    {
        var clean = new string[SignConfig.Lines];
        for (var i = 0; i < clean.Length; i++)
            clean[i] = CleanLine(lines != null && i < lines.Count ? lines[i] : null);
        return clean;
    }

    /// <summary>Whether nothing is written on any line.</summary>
    public static bool IsBlank(IReadOnlyList<string> lines) => lines.All(string.IsNullOrWhiteSpace);

    private static string CleanLine(string? line)
    {
        var text = new StringBuilder(SignConfig.MaxLineLength);
        foreach (var c in line ?? "")
        {
            if (text.Length == SignConfig.MaxLineLength) break;
            if (c is >= ' ' and <= '~') text.Append(c);
        }
        return text.ToString().TrimEnd();
    }
}
