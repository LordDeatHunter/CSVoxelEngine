using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Entities;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures.Dungeons;

namespace VoxelEngine.Simulation.Dungeons;

/// <summary>
/// The sleepers of the buried dungeons (authoritative worlds only; owned by <c>MobDirector</c>, ticked after the mobs).
/// Every <see cref="MobConfig.SleeperScanSeconds"/> it looks for the sleeper beds (<see cref="SleeperCells"/>) within
/// <see cref="MobConfig.SleeperSpawnRadiusBlocks"/> of a player, and lays the named mob down dormant on each loaded bed still
/// occupied (<see cref="SleeperBed"/>) that holds none yet. A sleeper wakes when a non-immune player comes within
/// <see cref="MobConfig.SleeperWakeRadiusBlocks"/> (a sneaking one only within <see cref="MobConfig.SleeperSneakWakeFactor"/>
/// of it), when it is hit (<see cref="RiggedMob.TakeDamage"/>: the ambush), or by an alarm: one waking wakes every sleeper
/// within <see cref="MobConfig.SleeperAlarmRadiusBlocks"/> of it, in a cascade, and a chest opened inside a dungeon wakes
/// every sleeper in it (<see cref="AlarmChest"/>). A woken or killed sleeper's bed is vacated through the edit path, so it
/// is saved and sent and never lays one down again; a sleeper that despawns asleep leaves its bed occupied, and dormant
/// mobs are never saved, so the bed lays it down again. Main thread only.
/// </summary>
internal sealed class DungeonSleepers(Func<string, Vector3, Mob?> spawn, Action<int, int, int, byte> writeState)
{
    // Sites whose beds are remembered before the memo starts over
    private const int BedMemoCapacity = 256;

    private readonly Dictionary<(int X, int Y, int Z), RiggedMob> _sleepers = [];
    private readonly Dictionary<(int Kind, int X, int Z), List<(int X, int Y, int Z, string Entity)>> _beds = [];
    private readonly Queue<Vector3> _alarms = new();
    private readonly List<(int X, int Y, int Z)> _gone = [];
    private float _scan;

    /// <summary>How many sleepers lie dormant on their beds now.</summary>
    internal int DormantCount => _sleepers.Count;

    /// <summary>One frame: lays sleepers down near the players on the scan's beat, then wakes and forgets them.</summary>
    internal void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _scan -= deltaTime;
        if (_scan <= 0f)
        {
            _scan = MobConfig.SleeperScanSeconds;
            foreach (var target in targets) LayDownNear(chunks, target.Eye);
        }

