using VoxelEngine.Content;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Simulation.Lanterns;

/// <summary>
/// The fragile everfuel (<c>items/ores/fragile_everfuel.json</c>) a generated structure's lanterns come stocked with, and the
/// rule every item of the <c>vanishes_when_moved</c> tag follows: it exists only in the container it was put in, and is
/// deleted the moment it would leave it (a withdraw, the container lifted, broken or swept away). GL-free.
/// </summary>
public static class FragileFuel
{
    /// <summary>The tag of the items that vanish instead of moving.</summary>
    public const string VanishTag = "vanishes_when_moved";

    /// <summary>Whether <paramref name="id"/> vanishes instead of leaving its container.</summary>
    public static bool Vanishes(ushort id) => id != 0 && ContentRegistry.IsInTag(VanishTag, id);

    /// <summary>Deletes every vanishing item in <paramref name="storage"/>. Returns how many slots it cleared.</summary>
    public static int Strip(ChestState storage)
    {
        var cleared = 0;
        for (var i = 0; i < storage.SlotCount; i++)
        {
            if (storage[i].IsEmpty || !Vanishes(storage[i].Id)) continue;
            storage.Set(i, ChestSlot.Empty);
            cleared++;
        }
        return cleared;
    }

    /// <summary>A lantern's fuel as a generated structure stocks it: one fragile everfuel in its first slot.</summary>
    public static LanternState Stocked()
    {
        var state = new LanternState();
        state.Storage.Set(0, new ChestSlot(ContentRegistry.RequireItem("fragile_everfuel").Id, 1, null));
        return state;
    }
}
