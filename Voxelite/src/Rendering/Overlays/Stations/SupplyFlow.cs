namespace VoxelEngine.Rendering.Overlays.Stations;

/// <summary>How the items in a glass pipe on a machine's screen behave.</summary>
internal enum SupplyFlow : byte
{
    /// <summary>They run along it.</summary>
    Moving,

    /// <summary>They wait where they are.</summary>
    Still,

    /// <summary>They stand end to end: nothing at the far end takes them.</summary>
    Packed,
}
