using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Core;

/// <summary>
/// An ordered set that counts its real changes in <see cref="Version"/>, so a consumer (the map's place pins) rebuilds only
/// when it moves: an add of a member already in it, a remove of one not in it and a replace by an equal list leave it
/// alone. The marked towers and the discovered dungeons are its lists. GL-free.
/// </summary>
public class VersionedSet<T> where T : IEquatable<T>
{
    private readonly List<T> _items = [];

    /// <summary>Moves whenever the set really changes.</summary>
    public int Version { get; private set; }

    public int Count => _items.Count;

    /// <summary>The members, oldest first.</summary>
    public IReadOnlyList<T> Items => _items;

    public bool Contains(T item) => _items.Contains(item);

    /// <summary>Adds <paramref name="item"/>; false when it was in already.</summary>
    public bool Add(T item)
    {
        if (Contains(item)) return false;
        _items.Add(item);
        Version++;
        return true;
    }

    /// <summary>Removes <paramref name="item"/>; false when it was not in.</summary>
    public bool Remove(T item)
    {
        if (!_items.Remove(item)) return false;
        Version++;
        return true;
    }

    /// <summary>Replaces the whole set (a save or a server snapshot); an equal list does not move <see cref="Version"/>.</summary>
    public void Replace(IEnumerable<T> items)
    {
        var next = items.Distinct().ToList();
        if (next.SequenceEqual(_items)) return;
        _items.Clear();
        _items.AddRange(next);
        Version++;
    }
}
