using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen.Dens;

namespace VoxelEngine.Simulation.Dens;

/// <summary>
/// The living side of the spider dens (<see cref="SpiderDenSites"/>), authoritative worlds only (singleplayer and a
/// server; a client mirrors the spiders it is sent). It hatches a broken egg sac's spiders
/// (<see cref="Hatch"/>, called by the block-removal path for any block with a <see cref="HatchProfile"/>), bursts the
/// sacs under a body that lands on them (<see cref="NoteLanding"/>), and every <see cref="SpiderDenConfig.CheckSeconds"/>
/// for each player standing in a den bursts a sac within <see cref="SpiderDenConfig.SacBurstRadius"/> now and then and
/// raises the den's broodmother when none of its own lives, its respawn cooldown has run out and the miniboss rules
/// (<see cref="MobCaps.AllowsMiniboss"/>) agree. Her death is remembered per den (<see cref="Capture"/>, saved with the
/// stations), so she returns only <see cref="SpiderDenConfig.BroodmotherRespawnSeconds"/> later.
/// </summary>
internal sealed class SpiderDenManager
{
    private readonly CaveMobManager _caveMobs;
    private readonly MobCaps _caps;
    private readonly Func<Vector3, DenSite?> _denAt;
    private readonly Dictionary<(int X, int Z), DenRecord> _records = new();
    private readonly List<Vector3> _bursting = [];
    private float _sinceCheck;

    /// <summary>One den's memory: the broodmother it raised (while she lives) and when she last died.</summary>
    private sealed class DenRecord
    {
        public CaveMob? Broodmother;
        public double? KilledAt;
    }

    /// <summary>The 0..1 rolls the hatch counts and the sac bursts read. A test seam.</summary>
    internal Func<float> Roll { get; set; } = static () => Random.Shared.NextSingle();

    /// <summary>A manager spawning into <paramref name="caveMobs"/> under <paramref name="caps"/>; <paramref name="denAt"/>
    /// finds the den a point lies in (worldgen's <see cref="SpiderDenSites.TryFindAt"/> by default).</summary>
    internal SpiderDenManager(CaveMobManager caveMobs, MobCaps caps, Func<Vector3, DenSite?>? denAt = null)
    {
        _caveMobs = caveMobs;
        _caps = caps;
        _denAt = denAt ?? (static point => SpiderDenSites.TryFindAt(point, out var site) ? site : null);
    }

    /// <summary>Hatches <paramref name="hatch"/> where the block at <paramref name="cell"/> stood: a rolled count spread
    /// round the cell's floor at the depth's tier. Returns how many came out (the hard cap may refuse some).</summary>
    internal int Hatch(Vector3 cell, HatchProfile hatch)
    {
        var count = hatch.Min + Math.Min(hatch.Max - hatch.Min, (int)(Roll() * (hatch.Max - hatch.Min + 1)));
        var center = new Vector3(cell.X + 0.5f, cell.Y, cell.Z + 0.5f);
        var lift = CaveMobManager.HeightOf(hatch.Entity) * 0.5f;
        var turn = Roll() * MathF.Tau;
        var hatched = 0;
        for (var i = 0; i < count; i++)
        {
            var angle = turn + i * MathF.Tau / count;
            var at = center + new Vector3(MathF.Cos(angle) * SpiderDenConfig.HatchSpread, lift,
                MathF.Sin(angle) * SpiderDenConfig.HatchSpread);
            if (_caveMobs.Spawn(hatch.Entity, at, CaveDifficulty.TierAt(at.Y)) != null) hatched++;
        }
        return hatched;
    }

    /// <summary>
    /// A body landed with its feet at <paramref name="feet"/> after a drop of <paramref name="drop"/> blocks: from
    /// <see cref="SpiderDenConfig.SacTrampleDrop"/> up, every hatching block its feet stand in bursts through
    /// <paramref name="burst"/> (the block-edit path, which hatches it).
    /// </summary>
    internal void NoteLanding(ChunkManager chunks, Vector3 feet, float drop, Action<Vector3> burst)
    {
        if (drop < SpiderDenConfig.SacTrampleDrop) return;
        _bursting.Clear();
        var y = MathUtils.FloorToInt(feet.Y + 0.05f);
        for (var x = MathUtils.FloorToInt(feet.X - PlayerPhysics.PlayerRadius); x <= MathUtils.FloorToInt(feet.X + PlayerPhysics.PlayerRadius); x++)
        for (var z = MathUtils.FloorToInt(feet.Z - PlayerPhysics.PlayerRadius); z <= MathUtils.FloorToInt(feet.Z + PlayerPhysics.PlayerRadius); z++)
            if (Hatches(chunks, x, y, z)) _bursting.Add(new Vector3(x, y, z));
        foreach (var cell in _bursting) burst(cell);
    }

