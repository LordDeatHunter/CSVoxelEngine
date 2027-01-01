using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A hill on a chamber's floor at <paramref name="floorY"/>: a bell <paramref name="radius"/> across and
/// <paramref name="height"/> high, carrying a second, smaller bell (<paramref name="topRadius"/>,
/// <paramref name="topHeight"/>) offset to (<paramref name="topX"/>, <paramref name="topZ"/>) on its slope: the hill on a
/// hill. With no second bell it is a mound, a heap of rubble or a scree fan. Its outline is lobed by noise and its
/// surface steps in beds. Solid all the way down, so it is rooted in the floor.
/// </summary>
internal sealed class HillForm(ChamberBox bounds, float x, float z, float floorY, float radius, float height,
    float topX, float topZ, float topRadius, float topHeight, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var px = x1 + 0.5f;
        var pz = z1 + 0.5f;
        if (y1 + 0.5f > floorY + height + topHeight + 1.5f) return false;
        // A lobed foot: the bell's radius wanders with the noise, so no heap is a perfect round
        var lobe = 1f + 0.22f * Rough(x1, 0, z1, 4f, hash);
        var surface = floorY + height * Bell(px - x, pz - z, radius * lobe) + topHeight * Bell(px - topX, pz - topZ, topRadius * lobe);
        // Off both bells there is no hill: the beds' jitter must not lay a plate on the floor round it
        if (surface <= floorY) return false;
        // Beds: the slope steps a block at a time where the jitter says so, rather than a smooth dome
        return y1 + 0.5f < surface + 0.6f * Layer(hash, (int)MathF.Floor(surface), 2);
    }

    // (1 - t^2)^2 inside the radius, 0 past it: a smooth bell with a flat-footed edge
    private static float Bell(float dx, float dz, float r)
    {
        if (r <= 0f) return 0f;
        var t2 = (dx * dx + dz * dz) / (r * r);
        if (t2 >= 1f) return 0f;
        var k = 1f - t2;
        return k * k;
    }

    /// <summary>
    /// Places hills round the focus, each carrying a second hill on its slope: a broad swell with a knoll, or a steep
    /// mound with a crag; a big room's hills climb toward its wall.
    /// </summary>
    public static void PlaceHills(FormRoom room)
    {
        var rng = room.Rng;
        var count = Math.Clamp((int)(room.Main.Rx / 11f), 1, 4);
        var steep = rng.NextFloat() < 0.5f;
        for (var i = 0; i < count; i++)
        {
            var radius = room.Main.Rz * rng.NextFloat(0.22f, 0.4f) * (i == 0 ? 1.2f : 0.85f);
            if (!room.TryFloorSpot(radius * 0.55f, out var x, out var z)) continue;
            var span = room.SpanAt(x, z);
            var height = MathF.Min(radius * (steep ? rng.NextFloat(0.6f, 0.9f) : rng.NextFloat(0.3f, 0.5f)), span * 0.4f);
            if (height < 2f) continue;
            var angle = rng.NextFloat() * MathF.Tau;
            var offset = radius * rng.NextFloat(0.25f, 0.55f);
            var topRadius = radius * rng.NextFloat(0.3f, 0.5f);
            var topHeight = MathF.Min(topRadius * (steep ? rng.NextFloat(0.9f, 1.4f) : rng.NextFloat(0.5f, 0.9f)),
                span - height - ChamberFormConfig.MinHeadroom);
            if (topHeight < 1f) topHeight = 0f;
            room.TakeFloor(x, z, radius * 0.6f);
            room.Add(new HillForm(room.Column(x, z, radius * 1.25f + 1f), x, z, room.FloorAt(x, z) - 0.5f, radius, height,
                x + MathF.Cos(angle) * offset, z + MathF.Sin(angle) * offset, topRadius, topHeight, rng.NextULong()));
        }
    }

    /// <summary>A heap of rubble at (x, z) if the spot is free; it claims no floor, so it may lean on its neighbor.</summary>
    public static void TryHeap(FormRoom room, float x, float z, float radius, float height)
    {
        if (room.ShareAt(x, z) > 0.95f || room.NearShaft(x, z, radius + 1f) || room.OnLane(x, z, radius)) return;
        room.Add(new HillForm(room.Column(x, z, radius * 1.25f + 1f), x, z, room.FloorAt(x, z) - 0.5f, radius,
            MathF.Max(1.2f, height), 0f, 0f, 0f, 0f, room.Rng.NextULong()));
    }

    /// <summary>Scree fans at the foot of the wall, in every room, more in a bigger one.</summary>
    public static void PlaceScree(FormRoom room)
    {
        var rng = room.Rng;
        var count = Math.Max(1, (int)(room.Area / 300f));
        for (var i = 0; i < count; i++)
        {
            var (x, z) = room.Point(0.72f, 0.95f);
            var r = rng.NextFloat(1.8f, 4.5f);
            if (room.NearShaft(x, z, r + 1f) || room.OnLane(x, z, r)) continue;
            room.Add(new HillForm(room.Column(x, z, r * 1.25f + 1f), x, z, room.FloorAt(x, z) - 0.5f, r, rng.NextFloat(1.2f, 3f),
                0f, 0f, 0f, 0f, rng.NextULong()));
        }
    }
}
