using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Content.Aspects;

/// <summary>
/// One compiled aspect of magic from <c>assets/data/aspects/&lt;name&gt;.json</c>, immutable: the items that carry
/// it and what studying them in the codex teaches, stage by stage. A player's progress is how many of its
/// items they have studied (<see cref="Studies"/>); nothing else is stored per aspect.
/// </summary>
public sealed class Aspect
{
    private readonly Dictionary<ushort, int> _counts = new();

    internal Aspect(string name, string displayName, string description, Vector3 colorSrgb,
        IReadOnlyList<AspectItem> items, IReadOnlyList<AspectStage> stages)
    {
        Name = name;
        DisplayName = displayName;
        Description = description;
        ColorSrgb = colorSrgb;
        Items = items;
        Stages = stages;
        foreach (var item in items) _counts[item.Id] = item.Count;
    }

    /// <summary>The file name the aspect was loaded from, without extension: its id.</summary>
    public string Name { get; }

    /// <summary>The name shown to the player.</summary>
    public string DisplayName { get; }

    /// <summary>One line the codex shows under the name; empty when the file gives none.</summary>
    public string Description { get; }

    /// <summary>The aspect's sRGB color.</summary>
    public Vector3 ColorSrgb { get; }

    /// <summary>The items that carry the aspect, in file order.</summary>
    public IReadOnlyList<AspectItem> Items { get; }

    /// <summary>The stages, by rising <see cref="AspectStage.Studies"/>.</summary>
    public IReadOnlyList<AspectStage> Stages { get; }

    /// <summary>How many of <paramref name="item"/> one study spends; 0 when it does not carry the aspect.</summary>
    public int CountOf(ushort item) => _counts.GetValueOrDefault(item);

    /// <summary>How many of the aspect's items are in <paramref name="studied"/>.</summary>
    public int Studies(IReadOnlySet<ushort> studied)
    {
        var count = 0;
        foreach (var item in Items)
            if (studied.Contains(item.Id)) count++;
        return count;
    }

    /// <summary>Whether <paramref name="studied"/> reaches the aspect's last stage: nothing is left to learn from it.</summary>
    public bool IsMastered(IReadOnlySet<ushort> studied) => Studies(studied) >= Stages[^1].Studies;
}
