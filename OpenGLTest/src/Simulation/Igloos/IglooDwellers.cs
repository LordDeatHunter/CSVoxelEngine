using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen.Igloos;

namespace VoxelEngine.Simulation.Igloos;

/// <summary>
/// The living side of the igloos (<see cref="IglooSites"/>), authoritative worlds only (singleplayer and a server; a
/// client mirrors the yeti it is sent). Every <see cref="IglooConfig.DwellerCheckSeconds"/>, for each player within
/// <see cref="IglooConfig.DwellerWakeBlocks"/> of a lived-in igloo (<see cref="IglooSite.LivedIn"/>), it stands the
/// hall's yeti behind the fire pit when none of its own lives there and its respawn cooldown has run out. The yeti's
/// death is remembered per igloo (<see cref="Capture"/>, saved with the stations), so a cleared hall stays empty for
/// <see cref="IglooConfig.DwellerRespawnSeconds"/>.
/// </summary>
internal sealed class IglooDwellers
{
    private readonly Func<Vector3, Animal?> _spawn;
    private readonly Func<IReadOnlyList<Animal>> _animals;
    private readonly Func<int, int, IglooSite?> _siteOf;
    private readonly Dictionary<(int X, int Z), Record> _records = new();
    private float _sinceCheck;

    /// <summary>One igloo's memory: the yeti it holds (while it lives) and when its yeti last died.</summary>
    private sealed class Record
    {
        public Animal? Dweller;
        public double? KilledAt;
    }

    /// <summary>Dwellers placed through <paramref name="spawn"/> (a yeti with its body's center at the given point, or
    /// null when the caps refuse) among <paramref name="animals"/> (every live animal); <paramref name="siteOf"/> gives
    /// an igloo cell's site (worldgen's <see cref="IglooSites.TryGetSite"/> by default).</summary>
    internal IglooDwellers(Func<Vector3, Animal?> spawn, Func<IReadOnlyList<Animal>> animals,
        Func<int, int, IglooSite?>? siteOf = null)
    {
        _spawn = spawn;
        _animals = animals;
        _siteOf = siteOf ?? (static (x, z) => IglooSites.TryGetSite(x, z, out var site) ? site : null);
    }

    /// <summary>Where a hall's yeti is placed: behind the fire pit, its feet on the floor.</summary>
    internal static Vector3 FeetOf(IglooSite site) => new(
        site.CenterX + 0.5f - site.Out.X * IglooConfig.DwellerPitOffset, site.Ground + 1,
        site.CenterZ + 0.5f - site.Out.Z * IglooConfig.DwellerPitOffset);

