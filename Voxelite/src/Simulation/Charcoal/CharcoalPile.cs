using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace VoxelEngine.Simulation.Charcoal;

/// <summary>
/// One lit log pile (<see cref="CharcoalPileManager"/>): its log cells, nearest the cell it was lit at first (the order
/// the fire chars them in), how far it has smoldered, how long it has stood open and, once burning, how long it has left
/// and how much had charred.
/// </summary>
public sealed class CharcoalPile
{
    /// <summary>The log cells, the lit cell first and the rest by distance from it; fixed at lighting.</summary>
    public List<(int X, int Y, int Z)> Logs { get; } = [];

    /// <summary>The same cells as a set, for the face checks.</summary>
    public HashSet<(int X, int Y, int Z)> LogSet { get; } = [];

    private List<Vector3>? _tops;

    /// <summary>Adds a log cell to both the list and the set.</summary>
    public void Add((int X, int Y, int Z) cell)
    {
        if (!LogSet.Add(cell)) return;
        Logs.Add(cell);
        _tops = null;
    }

    /// <summary>The cells over its top logs (its cover's top layer), each as its lower corner: where its smoke seeps
    /// out and its flames show.</summary>
    public IReadOnlyList<Vector3> Tops => _tops ??= Logs
        .Where(l => !LogSet.Contains((l.X, l.Y + 1, l.Z)))
        .Select(l => new Vector3(l.X, l.Y + 1, l.Z))
        .ToList();

    public CharcoalPilePhase Phase;

    /// <summary>Seconds smoldered under a full cover, up to <see cref="TotalSeconds"/>.</summary>
    public float Progress;

    /// <summary>Seconds the whole pile takes to char.</summary>
    public float TotalSeconds;

    /// <summary>Seconds it has stood open without a break (a closed cover starts it over).</summary>
    public float OpenSeconds;

    /// <summary>Whether a face stood open at the last check.</summary>
    public bool Open;

    /// <summary>Seconds a burning pile has left before it falls in.</summary>
    public float BurnLeft;

    /// <summary>How far through charring it is, 0..1.</summary>
    public float Charred => TotalSeconds > 0f ? System.Math.Clamp(Progress / TotalSeconds, 0f, 1f) : 0f;
}
