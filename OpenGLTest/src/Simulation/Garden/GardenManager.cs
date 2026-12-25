using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The Lost Gardens' rules. Keeps one <see cref="GardenRecord"/> per garden a player came near (scanned every
/// <see cref="GardenConfig.ScanSeconds"/>) and answers two questions for the whole world:
/// <list type="bullet">
/// <item>the site lock (<see cref="IsLocked"/>, one half of the world's <see cref="SiteLocks"/>): every <c>siteLocked</c>
/// block of a garden is unbreakable until its boss dies;</item>
/// <item>the placing rule (<see cref="RefusesPlacing"/>): until then nothing but a torch may be placed in its rooms, its
/// boss hall, its treasury or its gates' cells, while the hubs, halls and stairs allow it.</item>
/// </list>
/// <see cref="Conquer"/> lifts both and clears the gates that still stand. The conquered records are saved
/// (<see cref="Capture"/>). Every tracked garden goes to the clients in the station snapshot (<see cref="WriteNet"/>) as the
/// few numbers its layout follows from, so a client, which has no seed to find a garden with, asks the same rules of the
/// same rooms. A manager built without a writer is such a mirror and never ticks. Main thread only.
/// </summary>
public sealed class GardenManager(TowerBlockWriter? writer)
{
    /// <summary>The toast of a placement the garden refused.</summary>
    public const string RefusalText = "Nothing can be built in this room yet";

    private readonly Dictionary<(int, int, int), GardenRecord> _records = [];
    private float _scanTimer;

    /// <summary>Every tracked garden; on a client those its server told it of.</summary>
    public IReadOnlyCollection<GardenRecord> Records => _records.Values;

    /// <summary>Raised with the record when a garden is conquered (the authoritative side only).</summary>
    public event Action<GardenRecord>? Conquered;

    /// <summary>The record of <paramref name="site"/>, built on first use.</summary>
    public GardenRecord Track(GardenSite site)
    {
        if (!_records.TryGetValue(site.Key, out var record)) _records[site.Key] = record = new GardenRecord(site);
        return record;
    }

    /// <summary>Whether the garden of <paramref name="key"/> is conquered.</summary>
    public bool IsConquered((int CellX, int CellZ, int Set) key) => _records.TryGetValue(key, out var r) && r.Conquered;

    /// <summary>Whether the cell (x, y, z) lies in a garden whose boss still lives. A client cannot tell a garden it was not
    /// told of, so there every cell outside a conquered one counts as locked (<see cref="SiteLocks"/>).</summary>
    public bool IsLocked(int x, int y, int z) =>
        TryFindHolding(x, y, z, out var site) ? !IsConquered(site.Key) : writer == null;

    /// <summary>Whether the garden holding the cell refuses block <paramref name="blockId"/> being placed there: an
    /// unconquered one in its rooms and gates (<see cref="GardenSite.RefusesBuilding"/>), but for a block whose
    /// <c>sitePlaceable</c> flag allows it (a torch). Asked by every path that places a block for a player.</summary>
    public bool RefusesPlacing(int x, int y, int z, ushort blockId) =>
        BlockType.ById[blockId] is not { SitePlaceable: true } && TryFindHolding(x, y, z, out var site)
        && !IsConquered(site.Key) && site.RefusesBuilding(x, y, z);

    // The authoritative side asks worldgen, a client the gardens it was told of
    private bool TryFindHolding(int x, int y, int z, out GardenSite site)
    {
        if (writer != null) return GardenPlacement.TryFindHolding(x, y, z, out site);
        foreach (var record in _records.Values)
        {
            if (!record.Site.Holds(x, y, z)) continue;
            site = record.Site;
            return true;
        }
        site = null!;
        return false;
    }

    /// <summary>Tracks the gardens players came near and clears a conquered one's gates (authoritative side only).</summary>
    public void Update(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        if (writer == null) return;
        writer.BeginFrame();
        _scanTimer -= deltaTime;
        if (_scanTimer <= 0f)
        {
            _scanTimer = GardenConfig.ScanSeconds;
            foreach (var target in targets)
            {
                var (x, _, z) = target.Eye.BlockCell();
                foreach (var site in GardenPlacement.SitesNear(x, z, GardenConfig.TrackRadiusBlocks)) Track(site);
            }
        }
        foreach (var record in _records.Values) SweepGates(record);
    }

    /// <summary>Conquers the garden: the lock and the placing rule lift, and the gates still standing (the treasury's)
    /// clear.</summary>
    internal void Conquer(GardenRecord record)
    {
        if (record.Conquered) return;
        record.Conquered = true;
        var site = record.Site;
        foreach (var link in site.Layout.Links)
        foreach (var (u, y, v) in link.GateCells)
        {
            var (x, z) = site.ToWorld(u, v);
            record.GatesLeft.Add((x, y, z, GardenPalette.GateBlock(link, u, y, v)));
        }
        Conquered?.Invoke(record);
    }

