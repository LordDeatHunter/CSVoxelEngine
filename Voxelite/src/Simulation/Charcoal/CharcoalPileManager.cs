using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;

namespace VoxelEngine.Simulation.Charcoal;

/// <summary>
/// The lit log piles that smolder into charcoal, the renewable fuel. A player stacks logs, covers every
/// face of the stack with earth (<see cref="CharcoalPileShape"/>), and strikes a fire starter on a log through the one
/// gap left (<see cref="CanIgnite"/>: at most <see cref="CharcoalConfig.MaxOpenFacesToLight"/> open faces and
/// <see cref="CharcoalConfig.MaxLogs"/> logs, so a bare tree never lights). Covered, it chars for
/// <see cref="CharcoalPile.TotalSeconds"/> and then every log becomes a <c>charcoal_heap</c> (a charcoal when dug). A face
/// left open, or opened, for <see cref="CharcoalConfig.OpenGraceSeconds"/> lets the air in: the pile burns for
/// <see cref="CharcoalConfig.BurnSeconds"/> and falls in, the logs nearest where it was lit (the share that had charred)
/// as charcoal and the rest as <c>ash</c>. A pile all of whose logs are gone is forgotten.
/// The authoritative side (singleplayer, the server) checks and converts; a pile in an unloaded chunk freezes, as the
/// other stations do. What it is doing rides the station snapshot (<see cref="WriteNet"/>) for a client's look-at label
/// and smoke, and saves in <c>stations.json</c>. Main thread only.
/// </summary>
public sealed class CharcoalPileManager
{
    // The blocks a finished pile leaves: a charred log, and what a burnt one falls to
    private const string CharredBlock = "charcoal_heap";
    private const string BurntBlock = "ash";

    private readonly Dictionary<(int X, int Y, int Z), CharcoalPile> _piles = new();
    private readonly List<(int X, int Y, int Z)> _scratch = [];
    private readonly List<(int X, int Y, int Z)> _done = [];
    private float _checkClock;

    /// <summary>Every lit pile, keyed by the cell it was lit at.</summary>
    public IReadOnlyDictionary<(int X, int Y, int Z), CharcoalPile> Piles => _piles;

    /// <summary>The pile one of whose logs is <paramref name="cell"/>, or null.</summary>
    public CharcoalPile? PileOf((int X, int Y, int Z) cell)
    {
        foreach (var pile in _piles.Values)
            if (pile.LogSet.Contains(cell))
                return pile;
        return null;
    }

    /// <summary>The pile <paramref name="cell"/> is a log of or lies against (its cover), or null: what the look-at
    /// label reads.</summary>
    public CharcoalPile? PileTouching((int X, int Y, int Z) cell)
    {
        foreach (var pile in _piles.Values)
            if (CharcoalPileShape.Touches(pile.LogSet, cell))
                return pile;
        return null;
    }

