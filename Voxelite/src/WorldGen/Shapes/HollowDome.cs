using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A hollow hill: a dome of <see cref="Radius"/> rising <see cref="Height"/> over its floor at <see cref="FloorY"/>, its
/// rock <see cref="Shell"/> thick round a hall, open to the sky through a round oculus of <see cref="SkylightRadius"/>
/// at its crown and to the land through one doorway (<see cref="DoorHalfWidth"/> wide each side and
/// <see cref="DoorHeight"/> tall, cut out along <see cref="DoorYaw"/>). Under the floor a skirt
/// <see cref="Skirt"/> deep fills the footprint, so the hall's floor is level on uneven ground. The outline rolls a
/// two- and three-lobed bulge of up to <see cref="LobeAmplitude"/> per <see cref="LayerBlocks"/> of height, so the
/// hill is never a perfect bowl. Shared shape code; a pure value, every cell a function of the fields.
/// </summary>
internal readonly record struct HollowDome(float CenterX, int FloorY, float CenterZ, float Radius, float Height,
    float Shell, float SkylightRadius, float DoorYaw, float DoorHalfWidth, int DoorHeight, int Skirt, ulong Hash)
    : ISolidShape
{
    /// <summary>The height of the stepped layers whose lobes differ.</summary>
    internal const int LayerBlocks = 3;

    /// <summary>The largest share a lobe widens the outline by.</summary>
    internal const float LobeAmplitude = 0.12f;

    /// <summary>The highest solid y.</summary>
    internal int Top => FloorY + (int)MathF.Floor(Height);

    /// <inheritdoc />
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds
    {
        get
        {
            var r = Radius * (1f + LobeAmplitude) + 1f;
            return ((int)MathF.Floor(CenterX - r), FloorY - Skirt, (int)MathF.Floor(CenterZ - r),
                (int)MathF.Ceiling(CenterX + r), Top, (int)MathF.Ceiling(CenterZ + r));
        }
    }

    /// <summary>Whether the cell (x, y, z) lies in the hall's air (inside the shell, the oculus or the doorway).</summary>
    internal bool InHall(int x, int y, int z)
    {
        var dy = y + 0.5f - FloorY;
        if (dy < 0f) return false;
        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var d2 = dx * dx + dz * dz;
        var inner = Radius - Shell;
        var innerHeight = Height - Shell;
        if (d2 / (inner * inner) + dy * dy / (innerHeight * innerHeight) < 1f) return true;
        if (d2 < SkylightRadius * SkylightRadius) return true;
        if (y - FloorY >= DoorHeight) return false;
        var (sin, cos) = MathF.SinCos(DoorYaw);
        var along = dx * cos + dz * sin;
        var across = MathF.Abs(dz * cos - dx * sin);
        return along > 0f && across <= DoorHalfWidth;
    }

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        var dy = y + 0.5f - FloorY;
        if (dy > Height || y < FloorY - Skirt) return false;
        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var d2 = dx * dx + dz * dz;
        var reach = Radius * (1f + LobeAmplitude);
        if (d2 >= reach * reach) return false;
        var up = MathF.Max(dy, 0f) / Height;
        var r = Radius * Lobe(dx, dz, d2, y) * MathF.Sqrt(MathF.Max(0f, 1f - up * up));
        if (d2 >= r * r) return false;
        return !InHall(x, y, z);
    }

    // The outline's radius factor in direction (dx, dz) at height y: a two- and three-lobed bulge rolled per layer
    private float Lobe(float dx, float dz, float d2, int y)
    {
        if (d2 < 1e-6f) return 1f;
        var len = MathF.Sqrt(d2);
        var cos1 = dx / len;
        var sin1 = dz / len;
        var cos2 = cos1 * cos1 - sin1 * sin1;
        var sin2 = 2f * cos1 * sin1;
        var cos3 = cos1 * (4f * cos1 * cos1 - 3f);
        var sin3 = sin1 * (3f - 4f * sin1 * sin1);
        var layer = (int)MathF.Floor((float)(y - FloorY) / LayerBlocks);
        var h = Hash + (ulong)(uint)layer * 0x9E3779B97F4A7C15UL;
        return 1f + LobeAmplitude * 0.35f * ((SplitMix64.Unit(h, 0) * 2f - 1f) * cos2
                                             + (SplitMix64.Unit(h, 1) * 2f - 1f) * sin2
                                             + (SplitMix64.Unit(h, 2) * 2f - 1f) * cos3
                                             + (SplitMix64.Unit(h, 3) * 2f - 1f) * sin3);
    }
}
