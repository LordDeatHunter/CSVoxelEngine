using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Shrines;

namespace VoxelEngine.Simulation.Shrines;

/// <summary>
/// The bolt in the middle of a shrine's lower door, for whoever stands before it without having seen the riddle above. It is
/// heaved up a notch at a time and past the last one the door is free. How far it is up is its block's state, so everybody
/// sees the same and a save keeps it.
/// </summary>
internal static class DoorBolt
{
    /// <summary>What a heave came to.</summary>
    internal enum Outcome { Waits, Raised, Free }

    /// <summary>Heaves the bolt at <paramref name="at"/> up a notch. Nothing moves in a chunk that is not loaded.</summary>
    internal static Outcome Heave(ChunkManager chunks, TowerBlockWriter writer, (int X, int Y, int Z) at)
    {
        if (!chunks.TryGetCell(at.X, at.Y, at.Z, out var id, out var notch) || id != ShrinePalette.DoorBolt) return Outcome.Waits;
        if (notch + 1 >= BlockType.ById[id]!.StageCount) return Outcome.Free;
        return writer.TryReplace(at.X, at.Y, at.Z, id, id, (byte)(notch + 1)) == TowerWriteResult.Written ? Outcome.Raised : Outcome.Waits;
    }

    /// <summary>Puts the bolt into the shut door of a shrine whose chunk was saved before doors had one.</summary>
    internal static void Fit(TowerBlockWriter writer, JungleShrineRecord record)
    {
        var (x, y, z) = record.Site.Features.Bolt;
        if (!record.Opened) writer.TryReplace(x, y, z, ShrinePalette.Door, ShrinePalette.DoorBolt, 0);
    }
}