    /// <summary>
    /// Whether a fire starter at <paramref name="cell"/> would light a pile: a log in no lit pile, joined to at most
    /// <see cref="CharcoalConfig.MaxLogs"/> logs, all loaded, with at most <see cref="CharcoalConfig.MaxOpenFacesToLight"/>
    /// faces open round them. Reads cells only, so a client finds the same target.
    /// </summary>
    public bool CanIgnite(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        PileOf(cell) == null && TryShape(chunks, cell, _scratch);

    /// <summary>Lights the pile at <paramref name="cell"/> (<see cref="CanIgnite"/>): it starts smoldering, the gap it was
    /// lit through still open. The authoritative side's; false when nothing lit.</summary>
    public bool Ignite(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        if (!CanIgnite(chunks, cell)) return false;
        var pile = new CharcoalPile
        {
            TotalSeconds = CharcoalConfig.SmolderBaseSeconds + CharcoalConfig.SmolderSecondsPerLog * _scratch.Count,
        };
        foreach (var log in _scratch) pile.Add(log);
        _piles[cell] = pile;
        return true;
    }

    // The logs joined to the cell, when they make a pile small and closed enough to light
    private static bool TryShape(ChunkManager chunks, (int X, int Y, int Z) cell, List<(int X, int Y, int Z)> logs)
    {
        if (!CharcoalPileShape.TryGather(chunks, cell, logs) || logs.Count > CharcoalConfig.MaxLogs) return false;
        var open = CharcoalPileShape.OpenFaces(chunks, logs, logs.ToHashSet(), out _);
        return open <= CharcoalConfig.MaxOpenFacesToLight;
    }

    /// <summary>
    /// One authoritative frame: every <see cref="CharcoalConfig.CheckSeconds"/> each pile whose cells are all loaded checks
    /// its cover, chars on while covered, counts its open time while not, catches fire after the grace, burns down, and
    /// falls in to charcoal and ash through the cell-replace path every random tick uses (<see cref="RandomTickCells"/>:
    /// the raw write journaled to clients and saved, the remesh, the fluid, leaf decay, gravity and support hooks).
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, FluidManager fluids,
        LeafDecayManager leafDecay, FallingBlockManager falling)
    {
        if (deltaTime <= 0f || _piles.Count == 0) return;
        _checkClock += deltaTime;
        if (_checkClock < CharcoalConfig.CheckSeconds) return;
        var step = _checkClock;
        _checkClock = 0f;

        _done.Clear();
        foreach (var (key, pile) in _piles)
        {
            var open = CharcoalPileShape.OpenFaces(chunks, pile.Logs, pile.LogSet, out var remaining);
            if (open == null) continue;
            if (remaining == 0)
            {
                _done.Add(key);
                continue;
            }
            if (Advance(pile, open.Value > 0, step)) _done.Add(key);
        }
        if (_done.Count == 0) return;

        var cells = new RandomTickCells(new Random(0), drops, fluids, leafDecay, falling);
        cells.BeginFrame(chunks);
        foreach (var key in _done)
        {
            _piles.Remove(key, out var pile);
            FallIn(pile!, cells);
        }
        cells.FlushDirty();
    }

    /// <summary>
    /// Moves a pile on by <paramref name="step"/> seconds with its cover <paramref name="open"/> or closed: a covered
    /// smoldering pile chars, an open one counts toward catching fire, a burning one burns down. True once it is ready to
    /// fall in. GL-free and cell-free, the rule the tests drive.
    /// </summary>
    public static bool Advance(CharcoalPile pile, bool open, float step)
    {
        pile.Open = open;
        if (pile.Phase == CharcoalPilePhase.Burning)
        {
            pile.BurnLeft -= step;
            return pile.BurnLeft <= 0f;
        }
        // Charred through, it falls in to charcoal whatever its cover: digging it open on the moment it finished is no loss
        if (pile.Progress >= pile.TotalSeconds) return true;
        if (!open)
        {
            pile.OpenSeconds = 0f;
            pile.Progress = Math.Min(pile.TotalSeconds, pile.Progress + step);
            return pile.Progress >= pile.TotalSeconds;
        }
        pile.OpenSeconds += step;
        if (pile.OpenSeconds < CharcoalConfig.OpenGraceSeconds) return false;
        pile.Phase = CharcoalPilePhase.Burning;
        pile.BurnLeft = CharcoalConfig.BurnSeconds;
        return false;
    }

    /// <summary>How many of a pile's logs come out as charcoal: the share that had charred, nearest the lit cell first.</summary>
    public static int CharcoalCount(CharcoalPile pile) =>
        pile.Phase == CharcoalPilePhase.Smoldering && pile.Progress >= pile.TotalSeconds
            ? pile.Logs.Count
            : (int)MathF.Floor(pile.Charred * pile.Logs.Count);

    // The pile falls in: its first CharcoalCount logs still standing turn to charred blocks, the rest to ash
    private static void FallIn(CharcoalPile pile, RandomTickCells cells)
    {
        var charred = ContentRegistry.RequireBlock(CharredBlock).Id;
        var burnt = ContentRegistry.RequireBlock(BurntBlock).Id;
        var count = CharcoalCount(pile);
        for (var i = 0; i < pile.Logs.Count; i++)
        {
            var (x, y, z) = pile.Logs[i];
            if (!cells.TryGetCell(x, y, z, out var id, out var state) || !CharcoalPileShape.IsLog(id, state)) continue;
            cells.Replace(x, y, z, i < count ? charred : burnt, 0);
        }
    }

