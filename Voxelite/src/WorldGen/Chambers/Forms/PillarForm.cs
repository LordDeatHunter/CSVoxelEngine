using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A stone pillar grown through a chamber from floor to roof (<see cref="PillarSpec"/>): waisted, its foot and head
/// swelling in long trumpet flares with an apron where they meet the rock, so it reads as grown and not set in place.
/// Its outline is roughened by 3D noise and bedded every couple of blocks; it may be fluted, twisted, leaning or split
/// into twin stems that merge in the flares. A broken one keeps a ragged stump and a ragged tooth. Its axis runs on
/// straight down through the floor and up through the roof, so it is rooted both ways.
/// </summary>
internal sealed class PillarForm : ChamberForm
{
    private readonly PillarSpec _s;
    private readonly float _span, _footLength, _headLength, _cap, _phase, _twinYaw;

    public PillarForm(ChamberBox bounds, in PillarSpec spec) : base(bounds)
    {
        _s = spec;
        _span = spec.RoofY - spec.FloorY;
        _footLength = MathF.Max(2f, _span * 0.2f);
        _headLength = MathF.Max(2f, _span * 0.16f);
        _cap = Reach(spec);
        _phase = SplitMix64.Unit(spec.Hash, 1) * MathF.Tau;
        _twinYaw = SplitMix64.Unit(spec.Hash, 2) * MathF.Tau;
    }

    public PillarSpec Spec => _s;

    /// <summary>The farthest any of its cells lies from its axis.</summary>
    public static float Reach(in PillarSpec s) =>
        s.Waist * (2.1f + MathF.Max(s.FootFlare, s.HeadFlare) + MathF.Min(s.FootFlare, s.HeadFlare) * 0.5f + s.TwinSpread)
        * (1f + ChamberFormConfig.PillarRoughness) + 1.5f;

    public override bool Contains(int x, int y, int z, float siteDistance)
    {
        var cy = y + 0.5f;
        var h = cy - _s.FloorY;
        var hc = Math.Clamp(h, 0f, _span);
        var dx = x + 0.5f - _s.X - _s.LeanX * hc;
        var dz = z + 0.5f - _s.Z - _s.LeanZ * hc;
        var d2 = dx * dx + dz * dz;
        if (d2 >= _cap * _cap) return false;

        var r = Profile(h);
        float distance;
        if (_s.TwinSpread > 0f)
        {
            // Two stems wound round the axis, merging where the flares swell past their spread
            var (sin, cos) = MathF.SinCos(_twinYaw + _s.Twist * hc);
            var spread = _s.TwinSpread * _s.Waist;
            var ox = cos * spread;
            var oz = sin * spread;
            var a = MathF.Sqrt((dx - ox) * (dx - ox) + (dz - oz) * (dz - oz));
            var b = MathF.Sqrt((dx + ox) * (dx + ox) + (dz + oz) * (dz + oz));
            distance = SmoothMin(a, b, _s.Waist * 0.9f) - (r - _s.Waist * 0.3f);
        }
        else
        {
            distance = MathF.Sqrt(d2) - r;
        }
        if (_s.Flutes > 0 && d2 > 1e-4f)
        {
            // Grooves running down, turning with the twist and meandering a little, shallower in the flares
            var theta = MathF.Atan2(dz, dx) - _s.Twist * hc + _phase;
            var depth = _s.FluteDepth * _s.Waist * MathF.Min(1f, _s.Waist * 1.6f / r);
            distance += depth * (0.5f + 0.5f * MathF.Cos(_s.Flutes * theta));
        }
        // The outline noise only matters near the surface: skip it where the cell is surely in or out
        var band = r * ChamberFormConfig.PillarRoughness + 0.6f;
        if (distance > band) return false;
        if (distance > -band)
            distance -= r * ChamberFormConfig.PillarRoughness * Rough(x, y * 2, z, 5f, _s.Hash) + 0.35f * Layer(_s.Hash, y, 2);
        if (distance >= 0f) return false;
        if (!_s.Broken) return true;

        // A snapped end: the break line wanders round the shaft, higher on one side than the other
        var angle = MathF.Atan2(dz, dx);
        var jag = 1.4f * MathF.Sin(2f * angle + _phase) + 0.9f * MathF.Sin(5f * angle - _phase * 1.7f)
                  + 1.2f * Rough(x, 0, z, 3f, _s.Hash + 7);
        return cy < _s.StumpTop + jag || cy > _s.ToothBottom - jag * 0.8f;
    }

