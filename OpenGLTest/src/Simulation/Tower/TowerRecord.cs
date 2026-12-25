using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Simulation.Tower;

/// <summary>
/// One battle tower's lock state, keyed by its placement cell: its center and footprint radius and a
/// <see cref="TowerFloorState"/> per floor. Built from a site (<see cref="FromSite"/>, the only place a site's pile and
/// door cells are scanned), from explicit floor data (<see cref="Build"/>, the test seam) or, on a client, as a
/// display-only mirror of the server's (<see cref="Mirror"/>). Main thread only.
/// </summary>
public sealed class TowerRecord
{
    private TowerRecord((int CellX, int CellZ) key, int centerX, int centerZ, int outerRadius, TowerFloorState[] floors,
        bool hasSite, TowerSite? site)
    {
        if (floors.Length == 0) throw new ArgumentException("A tower needs at least one floor.", nameof(floors));
        Key = key;
        CenterX = centerX;
        CenterZ = centerZ;
        OuterRadius = outerRadius;
        Floors = floors;
        HasSite = hasSite;
        Site = site;
    }

    /// <summary>The tower's placement cell.</summary>
    public (int CellX, int CellZ) Key { get; }

    /// <summary>The center column's world X.</summary>
    public int CenterX { get; }

    /// <summary>The center column's world Z.</summary>
    public int CenterZ { get; }

    /// <summary>The footprint's radius in blocks (wall plus apron).</summary>
    public int OuterRadius { get; }

    /// <summary>How many more skeletons the tower may have alive this frame once its piles have raised theirs, what the
    /// king's summons may still take (<see cref="TowerManager.TakeSummonRoom"/>); recounted every frame, never saved.</summary>
    internal int LivingRoom { get; set; }

    /// <summary>The floors, ground floor first.</summary>
    public TowerFloorState[] Floors { get; }

    /// <summary>Whether the record was built from a world site, so it is saved (a test record or a mirror is not).</summary>
    public bool HasSite { get; }

    /// <summary>The world site the record was built from (<see cref="FromSite"/>), or null for a <see cref="Build"/>
    /// record or a client's <see cref="Mirror"/>; only a record with a site can collapse.</summary>
    public TowerSite? Site { get; }

    /// <summary>The staged collapse of the defeated tower into its ruin (BT-8): null until it starts, authoritative side
    /// only.</summary>
    public TowerCollapse? Collapse { get; internal set; }

    /// <summary>Whether the skeletons left in this defeated tower were killed (<c>TowerManager</c>, once its king fell;
    /// authoritative side only, never saved, so a reload kills any restored ones too).</summary>
    internal bool SkeletonsPurged { get; set; }

    /// <summary>Whether the players inside this tower were granted the collapse's fall immunity (<c>TowerManager</c>, once
    /// its collapse started; authoritative side only, never saved, so a collapse resumed from a save grants it again).</summary>
    internal bool CollapseImmunityGranted { get; set; }

    /// <summary>Where the roof altar's one fight stands.</summary>
    public TowerAltarState AltarState { get; set; }

    /// <summary>Seconds left of the ritual while <see cref="AltarState"/> is <see cref="TowerAltarState.Ritual"/>
    /// (authoritative side only; never saved or sent).</summary>
    public float RitualLeft { get; set; }

    /// <summary>Whether this tower's Skeleton King was killed: what <see cref="TowerRules.CollapseDue"/> reads to start
    /// the tower's <see cref="Collapse"/>.</summary>
    public bool BossDefeated => AltarState == TowerAltarState.Defeated;

    /// <summary>Whether the killed king is still dying, so the tower's end waits (authoritative side only, never saved: a
    /// reload finds no king).</summary>
    internal bool IsKingDying { get; set; }

    /// <summary>How far the end of the roof's forcefield and the trembling after it have come (<see cref="TowerDomeFalls"/>),
    /// in seconds up to <see cref="TowerSceneConfig.EndSeconds"/>; null until it begins. A mirror's runs on between
    /// snapshots.</summary>
    public float? DomeSeconds { get; internal set; }

    /// <summary>Whether the forcefield's end and its scene have played out; the tower still trembles.</summary>
    public bool IsDomeGone => DomeSeconds >= TowerSceneConfig.ShowSeconds;

    /// <summary>Whether the tower has trembled long enough after that, so the collapse may start.</summary>
    public bool IsDueToFall => DomeSeconds >= TowerSceneConfig.EndSeconds;

    /// <summary>The roof altar's cell: the center column right above the roof slab (the top floor's top), the same cell
    /// as the site's <see cref="TowerSite.AltarCell"/>.</summary>
    public (int X, int Y, int Z) AltarCell => (CenterX, Floors[^1].TopY + 1, CenterZ);

