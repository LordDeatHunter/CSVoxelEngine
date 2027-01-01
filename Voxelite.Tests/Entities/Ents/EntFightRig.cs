using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Ents;

namespace VoxelEngine.Tests.Entities.Ents;

/// <summary>
/// A forest ent fought headless, the way the world runs it: its manager stands it asleep on a wide grass floor and ticks the
/// body and its fight against stub fighters.
/// </summary>
internal sealed class EntFightRig
{
    public const float Step = 0.05f;

    /// <summary>The foot of the tree, on the floor's top.</summary>
    public static readonly Vector3 Home = new(8.5f, 1f, 8.5f);

    private readonly DropManager _drops = new();

    public EntFightRig(int seed, params StubTarget[] fighters)
    {
        TestContent.EnsureLoaded();
        Chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("grass").Id);
        Manager = new ForestEntManager(EntityRegistry.Require(ForestEnt.EntityName)) { Random = new Random(seed) };
        Fighters.AddRange(fighters);
        Ent = Manager.Raise(Home, MathF.PI * 0.5f)!;
    }

    public ChunkManager Chunks { get; }
    public ForestEntManager Manager { get; }
    public ForestEnt Ent { get; }
    public List<IMobTarget> Fighters { get; } = [];

    /// <summary>A fighter with its feet at an offset from the tree's.</summary>
    public static StubTarget FighterAt(float dx, float dz) => new(StubTarget.EyeAt(Home + new Vector3(dx, 0f, dz)));

    public void Tick() => Manager.Update(Step, Chunks, _drops, Fighters);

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
        var before = Ent.Health;
        Ent.TakeDamage(Ent.ScaleDamage(amount, from));
        return before - Ent.Health;
    }

    /// <summary>Strikes it awake and lets it climb out of the ground.</summary>
    public void Wake()
    {
        Strike(1, Home + new Vector3(2f, 1f, 0f));
        Xunit.Assert.True(RunUntil(() => Ent.IsBoss, 10f), "it never came out of the ground");
    }
}
