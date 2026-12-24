using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Chambers.Forms;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// Places one chamber's landforms on its main dome's floor, theme by theme, from the layout's random stream. Every form
/// is sized to the room (a pillar spans floor to roof where it stands, a bridge crosses at a share of the height, a
/// spire stays under the roof), and a rooted form's box is clipped to the chamber's, since it is kept solid only there.
/// </summary>
internal sealed class ChamberFurnisher(ChamberDome main, ChamberBox box, SplitMix64 rng, List<ChamberForm> forms,
    List<ChamberShaft> shafts, List<ChamberDome> domes)
{
    private float Area => MathF.PI * main.Rx * main.Rz;

    private int Count(float density, int min) =>
        Math.Clamp((int)(Area / ChamberConfig.FormArea * density), min, ChamberConfig.MaxFormsPerTheme);

    /// <summary>Places the forms of one theme.</summary>
    public void Place(ChamberTheme theme)
    {
        switch (theme)
        {
            case ChamberTheme.PillarHall: Pillars(broken: false); break;
            case ChamberTheme.BrokenPillars: Pillars(broken: true); break;
            case ChamberTheme.NaturalArches: Arches(); break;
            case ChamberTheme.RockBridge: Bridge(); break;
            case ChamberTheme.TableRocks: TableRocks(); break;
            case ChamberTheme.DoubleHills: Hills(); break;
            case ChamberTheme.SpireField: Spires(); break;
            case ChamberTheme.Terraces: Terraces(); break;
            case ChamberTheme.Curtains: Curtains(); break;
            case ChamberTheme.Sinkhole: Sinkhole(); break;
            case ChamberTheme.HeldSlab: HeldSlabs(); break;
            case ChamberTheme.RingLedge: Ledges(); break;
            case ChamberTheme.RockStacks: Stacks(); break;
        }
    }

    /// <summary>Scree heaps at the foot of the wall, in every room.</summary>
    public void Scree()
    {
        var count = Math.Max(1, (int)(Area / 260f));
        for (var i = 0; i < count; i++)
        {
            var (x, z) = Point(0.6f, 0.9f);
            var r = rng.NextFloat(1.5f, 3.5f);
            AddRooted(new HillForm(Rooted(x, z, r * 1.2f + 1f), x, z, main.FloorAt(x, z) - 0.5f, r, rng.NextFloat(1f, 2.6f),
                0f, 0f, 0f, 0f, rng.NextULong()));
        }
    }

    // A point on the main dome's floor between two shares of its radius, at a random angle
    private (float X, float Z) Point(float inner, float outer)
    {
        var angle = rng.NextFloat() * MathF.Tau;
        var r = MathF.Sqrt(rng.NextFloat(inner * inner, outer * outer));
        var u = MathF.Cos(angle) * r * main.Rx;
        var v = MathF.Sin(angle) * r * main.Rz;
        return (main.X + u * main.Cos - v * main.Sin, main.Z + u * main.Sin + v * main.Cos);
    }

    // The main dome's roof over (x, z), its lean ignored: the height a pillar or a curtain spans to
    private float RoofAt(float x, float z)
    {
        var dx = x - main.X;
        var dz = z - main.Z;
        var u = (dx * main.Cos + dz * main.Sin) / main.Rx;
        var v = (dz * main.Cos - dx * main.Sin) / main.Rz;
        return main.FloorY + main.Height * MathF.Sqrt(MathF.Max(0f, 1f - u * u - v * v));
    }

    // A rooted form's box: its own footprint, the chamber's height
    private ChamberBox Rooted(float x, float z, float radius) => new(
        (int)MathF.Floor(x - radius), box.MinY, (int)MathF.Floor(z - radius),
        (int)MathF.Ceiling(x + radius), box.MaxY, (int)MathF.Ceiling(z + radius));

    private void AddRooted(ChamberForm form)
    {
        if (form.Bounds.Intersects(box)) forms.Add(form);
    }

    // Rows, rings or loose groups of waisted pillars; broken ones snap into a stump and a tooth
    private void Pillars(bool broken)
    {
        var count = Count(0.55f, 2);
        var layout = rng.NextInt(3);
        var scale = MathF.Min(1f, main.Rx / 22f);
        var lineYaw = rng.NextFloat() * MathF.Tau;
        var ring = rng.NextFloat(0.4f, 0.6f);
        for (var i = 0; i < count; i++)
        {
            float x, z;
            if (layout == 0)
            {
                // A row across the room, its pillars spread evenly with a little jitter
                var t = count == 1 ? 0f : (i / (float)(count - 1) - 0.5f) * 1.3f;
                var u = t * main.Rx + rng.NextFloat(-1.5f, 1.5f);
                var v = rng.NextFloat(-1.5f, 1.5f);
                var (s, c) = MathF.SinCos(lineYaw);
                x = main.X + u * c - v * s;
                z = main.Z + u * s + v * c;
            }
            else if (layout == 1)
            {
                var a = lineYaw + i * MathF.Tau / count;
                x = main.X + MathF.Cos(a) * main.Rx * ring;
                z = main.Z + MathF.Sin(a) * main.Rz * ring;
            }
            else
            {
                (x, z) = Point(0f, 0.7f);
            }
            AddPillar(x, z, scale, broken && rng.NextFloat() < 0.75f);
        }
    }

    private void AddPillar(float x, float z, float scale, bool broken)
    {
        var floor = main.FloorAt(x, z) - 1f;
        var roof = RoofAt(x, z);
        var span = roof - floor;
        if (span < 5f) return;
        var waist = MathF.Max(ChamberConfig.PillarMinWaist,
            MathUtils.Lerp(ChamberConfig.PillarMinWaist, ChamberConfig.PillarMaxWaist, rng.NextFloat()) * scale);
        waist = MathF.Min(waist, span * 0.3f);
        var flare = rng.NextFloat(ChamberConfig.PillarMinFlare, ChamberConfig.PillarMaxFlare);
        var leaning = rng.NextFloat() < 0.3f;
        var leanYaw = rng.NextFloat() * MathF.Tau;
        var lean = leaning ? rng.NextFloat(0.05f, ChamberConfig.PillarMaxLean) : 0f;
        var fluted = rng.NextFloat() < 0.4f;
        var flutes = fluted ? rng.NextInt(5, 11) : 0;
        var stump = broken ? floor + span * rng.NextFloat(0.15f, 0.4f) : float.MaxValue;
        var tooth = broken ? roof - span * rng.NextFloat(0.12f, 0.3f) : float.MinValue;
        var form = new PillarForm(Rooted(x, z, 0f), x, z, floor, roof, waist, flare, MathF.Cos(leanYaw) * lean,
            MathF.Sin(leanYaw) * lean, flutes, fluted ? rng.NextFloat(0.07f, 0.14f) : 0f, stump, tooth, rng.NextULong());
        var reach = form.MaxRadius + lean * (box.MaxY - box.MinY);
        AddRooted(new PillarForm(Rooted(x, z, reach), x, z, floor, roof, waist, flare, MathF.Cos(leanYaw) * lean,
            MathF.Sin(leanYaw) * lean, flutes, fluted ? form.FluteDepth : 0f, stump, tooth, rng.NextULong()));
    }

    // Natural arches standing on the floor: the surface's arch rib, sized to the room
    private void Arches()
    {
        var count = Math.Clamp((int)(main.Rx / 14f), 1, 3);
        for (var i = 0; i < count; i++)
        {
            var (x, z) = Point(0f, 0.45f);
            var halfSpan = MathF.Max(4f, main.Rx * rng.NextFloat(0.25f, 0.45f));
            var roof = RoofAt(x, z);
            var floor = (int)MathF.Floor(main.FloorAt(x, z));
            var rise = MathF.Min((roof - floor) * rng.NextFloat(0.4f, 0.65f), roof - floor - 4f);
            if (rise < 4f) continue;
            var yaw = rng.NextFloat() * MathF.Tau;
            var crown = rng.NextFloat(1.2f, 2.4f);
            var rib = new ArchRib(x, z, MathF.Cos(yaw), MathF.Sin(yaw), floor, halfSpan, rise, crown * 1.5f, crown,
                rng.NextFloat(1.8f, 3f), rng.NextFloat(1.4f, 2.6f), rng.NextFloat(-0.2f, 0.2f), rng.NextULong());
            var b = rib.Bounds;
            AddRooted(new ShapeForm<ArchRib>(new ChamberBox(b.MinX, box.MinY, b.MinZ, b.MaxX, Math.Min(b.MaxY, box.MaxY), b.MaxZ), rib));
        }
    }

    // One bridge across the room, buttressed into its walls
    private void Bridge()
    {
        if (main.Height < 9f) return;
        var yaw = rng.NextFloat() * MathF.Tau;
        var (x, z) = Point(0f, 0.2f);
        var deck = main.FloorY + main.Height * rng.NextFloat(0.35f, 0.6f);
        var span = MathF.Max(main.Rx, main.Rz);
        var halfWidth = rng.NextFloat(1.6f, 3f);
        var reach = span * 1.5f;
        var bounds = new ChamberBox((int)MathF.Floor(x - reach), (int)MathF.Floor(deck - span * 0.5f) - 4,
            (int)MathF.Floor(z - reach), (int)MathF.Ceiling(x + reach), (int)MathF.Ceiling(deck) + 5, (int)MathF.Ceiling(z + reach));
        AddRooted(new BridgeForm(bounds, x, z, MathF.Cos(yaw), MathF.Sin(yaw), deck, rng.NextFloat(2f, 3.5f), halfWidth, span,
            rng.NextFloat(0.5f, 2.5f), rng.NextULong()));
    }

    private void TableRocks()
    {
        var count = Count(0.35f, 1);
        for (var i = 0; i < count; i++)
        {
            var (x, z) = Point(0f, 0.7f);
            var floor = main.FloorAt(x, z) - 1f;
            var roof = RoofAt(x, z);
            var top = floor + MathF.Min((roof - floor) * 0.55f, rng.NextFloat(4f, 10f));
            if (top - floor < 3.5f) continue;
            var cap = MathF.Min(rng.NextFloat(3f, 7f), main.Rz * 0.35f);
            AddRooted(new TableRockForm(Rooted(x, z, cap * 1.3f + 1f), x, z, floor, top, rng.NextFloat(1.1f, 2.1f), cap,
                rng.NextFloat(1.8f, 3f), rng.NextULong()));
        }
    }

    private void Hills()
    {
        var count = Math.Clamp((int)(main.Rx / 10f), 1, 3);
        for (var i = 0; i < count; i++)
        {
            var (x, z) = Point(0f, 0.6f);
            var radius = main.Rz * rng.NextFloat(0.28f, 0.45f);
            var height = MathF.Min(rng.NextFloat(3f, 9f), main.Height * 0.35f);
            var angle = rng.NextFloat() * MathF.Tau;
            var offset = radius * rng.NextFloat(0.3f, 0.6f);
            var topRadius = radius * rng.NextFloat(0.35f, 0.55f);
            AddRooted(new HillForm(Rooted(x, z, radius + 1f), x, z, main.FloorAt(x, z) - 0.5f, radius, height,
                x + MathF.Cos(angle) * offset, z + MathF.Sin(angle) * offset, topRadius,
                MathF.Min(rng.NextFloat(2f, 5f), main.Height * 0.25f), rng.NextULong()));
        }
    }

    private void Spires()
    {
        var count = Count(1.4f, 3);
        for (var i = 0; i < count; i++)
        {
            var (x, z) = Point(0f, 0.8f);
            var floor = main.FloorAt(x, z) - 0.5f;
            var roof = RoofAt(x, z);
            var span = roof - floor;
            if (span < 5f) continue;
            var hanging = rng.NextFloat() < 0.3f;
            var radius = rng.NextFloat(1f, 3f);
            var height = hanging ? span * rng.NextFloat(0.2f, 0.5f) : MathF.Min(rng.NextFloat(4f, 16f), span * 0.8f);
            var leanYaw = rng.NextFloat() * MathF.Tau;
            var lean = rng.NextFloat(0f, 0.12f);
            AddRooted(new SpireForm(Rooted(x, z, radius * 1.7f + lean * height + 1f), x, z, hanging ? roof + 0.5f : floor,
                radius, height, hanging, MathF.Cos(leanYaw) * lean, MathF.Sin(leanYaw) * lean, rng.NextULong()));
        }
    }

    private void Terraces()
    {
        var yaw = rng.NextFloat() * MathF.Tau;
        var steps = rng.NextInt(2, 5);
        var stepHeight = MathF.Min(rng.NextFloat(1f, 3f), main.Height * 0.4f / steps);
        if (stepHeight < 1f) return;
        var span = MathF.Max(main.Rx, main.Rz);
        AddRooted(new TerraceForm(Rooted(main.X, main.Z, span + 2f), main.X, main.Z, main.FloorY - 0.5f, MathF.Cos(yaw),
            MathF.Sin(yaw), span, rng.NextFloat(-0.1f, 0.3f), stepHeight, steps, rng.NextULong()));
    }

    private void Curtains()
    {
        var count = Math.Clamp((int)(main.Rx / 6f), 2, 5);
        for (var i = 0; i < count; i++)
        {
            var (x, z) = Point(0.1f, 0.7f);
            var roof = RoofAt(x, z) + 0.5f;
            var span = roof - main.FloorAt(x, z);
            if (span < 6f) continue;
            var yaw = rng.NextFloat() * MathF.Tau;
            var half = main.Rz * rng.NextFloat(0.2f, 0.45f);
            AddRooted(new CurtainForm(Rooted(x, z, half + 3f), x, z, MathF.Cos(yaw), MathF.Sin(yaw), half, roof,
                span * rng.NextFloat(0.3f, 0.55f), rng.NextFloat(0.6f, 1.1f), rng.NextULong()));
        }
    }

    // A hole in the floor to a smaller room below, kept over the barrier
    private void Sinkhole()
    {
        var (x, z) = Point(0f, 0.4f);
        var top = main.FloorAt(x, z) + 1f;
        var depth = rng.NextFloat(10f, 24f);
        var radius = rng.NextFloat(5f, 9f);
        var floor = MathF.Floor(top - depth);
        if (floor - ChamberConfig.MaxScree - 2f <= WorldGenerationConfig.BarrierTopY + ChamberConfig.BarrierMargin) return;
        var height = rng.NextFloat(4f, 7f);
        var yaw = rng.NextFloat() * MathF.Tau;
        domes.Add(new ChamberDome(x, floor, z, radius, radius * rng.NextFloat(0.7f, 1f), height, MathF.Cos(yaw), MathF.Sin(yaw),
            0f, 0f, 0f, 0f, rng.NextFloat(0.5f, 2f)));
        var driftYaw = rng.NextFloat() * MathF.Tau;
        var drift = rng.NextFloat(0f, 0.12f);
        shafts.Add(new ChamberShaft(x, z, top, floor + 1f, rng.NextFloat(2f, 3.8f), MathF.Cos(driftYaw) * drift,
            MathF.Sin(driftYaw) * drift));
    }

    private void HeldSlabs()
    {
        var count = Math.Clamp((int)(main.Rx / 12f), 1, 2);
        for (var i = 0; i < count; i++)
        {
            var (x, z) = Point(0f, 0.5f);
            var floor = main.FloorAt(x, z) - 0.5f;
            var roof = RoofAt(x, z);
            var y = floor + MathF.Min(rng.NextFloat(4f, 10f), (roof - floor) - 4f);
            if (y - floor < 3.5f) continue;
            var halfLength = rng.NextFloat(3f, 6.5f);
            var slab = new TiltedSlab(x, y, z, rng.NextFloat() * MathF.Tau, rng.NextFloat(0f, 0.28f), halfLength,
                rng.NextFloat(2f, 4f), rng.NextFloat(0.8f, 1.4f), 0.3f, rng.NextULong());
            AddRooted(new HeldSlabForm(Rooted(x, z, halfLength + 4f), slab, floor, rng.NextFloat(0.8f, 1.4f)));
        }
    }

    private void Ledges()
    {
        if (main.Height < 7f) return;
        var count = main.Height >= 16f ? 2 : 1;
        var low = main.FloorY + main.Height * 0.28f;
        for (var i = 0; i < count; i++)
        {
            var y = MathF.Floor(low + main.Height * 0.3f * i + rng.NextFloat(0f, 3f));
            AddRooted(new LedgeForm(box, main.X, main.Z, y, rng.NextFloat(2f, 4f), rng.NextFloat(1f, 1.8f), rng.NextULong()));
        }
    }

    // Bedded rock stacks: the surface's layered rock, standing on the floor
    private void Stacks()
    {
        var count = Count(0.3f, 1);
        for (var i = 0; i < count; i++)
        {
            var (x, z) = Point(0f, 0.7f);
            var floor = (int)MathF.Floor(main.FloorAt(x, z));
            var roof = RoofAt(x, z);
            var height = (int)MathF.Min(rng.NextFloat(4f, 12f), roof - floor - 3f);
            if (height < 3) continue;
            var bottom = rng.NextFloat(2f, 4.5f);
            var yaw = rng.NextFloat() * MathF.Tau;
            var rock = new LayeredRock(x, z, floor, height, bottom, bottom * rng.NextFloat(0.55f, 0.9f), rng.NextFloat(1f, 1.6f),
                MathF.Cos(yaw), MathF.Sin(yaw), rng.NextFloat(2f, 3f), 2, 1.5f, 0.15f, rng.NextULong());
            AddRooted(new ShapeForm<LayeredRock>(Rooted(x, z, rock.MaxRadius), rock));
        }
    }
}