    // The radius at height h over the floor: the waist, the two flares and the aprons where they meet the rock
    private float Profile(float h)
    {
        var foot = MathF.Max(h, 0f);
        var head = MathF.Max(_span - h, 0f);
        return _s.Waist * (1f + _s.FootFlare * MathF.Exp(-foot / _footLength) + _s.HeadFlare * MathF.Exp(-head / _headLength)
                           + 0.45f * MathF.Exp(-foot / 1.4f) + 0.3f * MathF.Exp(-head / 1.4f));
    }

    /// <summary>
    /// Places a hall of pillars round the room's focus: a row (two in a big room, a nave with depth behind depth), a
    /// ring, a tight group of one great pillar and its satellites, or a loose scatter. The hall shares a style (fluted,
    /// twisted, leaning, twin-stemmed) with each pillar varying it; a broken hall snaps most of its pillars and drops
    /// rubble at their feet.
    /// </summary>
    public static void PlaceHall(FormRoom room, bool broken)
    {
        var rng = room.Rng;
        var style = new HallStyle(
            rng.NextFloat(ChamberFormConfig.PillarMinWaistShare, ChamberFormConfig.PillarMaxWaistShare),
            rng.NextFloat() < 0.45f, rng.NextFloat() < 0.3f ? rng.NextFloat(0.03f, 0.09f) * (rng.NextFloat() < 0.5f ? -1f : 1f) : 0f,
            rng.NextFloat() < 0.3f, rng.NextFloat() < 0.22f, broken ? rng.NextFloat(0.6f, 0.95f) : rng.NextFloat() < 0.25f ? 0.2f : 0f);
        var layout = room.Main.Rx < 12f ? 3 : rng.NextInt(4);
        var (fx, fz, _) = room.Focus;
        switch (layout)
        {
            case 0:
            {
                // A row across the room through the focus, a second one beside it in a big room
                var yaw = rng.NextFloat() * MathF.Tau;
                var (sin, cos) = MathF.SinCos(yaw);
                var rows = room.Main.Rz >= 20f && rng.NextFloat() < 0.6f ? 2 : 1;
                var aisle = rng.NextFloat(5f, 9f) + room.Main.Rz * 0.12f;
                for (var row = 0; row < rows; row++)
                {
                    var off = rows == 1 ? 0f : (row - 0.5f) * aisle * 2f;
                    var t = -room.Main.Rx * 0.9f;
                    while (t < room.Main.Rx * 0.9f)
                    {
                        var x = fx + cos * t - sin * off + rng.NextFloat(-1f, 1f);
                        var z = fz + sin * t + cos * off + rng.NextFloat(-1f, 1f);
                        var placed = TryPillar(room, style, x, z, 1f);
                        t += (placed > 0f ? placed * 2f : 3f) + rng.NextFloat(3f, 7f);
                    }
                }
                break;
            }
            case 1:
            {
                // A ring round the focus, its pillars evenly spaced
                var radius = room.Main.Rz * rng.NextFloat(0.3f, 0.55f);
                var count = Math.Clamp((int)(MathF.Tau * radius / rng.NextFloat(9f, 15f)), 3, 9);
                var start = rng.NextFloat() * MathF.Tau;
                for (var i = 0; i < count; i++)
                {
                    var a = start + i * MathF.Tau / count;
                    TryPillar(room, style, fx + MathF.Cos(a) * radius, fz + MathF.Sin(a) * radius, 1f);
                }
                break;
            }
            case 2:
            {
                // One great pillar and a few lesser ones crowding round it
                TryPillar(room, style, fx, fz, 1.5f);
                var count = rng.NextInt(2, 5);
                for (var i = 0; i < count; i++)
                {
                    var (x, z) = room.NearFocus();
                    TryPillar(room, style, x, z, rng.NextFloat(0.45f, 0.8f));
                }
                break;
            }
            default:
            {
                var count = room.Count(0.6f, 3);
                for (var i = 0; i < 40; i++)
                {
                    var (x, z) = room.Point(0f, 0.8f);
                    if (TryPillar(room, style, x, z, rng.NextFloat(0.6f, 1.2f)) > 0f && --count == 0) break;
                }
                break;
            }
        }
    }

