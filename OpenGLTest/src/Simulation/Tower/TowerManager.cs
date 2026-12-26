using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.Status;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Simulation.Tower;

/// <summary>
/// The battle towers' floor locks. Keeps one <see cref="TowerRecord"/> per tower (keyed by its placement cell), built
/// lazily the first time a target stands in its footprint with its chunk loaded. Each frame it recounts every floor's
/// living bound skeletons, releases the ones that strayed past <see cref="MobConfig.TowerSkeletonLeashBlocks"/> from
/// their tower, credits every despawned or released bound skeleton (and every timed-out restore) to its floor as owed,
/// lets the awake floors' piles raise their waves and owed skeletons (<see cref="SkeletonPileManager"/>), and opens a
/// floor's door once <see cref="TowerRules.DoorMayOpen"/> holds (the floor below open, every pile depleted, nothing
/// living, owed or pending a restore). A capped, non-blocking sweep then clears depleted piles and open doors through
/// <see cref="TowerBlockWriter"/>: a cell in an unloaded chunk waits without holding back the others. Each record also
/// carries its roof altar's <see cref="TowerAltarState"/>: <see cref="BeginRitual"/> starts the ritual once every door
/// is open, and <see cref="MarkDefeated"/> records the Skeleton King's death (<see cref="BossDefeated"/>). A defeated tower's
/// altar then dissolves the roof's forcefield, which the players there are taken to watch (<see cref="TowerDomeFalls"/>), and
/// the tower, trembling since, collapses into its ruin (BT-8) <see cref="MobConfig.TowerCollapseDelaySeconds"/> after that: once
/// <see cref="TowerRules.CollapseDue"/> holds, its <see cref="TowerCollapse"/> rewrites it top-down, sharing the writer's frame cap with the sweep
/// under <see cref="MobConfig.TowerCollapseScanCellsPerFrame"/>; unloaded cells wait per chunk, and the progress is saved. A
/// manager built without a writer is a client's display-only mirror and never ticks (the ruin reaches a client through the
/// cell journal, like the doors). Main thread only.
/// </summary>
public sealed class TowerManager(TowerBlockWriter? writer, Func<int, int, TowerSite?>? findSite = null,
    SceneStage? stage = null)
{
    private readonly Func<int, int, TowerSite?> _findSite =
        findSite ?? ((x, z) => TowerPlacement.TryFindAt(x, z, out var site) ? site : null);
    private readonly Dictionary<(int, int), TowerRecord> _records = [];
    private readonly SkeletonPileManager _piles = new();
    private readonly TowerDomeFalls _domeFalls = new(stage);
    // Pile spots of one floor, gathered while writing a snapshot
    private readonly List<Vector3> _spotScratch = [];

    // Bound skeletons owed back to their floors, gathered once a frame
    private readonly List<OwedSkeleton> _owedScratch = [];
    private float _scanTimer;
    // The frame's targets, whose bodies a collapse never fills with rubble
    private IReadOnlyList<IMobTarget> _targets = [];
    private Func<int, int, int, bool>? _bodyAt;

    /// <summary>The largest footprint radius a station snapshot may carry.</summary>
    private const int MaxNetRadius = 64;

    /// <summary>Whether any tower is tracked (so the station broadcast carries the section).</summary>
    public bool HasAny => _records.Count > 0;

    /// <summary>Every tracked tower.</summary>
    public IReadOnlyCollection<TowerRecord> Records => _records.Values;

    /// <summary>The record of <paramref name="site"/>, built from it on first use.</summary>
    internal TowerRecord Track(TowerSite site)
    {
        var key = (site.CellX, site.CellZ);
        if (_records.TryGetValue(key, out var record)) return record;
        record = TowerRecord.FromSite(site);
        _records[key] = record;
        return record;
    }

    /// <summary>Tracks a prebuilt record (replacing any under its key): the test and loopback seam.</summary>
    internal TowerRecord Track(TowerRecord record)
    {
        _records[record.Key] = record;
        return record;
    }

    /// <summary>The first tracked tower whose footprint disc holds column (<paramref name="x"/>, <paramref name="z"/>),
    /// or null.</summary>
    public TowerRecord? RecordAt(int x, int z)
    {
        foreach (var record in _records.Values)
            if (record.Contains(x, z)) return record;
        return null;
    }

    /// <summary>
    /// Whether the chest at <paramref name="chest"/> stands on a floor (or the roof) of a tower that is not open yet
    /// (<see cref="TowerRules.ChestBarred"/>), so it can be neither opened nor broken. The authoritative side tracks a tower
    /// it is first asked of; a client answers from the towers it was told of. False outside every tower.
    /// </summary>
    public bool IsChestBarred((int X, int Y, int Z) chest) =>
        FindOrTrack(chest.X, chest.Z) is { } record && TowerRules.ChestBarred(record, chest.Y);

    // The tower over a column; the authoritative side finds and tracks one nobody came near yet
    private TowerRecord? FindOrTrack(int x, int z)
    {
        if (RecordAt(x, z) is { } record) return record;
        return writer != null && _findSite(x, z) is { } site ? Track(site) : null;
    }

    /// <summary>
    /// Opening the chest at <paramref name="chest"/> forces the awake floor it stands on to raise its piles: every
    /// pile of that floor with a wave left within <see cref="MobConfig.SkeletonChestAlarmBlocks"/> of the chest is
    /// <see cref="PileState.Alarmed"/>, so its next wave rises at once, past the near-pile limit. Returns how many
    /// piles were alarmed; none on a client's mirror or outside a tracked tower.
    /// </summary>
    public int AlarmPilesNear((int X, int Y, int Z) chest)
    {
        if (writer == null || RecordAt(chest.X, chest.Z) is not { } record) return 0;
        var k = record.FloorOf(chest.Y);
        if (!TowerRules.FloorAwake(k, k == 0 || record.Floors[k - 1].DoorOpen)) return 0;
        var floor = record.Floors[k];
        var center = new Vector3(chest.X + 0.5f, chest.Y + 0.5f, chest.Z + 0.5f);
        var alarmed = 0;
        foreach (var pile in floor.Piles)
        {
            if (pile.Depleted || !TowerRules.PileTriggers(pile.Spot, floor.BottomY, floor.TopY, center,
                    MobConfig.SkeletonChestAlarmBlocks)) continue;
            pile.Alarmed = true;
            alarmed++;
        }
        return alarmed;
    }

    /// <summary>Owes one skeleton back to floor <paramref name="owed"/>, when that tower and floor are tracked: it leaves
    /// a bone pile where it stood, which rises again for the next target.</summary>
    public void Owe(OwedSkeleton owed)
    {
        var floor = owed.Floor;
        if (!_records.TryGetValue((floor.CellX, floor.CellZ), out var record)) return;
        if (floor.Floor < 0 || floor.Floor >= record.Floors.Length) return;
        record.Floors[floor.Floor].OwedPiles.Add(owed.Spot);
    }

    /// <summary>
    /// One frame of the locks: materializes the towers <paramref name="targets"/> stand in, recounts and leashes the
    /// bound skeletons, credits the owed ones (<paramref name="takeDiscarded"/> hands over timed-out restores), runs
    /// the awake floors' piles, judges every door (<paramref name="pending"/> counts a floor's skeletons still waiting
    /// to be restored), sweeps and runs the defeated towers' ends, the forcefield's and then the collapse. Does nothing on a client's mirror or without
    /// skeletons.
    /// </summary>
    public void Update(float dt, ChunkManager chunks, SkeletonManager? skeletons, IReadOnlyList<IMobTarget> targets,
        Func<TowerFloorRef, int>? pending, Action<List<OwedSkeleton>>? takeDiscarded)
    {
        if (writer == null || skeletons == null) return;
        writer.BeginFrame();
        ScanForTowers(dt, chunks, targets);
        RecountAndLeash(skeletons);
        CreditOwed(skeletons, takeDiscarded);
        JudgeFloors(chunks, skeletons, targets, pending);
        PurgeDefeated(skeletons.Mobs);
        Sweep(writer);
        _targets = targets;
        _bodyAt ??= BodyAt;
        foreach (var record in _records.Values) _domeFalls.Update(dt, record, writer, chunks, targets);
        Collapse(chunks, writer);
    }

    /// <summary>
    /// Clears floor <paramref name="floor"/> of the tower at <paramref name="near"/> at once (the <c>towerclear</c>
    /// scenario op): its piles deplete, its owed skeletons are forgotten and its living bound skeletons die. False when
    /// no tower stands there, the floor does not exist or this is a client's mirror.
    /// </summary>
    public bool ClearFloor(Vector3 near, int floor, IReadOnlyList<Skeleton> skeletons)
    {
        if (writer == null) return false;
        var x = (int)MathF.Floor(near.X);
        var z = (int)MathF.Floor(near.Z);
        if (FindOrTrack(x, z) is not { } record || floor < 0 || floor >= record.Floors.Length) return false;

        var state = record.Floors[floor];
        foreach (var pile in state.Piles) pile.Raised = true;
        state.OwedPiles.Clear();
        for (var i = 0; i < skeletons.Count; i++)
        {
            var skeleton = skeletons[i];
            if (skeleton.IsDead || skeleton.IsDying || skeleton.Floor != state.Ref) continue;
            skeleton.TakeDamage(skeleton.Health);
        }
        return true;
    }

    /// <summary>
    /// Marks the Skeleton King of the tower at <paramref name="near"/> killed (the <c>towerdefeat</c> scenario op), through
    /// <see cref="MarkDefeated"/>, so the tower's forcefield and then the tower fall like after a real kill. A tower already defeated stays as it is. False when no tower stands there or this is a client's mirror.
    /// </summary>
    public bool DefeatAt(Vector3 near)
    {
        if (writer == null) return false;
        var x = (int)MathF.Floor(near.X);
        var z = (int)MathF.Floor(near.Z);
        var record = RecordAt(x, z);
        if (record == null && _findSite(x, z) is { } site) record = Track(site);
        if (record == null) return false;
        MarkDefeated(record);
        return true;
    }

    /// <summary>Raised once when a tower's Skeleton King is killed (its altar turns
    /// <see cref="TowerAltarState.Defeated"/>). A public hook only: the collapse polls <see cref="TowerRules.CollapseDue"/>
    /// each frame instead, so a defeat restored from a save takes the same path as a live one.</summary>
    public event Action<TowerRecord>? BossDefeated;

    /// <summary>
    /// What a right-click on the altar cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) comes to,
    /// without changing any altar: <see cref="AltarVerdict.NoTower"/> when no tracked tower's altar stands there, else
    /// <see cref="TowerRules.AltarVerdictOf"/>. On the authoritative side (a manager with a writer) a tower not yet
    /// tracked is looked up from the world sites and may be tracked on this first use; a client's mirror judges only the
    /// towers its snapshot carries.
    /// </summary>
    public AltarVerdict JudgeAltar(int x, int y, int z)
    {
        if (FindOrTrack(x, z) is not { } record || record.AltarCell != (x, y, z)) return AltarVerdict.NoTower;
        return TowerRules.AltarVerdictOf(record);
    }

    /// <summary>
    /// A right-click on the altar cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>): judges it like
    /// <see cref="JudgeAltar"/> and, on the authoritative side, starts the ritual when the verdict is
    /// <see cref="AltarVerdict.Begin"/>. Returns the verdict either way, so a repeated click reads
    /// <see cref="AltarVerdict.Stirring"/> and starts nothing twice.
    /// </summary>
    public AltarVerdict BeginRitual(int x, int y, int z)
    {
        var verdict = JudgeAltar(x, y, z);
        if (writer == null || verdict != AltarVerdict.Begin) return verdict;
        var record = RecordAt(x, z)!;
        record.AltarState = TowerAltarState.Ritual;
        record.RitualLeft = MobConfig.SkeletonKingRitualSeconds;
        return verdict;
    }

    /// <summary>
    /// Opening the chest at <paramref name="chest"/> starts the roof altar's ritual when that chest is one of the altar's
    /// treasure chests (the Skeleton King chest): the same as a right-click on the altar, so it begins only once every
    /// floor's door is open and nothing has started. Returns the altar's verdict, or <see cref="AltarVerdict.NoTower"/>
    /// when the chest is no tower's altar chest; none on a client's mirror.
    /// </summary>
    public AltarVerdict BeginRitualFromChest((int X, int Y, int Z) chest)
    {
        if (writer == null || RecordAt(chest.X, chest.Z) is not { Site: { } site } record) return AltarVerdict.NoTower;
        if (!TowerGenerator.AltarChestCells(site).Contains(chest)) return AltarVerdict.NoTower;
        var (x, y, z) = record.AltarCell;
        return BeginRitual(x, y, z);
    }

    /// <summary>Marks <paramref name="record"/>'s Skeleton King killed and raises <see cref="BossDefeated"/>, once: a
    /// record already defeated is left alone.</summary>
    internal void MarkDefeated(TowerRecord record)
    {
        if (record.AltarState == TowerAltarState.Defeated) return;
        record.AltarState = TowerAltarState.Defeated;
        record.RitualLeft = 0f;
        BossDefeated?.Invoke(record);
    }

    /// <summary>
    /// One frame of the altars: counts down every ritual whose king has not risen yet and, when it runs out, raises the
    /// king on top of the altar (<see cref="TowerRecord.KingHome"/>), turning the tower
    /// <see cref="TowerAltarState.Awake"/>; a spawn the hard cap refuses retries next frame. Then
    /// <see cref="SettleAltars"/>. Does nothing on a client's mirror or without kings.
    /// </summary>
    public void UpdateAltars(float dt, SkeletonKingManager? kings, Func<(int CellX, int CellZ), bool>? pendingKing)
    {
        if (writer == null || kings == null) return;
        foreach (var record in _records.Values)
        {
            if (record.AltarState != TowerAltarState.Ritual) continue;
            var status = kings.StatusFor(record.Key);
            if (status is not (KingStatus.None or KingStatus.Fading)) continue;
            record.RitualLeft -= dt;
            if (record.RitualLeft > 0f) continue;
            var home = record.KingHome;
            var king = kings.Spawn(home.Feet + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f), home);
            if (king == null) continue;
            record.AltarState = TowerAltarState.Awake;
            record.RitualLeft = 0f;
        }
        SettleAltars(kings, pendingKing);
    }

    /// <summary>
    /// Reconciles every altar with its king (<see cref="SkeletonKingManager.StatusFor"/>): a killed king defeats the
    /// tower at once (<see cref="MarkDefeated"/>), even before its death has started; a living king under a ritual
    /// makes the tower <see cref="TowerAltarState.Awake"/>; and an awake tower whose king is gone or fading out (it left
    /// unkilled) turns <see cref="TowerAltarState.Dormant"/> again, so the ritual comes free, unless
    /// <paramref name="pendingKing"/> says its king is still waiting to be restored from a save. Runs each frame after
    /// the kings and right before the stations are saved, so a kill is never saved as dormant. Does nothing on a
    /// client's mirror or without kings.
    /// </summary>
    public void SettleAltars(SkeletonKingManager? kings, Func<(int CellX, int CellZ), bool>? pendingKing)
    {
        if (writer == null || kings == null) return;
        foreach (var record in _records.Values)
        {
            if (record.AltarState == TowerAltarState.Dormant) continue;
            var status = kings.StatusFor(record.Key);
            record.IsKingDying = status == KingStatus.Killed;
            if (record.BossDefeated) continue;
            if (record.IsKingDying)
            {
                MarkDefeated(record);
                continue;
            }
            if (record.AltarState == TowerAltarState.Ritual)
            {
                if (status != KingStatus.Alive) continue;
                record.AltarState = TowerAltarState.Awake;
                record.RitualLeft = 0f;
                continue;
            }
            if (status == KingStatus.Alive || pendingKing?.Invoke(record.Key) == true) continue;
            record.AltarState = TowerAltarState.Dormant;
        }
    }

    /// <summary>Adds the top of every altar whose ritual is under way (where its sparks rise) to <paramref name="into"/>.
    /// Reads mirrors too.</summary>
    public void RitualAltars(List<Vector3> into)
    {
        foreach (var record in _records.Values)
        {
            if (record.AltarState != TowerAltarState.Ritual) continue;
            var (x, y, z) = record.AltarCell;
            into.Add(new Vector3(x + 0.5f, y + 1f, z + 0.5f));
        }
    }

    /// <summary>
    /// The look-at status line of the door or altar block <paramref name="blockId"/> at (<paramref name="x"/>,
    /// <paramref name="y"/>, <paramref name="z"/>), or null for any other block or a cell outside every tracked tower.
    /// Reads mirrors too. A door is named by the floor whose band holds it (a door sits on its own floor's stair).
    /// </summary>
    public string? Detail(ushort blockId, int x, int y, int z)
    {
        if (blockId != TowerPalette.DoorBlock && blockId != TowerPalette.AltarBlock) return null;
        var record = RecordAt(x, z);
        if (record == null) return null;
        if (blockId == TowerPalette.AltarBlock) return TowerReadout.Altar(TowerRules.AltarVerdictOf(record));
        var k = record.FloorOf(y);
        var floor = record.Floors[k];
        if (floor.DoorOpen) return null;
        return TowerReadout.Door(floor, k == 0 || record.Floors[k - 1].DoorOpen);
    }

    /// <summary>Appends where every bone pile of every tracked tower lies to <paramref name="into"/>: the authoritative
    /// side's live piles, a client's mirrored spots.</summary>
    internal void CollectPileSpots(List<Vector3> into)
    {
        foreach (var record in _records.Values)
        foreach (var floor in record.Floors)
            floor.CollectSpots(into);
    }

    /// <summary>The saved lock state of every tower built from a world site (<c>stations.json</c>), or null when there
    /// is none.</summary>
    public List<StationSaveData.TowerData>? Capture()
    {
        List<StationSaveData.TowerData>? towers = null;
        foreach (var record in _records.Values)
        {
            if (!record.HasSite) continue;
            var floors = new List<StationSaveData.TowerFloorData>(record.Floors.Length);
            foreach (var floor in record.Floors)
            {
                var raised = new bool[floor.Piles.Length];
                for (var i = 0; i < raised.Length; i++) raised[i] = floor.Piles[i].Raised;
                var owed = floor.OwedPiles.ConvertAll(spot => new[] { spot.X, spot.Y, spot.Z });
                floors.Add(new StationSaveData.TowerFloorData { Raised = raised, DoorOpen = floor.DoorOpen, OwedPiles = owed });
            }
            (towers ??= []).Add(new StationSaveData.TowerData
            {
                Cell = [record.Key.CellX, record.Key.CellZ],
                Floors = floors,
                Altar = record.AltarState == TowerAltarState.Dormant ? null : record.AltarState.ToString(),
                RitualLeft = record.AltarState == TowerAltarState.Ritual ? record.RitualLeft : null,
                Dome = record.DomeSeconds,
                Collapse = record.Collapse?.Capture(),
            });
        }
        return towers;
    }

    /// <summary>
    /// Restores the towers <see cref="Capture"/> saved, rebuilding each record from its world site. An entry whose cell
    /// holds no tower, or whose floors, piles, waves or owed count no longer fit that tower, is skipped. An open door is
    /// re-swept (its cells already cleared read as gone) and a depleted pile's block is cleared by the sweep. Returns how
    /// many entries were skipped. The altar's state comes back by name (absent or unknown reads dormant), and a ritual
    /// under way resumes with the seconds it had left (a full ritual when none were saved, clamped to one). A defeated
    /// tower's forcefield goes on dissolving, and the tower trembling, where it was, and its saved collapse resumes at once (a finished one stays
    /// finished); either entry on a tower that is not defeated is ignored, and a defeated tower with none starts its end afresh.
    /// </summary>
    public int Restore(List<StationSaveData.TowerData>? towers)
    {
        if (towers == null) return 0;
        var skipped = 0;
        foreach (var data in towers)
        {
            if (data?.Cell is not { Length: 2 } cell || data.Floors == null
                || !TowerPlacement.TryGetSite(cell[0], cell[1], out var site)
                || data.Floors.Count != site.Floors)
            {
                skipped++;
                continue;
            }
            var record = TowerRecord.FromSite(site);
            if (!TryApply(record, data.Floors))
            {
                skipped++;
                continue;
            }
            record.AltarState = Enum.TryParse<TowerAltarState>(data.Altar, true, out var altar) && Enum.IsDefined(altar)
                ? altar
                : TowerAltarState.Dormant;
            if (record.AltarState == TowerAltarState.Ritual)
                record.RitualLeft = data.RitualLeft is { } left && float.IsFinite(left)
                    ? Math.Clamp(left, 0f, MobConfig.SkeletonKingRitualSeconds)
                    : MobConfig.SkeletonKingRitualSeconds;
            if (data.Dome is { } dome && float.IsFinite(dome) && record.BossDefeated)
                record.DomeSeconds = Math.Clamp(dome, 0f, TowerSceneConfig.EndSeconds);
            if (data.Collapse != null && record.BossDefeated)
            {
                record.DomeSeconds = TowerSceneConfig.EndSeconds;
                record.Collapse = TowerCollapse.ForSite(site);
                record.Collapse.Apply(data.Collapse);
            }
            _records[record.Key] = record;
        }
        return skipped;
    }

    // Applies one saved tower's floors onto a freshly built record; false when any floor does not fit it
    private static bool TryApply(TowerRecord record, List<StationSaveData.TowerFloorData> saved)
    {
        for (var k = 0; k < record.Floors.Length; k++)
        {
            var data = saved[k];
            var floor = record.Floors[k];
            if (data?.Raised is not { } raised || raised.Length != floor.Piles.Length) return false;
            if (data.OwedPiles is not { } owed || owed.Count > MobConfig.MobHardCap) return false;
            foreach (var spot in owed)
                if (spot is not { Length: 3 } || !float.IsFinite(spot[0] + spot[1] + spot[2])) return false;
        }
        for (var k = 0; k < record.Floors.Length; k++)
        {
            var data = saved[k];
            var floor = record.Floors[k];
            for (var i = 0; i < floor.Piles.Length; i++) floor.Piles[i].Raised = data.Raised![i];
            foreach (var spot in data.OwedPiles!) floor.OwedPiles.Add(new Vector3(spot[0], spot[1], spot[2]));
            floor.PilesLeft = floor.CountPilesLeft();
            if (!data.DoorOpen) continue;
            floor.DoorOpen = true;
            floor.DoorRemaining.AddRange(floor.DoorCells);
        }
        return true;
    }

    /// <summary>
    /// Writes every tracked tower to the station frame: its cell, center and radius, then per floor its band, piles left,
    /// skeletons left (both clamped to a byte) and door bit, then the altar's state byte and the clock of the dome's end
    /// (negative before it begins), which is all a client's mirror shows.
    /// </summary>
    internal void WriteNet(PacketWriter writer)
    {
        var left = Math.Min(_records.Count, StationNetCodec.MaxEntries);
        writer.Write(left);
        foreach (var record in _records.Values)
        {
            if (left-- == 0) break;
            writer.Write(record.Key.CellX);
            writer.Write(record.Key.CellZ);
            writer.Write(record.CenterX);
            writer.Write(record.CenterZ);
            writer.Write(record.OuterRadius);
            writer.Write((byte)record.Floors.Length);
            foreach (var floor in record.Floors)
            {
                writer.Write(floor.BottomY);
                writer.Write(floor.TopY);
                writer.Write((byte)Math.Clamp(floor.PilesLeft, 0, byte.MaxValue));
                writer.Write((byte)Math.Clamp(floor.Alive, 0, byte.MaxValue));
                writer.Write(floor.DoorOpen);
                _spotScratch.Clear();
                floor.CollectSpots(_spotScratch);
                var spots = Math.Min(_spotScratch.Count, byte.MaxValue);
                writer.Write((byte)spots);
                for (var i = 0; i < spots; i++)
                {
                    writer.Write(_spotScratch[i].X);
                    writer.Write(_spotScratch[i].Y);
                    writer.Write(_spotScratch[i].Z);
                }
            }
            writer.Write((byte)record.AltarState);
            writer.Write(record.DomeSeconds is { } dome
                ? record.IsDueToFall ? dome : MathF.Floor(dome / TowerSceneConfig.ClockStepSeconds) * TowerSceneConfig.ClockStepSeconds
                : -1f);
        }
    }

    /// <summary>Raised with the tower's record and the floor's index when a floor's last skeleton falls and its door
    /// opens: by the authoritative tick, and on a client when a snapshot shows a door of a tower it already mirrored
    /// newly open. Never raised for a door already open on first sight (a loaded save, a tower just tracked).</summary>
    internal event Action<TowerRecord, int>? FloorConquered;

    /// <summary>Replaces the tracked towers with display-only mirrors of a snapshot written by <see cref="WriteNet"/>
    /// (a client's). A floor count outside 1..<see cref="MobConfig.TowerMaxTier"/> + 1, a radius outside
    /// 1..<see cref="MaxNetRadius"/>, an empty band, an undefined altar state or a dome clock that is no number is refused as
    /// malformed.</summary>
    internal void ReadNet(PacketReader reader)
    {
        var previous = new Dictionary<(int, int), TowerRecord>(_records);
        _records.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var key = (reader.ReadInt(), reader.ReadInt());
            var centerX = reader.ReadInt();
            var centerZ = reader.ReadInt();
            var radius = reader.ReadInt();
            if (radius is < 1 or > MaxNetRadius) throw new InvalidDataException($"tower snapshot with radius {radius}");
            int floorCount = reader.ReadByte();
            if (floorCount is < 1 or > MobConfig.TowerMaxTier + 1)
                throw new InvalidDataException($"tower snapshot with {floorCount} floors");
            var floors = new (int Bottom, int Top, int PilesLeft, int Alive, bool DoorOpen, Vector3[] Spots)[floorCount];
            for (var k = 0; k < floorCount; k++)
            {
                var bottom = reader.ReadInt();
                var top = reader.ReadInt();
                if (top <= bottom) throw new InvalidDataException("tower snapshot with an empty floor band");
                var pilesLeft = reader.ReadByte();
                var alive = reader.ReadByte();
                var doorOpen = reader.ReadBool();
                var spots = new Vector3[reader.ReadByte()];
                for (var s = 0; s < spots.Length; s++) spots[s] = new Vector3(reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat());
                floors[k] = (bottom, top, pilesLeft, alive, doorOpen, spots);
            }
            var altar = (TowerAltarState)reader.ReadByte();
            if (!Enum.IsDefined(altar)) throw new InvalidDataException($"tower snapshot with altar state {(byte)altar}");
            var dome = reader.ReadFloat();
            if (!float.IsFinite(dome)) throw new InvalidDataException("tower snapshot with a broken dome clock");
            previous.TryGetValue(key, out var before);
            var mirror = TowerRecord.Mirror(key, centerX, centerZ, radius, floors, altar, MirrorClock(dome, before?.DomeSeconds));
            _records[key] = mirror;
            if (before == null || before.Floors.Length != floorCount) continue;
            for (var k = 0; k < floorCount; k++)
                if (floors[k].DoorOpen && !before.Floors[k].DoorOpen) FloorConquered?.Invoke(mirror, k);
        }
    }

    // A mirror's own clock goes on smoothly unless the snapshot's is far off it
    private static float? MirrorClock(float sent, float? own) =>
        sent < 0f ? null
        : own is { } running && MathF.Abs(running - sent) <= TowerSceneConfig.ClockSlackSeconds ? MathF.Max(running, sent)
        : Math.Min(sent, TowerSceneConfig.EndSeconds);

    /// <summary>Runs a client's mirrored clocks on between two snapshots.</summary>
    internal void AnimateMirrors(float dt)
    {
        foreach (var record in _records.Values)
            if (record.DomeSeconds is { } seconds) record.DomeSeconds = MathF.Min(seconds + dt, TowerSceneConfig.EndSeconds);
    }

    // Every TowerScanSeconds, tracks the tower each target with a loaded eye chunk stands in
    private void ScanForTowers(float dt, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _scanTimer -= dt;
        if (_scanTimer > 0f) return;
        _scanTimer = MobConfig.TowerScanSeconds;
        for (var i = 0; i < targets.Count; i++)
        {
            var eye = targets[i].Eye;
            var x = (int)MathF.Floor(eye.X);
            var y = (int)MathF.Floor(eye.Y);
            var z = (int)MathF.Floor(eye.Z);
            if (chunks.ChunkAt(x, y, z) == null) continue;
            if (RecordAt(x, z) != null) continue;
            if (_findSite(x, z) is { } site) Track(site);
        }
    }

    // Zeroes every floor's living count, then counts each living bound skeleton, releasing those past the leash
    private void RecountAndLeash(SkeletonManager skeletons)
    {
        foreach (var record in _records.Values)
        foreach (var floor in record.Floors)
            floor.Living = 0;

        var mobs = skeletons.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            var skeleton = mobs[i];
            if (skeleton.IsDead || skeleton.IsDying || skeleton.Floor is not { } f) continue;
            if (!_records.TryGetValue((f.CellX, f.CellZ), out var record)) continue;
            if (f.Floor < 0 || f.Floor >= record.Floors.Length) continue;
            if (TowerRules.Strayed(skeleton.Position, record.CenterX, record.CenterZ, MobConfig.TowerSkeletonLeashBlocks))
            {
                skeletons.Release(skeleton);
                continue;
            }
            record.Floors[f.Floor].Living++;
        }
    }

    // Owes back every bound skeleton that despawned or was released, and every timed-out restore
    private void CreditOwed(SkeletonManager skeletons, Action<List<OwedSkeleton>>? takeDiscarded)
    {
        skeletons.TakeReleased(_owedScratch);
        takeDiscarded?.Invoke(_owedScratch);
        for (var i = 0; i < _owedScratch.Count; i++) Owe(_owedScratch[i]);
        _owedScratch.Clear();
    }

    // Runs the awake floors' piles (counting the skeletons they raise as living at once) under the tower's living limit,
    // keeps what room is left for the king's summons this frame, and opens each door whose floor is cleared, floor by
    // floor so a door that opens wakes the floor above in the same frame
    private void JudgeFloors(ChunkManager chunks, SkeletonManager skeletons, IReadOnlyList<IMobTarget> targets,
        Func<TowerFloorRef, int>? pending)
    {
        foreach (var record in _records.Values)
        {
            var room = TowerRules.LivingLimit(PlayersNear(record, targets)) - LivingIn(record, skeletons.Mobs);
            var floors = record.Floors;
            for (var k = 0; k < floors.Length; k++)
            {
                var floor = floors[k];
                var previousOpen = k == 0 || floors[k - 1].DoorOpen;
                if (TowerRules.FloorAwake(k, previousOpen))
                    floor.Living += _piles.Update(floor, chunks, skeletons, targets, ref room);
                floor.PilesLeft = floor.CountPilesLeft();
                floor.Alive = floor.Living + floor.Owed + (pending?.Invoke(floor.Ref) ?? 0);
                if (floor.DoorOpen || !TowerRules.DoorMayOpen(k, previousOpen, floor.PilesLeft, floor.Alive)) continue;
                floor.DoorOpen = true;
                floor.DoorRemaining.AddRange(floor.DoorCells);
                HealPlayersOn(record, floor, targets);
                FloorConquered?.Invoke(record, k);
            }
            record.LivingRoom = Math.Max(0, room);
        }
    }

    /// <summary>
    /// How many of <paramref name="wanted"/> summoned skeletons the tower keyed <paramref name="tower"/> has room for this
    /// frame under its living limit (<see cref="TowerRules.LivingLimit"/>), taken off that room; a king bound to no
    /// known tower (a scenario's, a debugger's) is granted all of them. The Skeleton King's summons ask here.
    /// </summary>
    public int TakeSummonRoom((int CellX, int CellZ)? tower, int wanted)
    {
        if (tower is not { } key || !_records.TryGetValue(key, out var record)) return wanted;
        var granted = Math.Clamp(wanted, 0, record.LivingRoom);
        record.LivingRoom -= granted;
        return granted;
    }

    // How many targets stand near the tower (at least one counts, so an empty tower still has its base limit)
    private static int PlayersNear(TowerRecord record, IReadOnlyList<IMobTarget> targets)
    {
        var near = 0;
        for (var i = 0; i < targets.Count; i++)
            if (TowerRules.PlayerNear(targets[i].Eye, record.CenterX, record.CenterZ, record.OuterRadius)) near++;
        return near;
    }

    // The tower's living skeletons: bound to one of its floors or standing over it (the king's summons)
    private static int LivingIn(TowerRecord record, IReadOnlyList<Skeleton> skeletons)
    {
        var living = 0;
        for (var i = 0; i < skeletons.Count; i++)
        {
            var skeleton = skeletons[i];
            if (!skeleton.IsDead && !skeleton.IsDying && BelongsTo(record, skeleton)) living++;
        }
        return living;
    }

    // Once per defeated tower (and again after a reload): every living skeleton left in it dies, whether bound to one of
    // its floors or standing over its footprint (the king's summons, which have no floor)
    private void PurgeDefeated(IReadOnlyList<Skeleton> skeletons)
    {
        foreach (var record in _records.Values)
        {
            if (!record.BossDefeated || record.SkeletonsPurged) continue;
            record.SkeletonsPurged = true;
            for (var i = 0; i < skeletons.Count; i++)
            {
                var skeleton = skeletons[i];
                if (skeleton.IsDead || skeleton.IsDying || !BelongsTo(record, skeleton)) continue;
                skeleton.TakeDamage(skeleton.Health);
            }
        }
    }

    // Whether the skeleton is bound to one of the tower's floors or stands over its footprint disc
    private static bool BelongsTo(TowerRecord record, Skeleton skeleton) =>
        skeleton.Floor is { } f
            ? (f.CellX, f.CellZ) == record.Key
            : record.Contains((int)MathF.Floor(skeleton.Position.X), (int)MathF.Floor(skeleton.Position.Z));

    // Rewards every living player standing on a just-cleared floor with a roll of HP
    private static void HealPlayersOn(TowerRecord record, TowerFloorState floor, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsDead) continue;
            if (!TowerRules.OnFloor(target.Eye, record.CenterX, record.CenterZ, record.OuterRadius, floor.BottomY, floor.TopY)) continue;
            target.Heal(Random.Shared.Next(MobConfig.TowerFloorClearHealMin, MobConfig.TowerFloorClearHealMax + 1));
        }
    }

    // Runs every defeated tower's collapse under one scan budget and the writer's shared frame cap
    private void Collapse(ChunkManager chunks, TowerBlockWriter blocks)
    {
        var scan = MobConfig.TowerCollapseScanCellsPerFrame;
        foreach (var record in _records.Values)
        {
            if (record.Site is not { } site) continue;
            if (!TowerRules.CollapseDue(record.AltarState, record.IsDueToFall, record.Collapse?.Done == true)) continue;
            if (record.Collapse == null)
            {
                record.Collapse = TowerCollapse.ForSite(site);
                Log.WriteLine($"Tower at ({record.CenterX}, {record.CenterZ}) begins to collapse.");
            }
            var going = record.Collapse.Step(blocks, chunks, ref scan, _bodyAt);
            if (!record.CollapseImmunityGranted)
            {
                record.CollapseImmunityGranted = true;
                GrantCollapseImmunity(record, _targets);
            }
            if (record.Collapse.Done) Log.WriteLine($"Tower at ({record.CenterX}, {record.CenterZ}) has collapsed into a ruin.");
            if (!going || scan <= 0) return;
        }
    }

    // The moment a collapse starts, every living player inside the tower (over its footprint disc, above its ground
    // floor) gets the fall-immunity effect, so riding the ruin down or leaping off it never hurts (FallTracker)
    private static void GrantCollapseImmunity(TowerRecord record, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (!TowerRules.OnFloor(target.Eye, record.CenterX, record.CenterZ, record.OuterRadius,
                    record.Floors[0].BottomY, int.MaxValue)) continue;
            StatusEffects.Apply(target, MobConfig.TowerCollapseFallEffect);
        }
    }

    // Whether any target's body overlaps the cell (x, y, z)
    private bool BodyAt(int x, int y, int z)
    {
        var cell = new Vector3(x, y, z);
        for (var i = 0; i < _targets.Count; i++)
            if (PlayerContext.BodyOverlapsCell(_targets[i].Eye, cell)) return true;
        return false;
    }

    // Clears open doors, within the writer's frame budget; an unloaded cell waits for later
    private void Sweep(TowerBlockWriter blocks)
    {
        foreach (var record in _records.Values)
        foreach (var floor in record.Floors)
        {
            var door = floor.DoorRemaining;
            for (var i = door.Count - 1; i >= 0; i--)
            {
                var (x, y, z) = door[i];
                var result = blocks.TryClear(x, y, z, TowerPalette.DoorBlock);
                if (result == TowerWriteResult.Capped) return;
                if (result == TowerWriteResult.Unloaded) continue;
                door[i] = door[^1];
                door.RemoveAt(door.Count - 1);
            }
        }
    }
}
