using System.Numerics;
using System;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Phase: the spell passes through blocks to reach what is behind them (each form reads
/// <see cref="FormTuning.Phase"/>), and it shatters the glass and ice the world generated where it touches and around
/// where it lands (<see cref="FormWorld.Shatter"/>; a player-placed pane stays).</summary>
internal sealed class PhaseTrait : ISpellTrait
{
    public string Id => "phase";

    /// <summary>On yourself: a ping that outlines ores and mobs behind stone for a moment.</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.Ping(cast, strength);

    public void Tune(ref FormTuning tuning, int strength) => tuning.Phase += strength;

    public void OnCell(in TraitTouch touch)
    {
        if (touch.Cast.World.Shatters(touch.Cell)) touch.Cast.World.Shatter(touch.Cell);
    }

    public void OnLand(in TraitLand land)
    {
        var world = land.Cast.World;
        var reach = FieldTraitsConfig.PhaseShatterReach * land.Strength;
        var center = new Vector3(MathF.Floor(land.At.X), MathF.Floor(land.At.Y), MathF.Floor(land.At.Z));
        for (var dx = -reach; dx <= reach; dx++)
        for (var dy = -reach; dy <= reach; dy++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            var cell = center + new Vector3(dx, dy, dz);
            if (world.Shatters(cell)) world.Shatter(cell);
        }
    }
}
