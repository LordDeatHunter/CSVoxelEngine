using System;
using System.Collections.Generic;

namespace VoxelEngine.Entities.BossMarks;

/// <summary>
/// The live ground marks of one boss, the same book on both sides: the authoritative fight lays them and runs their clocks
/// out (<see cref="Lay"/>, <see cref="Run"/>), a client's mirror takes them whole from every snapshot
/// (<see cref="Mirror"/>) and runs them down in between (<see cref="Coast"/>). Either way each mark that struck is told once
/// for its burst (<see cref="TryTakeStruck"/>) and, when <paramref name="burstSeconds"/> is not 0, kept that long after
/// (<see cref="Bursts"/>) for whatever still stands where it struck. Main thread only.
/// </summary>
/// <param name="burstSeconds">How long a struck mark stays in <see cref="Bursts"/>; 0 keeps none.</param>
internal sealed class MarkLedger<TMark>(float burstSeconds = 0f) where TMark : struct, IBossMark<TMark>
{
    /// <summary>The highest number a mark can have: what the wire has room for.</summary>
    public const int MaxId = 0xFFF;

    // A mirror takes a mark that left the wire with at most this long to go as struck, else as called off
    private const float MirrorStruckSeconds = 0.35f;

    private readonly List<TMark> _live = [];
    private readonly PendingList<TMark> _struck = new();
    private readonly List<(TMark Mark, float Age)> _bursts = [];
    private int _nextId = 1;

    /// <summary>The marks still to strike, or at work.</summary>
    public IReadOnlyList<TMark> Live => _live;

    /// <summary>The marks that struck a moment ago, each with the seconds since.</summary>
    public List<(TMark Mark, float Age)> Bursts => _bursts;

    /// <summary>Lays <paramref name="mark"/> down under the next free number and returns that number.</summary>
    public int Lay(in TMark mark)
    {
        var id = _nextId;
        _nextId = _nextId >= MaxId ? 1 : _nextId + 1;
        _live.Add(mark.Numbered(id));
        return id;
    }

    /// <summary>Calls every mark off: nothing strikes and nothing bursts.</summary>
    public void Clear() => _live.Clear();

    /// <summary>Calls the mark numbered <paramref name="id"/> off.</summary>
    public void Lift(int id) => _live.RemoveAll(mark => mark.Id == id);

    /// <summary>Puts <paramref name="mark"/> in the place of the live one with its number (one that moves).</summary>
    public void Replace(in TMark mark)
    {
        for (var i = 0; i < _live.Count; i++)
            if (_live[i].Id == mark.Id) _live[i] = mark;
    }

    /// <summary>Runs every mark's clock on by <paramref name="seconds"/>; the ones that ran out leave the list into
    /// <paramref name="struck"/>, for the fight to bill, and are told for their burst.</summary>
    public void Run(float seconds, List<TMark> struck)
    {
        for (var i = 0; i < _live.Count; i++)
        {
            _live[i] = _live[i].After(seconds);
            if (_live[i].Left > 0f) continue;
            struck.Add(_live[i]);
            Report(_live[i]);
            _live.RemoveAt(i--);
        }
    }

    /// <summary>A client's mirror takes the server's live marks whole. One it held that is no longer listed has struck when its
    /// clock had all but run out and was called off otherwise.</summary>
    public void Mirror(IReadOnlyList<TMark> live)
    {
        foreach (var held in _live)
        {
            if (held.Left > MirrorStruckSeconds || Lists(live, held.Id)) continue;
            Report(held);
        }
        _live.Clear();
        _live.AddRange(live);
    }

    /// <summary>A client's mirror runs its marks on between two snapshots, none of them past its end.</summary>
    public void Coast(float seconds)
    {
        for (var i = 0; i < _live.Count; i++)
            _live[i] = _live[i].After(MathF.Min(seconds, MathF.Max(0f, _live[i].Left)));
    }

    /// <summary>Ages the <see cref="Bursts"/>, each frame on both sides.</summary>
    public void TickBursts(float seconds)
    {
        for (var i = _bursts.Count - 1; i >= 0; i--)
        {
            var (mark, age) = _bursts[i];
            if (age + seconds >= burstSeconds) _bursts.RemoveAt(i);
            else _bursts[i] = (mark, age + seconds);
        }
    }

    /// <summary>True once per mark that struck, with the mark: its burst's cue, on the authoritative world and on a
    /// client's mirror alike.</summary>
    public bool TryTakeStruck(out TMark mark) => _struck.TryTake(out mark);

    private void Report(in TMark mark)
    {
        _struck.Add(mark);
        if (burstSeconds <= 0f) return;
        if (_bursts.Count >= PendingList<TMark>.MaxPending) _bursts.Clear();
        _bursts.Add((mark, 0f));
    }

    private static bool Lists(IReadOnlyList<TMark> marks, int id)
    {
        for (var i = 0; i < marks.Count; i++)
            if (marks[i].Id == id) return true;
        return false;
    }
}
