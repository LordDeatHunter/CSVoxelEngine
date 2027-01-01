namespace VoxelEngine.WorldGen.Ranges;

/// <summary>A mountainside a trail can be laid out on (<see cref="TrailWalk"/>): its smooth surface, without the ribs,
/// ledges and slabs that dress it.</summary>
internal interface ITrailFace
{
    /// <summary>The smooth surface's height at (x, z), and the height of the ground it rises from.</summary>
    float SurfaceAt(float x, float z, out float ground);

    /// <summary>The foot a walk of this <paramref name="hash"/> starts from.</summary>
    bool TryFoot(ulong hash, out float x, out float z);

    /// <summary>Whether the mountain stands whole at (x, z), with no gap, shore or other face there.</summary>
    bool IsWhole(float x, float z);
}
