using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The Lost Gardens' rules. Keeps one <see cref="GardenRecord"/> per garden a player came near (scanned every
/// <see cref="GardenConfig.ScanSeconds"/>), runs what goes on in them (<see cref="GardenGates"/>, <see cref="GardenRooms"/>,
/// <see cref="Fights"/>, <see cref="Garrisons"/>, <see cref="Halls"/>, <see cref="Scenes"/>) and answers two questions for the whole world:
/// <list type="bullet">
/// <item>the site lock (<see cref="IsLocked"/>, one half of the world's <see cref="SiteLocks"/>): every <c>siteLocked</c>
/// block of a garden is unbreakable until its boss dies;</item>
/// <item>the placing rule (<see cref="RefusesPlacing"/>): until then nothing but a torch may be placed in its rooms, its
/// boss hall, its treasury or its gates' cells, while the hubs, halls and stairs allow it.</item>
/// </list>
/// <see cref="Conquer"/> lifts both, finishes every room and opens the gates that still stand. The conquered gardens and
/// those anything was done in are saved (<see cref="Capture"/>). Every tracked garden goes to the clients in the station
/// snapshot (<see cref="WriteNet"/>) as the few numbers its layout follows from and its progress, so a client, which has no
/// seed to find a garden with, asks the same rules of the same rooms. A manager built without a writer is such a mirror and
/// never ticks. Main thread only.
/// </summary>
public sealed class GardenManager
{
    /// <summary>The toast of a placement the garden refused.</summary>
    public const string RefusalText = "Nothing can be built in this room yet";

    private readonly Dictionary<(int, int, int), GardenRecord> _records = [];
    // All three null on a client's mirror
    private readonly TowerBlockWriter? _writer;
    private readonly GardenGates? _gates;
    private readonly GardenRooms? _rooms;
    private float _scanTimer;
    // Whether a save is being read: the gates it opens are cleared without a show
    private bool _restoring;

    /// <summary>The authoritative side's gardens, which write their blocks through <paramref name="writer"/>; without one, a
    /// client's mirror. Its floors' scenes play on <paramref name="stage"/>, which the world runs.</summary>
    public GardenManager(TowerBlockWriter? writer, SceneStage? stage = null)
    {
        if (writer == null) return;
        _writer = writer;
        _gates = new GardenGates(writer, Show);
        _rooms = new GardenRooms(Show);
        Fights = new GardenFights(_gates);
        Garrisons = new GardenGarrisons();
        Halls = new GardenHalls();
        Scenes = new GardenScenes(stage ?? new SceneStage());
    }

    /// <summary>The fights of the fight rooms; null on a client.</summary>
    public GardenFights? Fights { get; }

    /// <summary>The mobs waiting in the other rooms; null on a client.</summary>
    public GardenGarrisons? Garrisons { get; }

    /// <summary>The boss halls; null on a client.</summary>
    public GardenHalls? Halls { get; }

    /// <summary>The scenes of the finished floors; null on a client.</summary>
    public GardenScenes? Scenes { get; }

    /// <summary>Every tracked garden; on a client those its server told it of.</summary>
    public IReadOnlyCollection<GardenRecord> Records => _records.Values;

    /// <summary>Raised with the record when a garden is conquered (the authoritative side only).</summary>
    public event Action<GardenRecord>? Conquered;

    /// <summary>Raised with whatever everybody near a garden is to see and hear of it (the authoritative side only).</summary>
    public event Action<GardenShow>? Shown;

    /// <summary>The record of <paramref name="site"/>, built on first use.</summary>
    public GardenRecord Track(GardenSite site)
    {
        if (_records.TryGetValue(site.Key, out var record)) return record;
        _records[site.Key] = record = new GardenRecord(site);
        if (_gates is not { } gates) return record;
        record.Progress.RoomFinished += room => Show(new GardenShow(GardenShowKind.RoomFinished, record.Key, room));
        record.Progress.GateOpened += link =>
        {
            if (_restoring) GardenGates.Clear(record, site.Layout.Links[link]);
            else gates.Open(record, site.Layout.Links[link]);
        };
        // A fight the world closed on left its vines standing
        foreach (var room in site.Layout.Spaces)
            if (room.Purpose == GardenRoomPurpose.Fight)
                GardenGates.ClearVines(record, GardenFights.DoorOf(site.Layout, room));
        return record;
    }

    /// <summary>The record of the garden of <paramref name="key"/>, or null while none is tracked.</summary>
    public GardenRecord? Find((int CellX, int CellZ, int Set) key) => _records.GetValueOrDefault(key);

    /// <summary>The tracked garden whose dungeon holds the point <paramref name="at"/>, or null.</summary>
    public GardenRecord? FindIndoors(Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        foreach (var record in _records.Values)
            if (record.Site.IsIndoors(x, y, z)) return record;
        return null;
    }

    private void Show(GardenShow show) => Shown?.Invoke(show);

