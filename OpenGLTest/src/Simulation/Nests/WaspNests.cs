using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Nests;

/// <summary>
/// The living side of the paper nests, authoritative worlds only (singleplayer and a server; a client mirrors the wasps
/// it is sent). A nest is its heart, the block with the opening, whose <see cref="BlockType.WaspNest"/> says how many
/// wasps live in it. Near a player it lets half of them out to drift about it; hit or broken (<see cref="Hit"/>), or with
/// somebody lingering right beside it, all of them come out after whoever did it, and a struck wasp calls the ones near
/// it the same way. A lit campfire or a burning block under a nest keeps its wasps calm. A nest's own wasps are never
/// saved: the nest remembers how many it has lost (<see cref="Capture"/>) and lets the rest out again, so a wasp is
/// neither lost nor doubled by a save. The wasps of a broken nest have no home and are saved like any animal. Main
/// thread only.
/// </summary>
internal sealed class WaspNests
{
    private readonly Func<Vector3, bool, GiantWasp?> _letOut;
    private readonly Func<IReadOnlyList<Animal>> _animals;
    private readonly Func<int, int, int, bool> _burns;
    private readonly Dictionary<(int X, int Y, int Z), Nest> _nests = new();
    private readonly List<(Vector3 Cell, ushort Id, Vector3 From)> _hits = [];
    private readonly List<(int X, int Y, int Z)> _gone = [];
    private float _sinceCheck;

    private sealed class Nest
    {
        /// <summary>How many live in it, 0 until its block has been looked at.</summary>
        public int Count;

        public Vector3 Center;
        public Vector3 Front;

        /// <summary>Its wasps in the world.</summary>
        public readonly List<GiantWasp> Out = [];

        /// <summary>How many of its wasps have died and not been replaced yet, and since when the next one is on its way.</summary>
        public int Lost;

        public double LostSince;
        public float Linger;
    }

    /// <summary><paramref name="letOut"/> puts a wasp into the world at a spot (forced past the wildlife budget when
    /// true), null when it may not; <paramref name="animals"/> is every animal of the world; <paramref name="burns"/>
    /// tells a cell with a lit campfire or a burning block.</summary>
    internal WaspNests(Func<Vector3, bool, GiantWasp?> letOut, Func<IReadOnlyList<Animal>> animals,
        Func<int, int, int, bool> burns)
    {
        _letOut = letOut;
        _animals = animals;
        _burns = burns;
    }

    /// <summary>A blow landed on the block <paramref name="id"/> in <paramref name="cell"/>, or broke it, dealt from
    /// <paramref name="from"/>. Any part of a nest will do; any other block is nobody's business.</summary>
    internal void Hit(Vector3 cell, ushort id, Vector3 from)
    {
        if (BlockType.ById[id]?.WaspNest != null) _hits.Add((cell, id, from));
    }

