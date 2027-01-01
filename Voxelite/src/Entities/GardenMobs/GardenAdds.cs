using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The room mobs a garden boss called into its hall and that still live. Its fight says when, which and where
/// (<see cref="TryCall"/>); this keeps count of exactly those, whatever else walks in, and makes sure none holds the fight
/// up: one that left the hall, or that nobody killed in <see cref="GardenBossConfig.AddLifeSeconds"/>, withers without
/// loot, as all do when the boss dies or sleeps again (<see cref="SendAway"/>). The authoritative side only. GL-free.
/// </summary>
internal sealed class GardenAdds
{
    // How near a fighter none is called in, and the room one needs
    private const float FighterRoom = 7f;
    private const float Clearance = 1.2f;
    private const int Tries = 32;

    private sealed class Add(Mob mob)
    {
        internal Mob Mob { get; } = mob;
        internal float Age { get; set; }
        internal float Outside { get; set; }
    }

    private readonly List<Add> _adds = [];

    /// <summary>Puts a called mob into the world and gives it back, or null when it does not fit there. Unset, nothing can
    /// be called.</summary>
    public Func<GardenCall, Mob?>? Spawn { get; set; }

    /// <summary>How many live.</summary>
    public int Living => _adds.Count;

    /// <summary>Whether <paramref name="mob"/> is one of them.</summary>
    public bool Holds(Mob mob)
    {
        foreach (var add in _adds)
            if (ReferenceEquals(add.Mob, mob)) return true;
        return false;
    }

    /// <summary>Calls one in; whether it came.</summary>
    public bool TryCall(in GardenCall call)
    {
        if (Spawn?.Invoke(call) is not { } mob) return false;
        _adds.Add(new Add(mob));
        return true;
    }

    /// <summary>One frame: forgets the dead and lets go of the ones outside <paramref name="arena"/> or past their time.</summary>
    public void Tick(float deltaTime, in GardenArena arena)
    {
        for (var i = _adds.Count - 1; i >= 0; i--)
        {
            var add = _adds[i];
            if (!add.Mob.IsDead && !add.Mob.IsDying)
            {
                add.Age += deltaTime;
                add.Outside = arena.Contains(add.Mob.Position) ? 0f : add.Outside + deltaTime;
                if (add.Age < GardenBossConfig.AddLifeSeconds && add.Outside < GardenBossConfig.AddStraySeconds) continue;
                add.Mob.BeginDying();
            }
            _adds.RemoveAt(i);
        }
    }

    /// <summary>Lets every one of them go, without loot.</summary>
    public void SendAway()
    {
        foreach (var add in _adds)
            if (!add.Mob.IsDead && !add.Mob.IsDying) add.Mob.BeginDying();
        _adds.Clear();
    }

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
