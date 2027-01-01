using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Map.Markers;

/// <summary>
/// Picks what the HUD compass points at out of the map's pins and the world spawn: of each kind the player has not hidden
/// only the nearest, so a full map never crowds the bar, but every other player. GL-free; main thread only, reuses its list.
/// </summary>
public sealed class CompassMarkers
{
    // Something this close (blocks) lies underfoot, where its bearing spins with every step
    private const float UnderfootBlocks = 1f;

    private static readonly MapPin Spawn = new(MapPinKind.Spawn, new Vector2(Compass.SpawnX, Compass.SpawnZ), 0f);

    private readonly List<CompassMarker> _markers = [];

    /// <summary>The markers for a player at world XZ <paramref name="at"/>, the farthest first so a nearer icon draws over
    /// it. The nearest of a kind is left out while underfoot. The list is reused by the next call.</summary>
    public IReadOnlyList<CompassMarker> Pick(IReadOnlyList<MapPin> pins, Vector2 at, IReadOnlySet<string> hidden)
    {
        _markers.Clear();
        Offer(Spawn, at, hidden);
        foreach (var pin in pins) Offer(pin, at, hidden);
        _markers.RemoveAll(static m => m.Distance <= UnderfootBlocks);
        _markers.Sort(static (a, b) => b.Distance.CompareTo(a.Distance));
        return _markers;
    }

    private void Offer(in MapPin pin, Vector2 at, IReadOnlySet<string> hidden)
    {
        if (CompassKinds.KeyOf(pin) is not { } kind || hidden.Contains(kind)) return;
        var marker = new CompassMarker(kind, pin, Vector2.Distance(at, pin.Position));
        var held = kind == CompassKinds.Player ? -1 : IndexOf(kind);
        if (held < 0) _markers.Add(marker);
        else if (marker.Distance < _markers[held].Distance) _markers[held] = marker;
    }

    private int IndexOf(string kind)
    {
        for (var i = 0; i < _markers.Count; i++)
            if (_markers[i].Kind == kind) return i;
        return -1;
    }
}
