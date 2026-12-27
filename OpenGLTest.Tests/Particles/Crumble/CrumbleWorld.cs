using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Tests.Particles.Crumble;

/// <summary>An empty meshable area to break blocks in, a stone floor over its center chunk's bottom layer, and the
/// component that shows them breaking.</summary>
internal sealed class CrumbleWorld
{
    internal const float FrameSeconds = 1f / 60f;

    internal CrumbleWorld(bool serverMode = false, int seed = 1)
    {
        (Chunks, Center) = MeshTestWorld.WalledArea();
        Stone = ContentRegistry.RequireBlock("stone").Id;
        Chunks.ColumnSource = new FlatWorldSource(-1, 1, -1, 1, 0, Stone, Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            Center.SetBlockRaw(x, 0, z, Stone, 0);
        Crumbles = new BlockCrumbles(Chunks, Debris, () => new Vector3(8f), serverMode, new Random(seed));
    }

    internal ChunkManager Chunks { get; }
    internal Chunk Center { get; }
    internal ushort Stone { get; }
    internal BlockDebrisSystem Debris { get; } = new();
    internal BlockCrumbles Crumbles { get; }

    internal IEnumerable<CrumblePiece> Pieces
    {
        get
        {
            foreach (var burst in Crumbles.Pool.Bursts)
            foreach (var piece in burst.Pieces)
                yield return piece;
        }
    }

    internal void Put(Vector3 cell, ushort id, byte state = 0) =>
        Center.SetBlockRaw((int)cell.X, (int)cell.Y, (int)cell.Z, id, state);

    /// <summary>Breaks what stands in the cell the way an edit does: shown first, cleared right after.</summary>
    internal void Break(Vector3 cell, Vector3? from = null)
    {
        var (x, y, z) = cell.BlockCell();
        Crumbles.Break(cell, Chunks.GetBlockGlobal(x, y, z), Chunks.GetStateGlobal(x, y, z), from);
        Put(cell, BlockType.Air);
    }
}
