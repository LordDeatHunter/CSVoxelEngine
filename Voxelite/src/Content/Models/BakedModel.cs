using System;

namespace VoxelEngine.Content.Models;

/// <summary>
/// A model turned into chunk-ready geometry: atlas slices resolved, UVs tile-local, element rotations applied and
/// full-face coverage worked out. Built once at startup by <see cref="ModelBaker"/> and then
/// read-only, so meshing threads can share it.
/// </summary>
/// <param name="Quads">Every quad of the model, in cell-local space.</param>
/// <param name="IsFullCube">Whether all six cube faces are fully covered, which is what lets a
/// block occlude its neighbors and block light by default.</param>
/// <param name="HasFullFace">Per engine face index, whether that cube face is fully covered.</param>
/// <param name="FaceTiles">Per engine face index, the tile of that side's full face — or of the
/// largest quad facing that side, or the first quad's tile when none does, so tile-based emitters
/// and cube copies (LOD, pebbles, tree wood, break debris, drops) show each side's own tile.</param>
public sealed record BakedModel(
    BakedQuad[] Quads,
    bool IsFullCube,
    bool[] HasFullFace,
    ushort[] FaceTiles)
{
    /// <summary>The model's moving parts, which <see cref="BakedQuad.Part"/> indexes; empty for a model that stands
    /// still. Always in the authored model's space, whichever way a copy of the model was turned.</summary>
    public ModelPart[] Parts { get; init; } = [];

    /// <summary>The model of an empty station: without the parts that show what it holds
    /// (<see cref="ModelPart.ShowsLoad"/>); the model itself when it has none.</summary>
    public BakedModel Emptied() => Array.Exists(Parts, p => p.ShowsLoad)
        ? this with { Quads = Array.FindAll(Quads, q => q.Part < 0 || !Parts[q.Part].ShowsLoad) }
        : this;
}
