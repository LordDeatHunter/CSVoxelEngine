using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dummies;

namespace VoxelEngine.Simulation.Dummies;

/// <summary>
/// Owns the world's training dummies: setting one up (<see cref="TryPlace"/>), taking it down (<see cref="Remove"/>) and
/// their frame, which floats a damage number for every hit they took, whatever dealt it. They stay until somebody takes
/// them down: no player's distance fades them, and they are in no <see cref="MobCaps"/> count, so they never keep a mob
/// from spawning. On a client the list holds the server's as mirrors. Main thread only.
/// </summary>
internal sealed class TrainingDummies(World world, ChunkManager chunks, bool serverMode)
{
    private readonly EntityType? _type = EntityRegistry.TryGet(TrainingDummy.EntityName);
    private readonly List<TrainingDummy> _dummies = [];
    private readonly List<int> _hits = [];

    /// <summary>Every dummy standing.</summary>
    internal IReadOnlyList<TrainingDummy> All => _dummies;

    /// <summary>Whether <paramref name="name"/> is the entity this runs, with its content registered.</summary>
    internal bool Knows(string name) =>
        _type != null && string.Equals(name, _type.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a dummy can be set up on the aimed cell <paramref name="hit"/> at the face <paramref name="normal"/>, and
    /// where its feet go: the middle of the cell in front of the face (or of the aimed cell itself, when that is a plant
    /// a body stands in), its whole body clear of blocks and of the other dummies. A client judges the same rule.
    /// </summary>
    internal bool CanPlace(Vector3 hit, Vector3 normal, out Vector3 feet)
    {
        var cell = hit.BlockCell();
        feet = default;
        if (_dummies.Count >= DummyConfig.MaxPlaced || !chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)) return false;
        if (BlockType.IsSolid(id))
            cell = (cell.X + (int)normal.X, cell.Y + (int)normal.Y, cell.Z + (int)normal.Z);
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out _, out _)) return false;

        feet = new Vector3(cell.X + 0.5f, cell.Y, cell.Z + 0.5f);
        var center = CenterAt(feet);
        var half = new Vector3(DummyConfig.HalfWidth, DummyConfig.Height * 0.5f, DummyConfig.HalfWidth);
        // A hair off the ground, which the body stands on and does not overlap
        if (BoxSweep.IsColliding(center + new Vector3(0f, 0.01f, 0f), half, chunks)) return false;
        foreach (var other in _dummies)
        {
            var d = Vector3.Abs(other.Position - center);
            if (d.X < half.X * 2f && d.Z < half.Z * 2f && d.Y < half.Y * 2f) return false;
        }
        return true;
    }

    /// <summary>Sets a dummy up where <see cref="CanPlace"/> allows, facing the eye it was placed from.</summary>
    internal bool TryPlace(string entity, Vector3 hit, Vector3 normal, Vector3 eye)
    {
        if (!Knows(entity) || !CanPlace(hit, normal, out var feet)) return false;
        var to = eye - feet;
        if (Spawn(CenterAt(feet), MathF.Atan2(-to.X, -to.Z)) is not { } placed) return false;
        world.Sounds.PlayAt("place_wood", placed.Position);
        world.Director.RefreshMobs();
        return true;
    }

    /// <summary>The body center of a dummy whose post stands at <paramref name="feet"/>.</summary>
    internal static Vector3 CenterAt(Vector3 feet) => feet + new Vector3(0f, DummyConfig.Height * 0.5f, 0f);

    /// <summary>Adds a dummy at a body center (placed, restored, mirrored or spawned by a scenario); null without its
    /// content.</summary>
    internal TrainingDummy? Spawn(Vector3 center, float yaw, bool spawnIn = true)
    {
        if (_type == null) return null;
        var dummy = new TrainingDummy(_type, center, yaw, spawnIn);
        _dummies.Add(dummy);
        return dummy;
    }

    /// <summary>Takes a dummy out of the world at once, leaving nothing.</summary>
    internal bool Remove(TrainingDummy dummy) => _dummies.Remove(dummy);

    /// <summary>The authoritative frame.</summary>
    internal void Update(float deltaTime)
    {
        foreach (var dummy in _dummies)
        {
            dummy.Update(deltaTime, chunks);
            // A burning dummy scorches nothing around it
            dummy.Effects.TakeBlockActions();
            ShowHits(dummy);
        }
    }

    /// <summary>A client's frame of its mirrors.</summary>
    internal void AnimateMirrors(float deltaTime)
    {
        foreach (var dummy in _dummies)
        {
            dummy.AnimateMirror(deltaTime);
            ShowHits(dummy);
        }
    }

    private void ShowHits(TrainingDummy dummy)
    {
        _hits.Clear();
        dummy.TakeUnshownHits(_hits);
        if (serverMode) return;
        foreach (var amount in _hits) world.Strikes.ShowDamageNumber(dummy, amount);
    }
}