    /// <summary>Where this tower's Skeleton King lives: its feet on top of the altar block, leashed to the footprint
    /// disc.</summary>
    public SkeletonKingHome KingHome => new(Key, new Vector3(CenterX + 0.5f, AltarCell.Y + 1, CenterZ + 0.5f),
        OuterRadius);

    /// <summary>Whether the column (<paramref name="x"/>, <paramref name="z"/>) lies in the tower's footprint disc.</summary>
    public bool Contains(int x, int z)
    {
        var dx = x - CenterX;
        var dz = z - CenterZ;
        return dx * dx + dz * dz <= OuterRadius * OuterRadius + OuterRadius;
    }

    /// <summary>The floor whose band holds height <paramref name="y"/>, or the nearest one (the ground floor below the
    /// tower, the top floor above it).</summary>
    public int FloorOf(int y)
    {
        for (var k = 0; k < Floors.Length; k++)
            if (y > Floors[k].BottomY && y <= Floors[k].TopY) return k;
        return y <= Floors[0].BottomY ? 0 : Floors.Length - 1;
    }

    /// <summary>
    /// A record from explicit floor data, ground floor first: each floor's band (<c>Bottom</c> exclusive, <c>Top</c>
    /// inclusive), its pile spot cells (each laying out <see cref="TowerDifficulty.PilesPerSpot"/> bone piles) and its door cells.
    /// <paramref name="hasSite"/> marks a record of a real world site, which is saved.
    /// </summary>
    public static TowerRecord Build((int CellX, int CellZ) key, int centerX, int centerZ, int outerRadius,
        IReadOnlyList<(int Bottom, int Top, IReadOnlyList<(int X, int Y, int Z)> Piles, IReadOnlyList<(int X, int Y, int Z)> Doors)> floors,
        bool hasSite) => Build(key, centerX, centerZ, outerRadius, floors, hasSite, null);

    private static TowerRecord Build((int CellX, int CellZ) key, int centerX, int centerZ, int outerRadius,
        IReadOnlyList<(int Bottom, int Top, IReadOnlyList<(int X, int Y, int Z)> Piles, IReadOnlyList<(int X, int Y, int Z)> Doors)> floors,
        bool hasSite, TowerSite? site)
    {
        var states = new TowerFloorState[floors.Count];
        for (var k = 0; k < floors.Count; k++)
        {
            var floor = floors[k];
            var perSpot = TowerDifficulty.PilesPerSpot(k);
            var piles = new PileState[floor.Piles.Count * perSpot];
            for (var i = 0; i < piles.Length; i++)
            {
                var (x, y, z) = floor.Piles[i / perSpot];
                piles[i] = new PileState(TowerRules.PileSpot(x, y, z, i % perSpot, perSpot));
            }
            states[k] = new TowerFloorState(k, floor.Bottom, floor.Top, new TowerFloorRef(key.CellX, key.CellZ, k), piles,
                floor.Doors);
        }
        return new TowerRecord(key, centerX, centerZ, outerRadius, states, hasSite, site);
    }

    /// <summary>The record of a world site: each floor's band from its slab to the next, its piles and its door. The
    /// only place a site's pile and door cells are scanned, so a consumer keeps the record.</summary>
    public static TowerRecord FromSite(TowerSite site)
    {
        var floors = new (int, int, IReadOnlyList<(int X, int Y, int Z)>, IReadOnlyList<(int X, int Y, int Z)>)[site.Floors];
        for (var k = 0; k < site.Floors; k++)
            floors[k] = (site.FloorY(k), site.FloorY(k + 1), site.PileCells(k), site.DoorCells(k));
        return Build((site.CellX, site.CellZ), site.CenterX, site.CenterZ, site.OuterRadius, floors, hasSite: true, site);
    }

    /// <summary>
    /// A client's display-only copy of the server's record: per floor its band, piles left, skeletons left, door bit and
    /// the spots of the piles to draw, the altar's state and how far the dome's end has come, with no piles or door cells of
    /// its own. Only that last clock runs on by itself.
    /// </summary>
    public static TowerRecord Mirror((int CellX, int CellZ) key, int centerX, int centerZ, int outerRadius,
        IReadOnlyList<(int Bottom, int Top, int PilesLeft, int Alive, bool DoorOpen, Vector3[] Spots)> floors,
        TowerAltarState altarState, float? domeSeconds = null)
    {
        var states = new TowerFloorState[floors.Count];
        for (var k = 0; k < floors.Count; k++)
        {
            var floor = floors[k];
            states[k] = new TowerFloorState(k, floor.Bottom, floor.Top, new TowerFloorRef(key.CellX, key.CellZ, k), [], [])
            {
                MirrorSpots = floor.Spots,
                PilesLeft = floor.PilesLeft,
                Alive = floor.Alive,
                DoorOpen = floor.DoorOpen,
            };
        }
        return new TowerRecord(key, centerX, centerZ, outerRadius, states, hasSite: false, null)
            { AltarState = altarState, DomeSeconds = domeSeconds };
    }
}
