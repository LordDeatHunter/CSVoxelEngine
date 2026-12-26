using System.Numerics;
using System.Runtime.InteropServices;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// One instanced entity draw's record in <see cref="EntityInstanceRing"/>: what a plain world draw sets through
/// <c>SetDrawUniforms</c> and <c>SetDrawLook</c>, read by <c>test-vertex.glsl</c> (and, for its <see cref="Mvp"/>, by
/// <c>shadow-vertex.glsl</c>) at <c>gl_BaseInstance + gl_InstanceID</c>. The field order and sizes are the shaders'
/// <c>EntityInstance</c> struct under std430, byte for byte; the matrices go in as the uniform upload sends them
/// (row-vector <see cref="Matrix4x4"/> memory read as a column-major mat4), so an instanced draw transforms exactly
/// like the uniform one.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct EntityInstance
{
    /// <summary>The record size the shaders' std430 struct has.</summary>
    internal const int Bytes = 208;

    /// <summary>The model matrix (world positions and normals); unused by a shadow caster.</summary>
    internal Matrix4x4 Model;

    /// <summary>The model times the pass's view-projection (the light's, for a shadow caster).</summary>
    internal Matrix4x4 Mvp;

    /// <summary>The world light (sun, block, the block-light palette slot as a float) and the fade alpha.</summary>
    internal Vector4 LightAlpha;

    /// <summary>The status tint: rgb a linear color, a its mix weight.</summary>
    internal Vector4 StatusTint;

    /// <summary>The champion aura: rgb its linear color, a its strength.</summary>
    internal Vector4 ChampionAura;

    /// <summary>x the hit flash; yzw the biome tint less white (what <c>uBiomeTint</c> is to a plain draw), so 0 is
    /// untinted.</summary>
    internal Vector4 Look;

    /// <summary>xyz what is added to 1 for the linear color the whole skin is multiplied by, zero (as it is painted) but for
    /// a mob's leaves (<see cref="VoxelEngine.Entities.FoliagePaint"/>); w unused.</summary>
    internal Vector4 Paint;
}
