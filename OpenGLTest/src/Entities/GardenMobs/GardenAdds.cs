using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The clock of the room mobs a garden boss keeps in its hall: at most <see cref="GardenBossConfig.AddsKept"/> alive, the
/// first a moment into the fight, and a pause before one that died is replaced. It only says when and where one is due;
/// the manager calls it in, and tells it how many still live. GL-free.
/// </summary>
internal sealed class GardenAdds
{
    // How near a fighter none is called in, and the room one needs
    private const float FighterRoom = 7f;
    private const float Clearance = 1.2f;
    private const int Tries = 32;

    private float _due = GardenBossConfig.FirstAddSeconds;
    private int _living;

    /// <summary>Back to the start of a fight.</summary>
    public void Reset()
    {
        _due = GardenBossConfig.FirstAddSeconds;
        _living = 0;
    }

    /// <summary>One frame with <paramref name="living"/> of them alive: true when one is to be called in now. Every death
    /// starts the pause again, so killing them buys time.</summary>
    public bool Tick(float deltaTime, int living)
    {
        if (living < _living) _due = MathF.Max(_due, GardenBossConfig.AddPauseSeconds);
        _living = living;
        _due -= deltaTime;
        return _due <= 0f && living < GardenBossConfig.AddsKept;
    }

    /// <summary>One was called in (<paramref name="came"/>), or could not be: the next try waits its pause either way.</summary>
    public void Called(bool came)
    {
        _due = came && _living + 1 < GardenBossConfig.AddsKept ? GardenBossConfig.FirstAddSeconds : GardenBossConfig.AddPauseSeconds;
        if (came) _living++;
    }

    /// <summary>How many live, as far as it knows.</summary>
    public int Living => _living;

    /// <summary>Open floor away from the boss and every fighter; the hall's middle when it is too full.</summary>
    public static Vector3 Spot(in GardenArena arena, Vector2 boss, IReadOnlyList<IMobTarget> fighters, Random random)
    {
        for (var tries = 0; tries < Tries; tries++)
        {
            var spot = arena.Center + new Vector2((random.NextSingle() * 2f - 1f) * (arena.HalfX - Clearance),
                (random.NextSingle() * 2f - 1f) * (arena.HalfZ - Clearance));
            if (arena.IsOpen(spot, Clearance) && Vector2.Distance(spot, boss) >= FighterRoom && FarFromAll(spot, fighters))
                return arena.OnFloor(spot);
        }
        return arena.OnFloor(arena.Clamp(arena.Center, Clearance));
    }

    private static bool FarFromAll(Vector2 spot, IReadOnlyList<IMobTarget> fighters)
    {
        for (var i = 0; i < fighters.Count; i++)
            if (Vector2.Distance(spot, new Vector2(fighters[i].Eye.X, fighters[i].Eye.Z)) < FighterRoom) return false;
        return true;
    }
}
