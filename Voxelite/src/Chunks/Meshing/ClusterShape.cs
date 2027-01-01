namespace VoxelEngine.Chunks.Meshing;

/// <summary>What grows out of a block's open faces (<see cref="FaceCluster"/>).</summary>
public enum ClusterShape : byte
{
    /// <summary>Nothing: the faces stay flat.</summary>
    None,

    /// <summary>Tall, pointed crystals leaning away from each other (<c>crystals</c> in the block JSON).</summary>
    Spikes,

    /// <summary>Low, wide, flat-topped nuggets half sunk into the face (<c>rocks</c> in the block JSON).</summary>
    Rocks,
}
