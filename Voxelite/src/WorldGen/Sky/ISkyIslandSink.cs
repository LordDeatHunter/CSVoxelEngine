namespace VoxelEngine.WorldGen.Sky;

/// <summary>What a walk over the islands of a box hands each one to.</summary>
internal interface ISkyIslandSink
{
    void Add(in SkyIsland island);
}
