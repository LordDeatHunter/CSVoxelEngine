using System;
using System.Collections.Generic;

namespace VoxelEngine.Map.Waypoints;

/// <summary>
/// The local player's waypoints in one world, in the order they were made: their own, those taken from the chat and the
/// one their last death left. Kept on this machine only (<see cref="Saves.Waypoints.WaypointKeeper"/>); the server hears of
/// one only when it is shared. <see cref="Version"/> moves with every change, for the pins, the list and the saves. GL-free;
/// main thread only.
/// </summary>
public sealed class WaypointBook
{
    private readonly List<Waypoint> _items = [];
    private int _lastId;

    public IReadOnlyList<Waypoint> Items => _items;

    public int Version { get; private set; }

    /// <summary>The death waypoint, or null when no death left one (or it was deleted).</summary>
    public Waypoint? Death => _items.FindIndex(w => w.IsDeath) is >= 0 and var i ? _items[i] : null;

    // The death waypoint takes nobody's place
    private bool IsFull => _items.Count - (Death == null ? 0 : 1) >= WaypointConfig.MaxCount;

    /// <summary>The waypoint known by <paramref name="id"/>, or null when it is gone.</summary>
    public Waypoint? Find(int id) => IndexOf(id) is >= 0 and var i ? _items[i] : null;

    /// <summary>A name for the next waypoint that no other one has: "Waypoint 1", "Waypoint 2", ...</summary>
    public string NextName()
    {
        for (var n = 1; ; n++)
        {
            var name = $"Waypoint {n}";
            if (!_items.Exists(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase))) return name;
        }
    }

    /// <summary>The palette color after the newest waypoint's, so waypoints made one after another differ.</summary>
    public byte NextColor() =>
        _items.FindLastIndex(w => !w.IsDeath) is >= 0 and var i ? (byte)((_items[i].Color + 1) % WaypointPalette.Count) : (byte)0;

    /// <summary>Makes a waypoint; the player may mark one block twice. Never <see cref="WaypointAdd.Known"/>.</summary>
    public WaypointAdd Create(in WaypointShare waypoint)
    {
        if (IsFull) return WaypointAdd.Full;
        Append(waypoint, isDeath: false);
        return WaypointAdd.Added;
    }

    /// <summary>Takes a shared waypoint, unless one of the player's own already marks its block.</summary>
    public WaypointAdd AddShared(in WaypointShare waypoint)
    {
        var (x, y, z) = (waypoint.X, waypoint.Y, waypoint.Z);
        return _items.Exists(w => !w.IsDeath && w.X == x && w.Y == y && w.Z == z) ? WaypointAdd.Known : Create(waypoint);
    }

    /// <summary>Renames and recolors one; false when it is gone or the death waypoint.</summary>
    public bool Edit(int id, string name, byte color)
    {
        var i = IndexOf(id);
        if (i < 0 || _items[i].IsDeath) return false;
        var edited = _items[i] with { Name = name, Color = color };
        if (edited == _items[i]) return true;
        _items[i] = edited;
        Version++;
        return true;
    }

    /// <summary>Deletes one, the death waypoint included; false when it is gone already.</summary>
    public bool Delete(int id)
    {
        var i = IndexOf(id);
        if (i < 0) return false;
        _items.RemoveAt(i);
        Version++;
        return true;
    }

    /// <summary>The player died at this block: the last death's waypoint moves here, named with <paramref name="when"/>.</summary>
    public void MarkDeath(int x, int y, int z, string when)
    {
        _items.RemoveAll(w => w.IsDeath);
        if (WaypointShare.TryClean($"Death, {when}", 0, x, Math.Clamp(y, -WaypointConfig.MaxHeight, WaypointConfig.MaxHeight), z,
                out var at))
            Append(at, isDeath: true);
        Version++;
    }

    /// <summary>Puts a saved book in place of this one. What no waypoint can be is left out, and of several death waypoints
    /// only the last stays.</summary>
    public void Restore(IEnumerable<Waypoint> saved)
    {
        _items.Clear();
        foreach (var waypoint in saved)
        {
            if (!WaypointShare.TryClean(waypoint.Name, waypoint.Color, waypoint.X, waypoint.Y, waypoint.Z, out var clean)) continue;
            if (waypoint.IsDeath) _items.RemoveAll(w => w.IsDeath);
            else if (IsFull) continue;
            Append(clean, waypoint.IsDeath);
        }
        Version++;
    }

    private int IndexOf(int id) => _items.FindIndex(w => w.Id == id);

    private void Append(in WaypointShare at, bool isDeath)
    {
        _items.Add(new Waypoint(++_lastId, at.Name, at.Color, at.X, at.Y, at.Z, isDeath));
        Version++;
    }
}
