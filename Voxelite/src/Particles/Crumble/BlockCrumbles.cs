using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Interaction;
using VoxelEngine.Juice;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Simulation;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// A block that breaks falls apart: every path that breaks one (<see cref="Interaction.BlockEditor.RemoveBlock"/>, a
/// blast) reports it here before or as its cell clears, and the pieces cut from it (<see cref="BlockPieces"/>) tumble off,
/// away from whoever broke it. Leaves, plants and what has no body to cut keep the small chips of
/// <see cref="BlockDebrisSystem.Burst"/>. A server shows nothing: it only notes the cells (<see cref="TakeBroken"/>), whose
/// broadcast carries the mark, and each client breaks them itself (<see cref="ShowBroken"/>). Main thread only.
/// </summary>
internal sealed class BlockCrumbles(ChunkManager chunks, BlockDebrisSystem debris, Func<Vector3> eye, bool serverMode,
    Random? random = null)
{
    // More cells than this broken in one batch from the server went up in a blast
    private const int BlastCells = 24;
    // Unseen breaks, one a frame, as a world opens: past the 30 calls after which the runtime optimizes a method
    private const int WarmUps = 40;

    private readonly Random _random = random ?? new Random();
    private readonly BlockPieces _pieces = new();
    private readonly CrumblePool _pool = new();
    private readonly HashSet<(int X, int Y, int Z)> _broken = [];
    private readonly List<(Vector3 Cell, ushort Id, byte State)> _blast = [];
    private readonly CrumblePool _unseen = new();
    private int _warmUpsLeft = WarmUps;

    /// <summary>The live pieces.</summary>
    internal CrumblePool Pool => _pool;

    /// <summary>
    /// Shows the block <paramref name="id"/> still standing in <paramref name="cell"/> breaking, its pieces thrown away from
    /// <paramref name="from"/> (the breaker's eye; null for nobody). Both halves of a two-cell block go together.
    /// </summary>
    internal void Break(Vector3 cell, ushort id, byte state, Vector3? from)
    {
        var key = cell.BlockCell();
        // On a client and in singleplayer the set holds this frame's breaks, so a cell reported twice breaks once
        if (!_broken.Add(key) || serverMode || !InRange(cell)) return;

        var count = CrumbleConfig.PiecesPerCube;
        if (_broken.Count > CrumbleConfig.FullBreaksPerFrame)
            count = Math.Max(CrumbleConfig.BlastPiecesPerBlock, count * CrumbleConfig.FullBreaksPerFrame / _broken.Count);
        if (!_pieces.TryCutStanding(chunks, cell, id, state, count, _random))
        {
            debris.Burst(cell, id, ParticleConfig.BlockDebrisOnBreak, _random, chunks.ColumnSource,
                PlantTint.PaletteAt(chunks, cell, id));
            return;
        }
        if (WholeBlock.TryGetOtherHalf(chunks, key.X, key.Y, key.Z, out var other, out var otherId)
            && _broken.Add(other.BlockCell()))
            _pieces.TryCutStanding(chunks, other, otherId, chunks.GetStateGlobal((int)other.X, (int)other.Y, (int)other.Z),
                count, _random);

        var middle = MiddleOf(_pieces.Cutter.Pieces);
        var push = PushFrom(key, middle, from);
        _pool.Add(_pieces.Cutter, cut => Spun(push * (0.6f + 0.8f * _random.NextSingle())
            + (cut.Center - middle) * CrumbleConfig.SpreadPerBlock
            + new Vector3(0f, CrumbleConfig.LiftSpeed * _random.NextSingle(), 0f)), _random);
    }

    /// <summary>
    /// Shows a blast of <paramref name="radius"/> at <paramref name="center"/> taking <paramref name="cells"/>: a share of
    /// its blocks, picked at random, comes apart into a few pieces each, flung from the center.
    /// </summary>
    internal void Blast(IReadOnlyList<(Vector3 Cell, ushort Id, byte State)> cells, Vector3 center, float radius)
    {
        if (serverMode)
        {
            foreach (var (cell, _, _) in cells) _broken.Add(cell.BlockCell());
            return;
        }
        if (!InRange(center)) return;

        // Every block of the blast is as likely to be one of those shown
        var left = CrumbleConfig.BlastPieces / CrumbleConfig.BlastPiecesPerBlock;
        var order = new int[cells.Count];
        for (var i = 0; i < order.Length; i++) order[i] = i;
        _random.Shuffle(order);
        foreach (var index in order)
        {
            if (left == 0) break;
            var (cell, id, state) = cells[index];
            if (_pieces.TryCutAlone(chunks, cell, id, state, CrumbleConfig.BlastPiecesPerBlock, _random)) left--;
        }
        _pool.Add(_pieces.Cutter, cut => Spun(BlastImpulse.At(center, cut.Center, radius * CrumbleConfig.BlastReach,
            CrumbleConfig.BlastSpeed, CrumbleConfig.BlastUpBias)), _random);
    }

    /// <summary>
    /// A client shows what the server says was broken (<see cref="NetCellChange.Broken"/>), before the batch is written:
    /// each block away from the player nearest to it, a crowd of them as the blast it was. A cell this client already
    /// cleared, its own predicted break, shows nothing again.
    /// </summary>
    internal void ShowBroken(IReadOnlyList<NetCellChange> changes, IReadOnlyList<RemotePlayer> players)
    {
        _blast.Clear();
        foreach (var change in changes)
            if (change.Broken && chunks.TryGetCell(change.X, change.Y, change.Z, out var id, out var state)
                && id != BlockType.Air && id != change.Id && !BlockType.IsFluid(id))
                _blast.Add((new Vector3(change.X, change.Y, change.Z), id, state));

        if (_blast.Count > BlastCells)
        {
            var center = Vector3.Zero;
            foreach (var (cell, _, _) in _blast) center += cell + new Vector3(0.5f);
            center /= _blast.Count;
            // As wide as the crowd itself lies
            var spread = 0f;
            foreach (var (cell, _, _) in _blast)
                spread = MathF.Max(spread, Vector3.DistanceSquared(cell + new Vector3(0.5f), center));
            Blast(_blast, center, MathF.Sqrt(spread) + 0.5f);
            return;
        }
        foreach (var (cell, id, state) in _blast)
            Break(cell, id, state, NearestEye(cell, players));
    }

    /// <summary>Whether the server broke what stood in the cell since it last asked, which it forgets.</summary>
    internal bool TakeBroken(int x, int y, int z) => _broken.Remove((x, y, z));

    /// <summary>Forgets the noted cells no write came for (a break that was refused).</summary>
    internal void ForgetBroken() => _broken.Clear();

    internal void Update(float deltaTime)
    {
        if (serverMode) return;
        if (_warmUpsLeft > 0) WarmUp();
        _broken.Clear();
        _pool.Update(deltaTime, chunks);
    }

    // Breaks a block nobody sees, once the eye's column is there: a session's first break would otherwise compile the
    // whole path in its frame, which a blast shows as a hitch. Grass and glass between them take every branch of it
    private void WarmUp()
    {
        var id = ContentRegistry.RequireBlock(_warmUpsLeft % 2 == 0 ? "grass" : "glass").Id;
        if (!_pieces.TryCutAlone(chunks, eye().Floor(), id, 0, CrumbleConfig.BlastPiecesPerBlock, _random)) return;
        _unseen.Add(_pieces.Cutter, _ => Spun(Vector3.Zero), _random);
        _unseen.Update(CrumbleConfig.StepSeconds, chunks);
        if (--_warmUpsLeft == 0) _unseen.Clear();
    }

    // Away from the breaker where that is open, and out of the hole when most of the cell's sides are not
    private Vector3 PushFrom((int X, int Y, int Z) cell, Vector3 middle, Vector3? from)
    {
        var push = from is { } breaker ? middle - breaker : Vector3.Zero;
        push.Y *= 0.35f;
        push = push.LengthSquared() > 1e-4f ? Vector3.Normalize(push) * CrumbleConfig.PushSpeed : Vector3.Zero;

        var open = SolidBox.OpenSides(chunks, cell.X, cell.Y, cell.Z);
        var vent = Vector3.Zero;
        for (var side = 0; side < 6; side++)
        {
            var normal = Chunk.CubeFaces[side].normal;
            if ((open & (1 << side)) != 0) vent += normal;
            else push -= normal * MathF.Max(0f, Vector3.Dot(push, normal));
        }
        var closed = 6 - BitOperations.PopCount((uint)open);
        if (closed > 3 && vent.LengthSquared() > 1e-4f)
            push += Vector3.Normalize(vent) * (CrumbleConfig.VentSpeed * MathF.Min(1f, (closed - 3) / 2f));
        return push;
    }

    private bool InRange(Vector3 cell) =>
        Vector3.DistanceSquared(cell, eye()) < CrumbleConfig.RangeBlocks * CrumbleConfig.RangeBlocks;

    // The player who can have broken the cell: the nearest within reach of it
    private static Vector3? NearestEye(Vector3 cell, IReadOnlyList<RemotePlayer> players)
    {
        const float reach = 8f;
        Vector3? nearest = null;
        var best = reach * reach;
        foreach (var player in players)
        {
            var distance = Vector3.DistanceSquared(player.Eye, cell + new Vector3(0.5f));
            if (distance >= best) continue;
            (nearest, best) = (player.Eye, distance);
        }
        return nearest;
    }

    private static Vector3 MiddleOf(List<CutPiece> pieces)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var piece in pieces)
        {
            min = Vector3.Min(min, piece.Center - piece.Half);
            max = Vector3.Max(max, piece.Center + piece.Half);
        }
        return (min + max) * 0.5f;
    }

    // The launch with its random part, and a spin that rolls the piece the way it flies
    private (Vector3 Velocity, Vector3 Spin) Spun(Vector3 velocity)
    {
        velocity += Scatter() * CrumbleConfig.ScatterSpeed;
        return (velocity, Vector3.Cross(Vector3.UnitY, velocity) + Scatter() * CrumbleConfig.SpinSpeed);
    }

    private Vector3 Scatter() =>
        new(_random.NextSingle() * 2f - 1f, _random.NextSingle() * 2f - 1f, _random.NextSingle() * 2f - 1f);
}
