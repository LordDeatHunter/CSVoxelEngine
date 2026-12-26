using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Effects.Climate;

namespace VoxelEngine.Entities;

/// <summary>
/// The leaves on a mob's skin (the entity file's <c>foliage</c>): the color they are painted in and the model groups that
/// are nothing but leaves. Those groups are drawn in the foliage tint of the column the mob stands in, like the leaf blocks
/// round it.
/// </summary>
/// <param name="Srgb">The painted foliage color, sRGB 0..1, no channel 0: what the leaf tile shows under this tint.</param>
/// <param name="Parts">The groups drawn in the local tint.</param>
public sealed record FoliagePaint(Vector3 Srgb, IReadOnlySet<string> Parts)
{
    private readonly Vector3 _painted = BiomeTint.VertexTint(Srgb);

    /// <summary>What the painted leaves' linear color is multiplied by to be those of a place whose foliage has
    /// <paramref name="tint"/> (<see cref="BiomeTint.TryCellTint"/>).</summary>
    public Vector3 FactorFor(Vector3 tint) => tint / _painted;
}
