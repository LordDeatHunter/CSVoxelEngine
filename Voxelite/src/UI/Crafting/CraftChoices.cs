using System.Collections.Generic;

namespace VoxelEngine.UI.Crafting;

/// <summary>
/// The way a player last picked for each item that can be made in several: the crafting list repeats it without asking.
/// Part of the inventory, so it is saved with the player and the server, which keeps it from the crafts it accepts, sends
/// it back with every snapshot.
/// </summary>
public sealed class CraftChoices
{
    private readonly Dictionary<ushort, CraftChoice> _byResult = new();

    /// <summary>Every kept way.</summary>
    public IReadOnlyCollection<CraftChoice> All => _byResult.Values;

    /// <summary>The way kept for <paramref name="resultId"/>, or null.</summary>
    public CraftChoice? Of(ushort resultId) => _byResult.GetValueOrDefault(resultId);

    /// <summary>Keeps <paramref name="choice"/> for the item it makes.</summary>
    public void Keep(CraftChoice choice) => _byResult[choice.Recipe.ResultId] = choice;

    /// <summary>Forgets every way and keeps <paramref name="choices"/> instead (a restored save, a server's snapshot).</summary>
    public void Replace(IEnumerable<CraftChoice> choices)
    {
        _byResult.Clear();
        foreach (var choice in choices) Keep(choice);
    }
}