    /// <summary>Notes the dwellers' deaths, then every <see cref="IglooConfig.DwellerCheckSeconds"/> fills the lived-in
    /// halls near each target that is not immune (creative, flying). <paramref name="now"/> is the lighting clock.</summary>
    internal void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, double now)
    {
        NoteFates(now);
        _sinceCheck += deltaTime;
        if (_sinceCheck < IglooConfig.DwellerCheckSeconds) return;
        _sinceCheck = 0f;

        const float wake = IglooConfig.DwellerWakeBlocks;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune) continue;
            var eye = target.Eye;
            for (var cellX = IglooSites.CellOf(MathUtils.FloorToInt(eye.X - wake)); cellX <= IglooSites.CellOf(MathUtils.FloorToInt(eye.X + wake)); cellX++)
            for (var cellZ = IglooSites.CellOf(MathUtils.FloorToInt(eye.Z - wake)); cellZ <= IglooSites.CellOf(MathUtils.FloorToInt(eye.Z + wake)); cellZ++)
            {
                if (_siteOf(cellX, cellZ) is not { LivedIn: true } site) continue;
                if (Vector3.DistanceSquared(eye, FeetOf(site)) > wake * wake) continue;
                Fill(site, chunks, now);
            }
        }
    }

    // The hall's own yeti: one already standing in it is adopted (it wandered in, or its record was forgotten), else
    // one is placed once the cooldown has passed and the hall's floor is loaded
    private void Fill(IglooSite site, ChunkManager chunks, double now)
    {
        var record = RecordOf(site);
        if (record.Dweller != null) return;
        if (Adopt(site) is { } living)
        {
            record.Dweller = living;
            return;
        }
        if (record.KilledAt is { } killed && now - killed < IglooConfig.DwellerRespawnSeconds) return;

        var feet = FeetOf(site);
        if (!chunks.TryGetCell(MathUtils.FloorToInt(feet.X), site.Ground, MathUtils.FloorToInt(feet.Z), out _, out _)) return;
        record.Dweller = _spawn(feet + new Vector3(0f, YetiConfig.Height * 0.5f, 0f));
    }

    private Animal? Adopt(IglooSite site)
    {
        var animals = _animals();
        var reach = site.Radius * site.Radius;
        for (var i = 0; i < animals.Count; i++)
        {
            if (animals[i] is not Yeti { IsDead: false } yeti) continue;
            var dx = yeti.Position.X - (site.CenterX + 0.5f);
            var dz = yeti.Position.Z - (site.CenterZ + 0.5f);
            if (dx * dx + dz * dz <= reach && yeti.Position.Y >= site.Ground && yeti.Position.Y <= site.TopY) return yeti;
        }
        return null;
    }

    // A dweller that died starts its hall's cooldown; one that left play (despawned, or the world reloaded) is simply
    // forgotten, to be adopted or placed again
    private void NoteFates(double now)
    {
        foreach (var record in _records.Values)
        {
            if (record.Dweller is not { } dweller) continue;
            if (dweller.IsDead)
            {
                record.KilledAt = now;
                record.Dweller = null;
            }
            else if (!Contains(_animals(), dweller))
                record.Dweller = null;
        }
    }

    private static bool Contains(IReadOnlyList<Animal> animals, Animal animal)
    {
        for (var i = 0; i < animals.Count; i++)
            if (ReferenceEquals(animals[i], animal)) return true;
        return false;
    }

    private Record RecordOf(IglooSite site)
    {
        if (!_records.TryGetValue((site.CellX, site.CellZ), out var record))
            _records[(site.CellX, site.CellZ)] = record = new Record();
        return record;
    }

    /// <summary>Whether <paramref name="site"/>'s own yeti stands in it.</summary>
    internal bool HasDweller(IglooSite site) =>
        _records.TryGetValue((site.CellX, site.CellZ), out var record) && record.Dweller != null;

    /// <summary>Whether <paramref name="site"/>'s yeti was killed and no other may have moved in yet.</summary>
    internal bool IsDwellerSlain(IglooSite site, double now) =>
        _records.TryGetValue((site.CellX, site.CellZ), out var record) && record.KilledAt is { } killed
        && now - killed < IglooConfig.DwellerRespawnSeconds;

    /// <summary>The igloos whose yeti has died, for <c>stations.json</c>; null when none has.</summary>
    internal List<StationSaveData.IglooData>? Capture()
    {
        List<StationSaveData.IglooData>? saved = null;
        foreach (var ((x, z), record) in _records)
            if (record.KilledAt is { } killed)
                (saved ??= []).Add(new StationSaveData.IglooData { Cell = [x, z], DwellerKilledAt = killed });
        return saved;
    }

    /// <summary>Puts back the deaths <see cref="Capture"/> saved; a malformed entry is skipped.</summary>
    internal void Restore(List<StationSaveData.IglooData>? saved)
    {
        _records.Clear();
        if (saved == null) return;
        foreach (var igloo in saved)
            if (igloo.Cell is { Length: 2 } cell && double.IsFinite(igloo.DwellerKilledAt))
                _records[(cell[0], cell[1])] = new Record { KilledAt = igloo.DwellerKilledAt };
    }
}
