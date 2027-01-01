using System.Numerics;
using System.Runtime.InteropServices;

namespace VoxelEngine.Effects.Fire;

/// <summary>
/// One vertex of the burning blocks' batch (<see cref="BlockFireGeometry"/>, drawn by <c>BlockFireRenderer</c> with
/// block-fire-vertex.glsl, which mirrors this layout): a char quad lying on a face of the block
/// (<see cref="CharMode"/>: <see cref="Uv"/> and <see cref="Layer"/> are the face's own texels, so the char follows
/// its pixels and its cutout) or a flame sheet standing off it (<see cref="FlameMode"/>: <see cref="Uv"/> runs in
/// blocks across and up the sheet).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FireVertex
{
    public const float CharMode = 0f;
    public const float FlameMode = 1f;

    /// <summary>Bytes a vertex.</summary>
    public const int Size = 13 * sizeof(float);

    public Vector3 Position;
    public Vector2 Uv;
    public float Layer;
    public float Mode;

    /// <summary>0..1, different for every cell and sheet, so neighbors flicker out of step.</summary>
    public float Seed;

    /// <summary>The renderer's clock (seconds) when the cell caught fire.</summary>
    public float Start;

    /// <summary>Seconds the cell burns in all.</summary>
    public float Duration;

    /// <summary>A flame sheet's width in blocks.</summary>
    public float Width;

    /// <summary>The height in blocks its tongues play around.</summary>
    public float Height;

    /// <summary>1 when the sheet narrows to nothing at its two ends (a flame standing free), 0 for one that runs the
    /// whole width of a face.</summary>
    public float Taper;
}