        _gone.Clear();
        foreach (var ((x, y, z), sleeper) in _sleepers)
        {
            if (sleeper.TakeRoused() || sleeper.IsDead) Wake(chunks, (x, y, z), sleeper, roused: true);
            else if (sleeper.IsDying || !sleeper.IsDormant) _gone.Add((x, y, z));
            else if (Disturbed(sleeper, targets)) Wake(chunks, (x, y, z), sleeper, roused: false);
        }
        Forget();
        RaiseAlarms(chunks);
    }

    /// <summary>A chest at <paramref name="cell"/> was opened: every sleeper of a dungeon holding it wakes, and each
    /// raises the pack alarm.</summary>
    internal void AlarmChest(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        _gone.Clear();
        foreach (var site in SitesNear(cell.X, cell.Z, 0))
        {
            if (cell.X < site.MinX || cell.X > site.MaxX || cell.Z < site.MinZ || cell.Z > site.MaxZ || cell.Y < site.BottomY
                || cell.Y > site.TopY)
                continue;
            foreach (var (x, y, z, _) in BedsOf(site))
                if (_sleepers.TryGetValue((x, y, z), out var sleeper) && !_gone.Contains((x, y, z)))
                    Wake(chunks, (x, y, z), sleeper, roused: false);
        }
        Forget();
        RaiseAlarms(chunks);
    }

    private void LayDownNear(ChunkManager chunks, Vector3 eye)
    {
        const float r = MobConfig.SleeperSpawnRadiusBlocks;
        foreach (var site in SitesNear((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z), (int)r))
        {
            if (eye.X < site.MinX - r || eye.X > site.MaxX + r || eye.Z < site.MinZ - r || eye.Z > site.MaxZ + r) continue;
            foreach (var (x, y, z, entity) in BedsOf(site))
            {
                if (_sleepers.ContainsKey((x, y, z))) continue;
                var feet = new Vector3(x + 0.5f, y, z + 0.5f);
                if (Vector3.DistanceSquared(feet, eye) > r * r) continue;
                if (chunks.ChunkAt(x, y, z) == null || BlockType.ById[chunks.GetBlockGlobal(x, y, z)]?.SleeperEntity != entity
                    || !SleeperBed.IsOccupied(chunks.GetStateGlobal(x, y, z)))
                    continue;
                if (spawn(entity, feet) is not RiggedMob sleeper) continue;
                sleeper.FinishSpawn();
                // Each bed lays its sleeper the same way round, a pure function of the cell
                sleeper.RestoreState(sleeper.Health, SplitMix64.Unit(SplitMix64.Hash(x, z, y), 0) * MathF.Tau, Vector3.Zero);
                sleeper.Doze();
                // A kind that cannot lie down is simply awake: its bed is spent
                if (!sleeper.IsDormant) Vacate(chunks, x, y, z);
                else _sleepers[(x, y, z)] = sleeper;
            }
        }
    }

    // Takes a sleeper off its bed: awake (a roused one already is), its bed vacated, its pack alarm raised
    private void Wake(ChunkManager chunks, (int X, int Y, int Z) bed, RiggedMob sleeper, bool roused)
    {
        if (!roused)
        {
            sleeper.Rouse();
            sleeper.TakeRoused();
        }
        Vacate(chunks, bed.X, bed.Y, bed.Z);
        _alarms.Enqueue(sleeper.Position);
        _gone.Add(bed);
    }

    // The pack alarm: each waking wakes the sleepers round it, whose waking wakes those round them in turn
    private void RaiseAlarms(ChunkManager chunks)
    {
        const float r = MobConfig.SleeperAlarmRadiusBlocks;
        while (_alarms.TryDequeue(out var at))
        {
            _gone.Clear();
            foreach (var (bed, sleeper) in _sleepers)
                if (Vector3.DistanceSquared(sleeper.Position, at) <= r * r) Wake(chunks, bed, sleeper, roused: false);
            Forget();
        }
    }

    private void Forget()
    {
        foreach (var bed in _gone) _sleepers.Remove(bed);
        _gone.Clear();
    }

    private static bool Disturbed(RiggedMob sleeper, IReadOnlyList<IMobTarget> targets)
    {
        foreach (var target in targets)
        {
            if (target.IsImmune) continue;
            var radius = MobConfig.SleeperWakeRadiusBlocks * (target.IsSneaking ? MobConfig.SleeperSneakWakeFactor : 1f);
            if (Vector3.DistanceSquared(target.Eye, sleeper.Position) <= radius * radius) return true;
        }
        return false;
    }

    private void Vacate(ChunkManager chunks, int x, int y, int z)
    {
        if (BlockType.ById[chunks.GetBlockGlobal(x, y, z)]?.SleeperEntity == null) return;
        writeState(x, y, z, (byte)(chunks.GetStateGlobal(x, y, z) | SleeperBed.VacatedBit));
    }

    private List<(int X, int Y, int Z, string Entity)> BedsOf(DungeonSite site)
    {
        var key = (site.Spec.Index, site.CenterX, site.CenterZ);
        if (_beds.TryGetValue(key, out var beds)) return beds;
        if (_beds.Count >= BedMemoCapacity) _beds.Clear();
        beds = SleeperCells.Of(site);
        _beds[key] = beds;
        return beds;
    }

    // Every site whose cells may reach within margin columns of column (x, z)
    private static IEnumerable<DungeonSite> SitesNear(int x, int z, int margin)
    {
        foreach (var spec in DungeonRegistry.All)
        {
            var reach = spec.Reach + margin;
            for (var cx = (x - reach) >> spec.CellShift; cx <= (x + reach) >> spec.CellShift; cx++)
            for (var cz = (z - reach) >> spec.CellShift; cz <= (z + reach) >> spec.CellShift; cz++)
                if (DungeonPlacement.SiteOf(spec, cx, cz) is { } site)
                    yield return site;
        }
    }
}
