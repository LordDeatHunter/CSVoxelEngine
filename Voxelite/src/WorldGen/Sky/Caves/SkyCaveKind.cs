namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>What made the caves of a sky island: the shape of their passages and chambers (<see cref="SkyCaveCarver"/>), and
/// with the biome what lies in them.</summary>
internal enum SkyCaveKind : byte
{
    /// <summary>Round passages the wind wore smooth, winding between domed chambers.</summary>
    WindTube,

    /// <summary>Narrow tall cracks with sharp turns, whose chambers are clefts.</summary>
    Fissure,

    /// <summary>Low wide halls with pillars left standing in them.</summary>
    Cavern,

    /// <summary>Tight passages to small round pockets lined with sapphire.</summary>
    CrystalPocket,
}