    // A hall's shared look: waist share of the span, fluted, the twist, leaning, twin-stemmed, the share snapped
    private readonly record struct HallStyle(float WaistShare, bool Fluted, float Twist, bool Leaning, bool Twin, float BrokenShare);

    // Places one pillar of the hall at (x, z), scaled; returns its footprint, or 0 if the spot was not free
    private static float TryPillar(FormRoom room, in HallStyle style, float x, float z, float scale)
    {
        var rng = room.Rng;
        var floor = room.FloorAt(x, z) - 1f;
        var roof = room.RoofAt(x, z) + 1f;
        var span = roof - floor;
        if (span < 7f) return 0f;
        var waist = Math.Clamp(span * style.WaistShare * scale * rng.NextFloat(0.8f, 1.2f),
            ChamberFormConfig.PillarMinWaist, ChamberFormConfig.PillarMaxWaist);
        var twin = style.Twin && waist >= 2.5f && rng.NextFloat() < 0.75f;
        var lean = style.Leaning ? rng.NextFloat(0.04f, ChamberFormConfig.PillarMaxLean) : rng.NextFloat(0f, 0.03f);
        var leanYaw = rng.NextFloat() * MathF.Tau;
        var flutes = style.Fluted ? rng.NextInt(6, 13) : rng.NextFloat() < 0.15f ? rng.NextInt(4, 8) : 0;
        var snapped = rng.NextFloat() < style.BrokenShare;
        var stump = snapped ? floor + 1f + span * rng.NextFloat(0.12f, 0.42f) : float.MaxValue;
        var tooth = snapped ? roof - span * rng.NextFloat(0.1f, 0.35f) : float.MinValue;
        if (snapped && tooth - stump < 5f) tooth = stump + 5f;
        var spec = new PillarSpec(x, z, floor, roof, twin ? waist * 0.8f : waist,
            rng.NextFloat(ChamberFormConfig.PillarMinFlare, ChamberFormConfig.PillarMaxFlare),
            rng.NextFloat(ChamberFormConfig.PillarMinFlare, ChamberFormConfig.PillarMaxFlare) * 0.9f,
            MathF.Cos(leanYaw) * lean, MathF.Sin(leanYaw) * lean, flutes, flutes > 0 ? rng.NextFloat(0.18f, 0.32f) : 0f,
            style.Twist * rng.NextFloat(0.7f, 1.3f), twin ? rng.NextFloat(0.55f, 0.85f) : 0f, stump, tooth, rng.NextULong());
        var foot = spec.Footprint + spec.TwinSpread * spec.Waist;
        // A crowded spot takes a slimmer pillar before it takes none
        while (!room.FloorFree(x, z, foot, 0.94f, 2f, ChamberFormConfig.PillarOpenLaneShare))
        {
            if (spec.Waist * 0.75f < ChamberFormConfig.PillarMinWaist) return 0f;
            spec = spec with { Waist = spec.Waist * 0.75f };
            foot = spec.Footprint + spec.TwinSpread * spec.Waist;
        }
        room.TakeFloor(x, z, foot);
        var reach = Reach(spec) + lean * span;
        room.Add(new PillarForm(room.Column(x + spec.LeanX * span * 0.5f, z + spec.LeanZ * span * 0.5f, reach), spec));

        // Rubble at a snapped pillar's foot: the fallen drum, broken into a heap
        if (snapped && rng.NextFloat() < 0.6f)
        {
            var a = rng.NextFloat() * MathF.Tau;
            var r = foot + rng.NextFloat(0.5f, 2.5f);
            HillForm.TryHeap(room, x + MathF.Cos(a) * r, z + MathF.Sin(a) * r, waist * rng.NextFloat(0.7f, 1.2f),
                waist * rng.NextFloat(0.6f, 1.1f));
        }
        return foot;
    }
}
