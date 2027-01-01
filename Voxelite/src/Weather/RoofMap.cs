using System;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Weather;

/// <summary>
/// Where falling weather stops around the eye, GL-free: for each column of a square of <see cref="Size"/> columns
/// centered on the eye, the y just over the highest cell between the top and the bottom of the precipitation box that
/// stops rain (<see cref="Rebuild"/>, the caller's rule: solid, fluid or leaves), or the box's bottom where nothing
/// does. The precipitation pass reads it as a texture and draws no drop under it, so nothing falls through a roof, a
/// canopy or into a cave.
/// </summary>
public sealed class RoofMap(int radius)
{
    /// <summary>Columns per side.</summary>
    public int Size { get; } = radius * 2;

    /// <summary>The lowest y a drop may fall to at each column, row-major by z then x (the texture's layout).</summary>
    public float[] Floors { get; } = new float[radius * radius * 4];

    /// <summary>World x and z of column (0, 0).</summary>
    public int OriginX { get; private set; }
    public int OriginZ { get; private set; }

    /// <summary>What a falling drop stops on: anything solid, any fluid and leaves (the drawn drops' cover and
    /// <see cref="RainRipples"/>' landings alike).</summary>
    public static bool StopsRain(ushort id) =>
        id != 0 && (BlockType.IsSolid(id) || BlockType.IsFluid(id) || TreeGenerator.IsLeaf(id));

    /// <summary>
    /// Rescans every column around (<paramref name="eyeX"/>, <paramref name="eyeZ"/>) from <paramref name="topY"/>
    /// down to <paramref name="bottomY"/>: the floor is one over the first cell <paramref name="stopsRain"/> holds,
    /// or <paramref name="bottomY"/> when none does.
    /// </summary>
    public void Rebuild(int eyeX, int eyeZ, int topY, int bottomY, Func<int, int, int, bool> stopsRain)
    {
        OriginX = eyeX - radius;
        OriginZ = eyeZ - radius;
        for (var dz = 0; dz < Size; dz++)
        for (var dx = 0; dx < Size; dx++)
        {
            var floor = (float)bottomY;
            for (var y = topY; y >= bottomY; y--)
            {
                if (!stopsRain(OriginX + dx, y, OriginZ + dz)) continue;
                floor = y + 1;
                break;
            }
            Floors[dz * Size + dx] = floor;
        }
    }
}
