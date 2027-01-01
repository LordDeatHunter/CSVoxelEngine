using System.Numerics;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// The quiet loops of the stations at work near the listener that no machine drives: a lit campfire's crackle and an alembic
/// simmering what steam smelts in it. Read from the stations every side has, all of a kind sharing one loop
/// (<see cref="HeldLoops"/>). Never built on a headless server. Main thread only.
/// </summary>
internal sealed class StationLoops(World world)
{
    /// <summary>One frame of the loops near <paramref name="listener"/>.</summary>
    internal void Tick(Vector3 listener)
    {
        foreach (var fire in world.Stations.Campfires.LitCells)
            Hold(SfxLibrary.CampfireCrackleGroup, fire + new Vector3(0.5f), AudioConfig.CampfireRangeBlocks, listener);
        foreach (var (cell, state) in world.Stations.Works.Alembics.All)
            if (state is { InputCount: > 0, Steamed: true, Full: false })
                Hold(SfxLibrary.AlembicSimmerGroup, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f), AudioConfig.AlembicRangeBlocks, listener);
    }

    private void Hold(string group, Vector3 at, float range, Vector3 listener)
    {
        if (Vector3.DistanceSquared(at, listener) <= range * range) world.Sounds.Hold(group, at, range: range);
    }
}
