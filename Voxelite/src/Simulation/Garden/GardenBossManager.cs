using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Particles;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// Runs the Lost Garden's bosses, the <see cref="OldBloom"/> and the <see cref="AntleredOne"/>: raises one in its hall
/// (<see cref="TryRaise"/>), ticks its fight and bills the fight's blows, brings in the room mobs it calls
/// (<see cref="SpawnAdd"/>) and reports its death once (<see cref="Defeated"/>). A boss sleeps until somebody comes, heals
/// and sleeps again when its hall stands empty, never fades out and is never saved: whoever owns the dungeon keeps its
/// wounds (<see cref="WoundsIn"/>) and raises it again. A boss made by a plain forced spawn (a scenario, a test) finds its hall by itself
/// (<see cref="GardenArenaSurvey"/>). Main thread only.
/// </summary>
public sealed class GardenBossManager : RealmMobManager<GardenBoss>
{
    // No player's distance ends a boss: only its death does
    private const float DespawnRadius = float.PositiveInfinity;

    private readonly EntityType? _bloomType;
    private readonly EntityType? _stagType;

    /// <param name="bloomType">The Old Bloom's kind, null when content has none.</param>
    /// <param name="stagType">The Antlered One's kind, null when content has none.</param>
    public GardenBossManager(EntityType? bloomType, EntityType? stagType, MobCaps? caps = null) : base(caps)
    {
        if (bloomType != null) OldBloom.ValidateContent(bloomType);
        if (stagType != null) AntleredOne.ValidateContent(stagType);
        _bloomType = bloomType;
        _stagType = stagType;
    }

    /// <summary>The dice of a raised boss's fight; a test seeds its own.</summary>
    internal Random Random { get; set; } = Random.Shared;

    /// <summary>Called once for each boss that died in a fight or outright: its entity name and the hall it died in.</summary>
    public Action<string, GardenArena>? Defeated { get; set; }

    /// <summary>Puts a room mob a fight called into the world and gives it back, or null when it does not fit there. Unset,
    /// no boss calls any.</summary>
    internal Func<GardenCall, Mob?>? SpawnAdd { get; set; }

    /// <summary>Whether <paramref name="mob"/> was called by a boss still fighting, which no save keeps: the fight itself
    /// is not saved either.</summary>
    public bool Owns(Mob mob)
    {
        foreach (var boss in Mobs)
            if (boss.Adds.Holds(mob)) return true;
        return false;
    }

    /// <summary>
    /// Raises the boss named <paramref name="entityName"/>, asleep, in the middle of <paramref name="arena"/>. False for a
    /// name that is no garden boss, a hall that has one already (a dying one too), or with no room under the mob cap. It wakes
    /// with <paramref name="wounds"/> (<see cref="GardenBoss.Wounds"/>) when a save kept some.
    /// </summary>
    public bool TryRaise(string entityName, GardenArena arena, float[]? wounds = null)
    {
        foreach (var other in Mobs)
            if (other.Arena is { } taken && arena.Contains(taken.Floor)) return false;
        if (Spawn(entityName, arena.Floor + new Vector3(0f, HeightOf(entityName) * 0.5f, 0f), spawnIn: false) is not { } boss)
            return false;
        boss.Enter(arena);
        boss.Fight!.Random = Random;
        boss.KeepWounds(wounds);
        return true;
    }

    /// <summary>What a fight has left of the living boss of <paramref name="arena"/>; null for a whole one, or none.</summary>
    public float[]? WoundsIn(GardenArena arena)
    {
        foreach (var boss in Mobs)
            if (!boss.IsDying && !boss.IsDead && boss.Arena is { } own && arena.Contains(own.Floor)) return boss.Wounds;
        return null;
    }

    /// <summary>Lets the living boss of <paramref name="arena"/> and the mobs it called fade away, without loot and without a
    /// defeat; nothing happens in a hall without one.</summary>
    public void LetGo(GardenArena arena)
    {
        foreach (var boss in Mobs)
        {
            if (boss.IsDying || boss.IsDead || boss.Arena is not { } own || !arena.Contains(own.Floor)) continue;
            boss.Adds.SendAway();
            boss.BeginDying();
        }
    }

    /// <summary>The body height of the kind named <paramref name="kind"/>, 0 for one this manager does not run.</summary>
    public static float HeightOf(string kind) =>
        Is(kind, OldBloom.EntityName) ? GardenBossConfig.BloomHeight
        : Is(kind, AntleredOne.EntityName) ? GardenBossConfig.AntleredHeight
        : 0f;

    private static bool Is(string kind, string name) => string.Equals(kind, name, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    protected override GardenBoss? Create(string kind, Vector3 position, bool spawnIn)
    {
        if (_bloomType != null && Is(kind, OldBloom.EntityName)) return new OldBloom(_bloomType, position);
        if (_stagType != null && Is(kind, AntleredOne.EntityName)) return new AntleredOne(_stagType, position);
        return null;
    }

    /// <summary>One frame of every boss and its fight.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, IReadOnlyList<IMobTarget> targets,
        BlockDebrisSystem? debris = null)
    {
        UpdateMobs(deltaTime, chunks, drops, targets, debris, DespawnRadius);
        // By index: whoever hears of a defeat may raise the next boss
        for (var i = Mobs.Count - 1; i >= 0; i--)
        {
            var boss = Mobs[i];
            if (!boss.IsDead || boss.DefeatReported || boss.Arena is not { } arena) continue;
            boss.DefeatReported = true;
            boss.Adds.SendAway();
            Defeated?.Invoke(boss.Type.Name, arena);
        }
    }

    /// <inheritdoc />
    protected override void Attack(GardenBoss mob, IReadOnlyList<IMobTarget> targets)
    {
        if (mob.Fight is not { } fight) return;
        mob.Adds.Spawn = SpawnAdd;
        fight.Update(FrameDelta, targets);
        foreach (var blow in fight.Blows)
            Hit(blow.Target, blow.Damage, blow.Kind, blow.From, blow.Speed, blow.Lift, mob.LabelName);
    }

    // --- The shared frame ---

    // A fight aims by itself, at everybody in its hall
    /// <inheritdoc />
    protected override int PickTarget(GardenBoss mob, IReadOnlyList<IMobTarget> targets, float deltaTime, ChunkManager chunks) => -1;

    /// <inheritdoc />
    protected override Vector3? WanderGoalOf(GardenBoss mob, IReadOnlyList<IMobTarget> targets, float deltaTime,
        ChunkManager chunks) => null;

    /// <inheritdoc />
    protected override bool StaysForever(GardenBoss mob) => true;

    /// <inheritdoc />
    protected override float ShoveSpeedOf(GardenBoss mob) => 0f;
}
