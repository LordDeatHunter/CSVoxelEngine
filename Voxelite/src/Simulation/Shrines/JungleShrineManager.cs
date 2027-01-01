using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Simulation.Traps;
using VoxelEngine.WorldGen.Shrines;

namespace VoxelEngine.Simulation.Shrines;

/// <summary>
/// The jungle shrines' living side. Keeps one <see cref="JungleShrineRecord"/> per shrine a player came near (scanned every
/// <see cref="JungleShrineConfig.ScanSeconds"/>), and on an authoritative world:
/// <list type="bullet">
/// <item>passes the stones of its bowls as players click them (<see cref="TryUse"/>, <see cref="ShrineBowls"/>), and when
/// each bowl holds the number on its tablet opens the shrine for good: its doors sink away row by row;</item>
/// <item>heaves the bolt of its lower door up a notch at a click (<see cref="DoorBolt"/>), the other way to open it, for whoever
/// comes from below;</item>
/// <item>runs its dart masks and spike tiles under players' steps (<c>Simulation/Traps</c>, the pyramids' rules);</item>
/// <item>raises the beasts of a nest once, when a player first comes within <see cref="JungleShrineConfig.WakeBlocks"/>.</item>
/// </list>
/// Until it is opened every <c>siteLocked</c> block of it is unbreakable (<see cref="IsLocked"/>). The records are saved
/// (<see cref="Capture"/>) and the opened ones sent to every client in the station snapshot (<see cref="WriteNet"/>). A
/// manager built without a writer is a client's mirror and never ticks. Main thread only.
/// </summary>
public sealed class JungleShrineManager(TowerBlockWriter? writer, CaveMobManager? caveMobs = null, WildlifeManager? wildlife = null)
{
    // How far round a shrine somebody still counts as near it
    private const int NearBlocks = 6;
    private const int DoorWidth = 2 * ShrinePiece.HalfWidth + 1;
    private const int DoorCells = DoorWidth * ShrinePiece.Headroom;

    private readonly Dictionary<(int, int), JungleShrineRecord> _records = [];
    private readonly TrapDarts _darts = new();
    private readonly OpenedSites _mirror = new();
    private readonly List<Mob> _nearMobs = [];
    // The stones clicked since the last frame, passed when the writer's budget is fresh, so none is ever half passed
    private readonly List<(JungleShrineRecord Record, int Bowl, bool Back)> _passes = [];
    // The shrines whose bolt was clicked since the last frame
    private readonly List<JungleShrineRecord> _heaves = [];
    private float _scanTimer;

    /// <summary>Every tracked shrine.</summary>
    public IReadOnlyCollection<JungleShrineRecord> Records => _records.Values;

    /// <summary>The trap darts in flight; drawn and mirrored like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Darts => _darts.Flying;

    /// <summary>The damage the traps dealt to players this frame (billed to the local player by the director).</summary>
    public int DamageDealtThisFrame { get; private set; }

    /// <summary>Plays a sound for everybody near a place.</summary>
    internal Action<string, Vector3>? PlaySound { get; init; }

    /// <summary>The record of <paramref name="site"/>, built on first use.</summary>
    public JungleShrineRecord Track(JungleShrineSite site)
    {
        if (_records.TryGetValue(site.Key, out var record)) return record;
        return _records[site.Key] = new JungleShrineRecord(site)
        {
            Spikes = writer == null ? null : new SpikeTiles(
                new SpikeBlocks(ShrinePalette.SpikeTrap, ShrinePalette.SpikeTrapArmed, ShrinePalette.Spikes), writer, PlaySound),
        };
    }

    /// <summary>Whether the cell lies in a shrine whose doors are still shut: the world's site lock.</summary>
    public bool IsLocked(int x, int y, int z) => writer == null
        // A client: a site-locked block stands only in a structure, so one outside every opened box is locked
        ? !_mirror.Holds(x, y, z)
        : JungleShrinePlacement.TryFindHolding(x, y, z, out var site) && !IsOpened(site.Key);

