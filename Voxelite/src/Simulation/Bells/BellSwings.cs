using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Simulation.Bells;

/// <summary>
/// The bells that are swinging after a stroke (<see cref="BlockType.IsBell"/>). A stroke is a state write
/// (<see cref="BellState"/>) made by the authoritative side; every side starts the swing and the sound from the
/// write it sees, so nothing here is saved or sent. While a bell swings its cell is in
/// <see cref="ChunkManager.SwingingCells"/>, out of the chunk mesh, and the bell pass draws it leaning
/// (<see cref="Active"/>); when it hangs still the cell goes back with one remesh. The bell collides as if it hung
/// still. GL-free; main thread only.
/// </summary>
public sealed class BellSwings(ChunkManager chunks)
{
    private readonly record struct Swing(ushort Id, Vector3 Push, Vector2 Carry, float Age);

    private readonly Dictionary<(int X, int Y, int Z), Swing> _swings = [];
    private readonly List<BellSwing> _active = [];
    // Scratch, so no pass edits the table it walks
    private readonly List<(int X, int Y, int Z)> _keys = [];

    /// <summary>Raised with the middle of a bell as it is struck: each side sounds the bells it sees.</summary>
    public event Action<Vector3>? Rung;

    /// <summary>The bells swinging this tick, as of the last <see cref="Update"/>.</summary>
    public IReadOnlyList<BellSwing> Active => _active;

    /// <summary>Whether the bell at the cell takes a stroke now: it was not struck a moment ago.</summary>
    public bool CanRing((int X, int Y, int Z) cell) =>
        !_swings.TryGetValue(cell, out var swing) || swing.Age >= BellConfig.RingCooldownSeconds;

    /// <summary>
    /// Starts the swing of the bell <paramref name="id"/> at the cell, about to take <paramref name="struckState"/>.
    /// Call it before the state write, so the remesh that write triggers already leaves the bell out. A bell still
    /// swinging keeps the lean it had and loses it over the new swing. Any other block is ignored.
    /// </summary>
    public void Start((int X, int Y, int Z) cell, ushort id, byte struckState)
    {
        if (BlockType.ById[id] is not { IsBell: true }) return;
        var carry = _swings.TryGetValue(cell, out var running) ? LeanOf(running) : Vector2.Zero;
        _swings[cell] = new Swing(id, BellState.PushOf(struckState), carry, 0f);
        chunks.SwingingCells.Add(cell.X, cell.Y, cell.Z);
        Rung?.Invoke(new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f));
    }

    /// <summary>
    /// Advances every swing by <paramref name="deltaTime"/> and rebuilds <see cref="Active"/>. A bell that hangs still
    /// again, or is no longer in its cell (broken, unloaded), hands the cell back to the chunk mesh.
    /// </summary>
    public void Update(float deltaTime)
    {
        _active.Clear();
        if (_swings.Count == 0) return;
        _keys.Clear();
        _keys.AddRange(_swings.Keys);
        foreach (var cell in _keys)
        {
            var swing = _swings[cell];
            swing = swing with { Age = swing.Age + deltaTime };
            if (swing.Age >= BellConfig.SwingSeconds
                || !chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var held, out _) || held != swing.Id)
            {
                End(cell);
                continue;
            }

            _swings[cell] = swing;
            _active.Add(new BellSwing(new Vector3(cell.X, cell.Y, cell.Z), swing.Id, LeanOf(swing)));
        }
    }

    private static Vector2 LeanOf(in Swing swing)
    {
        var lean = MathUtils.ToRadians(BellConfig.SwingDegrees)
                   * MathUtils.DampedWobble(swing.Age / BellConfig.SwingSeconds, BellConfig.SwingCycles);
        var kept = 1f - MathUtils.EaseOutCubic(swing.Age / BellConfig.CarrySeconds);
        return new Vector2(swing.Push.X, swing.Push.Z) * lean + swing.Carry * kept;
    }

    private void End((int X, int Y, int Z) cell)
    {
        _swings.Remove(cell);
        chunks.SwingingCells.Remove(cell.X, cell.Y, cell.Z);
        var position = new Vector3(cell.X, cell.Y, cell.Z);
        var chunkPos = VoxelCoords.ChunkPosOf(position);
        if (chunks.Chunks.ContainsKey(chunkPos))
            chunks.ImmediateRemeshWithBorders(chunkPos, position);
    }
}
