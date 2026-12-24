using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A chunky cumulus: a main lobe and a few smaller overlapping ones, each a flattened ellipsoid, all centered at one
/// height and cut flat at <see cref="BaseY"/> (the flat underside) and at <see cref="CapY"/> (a collar's top). Every
/// lobe's center lies inside the main lobe and no lobe reaches past <see cref="Radius"/>, so the cloud is one
/// face-connected body inside its bounds, with no loose cell. Shared shape code; a pure value of its fields.
/// </summary>
internal sealed class LobedCumulus : ISolidShape
{
    private readonly float[] _x;
    private readonly float[] _z;
    private readonly float[] _r;
    private readonly float[] _rv;
    private readonly float _centerY;
    private readonly int _topY;

    private LobedCumulus(float centerX, float centerZ, float radius, int baseY, int capY, float centerY,
        float[] x, float[] z, float[] r, float[] rv)
    {
        CenterX = centerX;
        CenterZ = centerZ;
        Radius = radius;
        BaseY = baseY;
        _centerY = centerY;
        _x = x;
        _z = z;
        _r = r;
        _rv = rv;
        var top = 0f;
        foreach (var v in rv) top = MathF.Max(top, v);
        _topY = Math.Min(capY, (int)MathF.Floor(centerY + top));
        CapY = capY;
    }

    /// <summary>The column the cloud gathers round.</summary>
    internal float CenterX { get; }

    /// <inheritdoc cref="CenterX"/>
    internal float CenterZ { get; }

    /// <summary>How far from its center column the cloud can reach.</summary>
    internal float Radius { get; }

    /// <summary>The lowest cell: the flat underside.</summary>
    internal int BaseY { get; }

    /// <summary>The highest cell the cloud may hold (a collar's flat top), or more than its lobes reach.</summary>
    internal int CapY { get; }

    /// <summary>The height of the lobes' widest section: a cap under it would split the lobes apart.</summary>
    internal float WaistY => _centerY;

    /// <summary>The highest cell the cloud holds.</summary>
    internal int TopY => _topY;

    /// <summary>
    /// Grows a cloud round (<paramref name="centerX"/>, <paramref name="centerZ"/>) from <paramref name="baseY"/> up:
    /// its main lobe <paramref name="mainShare"/> of <paramref name="radius"/> wide, 3 to 6 more lobes rolled from
    /// <paramref name="hash"/>, each lobe <paramref name="flatness"/> as tall as it is wide, all cut at
    /// <paramref name="capY"/>.
    /// </summary>
    internal static LobedCumulus Grow(float centerX, float centerZ, int baseY, float radius, float mainShare,
        float flatness, int capY, ulong hash)
    {
        var count = 4 + (int)(SplitMix64.Unit(hash, 7) * 4f);
        var x = new float[count];
        var z = new float[count];
        var r = new float[count];
        var rv = new float[count];
        var main = MathF.Max(3.5f, radius * mainShare);
        x[0] = centerX;
        z[0] = centerZ;
        r[0] = main;
        rv[0] = MathF.Max(2.5f, main * flatness);
        for (var k = 1; k < count; k++)
        {
            var size = SplitMix64.Unit(hash, 8 + 3 * k);
            var lobe = MathF.Max(3f, radius * (0.3f + 0.2f * size));
            // Inside the main lobe by two cells, so the two bodies always share a face, and never past the radius
            var reach = MathF.Max(0f, MathF.Min(radius - lobe, main - 2f));
            var distance = reach * (0.45f + 0.55f * SplitMix64.Unit(hash, 9 + 3 * k));
            var angle = SplitMix64.Unit(hash, 10 + 3 * k) * MathF.Tau;
            x[k] = centerX + MathF.Cos(angle) * distance;
            z[k] = centerZ + MathF.Sin(angle) * distance;
            r[k] = lobe;
            rv[k] = MathF.Max(2.5f, lobe * flatness * (0.8f + 0.5f * size));
        }

        // The lobes' waist sits a little over the base, so the cut leaves a flat underside under rounded domes
        var centerY = baseY + 0.3f * rv[0];
        return new LobedCumulus(centerX, centerZ, radius, baseY, capY, centerY, x, z, r, rv);
    }

    /// <inheritdoc />
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds =>
        ((int)MathF.Floor(CenterX - Radius) - 1, BaseY, (int)MathF.Floor(CenterZ - Radius) - 1,
            (int)MathF.Ceiling(CenterX + Radius) + 1, TopY, (int)MathF.Ceiling(CenterZ + Radius) + 1);

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        if (y < BaseY || y > _topY) return false;
        var py = y + 0.5f - _centerY;
        for (var k = 0; k < _x.Length; k++)
        {
            var dx = (x + 0.5f - _x[k]) / _r[k];
            var dz = (z + 0.5f - _z[k]) / _r[k];
            var dy = py / _rv[k];
            if (dx * dx + dz * dz + dy * dy <= 1f) return true;
        }
        return false;
    }
}
