using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Electricity;

/// <summary>
/// The danger of a live bare wire (<see cref="ElectricManager.IsLive"/>): twice a second every body within
/// <see cref="ElectricConfig.ShockBlocks"/> of one, wherever along its sag, gets the <c>electrocuted</c> effect for a
/// moment, whose ticks deal the damage, throw the sparks, show the icon and name the death like any other effect's. Each
/// body asks only the wires in the few coarse blocks of space around it (<see cref="WireGraph.Near"/>), so neither many
/// wires nor many mobs cost anything. A bird on a wire answers for that wire alone (<see cref="FlyingAnimal.WireAtFeet"/>),
/// so one on rubber is safe beside a bare one, and a shocked mob is told (<see cref="Mob.OnShocked"/>). Authoritative side only; a creative player is immune.
/// </summary>
internal sealed class WireShock(World world, WireGraph graph, ElectricManager manager)
{
    private const string EffectName = "electrocuted";
    private const string BuzzSfx = "spell_fizzle";
    private const float BuzzVolume = 0.7f;

    // A player's body: the eye hangs above its middle
    private static readonly Vector3 PlayerHalf = new(0.3f, 0.9f, 0.3f);

    private readonly HashSet<int> _near = [];
    private float _nextIn;

    /// <summary>One frame.</summary>
    public void Update(float deltaTime)
    {
        _nextIn -= deltaTime;
        if (_nextIn > 0f) return;
        _nextIn = ElectricConfig.ShockSeconds;
        if (graph.Spans.Count == 0) return;
        foreach (var target in world.Director.RefreshTargets())
        {
            var middle = target.Eye - new Vector3(0f, Camera.EyeHeight - PlayerHalf.Y, 0f);
            if (!target.IsImmune && LiveWireAt(middle, PlayerHalf) != null && StatusEffects.Apply(target, EffectName)) Buzz(middle);
        }
        foreach (var mob in world.Mobs)
        {
            var half = new Vector3(mob.BodyHalfExtent, mob.BodyHalfHeight, mob.BodyHalfExtent);
            var wire = mob is FlyingAnimal { WireAtFeet: { } own }
                ? Shocks(own, mob.Position, half) ? own : null
                : LiveWireAt(mob.Position, half);
            if (wire == null || !StatusEffects.Apply(mob, EffectName)) continue;
            Buzz(mob.Position);
            mob.OnShocked(wire.Curve.Nearest(mob.Position));
        }
    }

    private WireSpan? LiveWireAt(Vector3 center, Vector3 half)
    {
        _near.Clear();
        graph.Near(center, half, ElectricConfig.ShockBlocks, _near);
        foreach (var id in _near)
        {
            var span = graph.Spans[id];
            if (Shocks(span, center, half)) return span;
        }
        return null;
    }

    private bool Shocks(WireSpan span, Vector3 center, Vector3 half) =>
        span.Curve.ComesWithin(ElectricConfig.ShockBlocks, center, half) && manager.IsLive(span);

    private void Buzz(Vector3 at) => world.Sounds.PlayAt(BuzzSfx, at, volume: BuzzVolume);
}