    /// <summary>Whether the shrine of <paramref name="key"/> has been opened.</summary>
    public bool IsOpened((int CellX, int CellZ) key) => _records.TryGetValue(key, out var record) && record.Opened;

    /// <summary>
    /// A right-click of <paramref name="player"/>, claimed when it is aimed at an offering bowl of a shrine not opened yet
    /// (a stone goes to the next bowl, sneaking to the one before) or at the bolt of its lower door. A client only claims
    /// it, and its server's replay of the click decides.
    /// </summary>
    internal bool TryUse(PlayerContext player, float maxDistance, ChunkManager chunks)
    {
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || id != ShrinePalette.Bowl && id != ShrinePalette.DoorBolt
            || !IsLocked(x, y, z)) return false;
        if (writer == null || !JungleShrinePlacement.TryFindHolding(x, y, z, out var site)) return true;
        if (id == ShrinePalette.DoorBolt) _heaves.Add(Track(site));
        else Pass(Track(site), site.Features.Bowls.IndexOf((x, y, z)), player.IsSneaking);
        return true;
    }

    /// <summary>Passes a stone out of a bowl with the next frame's writes, as a player's click on it does.</summary>
    internal void Pass(JungleShrineRecord record, int bowl, bool back)
    {
        if (bowl >= 0 && !record.Opened) _passes.Add((record, bowl, back));
    }

    /// <summary>Runs every shrine one frame (authoritative side only): see the class summary.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, IReadOnlyList<Mob> mobs)
    {
        DamageDealtThisFrame = 0;
        if (writer == null) return;
        writer.BeginFrame();
        PassStones(chunks);
        HeaveBolts(chunks);
        _scanTimer -= deltaTime;
        if (_scanTimer <= 0f)
        {
            _scanTimer = JungleShrineConfig.ScanSeconds;
            foreach (var target in targets)
            {
                var (x, y, z) = target.Eye.BlockCell();
                if (JungleShrinePlacement.TryFindHolding(x, y, z, out var site)) DoorBolt.Fit(writer, Track(site));
            }
        }

        _nearMobs.Clear();
        foreach (var record in _records.Values)
        {
            record.HeaveSeconds -= deltaTime;
            SinkDoors(record, deltaTime);
            if (!AnyNear(record.Site.Bounds, targets)) continue;
            CollectMobs(record.Site.Bounds, mobs);
            foreach (var target in targets) Step(record, target, chunks);
            record.Darts.Update(deltaTime, mask => Fire(record.Site.Features.Masks[mask]));
            record.Spikes!.Update(deltaTime, chunks, _nearMobs, record.Site.Holds);
            WakeBeasts(record, chunks, targets);
        }
        DamageDealtThisFrame += _darts.Update(deltaTime, chunks, targets, _nearMobs);
    }

    private void PassStones(ChunkManager chunks)
    {
        foreach (var (record, bowl, back) in _passes)
        {
            if (record.Opened) continue;
            var features = record.Site.Features;
            var outcome = ShrineBowls.Pass(chunks, writer!, features, bowl, back);
            if (outcome == ShrineBowls.Outcome.Waits) continue;
            Sound(SfxLibrary.TrapClickGroup, features.Bowls[bowl]);
            if (outcome != ShrineBowls.Outcome.Solved) continue;
            PlaySound?.Invoke(SfxLibrary.PuzzleSolvedGroup, CenterOf(features.Bowls[1]));
            Open(record);
        }
        _passes.Clear();
    }

    private void HeaveBolts(ChunkManager chunks)
    {
        foreach (var record in _heaves)
        {
            if (record.Opened || record.HeaveSeconds > 0f) continue;
            var outcome = DoorBolt.Heave(chunks, writer!, record.Site.Features.Bolt);
            if (outcome == DoorBolt.Outcome.Waits) continue;
            record.HeaveSeconds = JungleShrineConfig.HeaveSeconds;
            Sound(SfxLibrary.GardenPullStoneGroup, record.Site.Features.Bolt);
            if (outcome == DoorBolt.Outcome.Free) Open(record);
        }
        _heaves.Clear();
    }

    /// <summary>Opens the shrine for good: the lock lifts and its doors begin to sink.</summary>
    internal void Open(JungleShrineRecord record)
    {
        if (record.Opened) return;
        record.Opened = true;
        record.DoorSeconds = JungleShrineConfig.DoorRowSeconds;
    }

    // Both doors lose a row at a time from the top; a row not loaded waits for its chunk
    private void SinkDoors(JungleShrineRecord record, float deltaTime)
    {
        if (!record.Opened || record.DoorRow >= ShrinePiece.Headroom || (record.DoorSeconds -= deltaTime) > 0f) return;
        record.DoorSeconds = JungleShrineConfig.DoorRowSeconds;
        var doors = record.Site.Features.DoorCells;
        var settled = true;
        for (var door = 0; door < doors.Count; door += DoorCells)
        {
            var written = false;
            for (var i = 0; i < DoorWidth; i++)
            {
                var (x, y, z) = doors[door + record.DoorRow * DoorWidth + i];
                var result = writer!.TryClear(x, y, z, ShrinePalette.Door);
                // The bolt's cell holds plain door where the bolt was never fitted
                if (result == TowerWriteResult.Gone && (x, y, z) == record.Site.Features.Bolt)
                    result = writer.TryClear(x, y, z, ShrinePalette.DoorBolt);
                settled &= result.IsSettled();
                written |= result == TowerWriteResult.Written;
            }
            if (written) Sound(SfxLibrary.PyramidSlabGroup, doors[door + record.DoorRow * DoorWidth + DoorWidth / 2]);
        }
        if (settled) record.DoorRow++;
    }

    // What the player's feet rest on, and the trap it sets off (a mob's step never does)
    private void Step(JungleShrineRecord record, IMobTarget target, ChunkManager chunks)
    {
        if (target.IsImmune || target.IsDead || !target.IsGrounded) return;
        var (x, y, z) = (target.Eye - new Vector3(0f, Camera.EyeHeight + 0.05f, 0f)).BlockCell();
        if (!record.Site.Holds(x, y, z) || !chunks.TryGetCell(x, y, z, out var id, out _)) return;
        if (record.Spikes!.IsTile(id))
        {
            record.Spikes.Step((x, y, z));
            return;
        }
        if (id != ShrinePalette.ToadTile) return;
        var masks = record.Site.Features.Masks;
        for (var i = 0; i < masks.Count; i++)
            if (masks[i].IsSetOffBy(x, y, z, ShrineRooms.Across) && record.Darts.TrySetOff(i)) Sound(SfxLibrary.TrapClickGroup, (x, y, z));
    }

    private void Fire(ShrineMask mask) => _darts.Fire(mask.X, mask.Y, mask.Z, mask.DX, mask.DZ, PlaySound);

    private void WakeBeasts(JungleShrineRecord record, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        var lairs = record.Site.Features.Lairs;
        for (var i = 0; i < lairs.Count; i++)
        {
            if (record.Woken.Contains(i) || !IsAnyoneAt(lairs[i], targets)
                || !chunks.TryGetCell(lairs[i].X, lairs[i].Y - 1, lairs[i].Z, out _, out _)) continue;
            record.Woken.Add(i);
            Raise(lairs[i], chunks);
        }
    }

    private void Raise(in ShrineLair lair, ChunkManager chunks)
    {
        if (lair.Beast == ShrineBeast.Centipede)
        {
            wildlife?.Place(chunks, WildlifeKind.Centipede, lair.X, lair.Y - 1, lair.Z);
            return;
        }
        var kind = lair.Beast == ShrineBeast.Spiderling ? Spider.SpiderlingEntityName : Spider.EntityName;
        caveMobs?.Spawn(kind, new Vector3(lair.X + 0.5f, lair.Y + Spider.BodySizeOf(kind) * 0.5f + 0.01f, lair.Z + 0.5f),
            CaveDifficulty.TierAt(lair.Y));
    }

    private static bool IsAnyoneAt(in ShrineLair lair, IReadOnlyList<IMobTarget> targets)
    {
        foreach (var target in targets)
        {
            if (target.IsImmune || target.IsDead) continue;
            var (dx, dy, dz) = (target.Eye.X - lair.X - 0.5f, target.Eye.Y - lair.Y - Camera.EyeHeight, target.Eye.Z - lair.Z - 0.5f);
            if (MathF.Abs(dy) <= 3f && dx * dx + dz * dz <= JungleShrineConfig.WakeBlocks * JungleShrineConfig.WakeBlocks) return true;
        }
        return false;
    }

    private void CollectMobs(in ShrineBox bounds, IReadOnlyList<Mob> mobs)
    {
        foreach (var mob in mobs)
        {
            var (x, y, z) = mob.Position.BlockCell();
            if (bounds.Holds(x, y, z)) _nearMobs.Add(mob);
        }
    }

    private static bool AnyNear(ShrineBox bounds, IReadOnlyList<IMobTarget> targets)
    {
        foreach (var target in targets)
        {
            var (x, y, z) = target.Eye.BlockCell();
            if (bounds.Meets(new ShrineBox(x - NearBlocks, y - NearBlocks, z - NearBlocks, x + NearBlocks, y + NearBlocks, z + NearBlocks)))
                return true;
        }
        return false;
    }

    private static Vector3 CenterOf((int X, int Y, int Z) cell) => new(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);

    private void Sound(string group, (int X, int Y, int Z) cell) => PlaySound?.Invoke(group, CenterOf(cell));

    /// <summary>The saved memory of every shrine something happened in (<c>stations.json</c>), or null when there is none.</summary>
    public List<StationSaveData.JungleShrineData>? Capture()
    {
        List<StationSaveData.JungleShrineData>? saved = null;
        foreach (var record in _records.Values)
        {
            if (!record.Opened && record.Woken.Count == 0) continue;
            (saved ??= []).Add(new StationSaveData.JungleShrineData
            {
                Cell = [record.Key.CellX, record.Key.CellZ],
                Opened = record.Opened,
                Woken = record.Woken.Count == 0 ? null : [.. record.Woken],
            });
        }
        return saved;
    }

    /// <summary>Restores what <see cref="Capture"/> saved; returns how many entries named no shrine and were skipped. The doors
    /// of an opened one are looked at again, so a save taken while they sank ends with them gone.</summary>
    public int Restore(List<StationSaveData.JungleShrineData>? saved)
    {
        var skipped = 0;
        foreach (var data in saved ?? [])
        {
            if (data?.Cell is not { Length: 2 } cell || !JungleShrinePlacement.TryGetSite(cell[0], cell[1], out var site))
            {
                skipped++;
                continue;
            }
            var record = Track(site);
            foreach (var i in data.Woken ?? [])
                if (i >= 0 && i < site.Features.Lairs.Count) record.Woken.Add(i);
            if (data.Opened) Open(record);
        }
        return skipped;
    }

    /// <summary>Writes the opened shrines' boxes to the station frame: all a client needs for the lock.</summary>
    internal void WriteNet(PacketWriter packet)
    {
        List<((int, int, int), (int, int, int))> boxes = [];
        foreach (var record in _records.Values)
        {
            var b = record.Site.Bounds;
            if (record.Opened) boxes.Add(((b.MinX, b.MinY, b.MinZ), (b.MaxX, b.MaxY, b.MaxZ)));
        }
        OpenedSites.Write(packet, boxes);
    }

    /// <summary>Replaces a client's mirror with the opened shrines of a snapshot written by <see cref="WriteNet"/>.</summary>
    internal void ReadNet(PacketReader reader) => _mirror.Read(reader);
}
