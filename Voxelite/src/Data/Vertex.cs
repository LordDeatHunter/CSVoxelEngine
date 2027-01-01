using System;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Data;

/// <summary>
/// The one vertex layout every textured mesh shares (chunks, LOD, drops, icons, UI, sun).
/// Textures are <c>TEXTURE_2D_ARRAY</c>s: <see cref="Layer"/> picks the slice and the UV is in
/// tile units on it, so a quad spanning W×H cells tiles its texture with UVs running 0..W and
/// 0..H and the sampler's REPEAT does the wrapping. Single-slice textures (item sprites, the
/// font, the crosshair, the sun) use layer 0 and UVs in 0..1 exactly as a plain 2D texture.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Vertex
{
    public Vector3 Position;
    public uint PackedColor;

    /// <summary>UV in texture-tile units: 0..1 across one tile, 0..W across a merged quad.
    /// Kept as floats so both integer extents up to a chunk and the font atlas's sub-texel
    /// glyph rectangles are exact.</summary>
    public Vector2 Uv;

    /// <summary>Skylight level 0..1, flood-filled from sky-exposed cells at mesh time.</summary>
    public byte Sun;

    /// <summary>Lamp light level 0..1, flood-filled from emissive blocks at mesh time.</summary>
    public byte Block;

    /// <summary>Low byte of the little-endian ushort the shaders read at attribute 5 (bytes 26-27,
    /// with <see cref="LightTint"/> the high byte). Bits 0-2: face index in
    /// <see cref="Chunk.CubeFaces"/> order, reconstructed in the vertex shader (6: a normal off the axes,
    /// <see cref="SetModelNormal"/>). Sloped fluid tops
    /// and spun pebbles snap to their dominant axis; both sit within a few degrees of one, so the
    /// sun diffuse barely moves. Bit 3: the face looks into water, which is what the fragment
    /// shader paints the caustic net onto. Bit 4: biome tint (<see cref="IsBiomeTinted"/>): the
    /// rgb carries shade * <see cref="BiomeTint"/> (chunks and the mining pop, LOD, the felled tree) or shade alone
    /// with the tint in <c>uBiomeTint</c> (break debris), and the fragment shader multiplies
    /// the texel by <see cref="BiomeTint.Gain"/>. Bit 5: leaf-wind sway (<see cref="IsSwaying"/>; chunk
    /// meshes, and so the mining pop, set it on canopy leaves and rooted plants; standalone cubes such as drops and
    /// icons stay planted), with the alpha byte then holding the sway weight
    /// (<see cref="SwayWeight"/>). Bits 6-7: the low two bits of the 10-bit block-light tint code
    /// (<see cref="BlockTint"/>).</summary>
    public byte Normal;

    /// <summary>Gives the vertex a normal off the six axes: face code 6 stores it octahedrally in the water word, so
    /// only a dry vertex or thrown fluid (<see cref="Thrown"/>) can carry one (sloped entity models, the facets of a <c>FaceCluster</c>). An axis-aligned
    /// normal keeps its plain face code. test-vertex.glsl unfolds it. The flag and tint bits stay as they are.</summary>
    internal void SetModelNormal(Vector3 normal)
    {
        var face = EncodeNormal(normal);
        var flags = Normal & ~FaceMask;
        Normal = (byte)(flags | face);
        if (normal == Chunk.CubeFaces[face].normal) return;
        SetOctahedralNormal(normal);
    }

    private void SetOctahedralNormal(Vector3 normal)
    {
        Normal = (byte)(Normal & ~FaceMask | OctahedralFace);
        var p = normal / (MathF.Abs(normal.X) + MathF.Abs(normal.Y) + MathF.Abs(normal.Z));
        if (p.Z < 0)
            (p.X, p.Y) = (MathF.CopySign(1 - MathF.Abs(p.Y), p.X), MathF.CopySign(1 - MathF.Abs(p.X), p.Y));
        WaterSurface = (ushort)(Pack(p.X) | Pack(p.Y) << 8);

        static int Pack(float x) => (int)MathF.Round((x + 1) * 127.5f);
    }

    /// <summary>High byte of the attribute-5 ushort: bits 2-9 of the 10-bit block-light tint code
    /// (<see cref="BlockTint"/>, <see cref="VoxelEngine.Effects.Lighting.LightTint"/> layout: slot A, slot B and
    /// B's weight), which the world vertex shader decodes against the light palette.</summary>
    public byte LightTint;

    /// <summary>Array-texture slice this vertex samples: the atlas tile for block geometry,
    /// 0 for every single-slice texture.</summary>
    public ushort Layer;

    /// <summary>For a submerged face (<see cref="Normal"/> bit 3): the world Y of the water
    /// surface above it, in quarter blocks offset by <see cref="WaterSurfaceOffset"/>
    /// (<see cref="EncodeWaterSurface"/>); 0 on every other non-fluid face. The caustic net fades with depth
    /// below this, so a pond above sea level measures from its own surface. Also keeps the
    /// struct at 32 bytes.
    /// <para>On a vertex with face code 6 it holds the normal (<see cref="SetModelNormal"/>), which only a dry one and thrown fluid (<see cref="Thrown"/>) have.</para>
    /// <para>On a vertex of a plant that bends (<see cref="IsRooted"/>) it holds the plant's <see cref="StemCode"/>; such a
    /// face is never submerged.</para>
    /// <para>On a fluid quad (alpha byte 254) the same ushort instead carries the flow code
    /// (<see cref="EncodeWaterFlow"/>), one per vertex, i.e. per top corner of the cell
    /// (<see cref="FluidFlow.Corner"/>); 0 means still. That is safe because the shader reads the
    /// surface meaning only on submerged faces that are not water themselves.</para></summary>
    public ushort WaterSurface;

    /// <summary>Blocks added to a world Y before <see cref="WaterSurface"/> quantizes it, so
    /// every surface down to -4096 encodes as a positive ushort. The world vertex shader
    /// mirrors this constant.</summary>
    public const int WaterSurfaceOffset = 4096;

    /// <summary>Quantization steps per block of <see cref="WaterSurface"/> (quarter blocks).
    /// The world vertex shader mirrors this constant.</summary>
    public const int WaterSurfaceStepsPerBlock = 4;

    /// <summary>Packs a world-space water surface Y into <see cref="WaterSurface"/>. Never
    /// returns 0, which is reserved for "not submerged".</summary>
    public static ushort EncodeWaterSurface(float worldY) =>
        (ushort)Math.Clamp((int)MathF.Round((worldY + WaterSurfaceOffset) * WaterSurfaceStepsPerBlock), 1, ushort.MaxValue);

    /// <summary>Inverse of <see cref="EncodeWaterSurface"/>.</summary>
    public static float DecodeWaterSurface(ushort v) => v / (float)WaterSurfaceStepsPerBlock - WaterSurfaceOffset;

    /// <summary>Quantization steps per unit of each flow component in
    /// <see cref="EncodeWaterFlow"/>. The world vertex shader mirrors this constant.</summary>
    public const int WaterFlowSteps = 63;

    private const int WaterFlowFallingBit = 1 << 14;
    private const int WaterVeilBit = 1 << 15;

    /// <summary>
    /// Packs a fluid vertex's horizontal flow (length clamped to 1: direction times strength)
    /// and the falling flag into <see cref="WaterSurface"/>: X in bits 0-6 and Z in bits 7-13 as
    /// 7-bit two's complement of <c>round(c * 63)</c>, falling in bit 14. Only (zero, not
    /// falling) packs to 0, so a still, non-falling vertex is bit-identical to every other emitter.
    /// </summary>
    public static ushort EncodeWaterFlow(Vector2 flow, bool falling)
    {
        var length = flow.Length();
        if (length > 1f)
            flow /= length;

        var qx = (int)MathF.Round(flow.X * WaterFlowSteps);
        var qz = (int)MathF.Round(flow.Y * WaterFlowSteps);
        if (qx == 0 && qz == 0 && length > 0f)
        {
            // A trickle too weak to quantize still has to read as moving, not still
            if (MathF.Abs(flow.X) >= MathF.Abs(flow.Y))
                qx = flow.X >= 0f ? 1 : -1;
            else
                qz = flow.Y >= 0f ? 1 : -1;
        }

        qx = Math.Clamp(qx, -WaterFlowSteps, WaterFlowSteps);
        qz = Math.Clamp(qz, -WaterFlowSteps, WaterFlowSteps);
        return (ushort)((qx & 0x7F) | ((qz & 0x7F) << 7) | (falling ? WaterFlowFallingBit : 0));
    }

    /// <summary>
    /// Packs a vertex of a fall that frays into spray: falling, with bit 15 set and how thin the water is, 0 whole to 1 gone,
    /// in the bits the flow takes elsewhere. The world vertex shader hands it on as a falling flag of 1 to 2.
    /// </summary>
    public static ushort EncodeWaterVeil(float thinness) =>
        (ushort)(WaterVeilBit | WaterFlowFallingBit | (int)MathF.Round(Math.Clamp(thinness, 0f, 1f) * WaterFlowSteps));

    /// <summary>Inverse of <see cref="EncodeWaterFlow"/>.</summary>
    public static (Vector2 Flow, bool Falling) DecodeWaterFlow(ushort code)
    {
        static int Signed7(int v) => v >= 64 ? v - 128 : v;
        var qx = Signed7(code & 0x7F);
        var qz = Signed7((code >> 7) & 0x7F);
        return (new Vector2(qx, qz) / WaterFlowSteps, (code & WaterFlowFallingBit) != 0);
    }

    /// <summary>Atlas geometry: a UV in tile units on <paramref name="layer"/>.</summary>
    public Vertex(Vector3 position, byte r, byte g, byte b, byte a, Vector2 uv, ushort layer,
        float sun = 1f, float block = 0f, Vector3? normal = null, float sway = 0f, bool submerged = false,
        ushort waterSurface = 0, ushort tint = 0, bool biomeTint = false)
    {
        System.Diagnostics.Debug.Assert(tint <= TintMask, "block-light tint code exceeds 10 bits");
        tint &= TintMask;
        Position = position;
        PackedColor = (uint)(r | (g << 8) | (b << 16) | (a << 24));
        Uv = uv;
        Layer = layer;
        WaterSurface = waterSurface;
        Sun = EncodeLight(sun);
        Block = EncodeLight(block);
        Normal = (byte)(EncodeNormal(normal ?? Vector3.UnitY) | (submerged ? SubmergedBit : 0)
                        | (biomeTint ? BiomeTintBit : 0)
                        | (sway >= 0.5f ? SwayBit : 0) | ((tint & 3) << 6));
        LightTint = (byte)(tint >> 2);
    }

    /// <summary>A vertex of fluid thrown up out of its surface (<c>FluidSplashMesh</c>): the fluid flag with face code 6, which
    /// no lying or falling fluid has, so its <see cref="WaterSurface"/> holds the unit <paramref name="normal"/> instead of a
    /// flow. The world shader gives it no waves and runs it like a fall. <paramref name="foam"/> (0..1, the red byte) is how
    /// far it has torn into foam.</summary>
    internal static Vertex Thrown(Vector3 position, Vector3 normal, Vector2 uv, ushort layer, float foam)
    {
        var vertex = new Vertex(position, EncodeLight(foam), 255, 255, FluidAlpha, uv, layer);
        vertex.SetOctahedralNormal(normal);
        return vertex;
    }

    /// <summary>Single-slice texture: a plain 0..1 UV on layer 0 (sprites, font, sun, UI).</summary>
    public Vertex(Vector3 position, byte r, byte g, byte b, byte a, Vector2 uv,
        float sun = 1f, float block = 0f, Vector3? normal = null, float sway = 0f, bool submerged = false)
        : this(position, r, g, b, a, uv, 0, sun, block, normal, sway, submerged)
    {
    }

    /// <summary>Atlas geometry with a packed <see cref="Rgba"/> color.</summary>
    public Vertex(Vector3 position, Rgba color, Vector2 uv, ushort layer,
        float sun = 1f, float block = 0f, Vector3? normal = null, float sway = 0f, bool submerged = false)
        : this(position, color.R, color.G, color.B, color.A, uv, layer, sun, block, normal, sway, submerged)
    {
    }

    /// <summary>Single-slice texture with a packed <see cref="Rgba"/> color.</summary>
    public Vertex(Vector3 position, Rgba color, Vector2 uv,
        float sun = 1f, float block = 0f, Vector3? normal = null, float sway = 0f, bool submerged = false)
        : this(position, color.R, color.G, color.B, color.A, uv, 0, sun, block, normal, sway, submerged)
    {
    }

    private const int FaceMask = 7;
    private const int OctahedralFace = 6;
    private const int SubmergedBit = 1 << 3;
    private const int BiomeTintBit = 1 << 4;
    private const int SwayBit = 1 << 5;
    private const int TintLowBits = 3 << 6;
    private const ushort TintMask = 0x3FF;

    /// <summary><see cref="Normal"/> bit 3: the face looks into a fluid.</summary>
    public readonly bool IsSubmerged => (Normal & SubmergedBit) != 0;

    /// <summary><see cref="Normal"/> bit 4: a biome-tinted face; the world fragment shader
    /// multiplies its texel by <see cref="BiomeTint.Gain"/>.</summary>
    public readonly bool IsBiomeTinted => (Normal & BiomeTintBit) != 0;

    /// <summary>This vertex recolored to <paramref name="r"/>/<paramref name="g"/>/
    /// <paramref name="b"/> with the biome-tint flag set, alpha unchanged: the mesher's
    /// <c>modelTint</c> path turns a sub-cell model quad's shade into shade * the palette field.</summary>
    internal Vertex WithBiomeTint(byte r, byte g, byte b)
    {
        var v = this;
        v.PackedColor = (uint)(r | (g << 8) | (b << 16)) | (PackedColor & 0xFF000000u);
        v.Normal |= BiomeTintBit;
        return v;
    }

    /// <summary>This vertex with another gray shade and light, as the constructor would pack them: the corners of one face
    /// differ in nothing else but their place.</summary>
    internal Vertex WithLight(byte shade, float sun, float block, ushort tint)
    {
        var v = this;
        v.PackedColor = (uint)(shade | (shade << 8) | (shade << 16)) | (PackedColor & 0xFF000000u);
        v.Sun = EncodeLight(sun);
        v.Block = EncodeLight(block);
        v.Normal = (byte)(Normal & ~TintLowBits | (tint & 3) << 6);
        v.LightTint = (byte)((tint & TintMask) >> 2);
        return v;
    }

    /// <summary><see cref="Normal"/> bit 5: the leaf-wave shader sways this vertex.</summary>
    public readonly bool IsSwaying => (Normal & SwayBit) != 0;

    /// <summary>The vertex belongs to a plant that stands in the ground and leans away from bodies (<c>FloraPush</c> in the
    /// vertex shaders): it sways, is not submerged and its <see cref="WaterSurface"/> holds a <see cref="StemCode"/>. A
    /// canopy leaf sways too, but a dry one has nothing there and a submerged one the flag.</summary>
    public readonly bool IsRooted => (Normal & (SwayBit | SubmergedBit)) == SwayBit && WaterSurface != 0;

    /// <summary>
    /// How far the wind moves this vertex, 0..1: on a swaying vertex (<see cref="IsSwaying"/>) the
    /// alpha byte is its sway weight (<see cref="EncodeSwayWeight"/>), 0 everywhere else. Canopy
    /// leaves carry 255 and sway uniformly; a rooted plant's vertices ease from 0 at the root to
    /// 1 at the tip. The one exception is <see cref="OpaqueFoliageAlpha"/>, which no weight encodes
    /// to: a vertex of a filled canopy face keeps that flag and sways at full weight. The world and shadow
    /// vertex shaders read it the same way and then hand the fragment stage an alpha of 1 (the
    /// opaque-foliage flag itself on such a vertex), so the weight never meets the water/foliage
    /// flags there.
    /// </summary>
    public readonly float SwayWeight => !IsSwaying ? 0f
        : PackedColor >> 24 == OpaqueFoliageAlpha ? 1f : (PackedColor >> 24) / 255f;

    /// <summary>The alpha byte that flags opaque foliage: a cutout leaf face whose texture holes the
    /// world fragment fills with the leaf color instead of discarding them (<c>lodLeaves</c> in
    /// test-fragment.glsl). Far LOD crowns carry it, and so do chunk leaves in the fast and
    /// balanced leaf styles (<see cref="VoxelEngine.Chunks.Meshing.LeafStyle"/>).</summary>
    public const byte OpaqueFoliageAlpha = 253;

    /// <summary>The alpha byte that flags a fluid.</summary>
    internal const byte FluidAlpha = 254;

    /// <summary>The alpha byte that flags a one-sided translucent face (<see cref="BlockType.OneSided"/>,
    /// ice): the world fragment discards it when seen from behind (<c>oneSided</c> in test-fragment.glsl).
    /// Such a block never sways, so the byte never meets a sway weight.</summary>
    public const byte OneSidedAlpha = 252;

    /// <summary>
    /// The alpha byte that carries a sway weight of <paramref name="weight"/> (clamped to 0..1).
    /// A weight that would round to 252..254 snaps to a full 255 (a hair at the very tip), so a
    /// swaying vertex never carries the fluid (254), opaque-foliage (<see cref="OpaqueFoliageAlpha"/>)
    /// or one-sided (<see cref="OneSidedAlpha"/>) alpha that readers check without looking at the sway bit.
    /// </summary>
    public static byte EncodeSwayWeight(float weight)
    {
        var a = (int)MathF.Round(MathUtils.Clamp01(weight) * 255f);
        return a >= OneSidedAlpha ? (byte)255 : (byte)a;
    }

    /// <summary>The 10-bit block-light tint code (<see cref="VoxelEngine.Effects.Lighting.LightTint"/>), split
    /// across <see cref="Normal"/> bits 6-7 and <see cref="LightTint"/>.</summary>
    public readonly int BlockTint => (Normal >> 6) | (LightTint << 2);

    /// <summary>The UV as stored (tests, debugging).</summary>
    public readonly Vector2 UV => Uv;

    public static readonly uint Size = (uint)Marshal.SizeOf<Vertex>();

    // Light arrives as one of 16 flood-fill levels (level/15), so a byte holds it exactly.
    private static byte EncodeLight(float v) =>
        (byte)(MathUtils.Clamp01(v) * 255f + 0.5f);

    internal static byte EncodeNormal(Vector3 n)
    {
        var ax = MathF.Abs(n.X);
        var ay = MathF.Abs(n.Y);
        var az = MathF.Abs(n.Z);
        if (ay >= ax && ay >= az) return n.Y >= 0f ? (byte)4 : (byte)5;
        if (ax >= az) return n.X >= 0f ? (byte)3 : (byte)2;
        return n.Z >= 0f ? (byte)1 : (byte)0;
    }
}
