using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The statues of the Lost Gardens. Where they stand and how they were carved is a pure function of the garden
/// (<see cref="GardenStatuePlan"/>); this keeps what changed since: the item in their hands, whether those are sealed, where
/// their heads turned, and their end. A statue is a pair of solid blocks (<c>garden_statue*</c> under
/// <c>garden_statue_upper</c>) whose figure is drawn over them, so bodies, arrows and clicks meet it like any block, and it
/// stands exactly as long as its lower cell holds its block (<see cref="Stands"/>).
/// <para>
/// For a puzzle: find its statues with <see cref="Of"/> (in the order of the plan's spots) or <see cref="TryGetAt"/>, listen to
/// <see cref="Used"/>, and change them with <see cref="SetHeld"/>, <see cref="Seal"/> and <see cref="TurnHead"/>;
/// <see cref="TryGaze"/> is where one looks. All of that belongs to the authoritative side; every change moves
/// <see cref="Version"/>, which sends the changed statues to the clients (<c>StatueSessions</c>), whose copies
/// (<see cref="Replace"/>) only turn heads and tremble along.
/// </para>
/// <para>
/// Once their garden is conquered the statues crumble, from the one nearest a player outward: a tremor, then the pair of
/// cells becomes one <c>broken_statue</c> through the <see cref="TowerBlockWriter"/> and the gift drops. That is asked of the
/// cells and not remembered, so statues in chunks nobody has loaded crumble when they are next loaded, and one out of
/// everybody's sight does so at once. Built without a writer it is a client's mirror. Main thread only.
/// </para>
/// </summary>
public sealed class GardenStatues(GardenManager gardens, ChunkManager chunks, TowerBlockWriter? writer)
{
    private readonly Dictionary<(int CellX, int CellZ, int Set), (GardenSite Site, GardenStatue[] Statues)> _gardens = [];
    private readonly List<GardenStatue> _all = [];
    private readonly Dictionary<(int X, int Y, int Z), GardenStatue> _byCell = [];
    // Changes to statues of gardens not tracked yet: a save's, or a message that came before its garden did
    private readonly Dictionary<(int X, int Y, int Z), StatueChange> _pending = [];
    // Statues no garden owns (StandLoose), and whether they were told to crumble
    private readonly List<GardenStatue> _loose = [];
    private bool _looseCrumble;
    private readonly List<(float Distance, GardenStatue Statue)> _ending = [];

    /// <summary>Raised after a player's right-click on a statue did what it does (the authoritative side only).</summary>
    public event Action<StatueUse>? Used;

    /// <summary>Moves with every change a client has to hear of.</summary>
    public int Version { get; private set; }

    /// <summary>Every statue of every garden known, standing or not (<see cref="Stands"/>).</summary>
    public IReadOnlyList<GardenStatue> All
    {
        get
        {
            Sync();
            return _all;
        }
    }

    /// <summary>The statues of <paramref name="site"/>, in the order of its plan (<see cref="GardenStatuePlan.Spots"/>).</summary>
    public IReadOnlyList<GardenStatue> Of(GardenSite site)
    {
        Sync();
        return _gardens.TryGetValue(site.Key, out var known) && known.Site == site ? known.Statues : Carve(site);
    }

    /// <summary>Whether the statue still stands: its lower cell is loaded and holds its block.</summary>
    public bool Stands(GardenStatue statue)
    {
        var (x, y, z) = statue.Cell;
        return chunks.TryGetCell(x, y, z, out var id, out _) && id == statue.Block;
    }

    /// <summary>The standing statue one of whose two cells is (x, y, z).</summary>
    public bool TryGetAt(int x, int y, int z, out GardenStatue statue)
    {
        Sync();
        return (_byCell.TryGetValue((x, y, z), out statue!) || _byCell.TryGetValue((x, y - 1, z), out statue!)) && Stands(statue);
    }

    /// <summary>The statue whose lower cell is <paramref name="cell"/>, standing or not.</summary>
    internal bool TryFind((int X, int Y, int Z) cell, out GardenStatue statue)
    {
        Sync();
        return _byCell.TryGetValue(cell, out statue!);
    }

    /// <summary>The ray out of a standing statue's eyes, as its head is turned right now; false once it trembles or is
    /// gone.</summary>
    public bool TryGaze(GardenStatue statue, out Vector3 origin, out Vector3 direction)
    {
        (origin, direction) = StatueBody.Gaze(statue.Floor, statue.BodyYaw, statue.ShownHeadYaw, statue.ShownHeadPitch);
        return statue.CrumbleIn == null && Stands(statue);
    }

    /// <summary>Puts <paramref name="itemId"/> into a statue's hands (0 empties them). What was in them is gone: the caller
    /// has given it to somebody.</summary>
    public void SetHeld(GardenStatue statue, ushort itemId)
    {
        if (statue.HeldId == itemId) return;
        statue.HeldId = itemId;
        statue.HeldFor = 0f;
        Version++;
    }

