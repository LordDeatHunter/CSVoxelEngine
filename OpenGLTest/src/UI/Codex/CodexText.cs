using System.Collections.Generic;
using VoxelEngine.Content.Aspects;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Codex;

/// <summary>The codex screen's words, GL-free: what it says about an aspect a player has or has not met, and after a study.</summary>
public static class CodexText
{
    public const string Title = "CODEX ARCANA";
    public const string Unknown = "???";
    public const string UnknownHint = "An aspect you have not met. Study something that carries it to learn its name.";
    public const string StudyLabel = "CAN BE STUDIED   (drag onto the book, or click)";
    public const string NothingToStudy = "Nothing you hold can be studied. Gather new things and come back.";
    public const string StudiedLabel = "STUDIED";
    public const string NoCodexHint = "Studying needs the Codex Arcana in your inventory.";

    /// <summary>Whether a player who has studied <paramref name="studied"/> has met <paramref name="aspect"/>: one study names it.</summary>
    public static bool IsMet(Aspect aspect, IReadOnlySet<ushort> studied) => aspect.Studies(studied) > 0;

    /// <summary>The toast after <paramref name="item"/> was studied, with how many runes it revealed.</summary>
    public static string Studied(ushort item, int learned) =>
        learned <= 0 ? $"Studied {Inventory.DisplayName(item)}"
        : learned == 1 ? $"Studied {Inventory.DisplayName(item)}: a new rune is revealed"
        : $"Studied {Inventory.DisplayName(item)}: {learned} new runes are revealed";

    /// <summary>Why the study strip's item cannot be studied yet: how many more are needed.</summary>
    public static string NeedMore(CodexRow row) => $"Needs {row.Need} {Inventory.DisplayName(row.Id)} (you hold {row.Have})";
}
