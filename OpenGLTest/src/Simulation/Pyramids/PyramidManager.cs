using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>
/// The desert pyramids' living side. Keeps one <see cref="PyramidRecord"/> per pyramid a player came near (scanned every
/// <see cref="PyramidConfig.ScanSeconds"/>), and on an authoritative world, round every pyramid with a player near:
/// <list type="bullet">
/// <item>raises its pharaoh on the throne (<see cref="CaveMobManager.SpawnPharaoh"/>) once the chamber's chunk is loaded,
/// runs the fight for its chamber (<see cref="PharaohFight"/>: a player's step into it gathers everybody inside the
/// pyramid, seals it and wakes the pharaoh), and sets the pharaoh aside once nobody living is left in the chamber, or after
/// <see cref="PyramidMobConfig.PharaohAbandonSeconds"/> with nobody near (it is raised fresh, on its throne);</item>
/// <item>raises the mummy of every sarcophagus a player comes within <see cref="PyramidConfig.SarcophagusWakeBlocks"/> of,
/// once (the burial chamber's answer only the pharaoh's crook, <see cref="SummonGuards"/>; a sand room's its trap);</item>
/// <item>runs its traps (<see cref="PyramidTraps"/>) and their darts;</item>
/// <item>on the pharaoh's death marks the pyramid conquered and clears the treasury's seal.</item>
/// </list>
/// The conquest is the site lock (<see cref="IsLocked"/>, the world's <see cref="ChunkManager.SiteLock"/>): every
/// <c>siteLocked</c> block of a pyramid is unbreakable until its pharaoh dies, decided by the record, never by rewriting
/// blocks. The records are saved (<see cref="Capture"/>) and the conquered ones sent to every client in the station
/// snapshot (<see cref="WriteNet"/>), so a late joiner mines what everyone else can. A manager built without a writer is
/// a client's mirror and never ticks. Main thread only.
/// </summary>
public sealed class PyramidManager(TowerBlockWriter? writer, CaveMobManager? caveMobs)
{
    private readonly Dictionary<(int, int), PyramidRecord> _records = [];
    private readonly MobMissiles _darts = new();
    private readonly List<Mob> _nearMobs = [];
    // A client's mirror: the conquered pyramids' boxes (a client cannot place a pyramid, it has no seed)
    private readonly List<ConqueredBox> _mirror = [];
    private float _scanTimer;

    /// <summary>Every tracked pyramid.</summary>
    public IReadOnlyCollection<PyramidRecord> Records => _records.Values;

    /// <summary>The trap darts in flight; drawn and mirrored like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Darts => _darts.Flying;

    /// <summary>The damage the traps dealt to players this frame (billed to the local player by the director).</summary>
    public int DamageDealtThisFrame { get; private set; }

    /// <summary>What a chamber's fight asks of the world: its scene, the moving of players, its sounds (the
    /// traps' too).</summary>
    internal PharaohFightHooks FightHooks { get; init; } = new();

    /// <summary>Raised with the record when a pyramid's pharaoh dies (the authoritative side only).</summary>
    public event Action<PyramidRecord>? Conquered;

    /// <summary>The record of <paramref name="site"/>, built on first use.</summary>
    public PyramidRecord Track(PyramidSite site)
    {
        if (_records.TryGetValue(site.Key, out var record)) return record;
        record = new PyramidRecord(site);
        if (writer != null)
        {
            record.Traps = new PyramidTraps(record, writer, FightHooks.PlaySound);
            record.Seal = new ChamberSeal(record.Chamber, writer);
        }
        _records[site.Key] = record;
        return record;
    }

    /// <summary>Whether the cell (x, y, z) lies in a pyramid whose pharaoh still lives: the world's site lock.</summary>
    public bool IsLocked(int x, int y, int z)
    {
        if (writer != null) return PyramidPlacement.TryFindHolding(x, y, z, out var site) && !IsConquered(site.Key);
        // A client: a site-locked block stands only in a pyramid, so one outside every conquered box is locked
        foreach (var box in _mirror)
            if (box.Holds(x, y, z)) return false;
        return true;
    }

    /// <summary>Whether the pyramid of <paramref name="key"/> is conquered.</summary>
    public bool IsConquered((int CellX, int CellZ) key) => _records.TryGetValue(key, out var r) && r.Conquered;

