using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Entities;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// One instanced entity draw's record in <see cref="EntityInstanceRing"/>: what a plain world draw sets through
/// <c>SetDrawUniforms</c> and <c>SetDrawLook</c>, read by <c>test-vertex.glsl</c> (and, for its <see cref="Mvp"/> and its
/// dissolve, by <c>shadow-vertex.glsl</c>) at <c>gl_BaseInstance + gl_InstanceID</c>. The field order and sizes are the shaders'
/// <c>EntityInstance</c> struct under std430, byte for byte; the matrices go in as the uniform upload sends them
/// (row-vector <see cref="Matrix4x4"/> memory read as a column-major mat4), so an instanced draw transforms exactly
/// like the uniform one.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct EntityInstance
{
    /// <summary>The record size the shaders' std430 struct has.</summary>
    internal const int Bytes = 256;

    /// <summary>The model matrix (world positions and normals); a shadow caster needs it only while it
    /// dissolves.</summary>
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
    /// a mob's leaves (<see cref="FoliagePaint"/>); w how far moss has grown over it.</summary>
    internal Vector4 Paint;

    /// <summary>What it withers to: rgb a linear color, a how far (<see cref="BodyDecay.Wither"/>).</summary>
    internal Vector4 Wither;

    /// <summary>x how far it has come apart, y and z the world heights that runs between, bottom and top; w how far its
    /// part reaches from the pivot, in the mesh's own blocks.</summary>
    internal Vector4 Dissolve;

    /// <summary>The texels about to go: rgb a linear color, a its glow (<see cref="BodyDecay.Edge"/>).</summary>
    internal Vector4 Edge;

    /// <summary>Takes <paramref name="decay"/>, for a part drawn by <paramref name="mesh"/>.</summary>
    internal void Rot(in BodyDecay decay, Mesh mesh)
    {
        Wither = decay.Wither;
        Paint.W = decay.Overgrowth;
        Dissolve = new Vector4(decay.Dissolve, decay.Bottom, decay.Top,
            Vector3.Max(Vector3.Abs(mesh.BoundsMin), Vector3.Abs(mesh.BoundsMax)).Length());
        Edge = decay.Edge;
    }
}