    /// <summary>Whether the garden of <paramref name="key"/> is conquered.</summary>
    public bool IsConquered((int CellX, int CellZ, int Set) key) => _records.TryGetValue(key, out var r) && r.Conquered;

    /// <summary>Whether the cell (x, y, z) lies in a garden whose boss still lives. A client cannot tell a garden it was not
    /// told of, so there every cell outside a conquered one counts as locked (<see cref="SiteLocks"/>).</summary>
    public bool IsLocked(int x, int y, int z) =>
        TryFindHolding(x, y, z, out var site) ? !IsConquered(site.Key) : _writer == null;

    /// <summary>Whether the garden holding the cell refuses block <paramref name="blockId"/> being placed there: an
    /// unconquered one in its rooms and gates (<see cref="GardenSite.RefusesBuilding"/>), but for a block whose
    /// <c>sitePlaceable</c> flag allows it (a torch). Asked by every path that places a block for a player.</summary>
    public bool RefusesPlacing(int x, int y, int z, ushort blockId) =>
        BlockType.ById[blockId] is not { SitePlaceable: true } && TryFindHolding(x, y, z, out var site)
        && !IsConquered(site.Key) && site.RefusesBuilding(x, y, z);

    /// <summary>Whether the chest at the cell stands behind a gate that has not opened yet (a nook's chest behind its room's),
    /// in a garden whose boss still lives: nobody is meant to be there, so it can be neither opened nor broken. A client
    /// answers from the progress it was told of; false outside every garden it knows.</summary>
    public bool IsChestBarred(int x, int y, int z)
    {
        if (!TryFindHolding(x, y, z, out var site) || IsConquered(site.Key)) return false;
        if (site.RoomAt(x, y, z) is not { } space) return false;
        // Nothing has opened in a garden that is not tracked yet
        var progress = Find(site.Key)?.Progress;
        for (var way = site.Layout.WayInto(space); way != null; way = site.Layout.WayInto(way.A))
            if (way.Kind != GardenGateKind.Open && progress?.HasOpened(way.Index) != true) return true;
        return false;
    }

    // The authoritative side asks worldgen, a client the gardens it was told of
    private bool TryFindHolding(int x, int y, int z, out GardenSite site)
    {
        if (_writer != null) return GardenPlacement.TryFindHolding(x, y, z, out site);
        foreach (var record in _records.Values)
        {
            if (!record.Site.Holds(x, y, z)) continue;
            site = record.Site;
            return true;
        }
        site = null!;
        return false;
    }

    /// <summary>
    /// A hand on the cell (x, y, z), which holds a block that <see cref="BlockType.Withers"/>: null when it is no gate's.
    /// The authoritative side turns a key of the ring in a key gate and lets any other gate that stays shut rattle; a client
    /// only answers what its server will, from the progress it was told of.
    /// </summary>
    internal GardenGateAnswer? UseGate(int x, int y, int z)
    {
        if (!TryFindHolding(x, y, z, out var site)) return null;
        var (u, v) = site.ToLocal(x, z);
        GardenLink? found = null;
        foreach (var link in site.Layout.Links)
            if (y > link.FloorY && y <= link.FloorY + GardenConfig.GateRows && link.TryLocate(u, v, out _, out _)) found = link;
        if (found == null) return null;

        var record = Track(site);
        var isGateCell = found.IsGateCell(u, y, v);
        var answer = Ask(record, found, isGateCell);
        if (_gates == null) return answer;
        if (answer == GardenGateAnswer.Unlocked) record.Progress.TryUnlock(found.Index);
        else if (isGateCell && answer != GardenGateAnswer.Opening) _gates.Rattle(record, found);
        return answer;
    }

    private static GardenGateAnswer Ask(GardenRecord record, GardenLink link, bool isGateCell)
    {
        // The layer behind the gate's is a fight's vines
        if (!isGateCell) return GardenGateAnswer.NeedsFight;
        if (record.Progress.HasOpened(link.Index)) return GardenGateAnswer.Opening;
        return link.Kind switch
        {
            GardenGateKind.Key => record.Progress.KeysOn(record.Site.Layout.Spaces[link.A].Floor) > 0
                ? GardenGateAnswer.Unlocked
                : GardenGateAnswer.NeedsKey,
            GardenGateKind.Puzzle => GardenGateAnswer.NeedsPuzzle,
            GardenGateKind.Fight => GardenGateAnswer.NeedsFight,
            GardenGateKind.Symbol => GardenGateAnswer.NeedsFloor,
            _ => GardenGateAnswer.NeedsBoss,
        };
    }

