using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Rendering.Geometry;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The bushy canopy outline: a leaf block with a fringe tile (<see cref="BlockType.HasFringe"/>)
/// grows an X of two crossed fins out of every face that looks out of the canopy, like a cross
/// plant's planes: each fin stands perpendicular to the face along one of its diagonals (turned a
/// hashed few degrees off it), roots <see cref="SurfaceShadingConfig.LeafFringeInset"/> behind the
/// face, sticks a hashed height out of it and runs past the face's corners, wearing a sparse tile of
/// loose leaf clumps. The tufts spill over the canopy's edges and corners, so the cube outline breaks
/// up. Each fin is drawn from both sides (the chunk pass culls back faces). Both mesh paths call
/// <see cref="Emit"/> with the face's own corner values, so their output stays identical.
/// </summary>
internal static class LeafFringe
{
    /// <summary>A bound on how far past its cell a fringe vertex can stand: the tallest fin plus its
    /// half span (which bounds its reach past the cell along the face). Must stay within
    /// <c>ReflectionCull.MeshOverhangBlocks</c>, the reach every chunk cull already allows a vertex
    /// past the chunk's box.</summary>
    internal const float ReachBlocks = SurfaceShadingConfig.LeafFringeHeightMax + SurfaceShadingConfig.LeafFringeHalfSpan;

    /// <summary>Whether the face of fringe block <paramref name="type"/> toward
    /// <paramref name="neighbor"/> looks out of the canopy: a face against another fringe block is
    /// inside the crown and grows none. The fast leaf style (<see cref="LeafStyle.Fast"/>) grows none at all.</summary>
    internal static bool Grows(BlockType type, ushort neighbor) =>
        type.HasFringe && LeafStyle.GrowsFringe && BlockType.ById[neighbor] is not { HasFringe: true };

    /// <summary>
    /// Emits the fringe fins of face <paramref name="f"/> of the cell at chunk-local
    /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), lit with the face's own
    /// corner values (<see cref="CubeFaces"/> order): each fin end takes the corner its diagonal
    /// points at. A biome-tinted block tints its fringe from the same palette, sampled at the face's
    /// corners so the fringe matches the leaves behind it.
    /// </summary>
    internal static void Emit(List<Vertex> vertices, List<uint> indices, ref uint indexOffset,
        BlockType type, int f, int x, int y, int z, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
        ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, in BiomeTintFields fields)
    {
        var hash = Hash(x, y, z, f);
        var height = SurfaceShadingConfig.LeafFringeHeightMin
                     + (SurfaceShadingConfig.LeafFringeHeightMax - SurfaceShadingConfig.LeafFringeHeightMin)
                     * ((hash & 0xFF) / 255f);
        // Shift the clumps by whole texels so neighboring fins do not repeat one pattern
        var uvShift = new Vector2(((hash >> 8) & 31) / 32f, ((hash >> 13) & 31) / 32f);

        var (normal, corners) = CubeFaces[f];
        var cell = new Vector3(x, y, z);
        // The face's in-plane axes from corner 0: its diagonals run toward corners 2 and 3
        var e1 = corners[1] - corners[0];
        var e2 = corners[3] - corners[0];
        var center = cell + (corners[0] + corners[2]) * 0.5f;
        // Each fin end is lit and tinted as the corner its diagonal points at
        var tint = type.BiomeTint;
        var field = tint == null ? default : fields.Field(tint.Palette);
        Span<Vertex> ends = stackalloc Vertex[4];
        for (var c = 0; c < 4; c++)
        {
            byte r = shade[c], g = shade[c], b = shade[c];
            if (tint != null)
            {
                var facePoint = cell + corners[c];
                BiomeTint.Shade(shade[c], field.Sample(facePoint.X, facePoint.Z), out r, out g, out b);
            }

            ends[c] = new Vertex(default, r, g, b, 255, default, type.FringeTile, sun[c], block[c], normal,
                type.Sway ? 1f : 0f, tint: lightTint[c], biomeTint: tint != null);
        }

        // Fin 0 runs corner 0 -> 2, fin 1 corner 1 -> 3; each turns by its own hashed angle
        EmitFin(vertices, indices, ref indexOffset, center, normal, e1, e2, Turns0[(hash >> 18) & 63], in ends[0], in ends[2],
            height, uvShift);
        EmitFin(vertices, indices, ref indexOffset, center, normal, e1, e2, Turns1[hash >> 24], in ends[1], in ends[3],
            height, uvShift + new Vector2(0.5f, 0f));
    }

    // The cosine and sine of every angle a fin can stand at, by its bits of the hash: the first fin's about the 0-2
    // diagonal, the second's about the 1-3 one (never exactly on it, so no two fins along one diagonal line share a plane)
    private static readonly Vector2[] Turns0 = Turns(MathF.PI / 4f, 64), Turns1 = Turns(3f * MathF.PI / 4f, 256);

    private static Vector2[] Turns(float diagonal, int count)
    {
        var jitter = SurfaceShadingConfig.LeafFringeJitterDegrees * MathF.PI / 180f;
        var turns = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            var angle = diagonal + jitter * (i / (count - 1f) * 2f - 1f);
            turns[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }
        return turns;
    }

    /// <summary>One fin through the face center along <c>turn.X e1 + turn.Y e2</c>, its near end's vertices like
    /// <paramref name="near"/> and its far end's like <paramref name="far"/>, emitted twice with opposite windings.</summary>
    private static void EmitFin(List<Vertex> vertices, List<uint> indices, ref uint indexOffset, Vector3 center, Vector3 normal,
        Vector3 e1, Vector3 e2, Vector2 turn, in Vertex near, in Vertex far, float height, Vector2 uvShift)
    {
        var halfSpan = SurfaceShadingConfig.LeafFringeHalfSpan;
        var inset = SurfaceShadingConfig.LeafFringeInset;
        var along = (turn.X * e1 + turn.Y * e2) * halfSpan;
        var root = -normal * inset;
        var tip = normal * height;
        // Near root, near tip, far tip, far root: the tile runs along the fin and up out of the face,
        // one tile per block either way
        var tall = inset + height;
        ReadOnlySpan<Vertex> fin =
        [
            near with { Position = center - along + root, Uv = new Vector2(0f, tall) + uvShift },
            near with { Position = center - along + tip, Uv = new Vector2(0f, 0f) + uvShift },
            far with { Position = center + along + tip, Uv = new Vector2(2f * halfSpan, 0f) + uvShift },
            far with { Position = center + along + root, Uv = new Vector2(2f * halfSpan, tall) + uvShift },
        ];
        EmitBothSides(vertices, indices, ref indexOffset, fin);
    }

    /// <summary>Emits a quad to be seen from both sides (the chunk pass culls back faces): the front side 0-1-2-3, then
    /// the back side, the same corners wound 0-3-2-1, each its own four vertices so every quad stays four consecutive
    /// vertices. The pair is the twin <see cref="ShadowCasterMesh.Compose"/> looks for.</summary>
    internal static void EmitBothSides(List<Vertex> vertices, List<uint> indices, ref uint indexOffset,
        ReadOnlySpan<Vertex> quad)
    {
        quad.CopyTo(QuadIndices.AddQuad(vertices, indices, ref indexOffset));
        var back = QuadIndices.AddQuad(vertices, indices, ref indexOffset);
        for (var j = 0; j < back.Length; j++)
            back[j] = quad[(4 - j) & 3];
    }

    private static uint Hash(int x, int y, int z, int f)
    {
        var h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(f * 2654435761u);
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        return h ^ (h >> 16);
    }
}
