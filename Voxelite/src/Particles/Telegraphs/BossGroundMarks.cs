using System.Collections.Generic;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.TowerMobs;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// Whose attacks are marked on the ground before they land (GL-free): a boss's (<see cref="Mob.IsBoss"/>, a mob with a boss
/// bar) and nobody else's. An ordinary mob is read from the pose it winds up in.
/// </summary>
public static class BossGroundMarks
{
    /// <summary>Appends the ground marks of every boss among <paramref name="mobs"/> to <paramref name="into"/>.</summary>
    public static void Collect(IReadOnlyList<Mob> mobs, List<GroundMark> into)
    {
        for (var i = 0; i < mobs.Count; i++)
        {
            if (!mobs[i].IsBoss) continue;
            switch (mobs[i])
            {
                case SkeletonKing king: KingGroundMarks.Collect(king, into); break;
                case MagmaElemental elemental: MagmaGroundMarks.Collect(elemental, into); break;
                case Sandworm worm: SandwormGroundMarks.Collect(worm, into); break;
                case GardenBoss boss: GardenGroundMarks.Collect(boss, into); break;
                case Pharaoh pharaoh: PharaohGroundMarks.Collect(pharaoh, into); break;
            }
        }
    }
}
