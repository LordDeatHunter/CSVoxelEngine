using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Simulation;

/// <summary>
/// What draws the scavengers (<see cref="Vulture"/>), kept on the authoritative side: the carrion a kill leaves
/// (where a mob died of its wounds lies meat for <see cref="VultureConfig.CarrionSeconds"/>, or until it is eaten up
/// a bite at a time), and each frame every vulture's briefing (<see cref="Vulture.Brief"/>): the nearest carrion in
/// its range, the nearest weakened player to circle over, and whether a healthy player crowds it. A mob that only
/// faded out leaves nothing, nor does an ambient one, a critter or a vulture. A client keeps none of this: its
/// vultures mirror what the server's do. GL-free.
/// </summary>
public sealed class Scavenging
{
    private const int MaxCarrion = 24;

    private readonly List<Carrion> _carrion = [];

    private sealed class Carrion(Vector3 at)
    {
        public Vector3 At { get; } = at;
        public float Left { get; set; } = VultureConfig.CarrionSeconds;
        public int Bites { get; set; } = VultureConfig.CarrionBites;
    }

    /// <summary>How many carrion spots lie in the world now.</summary>
    public int Count => _carrion.Count;

    /// <summary>The bites left on the carrion nearest <paramref name="at"/>, 0 when there is none.</summary>
    public int BitesNear(Vector3 at) => Nearest(at, float.MaxValue) is { } carrion ? carrion.Bites : 0;

    /// <summary>Lays carrion at ground point <paramref name="at"/>, unless some already lies within
    /// <see cref="VultureConfig.CarrionMergeBlocks"/> (one kill is one meal however long its body lies there).</summary>
    public void Leave(Vector3 at)
    {
        if (Nearest(at, VultureConfig.CarrionMergeBlocks) != null) return;
        if (_carrion.Count >= MaxCarrion) _carrion.RemoveAt(0);
        _carrion.Add(new Carrion(at));
    }

    /// <summary>One frame: the kills among <paramref name="mobs"/> (every live mob of the world) become carrion, old
    /// carrion rots away, and every vulture among <paramref name="animals"/> is briefed and its bites taken.</summary>
    public void Update(float deltaTime, IReadOnlyList<Mob> mobs, IReadOnlyList<Animal> animals,
        IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (!mob.IsDying || !mob.IsDead || mob.IsAmbient || mob is Vulture) continue;
            if (mob is Animal animal && WildlifeSpecies.IsCritter(animal.Kind)) continue;
            Leave(mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f));
        }

        for (var i = _carrion.Count - 1; i >= 0; i--)
        {
            _carrion[i].Left -= deltaTime;
            if (_carrion[i].Left <= 0f || _carrion[i].Bites <= 0) _carrion.RemoveAt(i);
        }

        for (var i = 0; i < animals.Count; i++)
        {
            if (animals[i] is not Vulture vulture || vulture.IsDying) continue;
            var meal = Nearest(vulture.Position, VultureConfig.CarrionRangeBlocks);
            if (meal != null && vulture.TakeBite()) meal.Bites--;
            vulture.Brief(meal?.At, WatchedNear(vulture.Position, targets), IsCrowded(vulture.Position, targets));
        }
    }

    private Carrion? Nearest(Vector3 at, float range)
    {
        Carrion? best = null;
        var bestSquared = range * range;
        foreach (var carrion in _carrion)
        {
            var squared = Vector3.DistanceSquared(carrion.At, at);
            if (squared > bestSquared) continue;
            best = carrion;
            bestSquared = squared;
        }
        return best;
    }

    // The eye of the nearest weakened player a vulture would wheel over
    private static Vector3? WatchedNear(Vector3 at, IReadOnlyList<IMobTarget> targets)
    {
        Vector3? best = null;
        var bestSquared = VultureConfig.WatchRangeBlocks * VultureConfig.WatchRangeBlocks;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead || !Vulture.IsWatched(target.HealthFraction)) continue;
            var squared = HorizontalSquared(target.Eye, at);
            if (squared > bestSquared) continue;
            best = target.Eye;
            bestSquared = squared;
        }
        return best;
    }

    // Whether a player it would not fight stands too close for a vulture on the ground
    private static bool IsCrowded(Vector3 at, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead || Vulture.IsPrey(target.HealthFraction)) continue;
            if (HorizontalSquared(target.Eye, at) <= VultureConfig.ShyRangeBlocks * VultureConfig.ShyRangeBlocks) return true;
        }
        return false;
    }

    private static float HorizontalSquared(Vector3 a, Vector3 b) =>
        (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);
}
