namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>The build of an organic sky island (<see cref="SkyIslandForms"/>): how its lobes are laid out.</summary>
public enum SkyIslandForm
{
    /// <summary>One broad body over a rounded hull, often with a smaller lobe or two fused to its side.</summary>
    Hull,

    /// <summary>A wide, low plate.</summary>
    Flat,

    /// <summary>Taller than it is wide.</summary>
    Tall,

    /// <summary>Several bodies of different sizes and heights fused into one.</summary>
    Cluster,

    /// <summary>A chain of lobes bent round an open bay.</summary>
    Crescent,

    /// <summary>A body with a hole right through it, from side to side or from top to bottom.</summary>
    Pierced,

    /// <summary>Two bodies with a stone arch over the drop between them.</summary>
    Arch,

    /// <summary>A body with a stem on it that carries a shelf out over the land below.</summary>
    Ledge,

    /// <summary>Two bodies joined by a thin neck of rock.</summary>
    Neck,

    /// <summary>A low top over a deep pointed root hung with stalactites: the old cone, now the exception.</summary>
    Shard,
}