    /// <summary>Conquers the garden nearest <paramref name="at"/> within <see cref="GardenConfig.TrackRadiusBlocks"/> of it
    /// (the <c>/conquer</c> command); false when there is none, or it is conquered already.</summary>
    internal bool TryConquerNear(Vector3 at)
    {
        if (writer == null) return false;
        var (x, _, z) = at.BlockCell();
        GardenSite? nearest = null;
        var best = double.MaxValue;
        foreach (var site in GardenPlacement.SitesNear(x, z, GardenConfig.TrackRadiusBlocks))
        {
            var distance = Vector3.DistanceSquared(at, new Vector3(site.CenterX, site.BaseY, site.CenterZ));
            if (distance >= best) continue;
            best = distance;
            nearest = site;
        }
        if (nearest == null || IsConquered(nearest.Key)) return false;
        Conquer(Track(nearest));
        return true;
    }

    private void SweepGates(GardenRecord record)
    {
        for (var i = record.GatesLeft.Count - 1; i >= 0; i--)
        {
            var (x, y, z, block) = record.GatesLeft[i];
            if (writer!.TryClear(x, y, z, block) is TowerWriteResult.Written or TowerWriteResult.Gone)
                record.GatesLeft.RemoveAt(i);
        }
    }

    /// <summary>The conquered gardens for <c>stations.json</c>, or null when there is none.</summary>
    public List<StationSaveData.GardenData>? Capture()
    {
        List<StationSaveData.GardenData>? saved = null;
        foreach (var record in _records.Values)
            if (record.Conquered)
                (saved ??= []).Add(new StationSaveData.GardenData
                {
                    Cell = [record.Key.CellX, record.Key.CellZ, record.Key.Set],
                });
        return saved;
    }

    /// <summary>Restores what <see cref="Capture"/> saved; an entry whose cell holds no garden is skipped. The gates are
    /// swept again (cells already cleared read as gone). Returns how many entries were skipped.</summary>
    public int Restore(List<StationSaveData.GardenData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved)
        {
            if (data?.Cell is not { Length: 3 } cell || !IsSet(cell[2])
                || !GardenPlacement.TryGetSite(cell[0], cell[1], cell[2], out var site))
            {
                skipped++;
                continue;
            }
            Conquer(Track(site));
        }
        return skipped;
    }

    private static bool IsSet(int set) => set is SkyStoreys.FirstLandmasses or SkyStoreys.HighLandmasses;

    /// <summary>Writes every tracked garden to the station frame: the numbers it is built from and whether it is
    /// conquered.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var count = Math.Min(_records.Count, StationNetCodec.MaxEntries);
        writer.Write(count);
        foreach (var record in _records.Values)
        {
            if (count-- == 0) break;
            var site = record.Site;
            StationNetCodec.WriteCell(writer, site.CellX, site.Set, site.CellZ);
            StationNetCodec.WriteCell(writer, site.CenterX, site.BaseY, site.CenterZ);
            writer.Write((byte)site.Facing);
            writer.Write((int)(site.Hash >> 32));
            writer.Write((int)site.Hash);
            writer.Write(record.Conquered);
        }
    }

    /// <summary>Replaces a client's gardens with a snapshot's (<see cref="WriteNet"/>). One already known keeps its site, so
    /// a layout is built once. A set, a facing or a ground row no garden can have is refused as malformed.</summary>
    internal void ReadNet(PacketReader reader)
    {
        var known = new Dictionary<(int, int, int), GardenRecord>(_records);
        _records.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var (cellX, set, cellZ) = StationNetCodec.ReadCell(reader);
            var (centerX, baseY, centerZ) = StationNetCodec.ReadCell(reader);
            var facing = reader.ReadByte();
            var hash = (ulong)(uint)reader.ReadInt() << 32 | (uint)reader.ReadInt();
            var conquered = reader.ReadBool();
            if (!IsSet(set) || facing > 3 || baseY < WorldGenerationConfig.SkyIslandBottomY
                || baseY > WorldGenerationConfig.SkyIslandTopY)
                throw new InvalidDataException("garden snapshot with a site no garden can have");
            var key = (cellX, cellZ, set);
            if (!known.TryGetValue(key, out var record) || record.Site.Hash != hash || record.Site.Facing != facing
                || (record.Site.CenterX, record.Site.BaseY, record.Site.CenterZ) != (centerX, baseY, centerZ))
                record = new GardenRecord(new GardenSite(cellX, cellZ, set, centerX, centerZ, baseY, facing, hash));
            record.Conquered = conquered;
            _records[key] = record;
        }
    }
}
