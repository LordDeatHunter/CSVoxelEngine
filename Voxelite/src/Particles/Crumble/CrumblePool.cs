using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// The live pieces of every block that broke in the last second. Never more than
/// <see cref="CrumbleConfig.MaxLivePieces"/>: a new break pushes the oldest ones out. Main thread only.
/// </summary>
internal sealed class CrumblePool
{
    // The longest step one update simulates: after a hitch the pieces are old, not far away
    private const float MaxStepSeconds = 0.05f;

    private readonly List<CrumbleBurst> _bursts = [];
    private readonly List<SolidBox> _solids = [];

    internal IReadOnlyList<CrumbleBurst> Bursts => _bursts;

    internal int LiveCount { get; private set; }

    /// <summary>Lets everything <paramref name="cutter"/> cut go, each piece launched and spun by
    /// <paramref name="launch"/>, and empties the cutter.</summary>
    internal void Add(BlockCutter cutter, Func<CutPiece, (Vector3 Velocity, Vector3 Spin)> launch, Random random)
    {
        if (cutter.Pieces.Count == 0) return;
        var pieces = new List<CrumblePiece>(cutter.Pieces.Count);
        foreach (var cut in cutter.Pieces)
        {
            if (pieces.Count == CrumbleConfig.MaxLivePieces) break;
            var (velocity, spin) = launch(cut);
            var life = CrumbleConfig.LifeSeconds * (1f + CrumbleConfig.LifeJitter * (random.NextSingle() * 2f - 1f));
            pieces.Add(new CrumblePiece(cut, velocity, spin, life));
        }
        while (LiveCount + pieces.Count > CrumbleConfig.MaxLivePieces)
        {
            LiveCount -= _bursts[0].Pieces.Count;
            _bursts.RemoveAt(0);
        }
        _bursts.Add(new CrumbleBurst([.. cutter.Vertices], [.. cutter.Indices], pieces));
        LiveCount += pieces.Count;
        cutter.Clear();
    }

    /// <summary>Drops every piece.</summary>
    internal void Clear()
    {
        _bursts.Clear();
        LiveCount = 0;
    }

    /// <summary>Moves every piece on and drops the ones that are gone.</summary>
    internal void Update(float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f) return;
        LiveCount = 0;
        for (var i = _bursts.Count - 1; i >= 0; i--)
        {
            var pieces = _bursts[i].Pieces;
            pieces.RemoveAll(piece => !piece.Update(deltaTime, MathF.Min(deltaTime, MaxStepSeconds), chunks, _solids));
            LiveCount += pieces.Count;
            if (pieces.Count == 0) _bursts.RemoveAt(i);
        }
    }
}
