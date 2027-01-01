using System.Collections.Generic;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// The sketches the book has drawn so far, by thing, GL-free. A page asks for a thing's sketch
/// (<see cref="Get"/>); one not made yet is noted as wanted, and whoever can make the thing's picture
/// (<c>IconCapture</c>, in the UI pass) takes the request and stores the sketch for the frames after.
/// </summary>
public sealed class BookSketches
{
    private const int Capacity = 96;

    private readonly Dictionary<string, InkSketch?> _sketches = new();
    private ScanTarget? _wanted;

    /// <summary>The sketch of <paramref name="target"/>, or null while it is not made (or the thing has no picture).</summary>
    public InkSketch? Get(in ScanTarget target)
    {
        if (_sketches.TryGetValue(target.Thing, out var sketch)) return sketch;
        _wanted = target;
        return null;
    }

    /// <summary>The thing whose sketch is wanted, once.</summary>
    public bool TryTakeRequest(out ScanTarget target)
    {
        target = _wanted ?? default;
        var has = _wanted != null;
        _wanted = null;
        return has;
    }

    /// <summary>Keeps the sketch of a thing (null for one that has no picture, so it is not asked for again).</summary>
    public void Store(string thing, InkSketch? sketch)
    {
        if (_sketches.Count >= Capacity) _sketches.Clear();
        _sketches[thing] = sketch;
    }
}
