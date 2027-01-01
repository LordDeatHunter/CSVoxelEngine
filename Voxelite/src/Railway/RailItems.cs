using VoxelEngine.Items;

namespace VoxelEngine.Railway;

/// <summary>
/// The item that plays each railway role (<see cref="Item.Rail"/>): what laying track pays and breaking it gives back, and
/// what a broken cart drops. Found by the role the item files name, never by id (the first item with the role wins).
/// Asked only on a player's action or a break, so it walks the registry each time.
/// </summary>
public static class RailItems
{
    /// <summary>The id of the item with <paramref name="role"/>, 0 when no item plays it.</summary>
    public static ushort Of(RailRole role)
    {
        ushort found = 0;
        foreach (var item in ItemRegistry.All)
            if (item.Rail == role && (found == 0 || item.Id < found))
                found = item.Id;
        return found;
    }
}
