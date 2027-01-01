namespace VoxelEngine.Magic.Arcana;

/// <summary>What became of one ring place in a compiled circle, for a screen to draw.</summary>
public enum PlaceState : byte
{
    /// <summary>No orb there.</summary>
    Empty,

    /// <summary>The orb adds its own traits.</summary>
    Active,

    /// <summary>The orb sits next to its opposite and does nothing.</summary>
    Cancelled,

    /// <summary>The orb fused with a neighbor; the pair adds the fused aspect's traits once.</summary>
    Fused,
}
