using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;

namespace VoxelEngine.Simulation.Doors;

/// <summary>
/// The side-hinged doors that are swinging (<see cref="BlockType.SideHinged"/>). The state byte flips at once, as it
/// always did; this only carries the quarter second in between: while a door swings, its two cells sit in
/// <see cref="ChunkManager.SwingingCells"/> (out of the chunk mesh and out of the block collision), the panel is
/// drawn turning (<c>DoorPasses</c>), then the cells go back to the chunk with one remesh. The turning panel passes
/// through every body; only those standing where it comes to rest are moved aside (<see cref="DoorPush"/>), and one
/// that could not be can still walk out before the door is solid again (<see cref="Release"/>). A swing reversed
/// midway turns back from where the panel stands. Every side runs it from the state flips it sees (the toggle, or a
/// server's block change on a client), so it is never saved or sent. GL-free; main thread only.
/// </summary>
public sealed class DoorSwings(ChunkManager chunks)
{
    private readonly Dictionary<(int X, int Y, int Z), (ushort LowerId, byte State, float Progress)> _swings = [];
    private readonly List<DoorSwing> _active = [];
    // Scratch: the doors to end, then the doors to advance, so no pass edits the table it walks
    private readonly List<(int X, int Y, int Z)> _keys = [];
    // The arrived doors that wait for whoever stands in them, by lower cell
    private readonly List<(int X, int Y, int Z)> _held = [];

    /// <summary>Raised when a door really starts to swing (<see cref="Start"/>), with the middle of the door and
    /// whether it opens: each side sounds the doors it sees.</summary>
    public event Action<Vector3, bool>? SwingStarted;

    /// <summary>Raised when a block that only flips opens or shuts with a sound of its own
    /// (<see cref="BlockType.OpenSfx"/>), with that group and the middle of its cell.</summary>
    public event Action<string, Vector3>? Flipped;

    /// <summary>The doors swinging this tick, as of the last <see cref="Update"/>.</summary>
    public IReadOnlyList<DoorSwing> Active => _active;

    /// <summary>
    /// Starts the swing of the door one of whose halves is the cell (x, y, z), holding <paramref name="id"/> and
    /// about to take <paramref name="targetState"/>. Call it before the state write, so the remesh that write
    /// triggers already leaves the door out. A second call for the same door and direction (its other half) changes
    /// nothing; a block that is not side-hinged swings nothing and is only heard (<see cref="Flipped"/>).
    /// </summary>
    public void Start(int x, int y, int z, ushort id, byte targetState)
    {
        if (BlockType.ById[id] is not { } type) return;
        if (!type.SideHinged)
        {
            if (type.OpenSfx is { } sfx) Flipped?.Invoke(sfx, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));
            return;
        }
        if (type.LowerHalfId != 0)
        {
            id = type.LowerHalfId;
            y--;
        }

        var progress = 0f;
        if (_swings.TryGetValue((x, y, z), out var running))
        {
            if (DoorState.IsOpen(running.State) == DoorState.IsOpen(targetState)) return;
            // Turned back midway: the eased curve is symmetric, so the mirrored progress is the same angle
            progress = 1f - running.Progress;
        }

        _swings[(x, y, z)] = (id, targetState, progress);
        SwingStarted?.Invoke(new Vector3(x + 0.5f, y + 1f, z + 0.5f), DoorState.IsOpen(targetState));
        chunks.SwingingCells.Add(x, y, z);
        chunks.SwingingCells.Add(x, y + 1, z);
    }

    /// <summary>
    /// Advances every swing by <paramref name="deltaTime"/> and rebuilds <see cref="Active"/>. A door whose panel
    /// arrived last tick, or whose lower cell no longer holds it (broken, unloaded), hands its cells back to the
    /// chunk mesh first.
    /// </summary>
    public void Update(float deltaTime)
    {
        foreach (var swing in _active)
        {
            var key = ((int)swing.Cell.X, (int)swing.Cell.Y, (int)swing.Cell.Z);
            if (swing.Done || !chunks.TryGetCell(key.Item1, key.Item2, key.Item3, out var held, out _) || held != swing.LowerId)
                _keys.Add(key);
        }
        foreach (var key in _keys)
        {
            Hold(key);
            End(key);
        }

        _keys.Clear();
        _keys.AddRange(_swings.Keys);
        _active.Clear();
        foreach (var key in _keys)
        {
            var (lowerId, state, progress) = _swings[key];
            progress = MathF.Min(progress + deltaTime / DoorConfig.SwingSeconds, 1f);
            _swings[key] = (lowerId, state, progress);
            var turned = MathUtils.EaseInOutCubic(progress);
            _active.Add(new DoorSwing(new Vector3(key.X, key.Y, key.Z), lowerId, state,
                DoorState.IsOpen(state) ? turned : 1f - turned, progress >= 1f));
        }
        _keys.Clear();
    }

    /// <summary>
    /// Makes every arrived door solid again that nobody stands in. Call it each tick after <see cref="Update"/>, before
    /// any body moves, with the players this side moves or judges and the mobs it knows.
    /// </summary>
    internal void Release(IReadOnlyList<IMobTarget> players, IReadOnlyList<Mob> mobs)
    {
        for (var i = _held.Count - 1; i >= 0; i--)
        {
            var (x, y, z) = _held[i];
            // Swinging again: its next arrival holds it anew
            if (!_swings.ContainsKey((x, y, z)) && DoorOccupancy.IsOccupied(x, y, z, chunks, players, mobs)) continue;
            _held.RemoveAt(i);
            chunks.OccupiedDoors.Remove(x, y, z);
            chunks.OccupiedDoors.Remove(x, y + 1, z);
        }
    }

    private void Hold((int X, int Y, int Z) key)
    {
        if (!_held.Contains(key)) _held.Add(key);
        chunks.OccupiedDoors.Add(key.X, key.Y, key.Z);
        chunks.OccupiedDoors.Add(key.X, key.Y + 1, key.Z);
    }

    // Hands a door's two cells back to the chunk mesh and the block collision
    private void End((int X, int Y, int Z) key)
    {
        if (!_swings.Remove(key)) return;
        for (var dy = 0; dy < 2; dy++)
        {
            chunks.SwingingCells.Remove(key.X, key.Y + dy, key.Z);
            var cell = new Vector3(key.X, key.Y + dy, key.Z);
            var chunkPos = VoxelCoords.ChunkPosOf(cell);
            if (chunks.Chunks.ContainsKey(chunkPos))
                chunks.ImmediateRemeshWithBorders(chunkPos, cell);
        }
    }
}