    /// <summary>Tracks the gardens players came near and runs their rooms, fights, scenes and gates (authoritative side
    /// only).</summary>
    public void Update(float deltaTime, IReadOnlyList<IMobTarget> targets, IReadOnlyList<IMobTarget>? scanned = null)
    {
        if (_writer == null) return;
        _writer.BeginFrame();
        _scanTimer -= deltaTime;
        var isScan = _scanTimer <= 0f;
        if (isScan)
        {
            _scanTimer = GardenConfig.ScanSeconds;
            // Only around players whose sites are known already (Dungeons.SiteWarmup), when the caller tells them apart
            foreach (var target in scanned ?? targets)
            {
                var (x, _, z) = target.Eye.BlockCell();
                foreach (var site in GardenPlacement.SitesNear(x, z, GardenConfig.TrackRadiusBlocks)) Track(site);
            }
        }
        foreach (var record in _records.Values)
        {
            if (!record.Conquered)
            {
                _rooms!.Update(record, targets);
                Fights!.Update(deltaTime, record, targets);
                Scenes!.Watch(record);
                if (isScan)
                {
                    Garrisons!.Update(record, targets);
                    Halls!.Update(record, targets);
                }
            }
            _gates!.Sweep(record);
        }
        Scenes!.Update(deltaTime, targets);
        _gates!.Update(deltaTime);
    }

    /// <summary>Takes the key waiting in a room of the record, wherever the players are; false when none waits there
    /// (a scenario's <c>garden</c> step).</summary>
    internal bool TakeKey(GardenRecord record, int room) => _rooms?.TakeKey(record, room, player: 0) == true;

    /// <summary>Conquers the garden: the lock and the placing rule lift, every room counts as finished, and the gates still
    /// standing (the treasury's) open.</summary>
    internal void Conquer(GardenRecord record)
    {
        if (record.Conquered) return;
        record.Conquered = true;
        record.Progress.FinishAll();
        Fights?.Abandon(record);
        Garrisons?.Abandon(record);
        Halls?.Abandon(record);
        Conquered?.Invoke(record);
    }

    /// <summary>A garden boss died in <paramref name="hall"/>: conquers the garden whose boss hall that is, if any (a boss
    /// placed by hand may have died anywhere).</summary>
    internal void BossDefeated(GardenArena hall)
    {
        var (x, y, z) = hall.Floor.BlockCell();
        if (_writer != null && FindIndoors(hall.Floor) is { } record
            && record.Site.SpaceAt(x, y, z) is { Kind: GardenSpaceKind.BossHall }) Conquer(record);
    }

    /// <summary>Conquers the garden nearest <paramref name="at"/> within <see cref="GardenConfig.TrackRadiusBlocks"/> of it
    /// (the <c>/conquer</c> command); false when there is none, or it is conquered already.</summary>
    internal bool TryConquerNear(Vector3 at)
    {
        if (_writer == null) return false;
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

    /// <summary>The gardens for <c>stations.json</c>, the conquered and those anything was done in; null when there is
    /// none.</summary>
    public List<StationSaveData.GardenData>? Capture()
    {
        List<StationSaveData.GardenData>? saved = null;
        foreach (var record in _records.Values)
        {
            var beaten = record.Conquered ? null : Garrisons?.Capture(record);
            var wounds = record.Conquered ? null : Halls?.Capture(record);
            if (!record.Conquered && !record.Progress.IsStarted && beaten == null && wounds == null) continue;
            var data = new StationSaveData.GardenData { Cell = [record.Key.CellX, record.Key.CellZ, record.Key.Set] };
            if (!record.Conquered)
            {
                data.Unconquered = true;
                (data.Rooms, data.Keys, data.Gates) = record.Progress.Capture();
                (data.Beaten, data.BossWounds) = (beaten, wounds);
            }
            (saved ??= []).Add(data);
        }
        return saved;
    }

    /// <summary>Restores what <see cref="Capture"/> saved; an entry whose cell holds no garden is skipped. The cells of the
    /// opened gates are swept again (those already cleared read as gone). Returns how many entries were skipped.</summary>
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
            Restore(Track(site), data);
        }
        return skipped;
    }

    private void Restore(GardenRecord record, StationSaveData.GardenData data)
    {
        if (data.Unconquered)
        {
            record.Progress.Restore(data.Rooms, data.Keys, data.Gates);
            Garrisons?.Restore(record, data.Beaten);
            Halls?.Restore(record, data.BossWounds);
            foreach (var link in record.Site.Layout.Links)
                if (record.Progress.HasOpened(link.Index)) GardenGates.Clear(record, link);
        }
        else
        {
            _restoring = true;
            Conquer(record);
            _restoring = false;
        }
        for (var floor = 1; floor <= GardenLayout.UpperFloors; floor++)
            if (record.Progress.HasOpened(record.Site.Layout.SymbolGateOf(floor).Index)) GardenGates.ClearFloor(record, floor);
    }

    /// <summary>Whether gardens can lie on landmasses of the set.</summary>
    internal static bool IsSet(int set) => set is SkyStoreys.FirstLandmasses or SkyStoreys.HighLandmasses;

    /// <summary>Writes every tracked garden to the station frame: the numbers it is built from, whether it is conquered and
    /// its progress.</summary>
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
            record.Progress.WriteNet(writer);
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
            record.Progress.ReadNet(reader);
            _records[key] = record;
        }
    }
}
