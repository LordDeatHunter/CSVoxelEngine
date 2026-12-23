using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>
/// A Magma Elemental fought headless, the way the world runs it: a cave manager ticks the body and its fight against
/// stub fighters, in the flat arena a boss outside any volcano gets (the same ring, arms and stations, arm 0 along +X).
/// </summary>
internal sealed class MagmaFightRig
{
    public const float Step = 0.05f;

    /// <summary>The middle of the arena's opening, on the lava's surface.</summary>
    public static readonly Vector3 Center = new(500.5f, 60f, 500.5f);

    private readonly ChunkManager _chunks = new(null!);
    private readonly List<IMobTarget> _targets = [];

    public MagmaFightRig(int seed, params StubTarget[] fighters) : this(seed, fighters, null)
    {
    }

    /// <summary>A fight whose body a save recorded at <paramref name="savedHealth"/>.</summary>
    public MagmaFightRig(int seed, StubTarget[] fighters, int? savedHealth)
    {
        TestContent.EnsureLoaded();
        Mobs = new CaveMobManager(null, null, null, elementalType: EntityRegistry.Require(MagmaElemental.EntityName));
        Boss = (MagmaElemental)Mobs.Spawn(MagmaElemental.EntityName,
            Center + new Vector3(0f, MagmaElementalConfig.SubmergedHeight * 0.5f, 0f), tier: 0)!;
        _targets.AddRange(fighters);
        if (savedHealth is { } health) Boss.RestoreState(health, 0f, Vector3.Zero);
        // Its first frame builds its fight
        Tick();
        Fight.Random = new Random(seed);
    }

    public CaveMobManager Mobs { get; }
    public DropManager Drops { get; } = new();
    public MagmaElemental Boss { get; }
    public MagmaFight Fight => Boss.Fight!;
    public MagmaArena Arena => Boss.Arena!;

    /// <summary>A fighter standing at an offset from the arena's center, feet on the lava's level.</summary>
    public static StubTarget FighterAt(float dx, float dz) =>
        new(StubTarget.EyeAt(Center + new Vector3(dx, 0f, dz)));

    public static Vector3 FeetOf(IMobTarget target) => target.Eye - new Vector3(0f, VoxelEngine.Player.Camera.EyeHeight, 0f);

    public void Tick() => Mobs.Update(Step, _chunks, Drops, _targets);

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

    /// <summary>A player's blow of <paramref name="amount"/>, through whatever its crust turns.</summary>
    public void Strike(int amount) => Boss.TakeDamage(Boss.ScaleDamage(amount, Boss.Position));

    /// <summary>Fights on until it can be hurt (up, awake, unshielded).</summary>
    public void UntilVulnerable() =>
        Xunit.Assert.True(RunUntil(() => Boss.IsVulnerable, 30f), "the elemental never became vulnerable");
}
