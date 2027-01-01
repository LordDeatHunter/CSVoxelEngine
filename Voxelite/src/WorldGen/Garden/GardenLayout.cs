using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// A garden's dungeon (<see cref="GardenLayoutBuilder"/>), a pure function of the site's hash and ground row: its spaces,
/// the doorways between them and the boss below. Two upper floors, each a hub with halls and rooms branching off it (a
/// tree, never a ring) and one symbol gate over the way down, then the boss's floor. Behind some rooms' walls lie nooks
/// (<see cref="Nooks"/>), which are neither spaces nor doorways. Everything is in the garden's own frame;
/// <see cref="GardenSite"/> turns it to the world.
/// </summary>
public sealed class GardenLayout
{
    /// <summary>The floors with rooms to finish and a symbol gate, from 1.</summary>
    public const int UpperFloors = 2;

    private readonly GardenSpace[] _spaces;
    private readonly GardenLink[] _links;
    private readonly GardenNook[] _nooks;

    internal GardenLayout(GardenSpace[] spaces, GardenLink[] links, GardenNook[] nooks, GardenBossKind boss,
        (int U, int V)[] pillars)
    {
        _spaces = spaces;
        _links = links;
        _nooks = nooks;
        Boss = boss;
        Pillars = pillars;
        BossHall = spaces.First(s => s.Kind == GardenSpaceKind.BossHall);
        Treasury = spaces.First(s => s.Kind == GardenSpaceKind.Treasury);
        Entrance = spaces.First(s => s.Kind == GardenSpaceKind.Entrance);
    }

    /// <summary>Every space, by index.</summary>
    public IReadOnlyList<GardenSpace> Spaces => _spaces;

    /// <summary>Every doorway, by index; a link's <see cref="GardenLink.A"/> is always the side the mouth lies on.</summary>
    public IReadOnlyList<GardenLink> Links => _links;

    /// <summary>The hidden nooks behind the rooms' walls, by index; a room has at most one.</summary>
    public IReadOnlyList<GardenNook> Nooks => _nooks;

    internal ReadOnlySpan<GardenSpace> SpaceArray => _spaces;
    internal ReadOnlySpan<GardenLink> LinkArray => _links;
    internal ReadOnlySpan<GardenNook> NookArray => _nooks;

    /// <summary>Which boss waits below.</summary>
    public GardenBossKind Boss { get; }

    public GardenSpace BossHall { get; }
    public GardenSpace Treasury { get; }
    public GardenSpace Entrance { get; }

    /// <summary>The middles of the boss hall's root pillars, each three columns square.</summary>
    public IReadOnlyList<(int U, int V)> Pillars { get; }

    /// <summary>The rooms to finish on an upper floor (1 or 2).</summary>
    public IEnumerable<GardenSpace> RoomsOf(int floor) => _spaces.Where(s => s.Kind == GardenSpaceKind.Room && s.Floor == floor);

    /// <summary>An upper floor's hub.</summary>
    public GardenSpace HubOf(int floor) => _spaces.First(s => s.Kind == GardenSpaceKind.Hub && s.Floor == floor);

    /// <summary>An upper floor's symbol gate, over the way down.</summary>
    public GardenLink SymbolGateOf(int floor) =>
        _links.First(l => l.Kind == GardenGateKind.Symbol && _spaces[l.A].Floor == floor);

    /// <summary>The doorways of a space, the one it is reached by and those behind it.</summary>
    public IEnumerable<GardenLink> LinksOf(int space) => _links.Where(l => l.A == space || l.B == space);

    /// <summary>The doorway space <paramref name="space"/> is reached by, or null for the entrance.</summary>
    internal GardenLink? WayInto(int space) => Array.Find(_links, l => l.B == space);

    /// <summary>The nook behind the walls of room <paramref name="room"/>, or null.</summary>
    public GardenNook? NookOf(int room) => Array.Find(_nooks, n => n.Room == room);

    /// <summary>The nooks of <paramref name="floor"/>, by index.</summary>
    public GardenNook[] NooksOf(int floor) => Array.FindAll(_nooks, n => _spaces[n.Room].Floor == floor);

    /// <summary>Whether nothing hangs from the boss hall's ceiling over local (<paramref name="u"/>, <paramref name="v"/>):
    /// the band boulders can fall from, all of it but the pillars and the lamps in the middle.</summary>
    public bool IsCeilingOpen(int u, int v)
    {
        var hall = BossHall.Box;
        if (!hall.Grown(-1).Holds(u, v) || GardenLights.IsHallLampColumn(this, u, v)) return false;
        foreach (var (pu, pv) in Pillars)
            if (Math.Max(Math.Abs(u - pu), Math.Abs(v - pv)) <= 2) return false;
        return true;
    }
}
