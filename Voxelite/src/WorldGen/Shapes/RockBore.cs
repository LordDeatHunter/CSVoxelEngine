using System;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A hollow eroded into rock: a flat-floored passage with a rounded roof, from its mouth at (<see cref="StartX"/>,
/// <see cref="StartZ"/>) along the unit direction (<see cref="DirX"/>, <see cref="DirZ"/>) for <see cref="Length"/>
/// blocks, <see cref="HalfWidth"/> wide each side and <see cref="Height"/> tall over its floor at <see cref="FloorY"/>
/// (the first air cell). The mouth flares wider and taller; a <see cref="Through"/> bore flares at its far end too (a
/// tunnel you see through), any other closes in a rounded back wall (an alcove or a grotto). A lattice noise roughens
/// the walls. Its cells are the air it opens in the rock it is cut from: a solid shape in the
/// <see cref="ISolidShape"/> sense, subtracted. A pure value, every cell a function of the fields and <see cref="Hash"/>.
/// </summary>
internal readonly record struct RockBore(float StartX, float StartZ, float DirX, float DirZ, int FloorY, float Length,
    float HalfWidth, float Height, bool Through, ulong Hash) : ISolidShape
{
    /// <summary>How much wider and taller the mouth opens than the passage.</summary>
    internal const float Flare = 0.4f;

    private const float WallNoise = 0.18f;
    private const float NoiseSpacing = 3.5f;

    /// <summary>The highest cell the hollow opens.</summary>
    internal int Top => FloorY + (int)MathF.Ceiling(Height * (1f + Flare) * (1f + WallNoise));

    /// <inheritdoc />
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds
    {
        get
        {
            var w = HalfWidth * (1f + Flare) * (1f + WallNoise) + 1f;
            var endX = StartX + DirX * Length;
            var endZ = StartZ + DirZ * Length;
            return ((int)MathF.Floor(MathF.Min(StartX, endX) - w), FloorY, (int)MathF.Floor(MathF.Min(StartZ, endZ) - w),
                (int)MathF.Ceiling(MathF.Max(StartX, endX) + w), Top, (int)MathF.Ceiling(MathF.Max(StartZ, endZ) + w));
        }
    }

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        var dy = y + 0.5f - FloorY;
        if (dy < 0f) return false;
        var dx = x + 0.5f - StartX;
        var dz = z + 0.5f - StartZ;
        var along = dx * DirX + dz * DirZ;
        if (along < -HalfWidth || along > Length) return false;
        var across = dz * DirX - dx * DirZ;

        // The mouth's flare over its first few blocks (and the far mouth's on a tunnel)
        var mouthReach = HalfWidth * 2f;
        var flare = MathUtils.SmoothStep(0f, 1f, 1f - along / mouthReach);
        if (Through) flare = MathF.Max(flare, MathUtils.SmoothStep(0f, 1f, 1f - (Length - along) / mouthReach));
        var open = 1f + Flare * flare;
        // An alcove's back wall rounds in over its last half width
        var back = 1f;
        if (!Through && along > Length - HalfWidth)
        {
            var c = (along - (Length - HalfWidth)) / HalfWidth;
            back = MathF.Sqrt(MathF.Max(0f, 1f - c * c));
        }
        var rough = 1f + WallNoise * (ValueLattice.Sample(x, y, z, NoiseSpacing, (int)Hash) * 2f - 1f);
        var w = HalfWidth * open * back * rough;
        var h = Height * open * MathF.Sqrt(back) * rough;
        if (w <= 0f || h <= 0f) return false;
        var a = across / w;
        var b = dy / h;
        return a * a + b * b < 1f;
    }
}
