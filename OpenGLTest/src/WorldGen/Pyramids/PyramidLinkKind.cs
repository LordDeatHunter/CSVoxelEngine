namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>How two pyramid rooms are joined (<see cref="PyramidLink"/>).</summary>
public enum PyramidLinkKind : byte
{
    /// <summary>A three-wide doorway passage on one level.</summary>
    Door,
    /// <summary>A spiral stair from the lower room's middle up through the upper room's floor.</summary>
    Stair,
    /// <summary>A one-wide passage whose mouth is a breakable false wall.</summary>
    Hidden,
    /// <summary>The crypt's way into the treasury: a doorway sealed until the pharaoh dies.</summary>
    Sealed,
}
