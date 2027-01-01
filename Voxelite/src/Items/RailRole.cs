namespace VoxelEngine.Items;

/// <summary>What an item does with the railway (JSON <c>rail</c>, <see cref="Item.Rail"/>).</summary>
public enum RailRole : byte
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Lays track: a click sets a span's start, a second its end, and the span costs these by its length.</summary>
    Track = 1,

    /// <summary>Sets a plain minecart down on the track it is clicked on.</summary>
    Cart = 2,

    /// <summary>Sets a chest cart down on the track it is clicked on.</summary>
    ChestCart = 3,
}
