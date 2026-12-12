using System;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// The solid cells of one <see cref="CoastFeatureSite"/>: every dimension drawn from the site's hash, so a
/// shape is a pure function of the site and any chunk evaluates the same cells. <see cref="IsSolid"/> is
/// the cell rule (before the stamp's air-or-source-water check and the column floor); <see cref="TopAt"/>
/// is a column's highest solid cell, which decides the cap and the cover.
/// </summary>
internal readonly struct CoastFeatureShape
{
    private const int MaxSkerries = CoastConfig.SkerryMaxRocks;
    private static readonly int Sea = WorldGenerationConfig.SeaLevel;

    private readonly CoastFeatureSite _site;
    private readonly float _cos;
    private readonly float _sin;
    private readonly float _stretch;
    private readonly float _radius;
    private readonly float _capRadius;
    private readonly int _top;
    private readonly int _halfSpan;
    private readonly int _clearance;
    private readonly float _phase;
    private readonly int _rocks;
    // Skerry rocks, packed (offset x, offset z, radius, top) so the struct stays allocation free
    private readonly SkerryRocks _skerries;

    /// <summary>The farthest any cell of the shape lies from its center column, in blocks. The across axis is
    /// stretched before the shape tests it, so the stretch only ever pulls cells inward.</summary>
    internal readonly int Reach;

    /// <summary>The highest cell the shape can fill.</summary>
    internal readonly int MaxTop;

    /// <summary>The site this shape belongs to.</summary>
    internal CoastFeatureSite Site => _site;

    internal CoastFeatureShape(CoastFeatureSite site)
    {
        _site = site;
        var h = site.Hash;
        var heading = SplitMix64.Unit(h, 10) * MathF.PI;
        _cos = MathF.Cos(heading);
        _sin = MathF.Sin(heading);
        _stretch = MathUtils.Lerp(1f, 1.45f, SplitMix64.Unit(h, 11));
        _phase = SplitMix64.Unit(h, 12) * MathF.Tau;
        _skerries = default;
        _rocks = 0;
        _radius = 0f;
        _capRadius = 0f;
        _top = Sea;
        _halfSpan = 0;
        _clearance = 0;
        switch (site.Kind)
        {
            case CoastFeatureKind.Stack:
                _radius = MathUtils.Lerp(CoastConfig.StackMinRadius, CoastConfig.StackMaxRadius, SplitMix64.Unit(h, 13));
                _top = Sea + RangeInt(h, 14, CoastConfig.StackMinTop, CoastConfig.StackMaxTop);
                _capRadius = _radius * (1f - CoastConfig.StackTaper) + CoastConfig.StackCapOverhang;
                Reach = (int)MathF.Ceiling(Math.Max(_radius, _capRadius) * 1.15f) + 1;
                break;
            case CoastFeatureKind.Arch:
                _halfSpan = RangeInt(h, 13, CoastConfig.ArchMinHalfSpan, CoastConfig.ArchMaxHalfSpan);
                _radius = MathUtils.Lerp(CoastConfig.ArchMinHalfWidth, CoastConfig.ArchMaxHalfWidth, SplitMix64.Unit(h, 14));
                _clearance = RangeInt(h, 16, CoastConfig.ArchMinClearance, CoastConfig.ArchMaxClearance);
                // The span's top: over the opening's crown (wobble included) by the span's thickness
                _top = Sea + _clearance + 1 + RangeInt(h, 15, CoastConfig.ArchMinSpanThickness, CoastConfig.ArchMaxSpanThickness);
                // The farthest corner of the footprint: the span's end and the widest point of its wobbling width
                Reach = (int)MathF.Ceiling(MathF.Sqrt((_halfSpan + 0.5f) * (_halfSpan + 0.5f) + 1.44f * _radius * _radius)) + 1;
                break;
            case CoastFeatureKind.Skerries:
                _rocks = RangeInt(h, 13, CoastConfig.SkerryMinRocks, CoastConfig.SkerryMaxRocks);
                _top = Sea + CoastConfig.SkerryMaxTop;
                for (var i = 0; i < _rocks; i++)
                {
                    var angle = SplitMix64.Unit(h, 20 + i * 4) * MathF.Tau;
                    var distance = (i == 0 ? 0f : MathF.Sqrt(SplitMix64.Unit(h, 21 + i * 4))) * CoastConfig.SkerrySpread;
                    _skerries[i] = new SkerryRock(MathF.Cos(angle) * distance, MathF.Sin(angle) * distance,
                        MathUtils.Lerp(CoastConfig.SkerryMinRadius, CoastConfig.SkerryMaxRadius, SplitMix64.Unit(h, 22 + i * 4)),
                        Sea + RangeInt(h, 23 + i * 4, CoastConfig.SkerryMinTop, CoastConfig.SkerryMaxTop));
                }
                Reach = (int)MathF.Ceiling(CoastConfig.SkerrySpread + CoastConfig.SkerryMaxRadius) + 1;
                break;
            default:
                _radius = MathUtils.Lerp(CoastConfig.IsletMinRadius, CoastConfig.IsletMaxRadius, SplitMix64.Unit(h, 13));
                _top = Sea + RangeInt(h, 14, CoastConfig.IsletMinRise, CoastConfig.IsletMaxRise);
                Reach = (int)MathF.Ceiling(_radius * (1f + CoastConfig.IsletWobble)) + 1;
                break;
        }
        MaxTop = _top;
    }

    /// <summary>
    /// The highest solid cell of the shape in column (x, z) above <paramref name="floor"/>, or
    /// <paramref name="floor"/> when the shape adds nothing there.
    /// </summary>
    internal int TopAt(int x, int z, int floor)
    {
        if (!Covers(x, z)) return floor;
        for (var y = MaxTop; y > floor; y--)
            if (IsSolid(x, y, z)) return y;
        return floor;
    }

    /// <summary>
    /// Whether column (x, z) can hold any cell of the shape: a cheap 2D bound over every height, so a column
    /// outside the footprint skips the per-cell scan. Never false where <see cref="IsSolid"/> is true at some y.
    /// </summary>
    internal bool Covers(int x, int z)
    {
        var dx = x - _site.X;
        var dz = z - _site.Z;
        if (Math.Abs(dx) > Reach || Math.Abs(dz) > Reach) return false;
        var u = dx * _cos + dz * _sin;
        var v = (dz * _cos - dx * _sin) * _stretch;
        switch (_site.Kind)
        {
            case CoastFeatureKind.Stack:
                var r = Math.Max(_radius, _capRadius) * 1.12f;
                return u * u + v * v <= r * r;
            case CoastFeatureKind.Arch:
                return MathF.Abs(u) <= _halfSpan + 0.5f && MathF.Abs(v) <= _radius * 1.2f;
            case CoastFeatureKind.Skerries:
                for (var i = 0; i < _rocks; i++)
                {
                    var rock = _skerries[i];
                    var ox = dx - rock.X;
                    var oz = dz - rock.Z;
                    if (ox * ox + oz * oz < rock.Radius * rock.Radius) return true;
                }
                return false;
            default:
                var reach = _radius * (1f + CoastConfig.IsletWobble * 0.75f);
                return u * u + v * v < reach * reach;
        }
    }

    /// <summary>Whether the shape fills world cell (x, y, z).</summary>
    internal bool IsSolid(int x, int y, int z)
    {
        var dx = x - _site.X;
        var dz = z - _site.Z;
        if (Math.Abs(dx) > Reach || Math.Abs(dz) > Reach || y > _top) return false;
        var u = dx * _cos + dz * _sin;
        var v = (dz * _cos - dx * _sin) * _stretch;
        return _site.Kind switch
        {
            CoastFeatureKind.Stack => StackSolid(x, y, z, u, v),
            CoastFeatureKind.Arch => ArchSolid(x, y, z, u, v),
            CoastFeatureKind.Skerries => SkerrySolid(dx, dz, y),
            _ => IsletSolid(u, v, y),
        };
    }

    // A pillar narrowing by StackTaper toward its top, its outline wobbling with the angle and height, under a
    // cap StackCapOverhang wider whose rim hangs drips down the pillar's side
    private bool StackSolid(int x, int y, int z, float u, float v)
    {
        var distance = MathF.Sqrt(u * u + v * v);
        var angle = MathF.Atan2(v, u);
        var capBottom = _top - CoastConfig.StackCapThickness + 1;
        var wobble = 1f + 0.12f * MathF.Sin(3f * angle + 0.7f * y + _phase);
        if (y >= capBottom) return distance <= _capRadius * wobble;
        var t = Math.Clamp((float)(y - (Sea - CoastConfig.FeatureMaxDepth)) / (_top - (Sea - CoastConfig.FeatureMaxDepth)), 0f, 1f);
        if (distance <= _radius * (1f - CoastConfig.StackTaper * t) * wobble) return true;
        if (distance > _capRadius * wobble) return false;
        return y >= capBottom - DripLength(x, z, CoastConfig.StackDripMax, CoastConfig.StackDripChance);
    }

    // Legs at both ends of the span axis u, joined by a span whose top sags at the ends; under the middle an
    // elliptic opening reaches down into the water, so the arch stands in the sea with a passage through it
    private bool ArchSolid(int x, int y, int z, float u, float v)
    {
        var along = MathF.Abs(u);
        if (along > _halfSpan + 0.5f) return false;
        var width = _radius * (1f + 0.2f * MathF.Sin(1.1f * u + _phase));
        if (MathF.Abs(v) > width) return false;
        var span = along / _halfSpan;
        if (y > _top - (int)MathF.Round(2f * span * span)) return false;
        var inner = _halfSpan - CoastConfig.ArchLegWidth;
        if (along >= inner) return true;
        var q = along / inner;
        var openingTop = Sea + (int)MathF.Round(_clearance * MathF.Sqrt(1f - q * q) + 0.7f * MathF.Sin(1.7f * u + 2f * _phase));
        if (y > openingTop) return true;
        // Drips from the opening's roof, never lower than ArchDripClearance over the water
        var drip = DripLength(x, z, 2, 0.4f);
        return drip > 0 && y > openingTop - drip && openingTop - drip >= Sea + CoastConfig.ArchDripClearance;
    }

    // Low mounds around the waterline: each rock is a dome whose top falls off with the square of the distance
    private bool SkerrySolid(int dx, int dz, int y)
    {
        for (var i = 0; i < _rocks; i++)
        {
            var rock = _skerries[i];
            var ox = dx - rock.X;
            var oz = dz - rock.Z;
            var q = (ox * ox + oz * oz) / (rock.Radius * rock.Radius);
            if (q >= 1f) continue;
            if (y <= rock.Top - (int)(2.5f * q)) return true;
        }
        return false;
    }

    // A dome rising from under the water to its top, its outline wobbled by two harmonics of the angle
    private bool IsletSolid(float u, float v, int y)
    {
        var angle = MathF.Atan2(v, u);
        var radius = _radius * (1f + CoastConfig.IsletWobble * 0.5f
            * (MathF.Sin(3f * angle + _phase) + 0.5f * MathF.Sin(5f * angle + 2f * _phase)));
        var q = (u * u + v * v) / (radius * radius);
        if (q >= 1f) return false;
        return y <= Sea - 2 + (int)MathF.Round((_top - Sea + 2) * (1f - q * q));
    }

    // How far a drip hangs under column (x, z): 0 in most columns, up to max in a chance of them
    private int DripLength(int x, int z, int max, float chance)
    {
        var h = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ 0xC0A6);
        return SplitMix64.Unit(h, 0) < chance ? 1 + (int)(SplitMix64.Unit(h, 1) * max) : 0;
    }

    private static int RangeInt(ulong h, int index, int min, int max) =>
        min + Math.Min(max - min, (int)(SplitMix64.Unit(h, index) * (max - min + 1)));

    private readonly record struct SkerryRock(float X, float Z, float Radius, int Top);

    [System.Runtime.CompilerServices.InlineArray(MaxSkerries)]
    private struct SkerryRocks
    {
        private SkerryRock _element;
    }
}
