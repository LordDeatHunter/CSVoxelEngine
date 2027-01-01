using System;
using System.Text;

namespace VoxelEngine.Networking;

/// <summary>
/// The one rule for a player's name, which keys their save file on a server (<see cref="Saves.ServerPlayerSaves"/>): between
/// <see cref="MinLength"/> and <see cref="MaxLength"/> characters of printable ASCII with no spaces. The multiplayer menu's
/// name field refuses anything else (<see cref="Validate"/>); a server cleans whatever name a client sends with
/// <see cref="Sanitize"/>. A fresh install picks a random <see cref="NewDefault"/>, so two players who never typed a name
/// still connect as different people. GL-free.
/// </summary>
public static class PlayerNames
{
    public const int MinLength = 2;
    public const int MaxLength = 16;

    /// <summary>The name a server falls back to when a client's name has nothing usable in it.</summary>
    public const string Fallback = "Player";

    /// <summary>Whether <paramref name="c"/> may stand in a name: printable ASCII, never a space.</summary>
    public static bool IsNameChar(char c) => c is > ' ' and <= '~';

    /// <summary>Whether <paramref name="name"/> follows the rule as it stands.</summary>
    public static bool IsValid(string? name)
    {
        if (name is null || name.Length is < MinLength or > MaxLength) return false;
        foreach (var c in name)
            if (!IsNameChar(c)) return false;
        return true;
    }

    /// <summary>Why <paramref name="input"/> (trimmed) cannot be a name, or null when it can, with the trimmed name in
    /// <paramref name="name"/>.</summary>
    public static string? Validate(string input, out string name)
    {
        name = input.Trim();
        foreach (var c in name)
            if (!IsNameChar(c))
                return c == ' ' ? "A name cannot contain spaces" : "A name may only use letters, digits and symbols";
        if (name.Length < MinLength) return $"A name needs at least {MinLength} characters";
        return name.Length > MaxLength ? $"A name can have at most {MaxLength} characters" : null;
    }

    /// <summary>A client's requested name made legal: every character the rule refuses dropped, cut to
    /// <see cref="MaxLength"/>, and <see cref="Fallback"/> when fewer than <see cref="MinLength"/> remain.</summary>
    public static string Sanitize(string? requested)
    {
        if (requested == null) return Fallback;
        var kept = new StringBuilder(Math.Min(requested.Length, MaxLength));
        foreach (var c in requested)
        {
            if (!IsNameChar(c)) continue;
            kept.Append(c);
            if (kept.Length == MaxLength) break;
        }
        return kept.Length < MinLength ? Fallback : kept.ToString();
    }

    /// <summary>A fresh install's name: <see cref="Fallback"/> and four random digits.</summary>
    public static string NewDefault(Random random) => $"{Fallback}{random.Next(10000):D4}";
}
