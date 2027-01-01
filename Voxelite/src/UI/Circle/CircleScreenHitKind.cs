namespace VoxelEngine.UI.Circle;

/// <summary>What a point on the circle screen is over.</summary>
public enum CircleScreenHitKind : byte
{
    /// <summary>Off the table.</summary>
    None,

    /// <summary>The table, on nothing in particular.</summary>
    Table,

    /// <summary>An aspect's cell in the orb pack; the index is its place in the pack's list.</summary>
    Orb,

    /// <summary>The heart of the circle.</summary>
    Heart,

    /// <summary>A ring place; the index is the place.</summary>
    Place,

    /// <summary>A spell slot of the staff; the index is the slot.</summary>
    Slot,

    Bind,

    Clear,

    Close,
}