    /// <summary>Runs every pyramid one frame (authoritative side only): see the class summary.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, IReadOnlyList<Mob> mobs)
    {
        DamageDealtThisFrame = 0;
        if (writer == null) return;
        writer.BeginFrame();
        _scanTimer -= deltaTime;
        if (_scanTimer <= 0f)
        {
            _scanTimer = PyramidConfig.ScanSeconds;
            foreach (var target in targets)
            {
                var (x, _, z) = target.Eye.BlockCell();
                if (PyramidPlacement.TryFindAt(x, z, out var site)) Track(site);
            }
        }

        _nearMobs.Clear();
        foreach (var record in _records.Values)
        {
            var near = AnyNear(record.Site, targets);
            UpkeepPharaoh(record, near, deltaTime, chunks, targets, mobs);
            record.Seal!.Update(deltaTime);
            SweepSeal(record);
            if (!near) continue;
            CollectMobs(record.Site, mobs);
            JoinLooseHalves(record, chunks);
            WakeSarcophagi(record, targets);
            DamageDealtThisFrame += record.Traps!.Update(deltaTime, chunks, targets, _nearMobs, _darts,
                room => RaiseRoom(record, room));
        }
        UpdateDarts(deltaTime, chunks, targets);
    }

    /// <summary>A pharaoh raised its crook: the sarcophagi of its chamber still asleep rise; true when any did.</summary>
    public bool SummonGuards(Pharaoh pharaoh)
    {
        foreach (var record in _records.Values)
        {
            if (record.Pharaoh != pharaoh) continue;
            var any = false;
            var sarcophagi = record.Site.Features.Sarcophagi;
            for (var i = 0; i < sarcophagi.Count; i++)
                if (sarcophagi[i].InChamber) any |= Rise(record, i);
            return any;
        }
        return false;
    }

    /// <summary>Whether <paramref name="eye"/> is in a burial chamber shut for its fight: nobody comes in or goes out by any
    /// way of their own.</summary>
    public bool IsSealedIn(Vector3 eye)
    {
        foreach (var record in _records.Values)
            if (record.Fight is { IsSealed: true } && record.Chamber.Holds(eye)) return true;
        return false;
    }

    /// <summary>Whether a player at <paramref name="eye"/> may not teleport to <paramref name="feet"/>, with what to tell
    /// them: a chamber shut for its fight (<see cref="IsSealedIn"/>) lies at one end of the way.</summary>
    internal bool RefusesTeleport(string name, Vector3 eye, Vector3 feet, out string refusal)
    {
        refusal = IsSealedIn(eye) ? $"{name} is sealed in the burial chamber until the fight is over"
            : IsSealedIn(feet + new Vector3(0f, Camera.EyeHeight, 0f)) ? "The burial chamber is sealed until the fight is over"
            : "";
        return refusal.Length > 0;
    }

    // Raises the pyramid's pharaoh, runs its fight, sets it aside or buries it
    private void UpkeepPharaoh(PyramidRecord record, bool near, float deltaTime, ChunkManager chunks,
        IReadOnlyList<IMobTarget> targets, IReadOnlyList<Mob> mobs)
    {
        if (record.Conquered || caveMobs == null) return;
        var features = record.Site.Features;
        var pharaoh = record.Pharaoh;
        if (pharaoh == null)
        {
            if (!near) return;
            var (x, y, z) = features.ThroneFeet.BlockCell();
            if (!chunks.TryGetCell(x, y - 1, z, out _, out _)) return;
            record.Unvisited = 0f;
            record.Pharaoh = caveMobs.SpawnPharaoh(
                features.ThroneFeet + new Vector3(0f, PyramidMobConfig.PharaohHeight * 0.5f + 0.01f, 0f),
                features.ThroneFacing);
            record.Pharaoh?.Enter(record.Chamber.Arena);
            return;
        }

        // Its death conquers the pyramid
        if ((pharaoh.IsDying || pharaoh.IsDead) && pharaoh.Health <= 0)
        {
            Conquer(record);
            return;
        }
        if (near) record.Unvisited = 0f;
        else if ((record.Unvisited += deltaTime) > PyramidMobConfig.PharaohAbandonSeconds)
        {
            SetAside(record, pharaoh);
            return;
        }

        record.Fight ??= PharaohFight.TryStart(record, targets, FightHooks);
        if (record.Fight?.Update(deltaTime, chunks, targets, mobs) == PharaohFightState.Lost) SetAside(record, pharaoh);
    }

    // Back to the throne whole: the next frame with somebody near raises a fresh one
    private void SetAside(PyramidRecord record, Pharaoh pharaoh)
    {
        EndFight(record);
        record.Pharaoh = null;
        caveMobs!.Remove(pharaoh);
    }

    private void EndFight(PyramidRecord record)
    {
        if (record.Fight is not { } fight) return;
        record.Fight = null;
        if (!fight.IsSealed) return;
        record.Seal!.Open();
        FightHooks.PlaySound?.Invoke(SfxLibrary.PyramidSlabGroup, record.Chamber.Doorway);
    }

    /// <summary>Marks the pyramid conquered (its pharaoh died): the lock lifts and the seal is cleared.</summary>
    internal void Conquer(PyramidRecord record)
    {
        if (record.Conquered) return;
        record.Conquered = true;
        record.Pharaoh = null;
        EndFight(record);
        record.SealLeft.AddRange(record.Site.Features.SealCells);
        Conquered?.Invoke(record);
    }

