namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

/// <summary>What a smaller deck round a waystone terrace is for (<see cref="TerraceWings"/> builds them). A terrace never has two of a
/// kind.</summary>
internal enum TerraceWingKind
{
    /// <summary>Down a stair: a low table with mats round it.</summary>
    Tea,

    /// <summary>Up a stair: a bell in a frame over the open sky, and a bench.</summary>
    Lookout,

    /// <summary>Over a bridge: beds of plants on both sides of a stone lantern.</summary>
    Garden,

    /// <summary>Down a stair: the keeper's bed behind paper screens.</summary>
    Nook,
}
