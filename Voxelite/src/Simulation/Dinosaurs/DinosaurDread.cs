using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Simulation.Dinosaurs;

/// <summary>The other dinosaurs keep away from a T-rex, asleep or not: one that strolls within
/// <see cref="TRexConfig.DreadRangeBlocks"/> of it strolls off.</summary>
internal static class DinosaurDread
{
    /// <summary>Where <paramref name="mob"/> goes instead of its stroll among <paramref name="mobs"/>, straight away from the
    /// T-rex near it, or null for no reason to.</summary>
    public static Vector3? GoalOf(Animal mob, IReadOnlyList<Animal> mobs)
    {
        if (!mob.Type.IsDinosaur || mob is TRex) return null;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not TRex { IsDying: false } rex) continue;
            var away = (mob.Position - rex.Position) with { Y = 0f };
            var distance = away.Length();
            if (distance is > TRexConfig.DreadRangeBlocks or < 1e-3f) continue;
            return mob.Position + away / distance * 8f;
        }
        return null;
    }
}