    /// <summary>
    /// Every <see cref="SpiderDenConfig.CheckSeconds"/>: notes a broodmother's death, then for each target standing in a
    /// den raises its broodmother when it may and gives every egg sac within <see cref="SpiderDenConfig.SacBurstRadius"/>
    /// of its feet a <see cref="SpiderDenConfig.SacBurstChance"/> to burst through <paramref name="burst"/>. An immune
    /// target (creative, flying) wakes nothing. <paramref name="now"/> is the lighting clock.
    /// </summary>
    internal void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, double now,
        Action<Vector3, IMobTarget> burst)
    {
        NoteBroodmotherFates(now);
        _sinceCheck += deltaTime;
        if (_sinceCheck < SpiderDenConfig.CheckSeconds) return;
        _sinceCheck = 0f;

        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || _denAt(target.Eye) is not { } den) continue;
            RaiseBroodmother(den, chunks, now);
            BurstNear(chunks, target, burst);
        }
    }

    private void BurstNear(ChunkManager chunks, IMobTarget target, Action<Vector3, IMobTarget> burst)
    {
        const float r = SpiderDenConfig.SacBurstRadius;
        var feet = target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
        _bursting.Clear();
        for (var x = MathUtils.FloorToInt(feet.X - r); x <= MathUtils.FloorToInt(feet.X + r); x++)
        for (var y = MathUtils.FloorToInt(feet.Y - 2f); y <= MathUtils.FloorToInt(feet.Y + 2f); y++)
        for (var z = MathUtils.FloorToInt(feet.Z - r); z <= MathUtils.FloorToInt(feet.Z + r); z++)
        {
            if (Vector3.DistanceSquared(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), feet) > r * r) continue;
            if (Hatches(chunks, x, y, z) && Roll() < SpiderDenConfig.SacBurstChance) _bursting.Add(new Vector3(x, y, z));
        }
        foreach (var cell in _bursting) burst(cell, target);
    }

    private static bool Hatches(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.ById[id]?.Hatch != null;

    // The den's own broodmother: one already standing in it is adopted (one a save brought back), else she rises by the
    // heart once her cooldown has passed, the floor is loaded and the miniboss rules allow
    private void RaiseBroodmother(DenSite den, ChunkManager chunks, double now)
    {
        var record = RecordOf(den);
        if (record.Broodmother != null) return;
        if (Adopt(den) is { } living)
        {
            record.Broodmother = living;
            return;
        }
        if (record.KilledAt is { } killed && now - killed < SpiderDenConfig.BroodmotherRespawnSeconds) return;

        var (heartX, heartY, heartZ) = den.Heart;
        var feet = new Vector3(heartX + 0.5f, heartY, heartZ + 0.5f + SpiderDenConfig.BroodmotherHeartOffset);
        if (!chunks.TryGetCell(MathUtils.FloorToInt(feet.X), heartY, MathUtils.FloorToInt(feet.Z), out _, out _)) return;
        if (!_caps.AllowsMiniboss(feet)) return;
        var body = feet + new Vector3(0f, CaveMobManager.HeightOf(Spider.BroodmotherEntityName) * 0.5f, 0f);
        record.Broodmother = _caveMobs.Spawn(Spider.BroodmotherEntityName, body, CaveDifficulty.TierAt(body.Y));
    }

    private CaveMob? Adopt(DenSite den)
    {
        var mobs = _caveMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
            if (mobs[i] is Spider { IsBroodmother: true, IsDead: false } spider && den.Encloses(spider.Position, 1.6f))
                return spider;
        return null;
    }

    // A broodmother that died starts her den's cooldown; one that left play (despawned, or the world reloaded) is
    // simply forgotten, to be adopted or raised again
    private void NoteBroodmotherFates(double now)
    {
        foreach (var record in _records.Values)
        {
            if (record.Broodmother is not { } mother) continue;
            if (mother.IsDead)
            {
                record.KilledAt = now;
                record.Broodmother = null;
            }
            else if (!Contains(_caveMobs.Mobs, mother))
                record.Broodmother = null;
        }
    }

    private static bool Contains(IReadOnlyList<CaveMob> mobs, CaveMob mob)
    {
        for (var i = 0; i < mobs.Count; i++)
            if (ReferenceEquals(mobs[i], mob)) return true;
        return false;
    }

    private DenRecord RecordOf(DenSite den)
    {
        if (!_records.TryGetValue((den.CellX, den.CellZ), out var record))
            _records[(den.CellX, den.CellZ)] = record = new DenRecord();
        return record;
    }

    /// <summary>Whether <paramref name="den"/>'s own broodmother stands in it.</summary>
    internal bool HasBroodmother(DenSite den) =>
        _records.TryGetValue((den.CellX, den.CellZ), out var record) && record.Broodmother != null;

    /// <summary>Whether <paramref name="den"/>'s broodmother was killed and has not had the time to return.</summary>
    internal bool IsBroodmotherSlain(DenSite den, double now) =>
        KilledAt(den.CellX, den.CellZ) is { } killed && now - killed < SpiderDenConfig.BroodmotherRespawnSeconds;

    /// <summary>When the broodmother of the den in cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) last died on
    /// the lighting clock, or null when she never has (or the den was never visited).</summary>
    internal double? KilledAt(int cellX, int cellZ) =>
        _records.TryGetValue((cellX, cellZ), out var record) ? record.KilledAt : null;

    /// <summary>The dens whose broodmother has died, for <c>stations.json</c>; null when none has.</summary>
    internal List<StationSaveData.DenData>? Capture()
    {
        List<StationSaveData.DenData>? saved = null;
        foreach (var ((x, z), record) in _records)
            if (record.KilledAt is { } killed)
                (saved ??= []).Add(new StationSaveData.DenData { Cell = [x, z], BroodmotherKilledAt = killed });
        return saved;
    }

    /// <summary>Puts back the deaths <see cref="Capture"/> saved; a malformed entry is skipped.</summary>
    internal void Restore(List<StationSaveData.DenData>? saved)
    {
        _records.Clear();
        if (saved == null) return;
        foreach (var den in saved)
            if (den.Cell is { Length: 2 } cell && double.IsFinite(den.BroodmotherKilledAt))
                _records[(cell[0], cell[1])] = new DenRecord { KilledAt = den.BroodmotherKilledAt };
    }
}