    /// <summary>Writes every pile (at most <see cref="StationNetCodec.MaxEntries"/>) for the station snapshot: its phase,
    /// progress, open time and logs, what a client's label and smoke read.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var count = Math.Min(_piles.Count, StationNetCodec.MaxEntries);
        writer.Write(count);
        foreach (var ((x, y, z), pile) in _piles.Take(count))
        {
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write((byte)pile.Phase);
            writer.Write(pile.Progress);
            writer.Write(pile.TotalSeconds);
            writer.Write(pile.OpenSeconds);
            writer.Write(pile.Open);
            writer.Write(pile.BurnLeft);
            writer.Write(pile.Logs.Count);
            foreach (var (lx, ly, lz) in pile.Logs) StationNetCodec.WriteCell(writer, lx, ly, lz);
        }
    }

    /// <summary>Replaces the piles with a snapshot written by <see cref="WriteNet"/> (a client's display-only mirror).</summary>
    internal void ReadNet(PacketReader reader)
    {
        var count = StationNetCodec.ReadCount(reader);
        _piles.Clear();
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var phase = reader.ReadByte();
            if (phase > (byte)CharcoalPilePhase.Burning) throw new System.IO.InvalidDataException($"charcoal pile phase {phase}");
            var pile = new CharcoalPile
            {
                Phase = (CharcoalPilePhase)phase,
                Progress = Math.Max(0f, StationNetCodec.ReadFinite(reader)),
                TotalSeconds = Math.Max(0f, StationNetCodec.ReadFinite(reader)),
                OpenSeconds = Math.Max(0f, StationNetCodec.ReadFinite(reader)),
                Open = reader.ReadBool(),
                BurnLeft = StationNetCodec.ReadFinite(reader),
            };
            var logs = reader.ReadInt();
            if (logs is <= 0 or > CharcoalConfig.MaxLogs) throw new System.IO.InvalidDataException($"charcoal pile of {logs} logs");
            for (var l = 0; l < logs; l++) pile.Add(StationNetCodec.ReadCell(reader));
            _piles[key] = pile;
        }
    }

    /// <summary>Every pile by its cells, for <c>stations.json</c> (at most <see cref="StationNetCodec.MaxEntries"/>).</summary>
    internal List<StationSaveData.CharcoalPileData> Capture() => _piles
        .Take(StationNetCodec.MaxEntries)
        .Select(pair => new StationSaveData.CharcoalPileData
        {
            Cell = [pair.Key.X, pair.Key.Y, pair.Key.Z],
            Logs = pair.Value.Logs.SelectMany(l => new[] { l.X, l.Y, l.Z }).ToArray(),
            Burning = pair.Value.Phase == CharcoalPilePhase.Burning,
            Progress = pair.Value.Progress,
            TotalSeconds = pair.Value.TotalSeconds,
            OpenSeconds = pair.Value.OpenSeconds,
            BurnLeft = pair.Value.BurnLeft,
        })
        .ToList();

    /// <summary>Adds the piles saved by <see cref="Capture"/>; an entry with a bad cell or no logs is dropped. Returns how
    /// many were dropped.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.CharcoalPileData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key) || data.Logs is not { Length: > 0 } flat
                || flat.Length % 3 != 0 || flat.Length / 3 > CharcoalConfig.MaxLogs
                || !float.IsFinite(data.Progress) || !float.IsFinite(data.TotalSeconds) || data.TotalSeconds <= 0f)
            {
                skipped++;
                continue;
            }
            var pile = new CharcoalPile
            {
                Phase = data.Burning ? CharcoalPilePhase.Burning : CharcoalPilePhase.Smoldering,
                Progress = Math.Clamp(data.Progress, 0f, data.TotalSeconds),
                TotalSeconds = data.TotalSeconds,
                OpenSeconds = float.IsFinite(data.OpenSeconds) ? Math.Max(0f, data.OpenSeconds) : 0f,
                BurnLeft = float.IsFinite(data.BurnLeft) ? data.BurnLeft : 0f,
            };
            for (var i = 0; i < flat.Length; i += 3) pile.Add((flat[i], flat[i + 1], flat[i + 2]));
            _piles[key] = pile;
        }
        return skipped;
    }
}
