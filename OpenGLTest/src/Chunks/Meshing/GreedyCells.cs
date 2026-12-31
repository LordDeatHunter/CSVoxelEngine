using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using static VoxelEngine.Chunks.Chunk;
using static VoxelEngine.Chunks.Meshing.ChunkFaceTables;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The greedy pass's view of a padded snapshot, one per thread (<see cref="MeshScratch.Cells"/>): every cell's
/// <see cref="CellTraits"/> and light in arrays that a face's corners add up from, and which faces show, as bits.
/// </summary>
internal sealed class GreedyCells
{
    private readonly CellTraits[] _traits = new CellTraits[PaddedCount];

    // Sun level in bits 0-3 and lamp level in bits 6-9, so four of them add up to the light part of a SmoothCornerLight code
    private readonly ushort[] _light = new ushort[PaddedCount];

    // One mask of 18 bits per z row of the snapshot, row px * 18 + py
    private readonly uint[] _greedy = new uint[PaddedSq];
    private readonly uint[] _occluding = new uint[PaddedSq];

    private byte[] _sunLight = [], _blockLight = [];
    private bool _colored;

    /// <summary>The faces <see cref="FindFaces"/> found: bit <c>col</c> of <c>[depth * 16 + row]</c>, in the row and column
    /// convention of <see cref="ChunkMesher.FaceAxis"/>.</summary>
    internal readonly ushort[] Faces = new ushort[Size * Size];

    /// <summary>Takes in a snapshot and its light, and returns whether it holds any greedy cell.</summary>
    internal bool Fill(ushort[] padded, byte[] sunLight, byte[] blockLight)
    {
        var traitsById = BlockType.TraitsById;
        var any = 0u;
        for (var row = 0; row < PaddedSq; row++)
        {
            var ids = padded.AsSpan(row * Padded, Padded);
            var traits = _traits.AsSpan(row * Padded, Padded);
            for (var z = 0; z < traits.Length; z++)
                traits[z] = traitsById[ids[z]];

            // The row's 18 cells in two overlapping loads
            var bytes = MemoryMarshal.AsBytes(traits);
            var low = Vector128.Create<byte>(bytes);
            var high = Vector128.Create<byte>(bytes[(Padded - Size)..]);
            _greedy[row] = Bits(low, high, CellTraits.Greedy);
            _occluding[row] = Bits(low, high, CellTraits.Occludes);
            any |= _greedy[row];
        }
        if (any == 0) return false;

        (_sunLight, _blockLight) = (sunLight, blockLight);
        var slots = Vector128<byte>.Zero;
        for (var i = 0; i < PaddedCount; i += Vector128<byte>.Count)
        {
            // The last step goes over a few cells of the one before again
            var at = Math.Min(i, PaddedCount - Vector128<byte>.Count);
            var block = Vector128.Create<byte>(blockLight.AsSpan(at));
            slots |= block >>> 4;
            var (sunLow, sunHigh) = Vector128.Widen(Vector128.Create<byte>(sunLight.AsSpan(at)));
            var (blockLow, blockHigh) = Vector128.Widen(block & Vector128.Create((byte)BlockLevelMask));
            (sunLow | blockLow << 6).CopyTo(_light, at);
            (sunHigh | blockHigh << 6).CopyTo(_light, at + Vector128<ushort>.Count);
        }
        _colored = slots != Vector128<byte>.Zero;
        return true;
    }

    /// <summary>Fills <see cref="Faces"/> with the faces of direction <paramref name="f"/> that show: the cell is greedy and
    /// the one beside it does not occlude. Returns whether there is any.</summary>
    internal bool FindFaces(int f)
    {
        var step = ChunkMesher.FacePositive[f] ? 1 : -1;
        var any = 0;
        switch (ChunkMesher.FaceAxis[f])
        {
            case 0:
                for (var x = 0; x < Size; x++)
                for (var y = 0; y < Size; y++)
                    any |= Faces[x * Size + y] = Showing(Row(x, y), Row(x + step, y));
                return any != 0;
            case 1:
                for (var x = 0; x < Size; x++)
                for (var y = 0; y < Size; y++)
                    any |= Faces[y * Size + x] = Showing(Row(x, y), Row(x, y + step));
                return any != 0;
        }

        // The z faces' rows run along x, across the masks: turn each layer's 16 of them over
        Span<ushort> layer = stackalloc ushort[Size];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var row = Row(x, y);
                var beside = step > 0 ? _occluding[row] >> 1 : _occluding[row] << 1;
                any |= layer[x] = (ushort)((_greedy[row] & ~beside) >> 1);
            }
            var bits = Vector256.Create<ushort>(layer);
            for (var z = Size - 1; z >= 0; z--, bits <<= 1)
                Faces[z * Size + y] = (ushort)bits.ExtractMostSignificantBits();
        }
        return any != 0;

        static int Row(int x, int y) => (x + 1) * Padded + y + 1;
    }

    /// <summary>
    /// The corner values of face <paramref name="f"/> of the greedy cell at padded index <paramref name="pIdx"/>, corner j's
    /// AO at bit 2j of <paramref name="ao"/>, its light at bit 12j and its lamp color at bit 10j: per corner exactly
    /// <see cref="VertexAO"/> and <see cref="ChunkLighting.SmoothCornerLight"/>.
    /// </summary>
    internal void Corners(int f, int pIdx, ushort[] padded, out int ao, out ulong light, out ulong tint)
    {
        var deltas = AODeltas[f];
        var traits = _traits;
        var levels = _light;
        var front = levels[pIdx + FaceNeighborDelta[f]];
        ao = 0;
        light = 0;
        for (var j = 0; j < 4; j++)
        {
            var (i1, i2, iC) = (pIdx + deltas[j * 3], pIdx + deltas[j * 3 + 1], pIdx + deltas[j * 3 + 2]);
            var (side1, side2, corner) = (traits[i1], traits[i2], traits[iC]);
            ao |= CornerAo[(int)(side1 & CellTraits.Ao) | (int)(side2 & CellTraits.Ao) << 1 | (int)(corner & CellTraits.Ao) << 2] << (2 * j);

            var sum = front + ((side1 & CellTraits.PassesLight) != 0 ? levels[i1] : front)
                            + ((side2 & CellTraits.PassesLight) != 0 ? levels[i2] : front)
                            + (((side1 | side2) & corner & CellTraits.PassesLight) != 0 ? levels[iC] : front);
            light |= (ulong)sum << (12 * j);
        }

        tint = 0;
        if (!_colored) return;
        for (var j = 0; j < 4; j++)
        {
            var code = ChunkLighting.SmoothCornerLight(f, j, _sunLight, _blockLight, pIdx,
                padded[pIdx + deltas[j * 3]], padded[pIdx + deltas[j * 3 + 1]], padded[pIdx + deltas[j * 3 + 2]]);
            tint |= (ulong)(code >> 12) << (10 * j);
        }
    }

    private ushort Showing(int row, int beside) => (ushort)((_greedy[row] & ~_occluding[beside]) >> 1);

    // One bit per cell of the row that has the trait, moved to the top of each byte
    private static uint Bits(Vector128<byte> low, Vector128<byte> high, CellTraits trait)
    {
        var up = BitOperations.LeadingZeroCount((uint)trait) - 24;
        return (low << up).ExtractMostSignificantBits() | (high << up).ExtractMostSignificantBits() << (Padded - Size);
    }
}