    private void SweepSeal(PyramidRecord record)
    {
        for (var i = record.SealLeft.Count - 1; i >= 0 && writer != null; i--)
        {
            var (x, y, z) = record.SealLeft[i];
            var result = writer.TryClear(x, y, z, PyramidPalette.Seal);
            if (result is TowerWriteResult.Written or TowerWriteResult.Gone) record.SealLeft.RemoveAt(i);
        }
    }

    /// <summary>
    /// Joins the sarcophagi of a world made before a sarcophagus was one block two cells long: its generated chunks hold
    /// two head halves end to end, each a block of its own, and the second becomes the foot half it stands for (with the
    /// head's facing), so the coffin is whole, breaks as one and drops once. Each coffin is looked at once per session, as
    /// soon as its cells are loaded; one already joined, mined or rebuilt is left alone.
    /// </summary>
    internal void JoinLooseHalves(PyramidRecord record, ChunkManager chunks)
    {
        if (writer == null) return;
        var left = record.CoffinsToJoin ??= [.. record.Site.Features.Coffins];
        for (var i = left.Count - 1; i >= 0; i--)
        {
            var (head, foot, state) = left[i];
            if (!chunks.TryGetCell(head.X, head.Y, head.Z, out var headId, out var headState)
                || !chunks.TryGetCell(foot.X, foot.Y, foot.Z, out var footId, out _)) continue;
            var loose = headId == PyramidPalette.Sarcophagus && headState == state && footId == PyramidPalette.Sarcophagus;
            if (loose && writer.TryReplace(foot.X, foot.Y, foot.Z, footId, PyramidPalette.SarcophagusFoot, state)
                    is TowerWriteResult.Capped or TowerWriteResult.Unloaded) continue;
            left.RemoveAt(i);
        }
    }

    // Every sleeping sarcophagus a player comes near rises; the chamber's and a sand room's wait for their own call
    private void WakeSarcophagi(PyramidRecord record, IReadOnlyList<IMobTarget> targets)
    {
        var sarcophagi = record.Site.Features.Sarcophagi;
        var rooms = record.Site.Layout.Rooms;
        for (var i = 0; i < sarcophagi.Count; i++)
        {
            var s = sarcophagi[i];
            if (s.InChamber || record.Risen.Contains(i) || rooms[s.Room].Kind == PyramidRoomKind.SandTrap) continue;
            foreach (var target in targets)
            {
                if (target.IsImmune || target.IsDead) continue;
                var eye = target.Eye;
                var dx = eye.X - s.Feet.X;
                var dz = eye.Z - s.Feet.Z;
                if (MathF.Abs(eye.Y - s.Feet.Y - 1.6f) > 3f
                    || dx * dx + dz * dz > PyramidConfig.SarcophagusWakeBlocks * PyramidConfig.SarcophagusWakeBlocks)
                    continue;
                Rise(record, i);
                break;
            }
        }
    }

    // A sand room's trap went off: its sarcophagi rise
    private void RaiseRoom(PyramidRecord record, int room)
    {
        var sarcophagi = record.Site.Features.Sarcophagi;
        for (var i = 0; i < sarcophagi.Count; i++)
            if (sarcophagi[i].Room == room) Rise(record, i);
    }

    private bool Rise(PyramidRecord record, int index)
    {
        if (caveMobs == null || !record.Risen.Add(index)) return false;
        var s = record.Site.Features.Sarcophagi[index];
        var mummy = caveMobs.SpawnMummy(s.Feet + new Vector3(0f, PyramidMobConfig.MummyHeight * 0.5f + 0.01f, 0f),
            MummyEntrance.Rise);
        if (mummy == null) return true;
        mummy.RestoreState(mummy.MaxHealth, s.Facing, Vector3.Zero);
        record.Mummies[mummy] = index;
        return true;
    }

    // Darts strike the first player they touch (MobMissiles) or the first mob, each dropped then
    private void UpdateDarts(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _darts.Update(deltaTime, chunks, targets);
        foreach (var hit in _darts.Hits)
        {
            var eye = hit.Target.Eye;
            if (hit.Target.TakeHit(hit.Damage, HitKind.Projectile, new Vector3(eye.X - hit.Position.X, 0f, eye.Z - hit.Position.Z),
                    2f, 0f, "a dart trap"))
                DamageDealtThisFrame += hit.Damage;
        }
        for (var i = _darts.Flying.Count - 1; i >= 0; i--)
        {
            var dart = _darts.Flying[i];
            foreach (var mob in _nearMobs)
            {
                if (mob.IsDying || mob.IsAmbient || !mob.OverlapsBox(dart.Position, ThrownProjectile.HalfExtent)) continue;
                mob.TakeDamage(PyramidConfig.DartDamage);
                _darts.Drop(i);
                break;
            }
        }
    }