    /// <summary>One frame: the blows and the calls for help since the last one, then every
    /// <see cref="WaspConfig.NestCheckSeconds"/> a look at the nests near <paramref name="targets"/>.
    /// <paramref name="now"/> is the lighting clock.</summary>
    internal void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, double now)
    {
        AnswerHits(chunks, targets, now);
        AnswerAlarms(chunks, now);

        _sinceCheck += deltaTime;
        if (_sinceCheck < WaspConfig.NestCheckSeconds) return;
        FindNests(chunks, targets);
        _gone.Clear();
        foreach (var (cell, nest) in _nests)
            if (!Tend(cell, nest, chunks, targets, now)) _gone.Add(cell);
        foreach (var cell in _gone) _nests.Remove(cell);
        _sinceCheck = 0f;
    }

    private void AnswerHits(ChunkManager chunks, IReadOnlyList<IMobTarget> targets, double now)
    {
        foreach (var (cell, id, from) in _hits)
        {
            var nearest = MobTargets.Nearest(targets, from);
            var who = nearest < 0 ? null : targets[nearest];
            var at = cell + new Vector3(0.5f);
            var heart = BlockType.ById[id]!.WaspNest > 0;
            // One nobody has looked at yet
            if (heart) Meet(cell.BlockCell(), id, chunks.GetStateGlobal((int)cell.X, (int)cell.Y, (int)cell.Z));
            AngerNear(at, WaspConfig.NestPartBlocks, who, chunks, now);
            // Broken, it loses its wasps at once, so no save finds them without a nest
            if (heart && !Tend(cell.BlockCell(), _nests[cell.BlockCell()], chunks, targets, now)) _nests.Remove(cell.BlockCell());
        }
        _hits.Clear();
    }

    private void AnswerAlarms(ChunkManager chunks, double now)
    {
        var animals = _animals();
        // Letting wasps out adds to the list behind the ones read here
        var count = animals.Count;
        for (var i = 0; i < count; i++)
        {
            if (animals[i] is not GiantWasp struck || !struck.TakeAlarm()) continue;
            AngerNear(struck.Position, WaspConfig.AlarmRangeBlocks, struck.Quarry, chunks, now);
            for (var j = 0; j < count; j++)
                if (animals[j] is GiantWasp { IsDying: false } other && !ReferenceEquals(other, struck)
                    && Vector3.DistanceSquared(other.Position, struck.Position)
                    <= WaspConfig.AlarmRangeBlocks * WaspConfig.AlarmRangeBlocks)
                    other.Provoke(struck.Quarry);
        }
    }

    private void AngerNear(Vector3 at, float radius, IMobTarget? who, ChunkManager chunks, double now)
    {
        foreach (var (cell, nest) in _nests)
            if (nest.Count > 0 && Vector3.DistanceSquared(nest.Center, at) <= radius * radius)
                Anger(cell, nest, who, chunks, now);
    }

    // Everybody out, and after them; nobody stirs in the smoke
    private void Anger((int X, int Y, int Z) cell, Nest nest, IMobTarget? who, ChunkManager chunks, double now)
    {
        if (IsSmoked(cell)) return;
        CountLosses(nest, now);
        LetOut(nest, nest.Count, forced: true, chunks);
        foreach (var wasp in nest.Out) wasp.Provoke(who);
    }

    // Every heart in the loaded chunks round the players
    private void FindNests(ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        foreach (var chunk in chunks.Chunks.Swept.Chunks)
        {
            if (!chunk.IsBlockDataReady || !IsNear(chunk, targets)) continue;
            var storage = chunk.Storage;
            foreach (var id in storage.IdSpan)
            {
                if (BlockType.ById[id]?.WaspNest is not > 0) continue;
                int x0 = (int)chunk.Position.X * Chunk.Size, y0 = chunk.LowerBoundY, z0 = (int)chunk.Position.Z * Chunk.Size;
                for (var i = storage.IndexOf(id, 0); i >= 0; i = storage.IndexOf(id, i + 1))
                {
                    int x = i >> 2 * Chunk.SizeShift, y = (i >> Chunk.SizeShift) & Chunk.SizeMask, z = i & Chunk.SizeMask;
                    Meet((x0 + x, y0 + y, z0 + z), id, chunk.GetLocalState(x, y, z));
                }
            }
        }
    }

    private static bool IsNear(Chunk chunk, IReadOnlyList<IMobTarget> targets)
    {
        var center = new Vector3(chunk.Position.X * Chunk.Size, chunk.LowerBoundY, chunk.Position.Z * Chunk.Size)
                     + new Vector3(Chunk.Size * 0.5f);
        const float reach = WaspConfig.NestWakeBlocks + Chunk.Size;
        for (var t = 0; t < targets.Count; t++)
            if (Vector3.DistanceSquared(targets[t].Eye, center) <= reach * reach) return true;
        return false;
    }

    private void Meet((int X, int Y, int Z) cell, ushort id, byte state)
    {
        if (!_nests.TryGetValue(cell, out var nest)) _nests[cell] = nest = new Nest();
        if (nest.Count > 0) return;
        nest.Count = BlockType.ById[id]!.WaspNest!.Value;
        nest.Center = new Vector3(cell.X, cell.Y, cell.Z) + new Vector3(0.5f);
        nest.Front = HorizontalFacing.FrontOf(state & 3);
    }

    // One look at a nest; false when it is to be forgotten: its heart is gone, or it is far away with nothing to remember
    private bool Tend((int X, int Y, int Z) cell, Nest nest, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, double now)
    {
        if (chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && BlockType.ById[id]?.WaspNest is not > 0)
        {
            if (nest.Count == 0) return false;
            // However it went: burnt, blown up or broken
            Anger(cell, nest, null, chunks, now);
            foreach (var wasp in nest.Out) wasp.Home = null;
            return false;
        }
        if (nest.Count == 0) return true;

        CountLosses(nest, now);
        var (near, beside) = Neighbors(nest, targets);
        if (!near) return nest.Out.Count > 0 || nest.Lost > 0;

        if (IsSmoked(cell))
        {
            foreach (var wasp in nest.Out) wasp.CalmDown();
            nest.Linger = 0f;
        }
        nest.Linger = beside == null ? 0f : nest.Linger + _sinceCheck;
        if (nest.Linger >= WaspConfig.LingerSeconds) Anger(cell, nest, beside, chunks, now);
        LetOut(nest, (nest.Count + 1) / 2, forced: false, chunks);
        return true;
    }

    // Whether anybody is near enough for the nest to be awake, and who stands right beside it (never one no hit can reach)
    private static (bool Near, IMobTarget? Beside) Neighbors(Nest nest, IReadOnlyList<IMobTarget> targets)
    {
        var near = false;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            var distance = Vector3.Distance(target.Eye, nest.Center);
            near |= distance <= WaspConfig.NestWakeBlocks;
            if (distance <= WaspConfig.LingerBlocks && !target.IsImmune && !target.IsDead) return (true, target);
        }
        return (near, null);
    }

    // The dead are missed for a while, one after another; one that only faded (left behind, or lost) is back inside
    private static void CountLosses(Nest nest, double now)
    {
        for (var i = nest.Out.Count - 1; i >= 0; i--)
        {
            var wasp = nest.Out[i];
            if (!wasp.IsDead && !wasp.IsDying) continue;
            nest.Out.RemoveAt(i);
            if (!wasp.IsDead) continue;
            if (nest.Lost++ == 0) nest.LostSince = now;
        }

        // A clock set back must not stop the nest from filling up
        if (nest.LostSince > now) nest.LostSince = now;
        while (nest.Lost > 0 && now - nest.LostSince >= WaspConfig.NestRefillSeconds)
        {
            nest.Lost--;
            nest.LostSince += WaspConfig.NestRefillSeconds;
        }
    }

    // Lets wasps out until `wanted` of them are about, as far as the nest has them
    private void LetOut(Nest nest, int wanted, bool forced, ChunkManager chunks)
    {
        wanted = Math.Min(wanted, nest.Count - nest.Lost);
        while (nest.Out.Count < wanted)
        {
            if (DoorOf(nest, chunks) is not { } at || _letOut(at, forced) is not { } wasp) return;
            wasp.Home = nest.Center;
            nest.Out.Add(wasp);
        }
    }

    // Free air for a wasp to come out into: before the opening, else at another side, else under the nest
    private static Vector3? DoorOf(Nest nest, ChunkManager chunks)
    {
        var half = new Vector3(WaspConfig.HalfExtent, WaspConfig.Height * 0.5f, WaspConfig.HalfExtent);
        var side = new Vector3(nest.Front.Z, 0f, -nest.Front.X);
        ReadOnlySpan<Vector3> ways = [nest.Front, side, -side, -nest.Front, -Vector3.UnitY * 2f];
        foreach (var way in ways)
        {
            var at = nest.Center + way * WaspConfig.DoorBlocks;
            if (!BoxSweep.IsColliding(at, half, chunks)) return at;
        }
        return null;
    }

    // Whether something burns under the nest, close enough for its smoke to reach it
    private bool IsSmoked((int X, int Y, int Z) cell)
    {
        for (var y = cell.Y - 1; y >= cell.Y - WaspConfig.SmokeReachBlocks; y--)
        for (var x = cell.X - 1; x <= cell.X + 1; x++)
        for (var z = cell.Z - 1; z <= cell.Z + 1; z++)
            if (_burns(x, y, z)) return true;
        return false;
    }

    /// <summary>How many wasps of the nest at <paramref name="cell"/> are about, and how many it has lost.</summary>
    internal (int Out, int Lost) CountsAt((int X, int Y, int Z) cell) =>
        _nests.TryGetValue(cell, out var nest) ? (nest.Out.Count, nest.Lost) : (0, 0);

    /// <summary>The nests that have lost wasps, for <c>stations.json</c>; null when none has.
    /// <paramref name="now"/> is the lighting clock.</summary>
    internal List<StationSaveData.WaspNestData>? Capture(double now)
    {
        List<StationSaveData.WaspNestData>? saved = null;
        foreach (var ((x, y, z), nest) in _nests)
        {
            CountLosses(nest, now);
            if (nest.Lost > 0)
                (saved ??= []).Add(new StationSaveData.WaspNestData { Cell = [x, y, z], Lost = nest.Lost, LostSince = nest.LostSince });
        }
        return saved;
    }

    /// <summary>Puts back the losses <see cref="Capture"/> saved; a malformed entry is skipped.</summary>
    internal void Restore(List<StationSaveData.WaspNestData>? saved)
    {
        _nests.Clear();
        if (saved == null) return;
        foreach (var nest in saved)
            if (nest is { Cell: { Length: 3 } cell, Lost: > 0 } && double.IsFinite(nest.LostSince))
                _nests[(cell[0], cell[1], cell[2])] = new Nest { Lost = nest.Lost, LostSince = nest.LostSince };
    }
}