    /// <summary>Closes a statue's hands for good: what they hold stays until it crumbles. For a solved puzzle.</summary>
    public void Seal(GardenStatue statue)
    {
        if (statue.Sealed) return;
        statue.Sealed = true;
        Version++;
    }

    /// <summary>Turns a statue's head, slowly, to the given angles from its body (radians), as far as a neck goes.</summary>
    public void TurnHead(GardenStatue statue, float headYaw, float headPitch)
    {
        headYaw = MathUtils.Clamp(headYaw, -StatueBody.MaxHeadYaw, StatueBody.MaxHeadYaw);
        headPitch = MathUtils.Clamp(headPitch, -StatueBody.MaxHeadPitch, StatueBody.MaxHeadPitch);
        if (statue.HeadYaw == headYaw && statue.HeadPitch == headPitch) return;
        statue.HeadYaw = headYaw;
        statue.HeadPitch = headPitch;
        Version++;
    }

    /// <summary>Tells <see cref="Used"/>'s listeners of a click (<see cref="StatueInteraction"/>).</summary>
    internal void NoteUsed(in StatueUse use) => Used?.Invoke(use);

    // --- Gardens ---

    // Carves the statues of every garden tracked since the last call
    private void Sync()
    {
        foreach (var record in gardens.Records)
            if (!_gardens.TryGetValue(record.Key, out var known) || known.Site != record.Site)
                Carve(record.Site);
    }

    private GardenStatue[] Carve(GardenSite site)
    {
        // A client whose server's garden changed under the same key: the old one's statues go
        if (_gardens.Remove(site.Key, out var old))
            foreach (var statue in old.Statues) Forget(statue);
        var statues = site.Statues.Spots.Select(spot =>
        {
            var (x, z) = site.ToWorld(spot.U, spot.V);
            return new GardenStatue(spot, (x, spot.Y, z), site.YawToWorld(spot.Yaw));
        }).ToArray();
        _gardens[site.Key] = (site, statues);
        foreach (var statue in statues) Add(statue);
        return statues;
    }

    private void Add(GardenStatue statue)
    {
        _all.Add(statue);
        _byCell[statue.Cell] = statue;
        if (!_pending.Remove(statue.Cell, out var change)) return;
        statue.Apply(change, snap: true);
        Version++;
    }

    private void Forget(GardenStatue statue)
    {
        _all.Remove(statue);
        _byCell.Remove(statue.Cell);
    }

    /// <summary>Stands a statue no garden owns, carved as <paramref name="spot"/> says with its column and yaw read as the
    /// world's, for a scenario's stage: the caller sets its two blocks. It is not saved, and a client draws none.</summary>
    internal GardenStatue StandLoose(GardenStatueSpot spot)
    {
        var statue = new GardenStatue(spot, (spot.U, spot.Y, spot.V), spot.Yaw);
        if (_byCell.TryGetValue(statue.Cell, out var before))
        {
            Forget(before);
            _loose.Remove(before);
        }
        Add(statue);
        _loose.Add(statue);
        return statue;
    }

    /// <summary>Crumbles the statues <see cref="StandLoose"/> stood, as a conquest does a garden's.</summary>
    internal void CrumbleLoose() => _looseCrumble = true;

    // --- The world's frame ---

    /// <summary>One authoritative frame: heads turn, and the statues of conquered gardens crumble.</summary>
    internal void Update(float deltaTime, IReadOnlyList<IMobTarget> targets, DropManager drops, WorldSounds sounds)
    {
        if (writer == null) return;
        writer.BeginFrame();
        Animate(deltaTime);
        _ending.Clear();
        foreach (var record in gardens.Records)
            if (record.Conquered)
                foreach (var statue in _gardens[record.Key].Statues)
                    NoteEnding(statue, targets);
        if (_looseCrumble)
            foreach (var statue in _loose) NoteEnding(statue, targets);
        if (_ending.Count > 0) BeginCrumbling(sounds);
        foreach (var statue in _all)
            if (statue.CrumbleIn <= 0f)
                Break(statue, drops, sounds);
    }

    /// <summary>Every world's frame of the heads, the gifts and the tremors; a client's whole one.</summary>
    internal void Animate(float deltaTime)
    {
        Sync();
        foreach (var statue in _all) statue.Advance(deltaTime);
    }

    private void NoteEnding(GardenStatue statue, IReadOnlyList<IMobTarget> targets)
    {
        if (statue.CrumbleIn != null || !Stands(statue)) return;
        var nearest = float.MaxValue;
        foreach (var target in targets) nearest = MathF.Min(nearest, Vector3.Distance(target.Eye, statue.Middle));
        _ending.Add((nearest, statue));
    }