    private void CollectMobs(PyramidSite site, IReadOnlyList<Mob> mobs)
    {
        foreach (var mob in mobs)
        {
            var p = mob.Position;
            if (p.X >= site.MinX && p.X <= site.MaxX + 1 && p.Z >= site.MinZ && p.Z <= site.MaxZ + 1) _nearMobs.Add(mob);
        }
    }

    private static bool AnyNear(PyramidSite site, IReadOnlyList<IMobTarget> targets)
    {
        foreach (var target in targets)
        {
            var eye = target.Eye;
            if (eye.X >= site.MinX && eye.X <= site.MaxX + 1 && eye.Z >= site.MinZ && eye.Z <= site.MaxZ + 1) return true;
        }
        return false;
    }

    /// <summary>The saved memory of every tracked pyramid (<c>stations.json</c>), or null when there is none.</summary>
    public List<StationSaveData.PyramidData>? Capture()
    {
        List<StationSaveData.PyramidData>? saved = null;
        foreach (var record in _records.Values)
        {
            if (!record.Conquered && record.Risen.Count == 0 && record.Sprung.Count == 0) continue;
            (saved ??= []).Add(new StationSaveData.PyramidData
            {
                Cell = [record.Key.CellX, record.Key.CellZ],
                Conquered = record.Conquered,
                Risen = record.Risen.Count == 0 ? null : [.. record.Risen],
                Sprung = record.Sprung.Count == 0 ? null : [.. record.Sprung],
            });
        }
        return saved;
    }

    /// <summary>Restores what <see cref="Capture"/> saved. An entry whose cell holds no pyramid is skipped, and so is a
    /// sarcophagus or room index the pyramid does not have. A conquered pyramid sweeps its seal again (cells already
    /// cleared read as gone). Returns how many entries were skipped.</summary>
    public int Restore(List<StationSaveData.PyramidData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved)
        {
            if (data?.Cell is not { Length: 2 } cell || !PyramidPlacement.TryGetSite(cell[0], cell[1], out var site))
            {
                skipped++;
                continue;
            }
            var record = Track(site);
            foreach (var i in data.Risen ?? [])
                if (i >= 0 && i < site.Features.Sarcophagi.Count && record.Risen.Add(i)) record.RisenBeforeLoad.Add(i);
            foreach (var i in data.Sprung ?? [])
                if (i >= 0 && i < site.Layout.Rooms.Count) record.Sprung.Add(i);
            if (data.Conquered) Conquer(record);
        }
        return skipped;
    }

    /// <summary>Writes the conquered pyramids' boxes to the station frame (a client places no pyramid itself): all a
    /// client needs for the lock.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var count = 0;
        foreach (var record in _records.Values)
            if (record.Conquered) count++;
        count = Math.Min(count, StationNetCodec.MaxEntries);
        writer.Write(count);
        foreach (var record in _records.Values)
        {
            if (!record.Conquered) continue;
            if (count-- == 0) break;
            var box = ConqueredBox.Of(record.Site);
            StationNetCodec.WriteCell(writer, box.MinX, box.MinY, box.MinZ);
            StationNetCodec.WriteCell(writer, box.MaxX, box.MaxY, box.MaxZ);
        }
    }

    /// <summary>Replaces a client's mirror with the conquered pyramids of a snapshot written by <see cref="WriteNet"/>. An
    /// empty or inverted box is refused as malformed.</summary>
    internal void ReadNet(PacketReader reader)
    {
        _mirror.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var (x0, y0, z0) = StationNetCodec.ReadCell(reader);
            var (x1, y1, z1) = StationNetCodec.ReadCell(reader);
            if (x1 < x0 || y1 < y0 || z1 < z0) throw new InvalidDataException("pyramid snapshot with an inverted box");
            _mirror.Add(new ConqueredBox(x0, y0, z0, x1, y1, z1));
        }
    }

    /// <summary>The conquered boxes a client mirrors (tests).</summary>
    internal int MirroredCount => _mirror.Count;

    /// <summary>A conquered pyramid's box as a client sees it: the footprint and the portico, from the crypt's floor to the
    /// summit.</summary>
    private readonly record struct ConqueredBox(int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ)
    {
        public bool Holds(int x, int y, int z) =>
            x >= MinX && x <= MaxX && y >= MinY && y <= MaxY && z >= MinZ && z <= MaxZ;

        public static ConqueredBox Of(PyramidSite site)
        {
            var r = site.HalfWidth + PyramidShape.PorchDepth + 1;
            return new ConqueredBox(site.CenterX - r, site.BottomY, site.CenterZ - r, site.CenterX + r,
                Math.Max(site.TopY, site.BaseY + PyramidShape.LintelRise), site.CenterZ + r);
        }
    }
}
