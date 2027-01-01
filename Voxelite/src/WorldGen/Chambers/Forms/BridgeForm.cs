using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A natural rock bridge across a chamber from one wall to the other: a deck from (<paramref name="x0"/>,
/// <paramref name="z0"/>) to (<paramref name="x1"/>, <paramref name="z1"/>), both ends buried in rock, its walk at
/// <paramref name="deckY"/> rising <paramref name="rise"/> at its middle, <paramref name="halfWidth"/> wide each side
/// (never narrower than <see cref="ChamberFormConfig.BridgeMinHalfWidth"/>), its sides wobbling with the noise. Under the
/// deck the rock is <paramref name="thickness"/> deep at the middle and thickens along an arch toward the ends, so it
/// reads as an arch of rock that held when the room opened round it. The deck runs on into the walls at both ends, so it
/// is rooted.
/// </summary>
internal sealed class BridgeForm : ChamberForm
{
    private readonly float _x0, _z0, _ux, _uz, _half, _deckY, _rise, _halfWidth, _thickness, _arch;
    private readonly ulong _hash;

    public BridgeForm(float x0, float z0, float x1, float z1, float deckY, float rise, float halfWidth, float thickness,
        float arch, ulong hash) : base(BoxOf(x0, z0, x1, z1, deckY, rise, halfWidth, thickness, arch))
    {
        var dx = x1 - x0;
        var dz = z1 - z0;
        var length = MathF.Max(1f, MathF.Sqrt(dx * dx + dz * dz));
        (_x0, _z0) = ((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
        (_ux, _uz) = (dx / length, dz / length);
        _half = length * 0.5f;
        (_deckY, _rise, _halfWidth, _thickness, _arch, _hash) =
            (deckY, rise, MathF.Max(halfWidth, ChamberFormConfig.BridgeMinHalfWidth), thickness, arch, hash);
    }

    /// <summary>The deck's height at its middle, the walk's top.</summary>
    public float DeckY => _deckY + _rise;

    private static ChamberBox BoxOf(float x0, float z0, float x1, float z1, float deckY, float rise, float halfWidth,
        float thickness, float arch)
    {
        var pad = MathF.Max(halfWidth, ChamberFormConfig.BridgeMinHalfWidth) * 1.4f + 2f;
        return new ChamberBox((int)MathF.Floor(MathF.Min(x0, x1) - pad), (int)MathF.Floor(deckY - thickness - arch) - 2,
            (int)MathF.Floor(MathF.Min(z0, z1) - pad), (int)MathF.Ceiling(MathF.Max(x0, x1) + pad),
            (int)MathF.Ceiling(deckY + rise) + 2, (int)MathF.Ceiling(MathF.Max(z0, z1) + pad));
    }

    public override bool Contains(int x, int y, int z, float siteDistance)
    {
        var dx = x + 0.5f - _x0;
        var dz = z + 0.5f - _z0;
        var u = dx * _ux + dz * _uz;
        if (MathF.Abs(u) > _half) return false;
        var v = dz * _ux - dx * _uz;
        var share = u / _half;
        var width = _halfWidth * (1f + 0.25f * Rough(x, 0, z, 5f, _hash) + 0.35f * share * share);
        if (MathF.Abs(v) > width) return false;
        var top = _deckY + _rise * (1f - share * share);
        // The underside: an arch, thin at the middle and dropping toward the walls, its edge rounded off sideways
        var arch = _arch * (1f - MathF.Sqrt(MathF.Max(0f, 1f - share * share)));
        var side = v / width;
        var bottom = top - _thickness - arch + 1.2f * side * side + 0.6f * Rough(x, y, z, 3f, _hash + 1);
        var cy = y + 0.5f;
        return cy <= top && cy >= bottom;
    }

    /// <summary>
    /// Throws one bridge across the room from wall to wall: high over the floor, or low over a sinkhole's shaft when the
    /// room has one, so it crosses the drop. Its ends must reach rock deep enough that the warp cannot pull the wall off
    /// them; a room with no such line gets none.
    /// </summary>
    public static void PlaceBridge(FormRoom room)
    {
        var rng = room.Rng;
        var main = room.Main;
        if (main.Height < 8f) return;
        var overShaft = room.Shafts.Count > 0 && rng.NextFloat() < 0.75f;
        for (var tries = 0; tries < 6; tries++)
        {
            float cx, cz, deck;
            var halfWidth = rng.NextFloat(ChamberFormConfig.BridgeMinHalfWidth, 2.8f);
            if (overShaft)
            {
                var shaft = room.Shafts[0];
                // The hole stays open on both sides of the deck
                if (shaft.Radius < halfWidth * 1.4f + 1f) halfWidth = ChamberFormConfig.BridgeMinHalfWidth;
                (cx, cz) = (shaft.X, shaft.Z);
                // Flush with the floor: a walk across the hole, not a wall across the room
                deck = room.FloorAt(cx, cz) + rng.NextFloat(0f, 1.5f);
            }
            else
            {
                (cx, cz) = room.Point(0f, 0.35f);
                deck = main.FloorY + main.Height * rng.NextFloat(0.3f, 0.55f);
            }
            var yaw = rng.NextFloat() * MathF.Tau;
            var (sin, cos) = MathF.SinCos(yaw);
            var margin = ChamberConfig.WarpAcross + ChamberConfig.DetailAmplitude + 2f;
            if (!TryEnd(room, cx, cz, cos, sin, deck, margin, out var a) || !TryEnd(room, cx, cz, -cos, -sin, deck, margin, out var b))
                continue;
            var length = a + b;
            if (length < 10f) continue;
            var x0 = cx - cos * b;
            var z0 = cz - sin * b;
            var x1 = cx + cos * a;
            var z1 = cz + sin * a;
            var thickness = rng.NextFloat(1.5f, 2.8f);
            var rise = rng.NextFloat(0f, MathF.Min(2.5f, length * 0.05f));
            var arch = MathF.Min(length * rng.NextFloat(0.25f, 0.45f), deck - main.FloorY - thickness);
            room.Add(new BridgeForm(x0, z0, x1, z1, deck, rise, halfWidth, thickness, MathF.Max(arch, 0f), rng.NextULong()));
            return;
        }
    }

    // How far along the heading from (x, z) the deck first lies buried by the margin, or false if it never does in reach
    private static bool TryEnd(FormRoom room, float x, float z, float cos, float sin, float deck, float margin, out float distance)
    {
        var limit = room.Main.Rx * 2.4f;
        for (distance = 2f; distance < limit; distance += 1f)
            if (room.Buried(x + cos * distance, deck, z + sin * distance, margin))
                return true;
        return false;
    }
}
