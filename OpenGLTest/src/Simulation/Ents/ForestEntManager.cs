using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Particles;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Ents;

/// <summary>
/// Runs the <see cref="ForestEnt"/>s: ticks each one's fight and bills its blows, and reports its death once
/// (<see cref="Defeated"/>). One never spawns or fades by itself and is never saved: <see cref="EntGrove"/> raises one
/// asleep on each site near somebody, and one asleep with nobody near any more is set aside without a trace. Main thread
/// only.
/// </summary>
public sealed class ForestEntManager : RealmMobManager<ForestEnt>
{
    private readonly EntityType _type;
    private ChunkManager? _chunks;

    public ForestEntManager(EntityType type, MobCaps? caps = null) : base(caps)
    {
        ForestEnt.ValidateContent(type);
        _type = type;
    }

    /// <summary>The dice of the fights; a test seeds its own.</summary>
    internal Random Random { get; set; } = Random.Shared;

    /// <summary>Called once for each ent that died.</summary>
    internal Action<ForestEnt>? Defeated { get; set; }

    /// <summary>The body height of the kind named <paramref name="kind"/>, 0 for one this manager does not run.</summary>
    public static float HeightOf(string kind) =>
        string.Equals(kind, ForestEnt.EntityName, StringComparison.OrdinalIgnoreCase) ? ForestEntConfig.Height : 0f;

    /// <summary>Stands one asleep with its foot at <paramref name="feet"/>, looking along <paramref name="yaw"/>; null with
    /// no room under the mob cap.</summary>
    internal ForestEnt? Raise(Vector3 feet, float yaw)
    {
        var ent = Spawn(ForestEnt.EntityName, feet + new Vector3(0f, ForestEntConfig.Height * 0.5f, 0f), spawnIn: false);
        ent?.Root(feet, yaw);
        return ent;
    }

    /// <inheritdoc />
    protected override ForestEnt? Create(string kind, Vector3 position, bool spawnIn)
    {
        if (HeightOf(kind) <= 0f) return null;
        var ent = new ForestEnt(_type, position);
        ent.Fighting.Random = Random;
        return ent;
    }

    /// <summary>Keeps the local player out of the trunk of every ent asleep: as a tree it is as solid as any other.</summary>
    internal void KeepOut(Camera camera, ChunkManager chunks)
    {
        foreach (var ent in Mobs)
        {
            if (!ent.Dormant || ent.IsDying) continue;
            const float half = ForestEntConfig.TrunkHalfExtent;
            BodyCollision.PushOutOfBox(camera, ent.Feet - new Vector3(half, 0f, half),
                ent.Feet + new Vector3(half, ent.BodyHeight, half), chunks);
        }
    }

    /// <summary>One frame of every ent and its fight.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, IReadOnlyList<IMobTarget> targets,
        BlockDebrisSystem? debris = null)
    {
        _chunks = chunks;
        UpdateMobs(deltaTime, chunks, drops, targets, debris, ForestEntConfig.SetAsideBlocks);
        foreach (var ent in Mobs)
        {
            if (!ent.IsDead || ent.DefeatReported) continue;
            ent.DefeatReported = true;
            Defeated?.Invoke(ent);
        }
    }

    /// <inheritdoc />
    protected override void Attack(ForestEnt mob, IReadOnlyList<IMobTarget> targets)
    {
        if (_chunks == null) return;
        mob.Fighting.Update(FrameDelta, _chunks, targets);
        foreach (var blow in mob.Fighting.Blows)
            Hit(blow.Target, blow.Damage, blow.Kind, blow.From, blow.Speed, blow.Lift, mob.LabelName);
    }

    // Its fight aims by itself, at everybody round it
    /// <inheritdoc />
    protected override int PickTarget(ForestEnt mob, IReadOnlyList<IMobTarget> targets, float deltaTime, ChunkManager chunks) => -1;

    /// <inheritdoc />
    protected override Vector3? WanderGoalOf(ForestEnt mob, IReadOnlyList<IMobTarget> targets, float deltaTime,
        ChunkManager chunks) => null;

    // Awake it never fades: with nobody left it goes back to sleep first
    /// <inheritdoc />
    protected override bool StaysForever(ForestEnt mob) => true;

    /// <summary>One asleep out of everybody's reach (<see cref="ForestEnt.IsKept"/>), or over a chunk that unloaded, is
    /// simply gone: its site raises it again.</summary>
    protected override bool Park(ForestEnt mob) => true;

    /// <inheritdoc />
    protected override float ShoveSpeedOf(ForestEnt mob) => 0f;
}
