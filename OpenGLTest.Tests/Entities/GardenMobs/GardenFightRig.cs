using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>
/// A garden boss fought headless, the way the world runs it: its manager raises it in a hall given as plain data and ticks
/// the body and its fight against stub fighters.
/// </summary>
internal sealed class GardenFightRig
{
    public const float Step = 0.05f;
    public const float Half = 19f;

    /// <summary>The middle of the hall, on its floor.</summary>
    public static readonly Vector3 Center = new(500.5f, 60f, 500.5f);

    private readonly ChunkManager _chunks = new(null!);

    public GardenFightRig(string boss, int seed, IReadOnlyList<GardenPillar> pillars, params StubTarget[] fighters)
    {
        TestContent.EnsureLoaded();
        Arena = new GardenArena(Center, Half, Half, (int)Center.Y + 17, pillars);
        Manager = new GardenBossManager(EntityRegistry.Require(OldBloom.EntityName),
            EntityRegistry.Require(AntleredOne.EntityName)) { Random = new Random(seed) };
        Fighters.AddRange(fighters);
        Xunit.Assert.True(Manager.TryRaise(boss, Arena));
        Boss = Manager.Mobs[0];
    }

    public GardenArena Arena { get; }
    public GardenBossManager Manager { get; }
    public GardenBoss Boss { get; }
    public DropManager Drops { get; } = new();
    public List<IMobTarget> Fighters { get; } = [];

    /// <summary>Every room mob the boss called so far, oldest first (<see cref="AnswerCalls"/>). They stand where they came
    /// in: only the boss is ticked.</summary>
    public List<Mob> Called { get; } = [];

    /// <summary>A pillar three blocks thick, its middle at an offset from the hall's.</summary>
    public static GardenPillar PillarAt(float dx, float dz)
    {
        var middle = new Vector2(Center.X + dx, Center.Z + dz);
        return new GardenPillar(middle - new Vector2(1.5f), middle + new Vector2(1.5f));
    }

    /// <summary>A fighter with its feet at an offset from the middle of the floor.</summary>
    public static StubTarget FighterAt(float dx, float dz, float height = 0f) =>
        new(StubTarget.EyeAt(Center + new Vector3(dx, height, dz)));

    /// <summary>Answers every call of the boss with a real mob; <paramref name="heard"/> sees each call first.</summary>
    public void AnswerCalls(Action<GardenCall>? heard = null) => Manager.SpawnAdd = call =>
    {
        heard?.Invoke(call);
        var mob = GardenMobManager.Build(EntityRegistry.Require(call.Kind), call.Feet, default, spawnIn: false)!;
        Called.Add(mob);
        return mob;
    };

    /// <summary>Kills every called mob that still lives.</summary>
    public void KillCalled() => KillCalledDownTo(0);

    /// <summary>Kills called mobs, the oldest first, until only <paramref name="left"/> live.</summary>
    public void KillCalledDownTo(int left)
    {
        var alive = Called.FindAll(static mob => !mob.IsDead && !mob.IsDying);
        for (var i = 0; i < alive.Count - left; i++) alive[i].TakeDamage(alive[i].MaxHealth);
    }

    public void Tick() => Manager.Update(Step, _chunks, Drops, Fighters);

    /// <summary>Ticks until <paramref name="done"/> or <paramref name="seconds"/> ran out; whether it was reached.</summary>
    public bool RunUntil(Func<bool> done, float seconds, Action? eachTick = null)
    {
        for (var frame = 0; frame < (int)(seconds / Step); frame++)
        {
            if (done()) return true;
            Tick();
            eachTick?.Invoke();
        }
        return done();
    }

    public void Run(float seconds, Action? eachTick = null) => RunUntil(static () => false, seconds, eachTick);

    /// <summary>A player's blow of <paramref name="amount"/> from <paramref name="from"/>; the health it took.</summary>
    public int Strike(int amount, Vector3 from)
    {
        var before = Boss.Health;
        Boss.TakeDamage(Boss.ScaleDamage(amount, from));
        return before - Boss.Health;
    }
}