    // Gives every statue whose end has come its moment: at once out of sight, else one after another, the nearest first
    private void BeginCrumbling(WorldSounds sounds)
    {
        _ending.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        var step = MathF.Min(GardenStatueConfig.BreakStepSeconds, GardenStatueConfig.BreakSpreadSeconds / _ending.Count);
        for (var i = 0; i < _ending.Count; i++)
        {
            var (distance, statue) = _ending[i];
            var shown = distance <= GardenStatueConfig.ShowBlocks;
            statue.CrumbleIn = shown ? GardenStatueConfig.TremorSeconds + i * step : 0f;
            if (shown && i == 0) sounds.PlayAt(SfxLibrary.QuernGrindGroup, statue.Middle, volume: GardenStatueConfig.GrindVolume);
        }
        Version++;
    }

    // The upper cell goes first, so a pair whose lower chunk is not loaded is finished later and never left half solid
    private void Break(GardenStatue statue, DropManager drops, WorldSounds sounds)
    {
        var (x, y, z) = statue.Cell;
        if (!Stands(statue)) return;
        if (writer!.TryClear(x, y + 1, z, GardenPalette.StatueUpper) is TowerWriteResult.Capped or TowerWriteResult.Unloaded) return;
        if (writer.TryReplace(x, y, z, statue.Block, GardenPalette.StatueRubble, FacingOf(statue)) != TowerWriteResult.Written) return;
        if (statue.HeldId != 0) drops.SpawnAt(statue.HeldId, statue.Middle);
        sounds.PlayAt(SfxLibrary.StoneGroup, statue.Middle, volume: GardenStatueConfig.BreakVolume);
        statue.Reset();
        Version++;
    }

    // The fallen head lies the way the body faced
    private static byte FacingOf(GardenStatue statue)
    {
        var way = StatueBody.Forward(statue.BodyYaw, 0f);
        return MathF.Abs(way.X) > MathF.Abs(way.Z)
            ? PyramidPalette.FacingOf(Math.Sign(way.X), 0)
            : PyramidPalette.FacingOf(0, Math.Sign(way.Z));
    }

    // --- Saves and the wire ---

    /// <summary>The changed statues, for the wire; those of gardens nobody came near yet are only saved.</summary>
    internal IReadOnlyList<StatueChange> Changes()
    {
        Sync();
        return _all.Where(statue => statue.IsChanged).Select(statue => statue.Change)
            .Take(StationNetCodec.MaxEntries).ToArray();
    }

    /// <summary>A client takes over the changed statues its server sent; every other is as it was carved.</summary>
    internal void Replace(IReadOnlyList<StatueChange> changes)
    {
        Sync();
        _pending.Clear();
        foreach (var change in changes) _pending[change.Cell] = change;
        foreach (var statue in _all)
        {
            if (_pending.Remove(statue.Cell, out var change)) statue.Apply(change, snap: false);
            else if (statue.IsChanged) statue.Reset();
        }
    }

    /// <summary>The changed statues for <c>stations.json</c>, or null when there is none.</summary>
    internal List<StationSaveData.GardenStatueData>? Capture()
    {
        Sync();
        var changes = _all.Where(statue => statue.IsChanged && !_loose.Contains(statue)).Select(statue => statue.Change);
        var saved = changes.Concat(_pending.Values).Select(change => new StationSaveData.GardenStatueData
        {
            Cell = [change.Cell.X, change.Cell.Y, change.Cell.Z],
            Held = change.HeldId == 0 ? null : SaveNames.NameOf(change.HeldId),
            Sealed = change.Sealed,
            HeadYaw = change.HeadYaw,
            HeadPitch = change.HeadPitch,
        }).ToList();
        return saved.Count > 0 ? saved : null;
    }

    /// <summary>Restores what <see cref="Capture"/> saved, each to its statue once its garden is tracked. An entry with a bad
    /// cell or angle, or an item that no longer resolves, is dropped; returns how many were.</summary>
    internal int Restore(List<StationSaveData.GardenStatueData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved)
        {
            ushort held = 0;
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var cell)
                || !float.IsFinite(data.HeadYaw) || !float.IsFinite(data.HeadPitch)
                || (data.Held != null && !SaveNames.TryResolve(data.Held, out held)))
            {
                skipped++;
                continue;
            }
            _pending[cell] = new StatueChange(cell, held, data.Sealed,
                MathUtils.Clamp(data.HeadYaw, -StatueBody.MaxHeadYaw, StatueBody.MaxHeadYaw),
                MathUtils.Clamp(data.HeadPitch, -StatueBody.MaxHeadPitch, StatueBody.MaxHeadPitch));
        }
        return skipped;
    }
}
