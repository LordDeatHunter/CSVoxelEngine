namespace VoxelEngine.WorldGen.Chambers;

/// <summary>How a passage joins two chambers.</summary>
internal enum PassageKind : byte
{
    /// <summary>A wide, tall opening: one room seen through into the next.</summary>
    Arch,
    /// <summary>A plain tunnel whose floor ramps from one room's floor to the other's.</summary>
    Slope,
    /// <summary>A crawl a block or two across, opening into the room beyond.</summary>
    Squeeze,
    /// <summary>A level run from the higher floor that ends in a lip over the lower one: the cave drop.</summary>
    Drop,
}
