using System;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.Arches;

/// <summary>
/// A mega arch candidate's rolled layout before its ground is known (<see cref="MegaArchSites"/> measures the floors
/// and calls <see cref="Build"/>), all from the cell's hash: its size, its heading (any direction), its row of legs
/// (each its own thickness, the spans between them wide or narrow, the row wandering off the straight axis), the
/// deck's lift over each leg and its slope, each span's rise and soffit curve, the top profile
/// (<see cref="MegaArchTop"/>), an optional spire leg at either end, and the vines its climate allows.
/// </summary>
internal readonly struct MegaArchLayout
{
    internal readonly float CenterX, CenterZ, AxisX, AxisZ, Size;
    internal readonly int Count;
    internal readonly float RoofMinU, RoofMaxU, Crown;
    internal readonly MegaArchRoof Roof;
    internal readonly MegaArchVineKind Vines;
    internal readonly float VineDensity;

    // The legs' positions along and across the axis, the roof's center line at each, their radii, their seats' lifts,
    // the deck's slope, the row (unlifted) and each span's rise share and soffit power
    private readonly float[] _u, _v, _line, _radius, _lift, _riseShare, _power;
    private readonly float _tilt, _spikeRise, _spikeTip;
    private readonly int _spike;
    private readonly MegaArchRow _row;
    private readonly ulong _hash;

    private MegaArchLayout(float cx, float cz, ulong hash)
    {
        (CenterX, CenterZ, _hash) = (cx, cz, hash);
        Size = MathF.Pow(SplitMix64.Unit(hash, 3), MegaArchConfig.SizeSkew);
        // Any heading: an arch is not symmetric along its axis (its slope, its spire leg), so the full turn counts
        var heading = SplitMix64.Unit(hash, 4) * MathF.Tau;
        (AxisX, AxisZ) = (MathF.Cos(heading), MathF.Sin(heading));
        // Two legs for the small arches, up to four for the largest
        Count = Math.Min(4, 2 + (int)(Size * 2.4f + SplitMix64.Unit(hash, 5) * 0.6f));

        var radius = MathUtils.Lerp(MegaArchConfig.MinPillarRadius, MegaArchConfig.MaxPillarRadius, Size);
        var spanBlocks = MathUtils.Lerp(MegaArchConfig.MinSpan, MegaArchConfig.MaxSpan, Size);
        var thickness = MathUtils.Lerp(MegaArchConfig.MinThickness, MegaArchConfig.MaxThickness, Size);
        var halfWidth = MathF.Min(MegaArchConfig.MaxHalfWidth, MathF.Max(radius * MegaArchConfig.WidthOverRadius,
            MathUtils.Lerp(MegaArchConfig.MinHalfWidth, MegaArchConfig.MaxHalfWidth, Size)));
        Roof = RollRoof(hash, halfWidth, thickness, MathUtils.Lerp(MegaArchConfig.MinDome, MegaArchConfig.MaxDome, Size));
        Crown = MathUtils.Lerp(MegaArchConfig.MinCrown, MegaArchConfig.MaxCrown, Size);

        _u = new float[Count];
        _v = new float[Count];
        _radius = new float[Count];
        _lift = new float[Count];
        _line = new float[Count];
        var liftScale = MegaArchConfig.MaxPillarLift * (0.35f + 0.65f * Size);
        var at = 0f;
        for (var i = 0; i < Count; i++)
        {
            _radius[i] = radius * (1f + MegaArchConfig.RadiusJitter * Signed(hash, 10 + i));
            if (i > 0)
                at += _radius[i - 1] + _radius[i] + spanBlocks * (1f + MegaArchConfig.SpanJitter * Signed(hash, 20 + i));
            _u[i] = at;
            _line[i] = halfWidth * MegaArchConfig.RowWander * Signed(hash, 40 + i);
            _v[i] = _line[i] + halfWidth * MegaArchConfig.CrossJitter * Signed(hash, 30 + i);
            _lift[i] = liftScale * Signed(hash, 50 + i);
        }
        // Center the row on the site
        var shift = at * 0.5f;
        for (var i = 0; i < Count; i++) _u[i] -= shift;
        _tilt = MegaArchConfig.MaxTilt * (0.4f + 0.6f * Size) * Signed(hash, 60);

        // A wider span rises higher; each one rolls its own share and soffit curve on top of that
        _riseShare = new float[Count - 1];
        _power = new float[Count - 1];
        for (var k = 0; k < Count - 1; k++)
        {
            var gap = _u[k + 1] - _u[k] - _radius[k] - _radius[k + 1];
            _riseShare[k] = MathUtils.Lerp(MegaArchConfig.SpanRiseMin, MegaArchConfig.SpanRiseMax,
                SplitMix64.Unit(hash, 70 + k)) * (0.6f + 0.4f * gap / spanBlocks);
            _power[k] = MathUtils.Lerp(MegaArchConfig.SoffitPowerMin, MegaArchConfig.SoffitPowerMax,
                SplitMix64.Unit(hash, 80 + k));
        }
        _row = new MegaArchRow(_u, _line, PillarHalves(_radius), _lift, _tilt, _riseShare, _power);

        // A spire leg at either end (or none): a thin point or a wide stub
        var spiked = Size >= MegaArchConfig.SpikeMinSize && SplitMix64.Unit(hash, 6) < MegaArchConfig.SpikeChance;
        _spike = !spiked ? -1 : SplitMix64.Unit(hash, 8) < 0.5f ? 0 : Count - 1;
        _spikeRise = MathUtils.Lerp(MegaArchConfig.SpikeMinRise, MegaArchConfig.SpikeMaxRise, SplitMix64.Unit(hash, 7));
        _spikeTip = MathUtils.Lerp(MegaArchConfig.SpikeMinTip, MegaArchConfig.SpikeMaxTip, SplitMix64.Unit(hash, 9));
        // A spire leg stands at the roof's end: the roof stops at its center so its point rises clear
        RoofMinU = _spike == 0 ? _u[0] : _u[0] - _radius[0] * MegaArchConfig.EndOverhang;
        RoofMaxU = _spike == Count - 1 ? _u[Count - 1] : _u[Count - 1] + _radius[Count - 1] * MegaArchConfig.EndOverhang;

        (Vines, VineDensity) = RollVines(cx, cz, hash);
    }

    internal static MegaArchLayout Roll(float cx, float cz, ulong hash) => new(cx, cz, hash);

    internal float HalfLength => MathF.Max(-RoofMinU, RoofMaxU) + 2f;

    internal float HalfWidth => Roof.HalfWidth;

    /// <summary>The world column at <paramref name="u"/> along the axis and <paramref name="v"/> off the roof's center line.</summary>
    internal (int X, int Z) AtLine(float u, float v) => At(u, _row.LineAt(u) + v);

    internal (int X, int Z) PillarAt(int i) => At(_u[i], _v[i]);

    internal (int X, int Z) ArchMidAt(int i)
    {
        var u = _row.MidU(i);
        return At(u, _row.LineAt(u));
    }

    /// <summary>A generous world box of the candidate (the exclusion gates' footprint).</summary>
    internal (int MinX, int MinZ, int MaxX, int MaxZ) Box()
    {
        var wander = 0f;
        foreach (var v in _v) wander = MathF.Max(wander, MathF.Abs(v));
        var r = MathF.Max(HalfLength, HalfWidth + wander) + MegaArchConfig.MaxPillarRadius * 2f;
        return ((int)(CenterX - r), (int)(CenterZ - r), (int)(CenterX + r), (int)(CenterZ + r));
    }

    /// <summary>The arch on its measured floors, or null when it would rise past the terrain ceiling.</summary>
    internal MegaArch? Build(bool wet, int floorY, int[] floors)
    {
        var crownY = floorY + (int)MathF.Round(Crown);
        var baseUnder = crownY - (crownY - floorY) * MegaArchConfig.CrownRiseShare;
        var row = Lifted(floorY, baseUnder, crownY - baseUnder);
        var roofTop = crownY + Roof.Thickness;
        var ceiling = (int)WorldGenerationConfig.DynamicReliefCeilingHeight - MegaArchConfig.CeilingClearance;
        var spikeTop = _spike < 0 ? 0f : roofTop + row.LiftAt(_u[_spike]) + Roof.Dome + _spikeRise;
        var deckTop = roofTop + row.MaxLift(RoofMinU, RoofMaxU) + Roof.Dome + Roof.Bump * MegaArchConfig.TopBump
                      + MegaArchConfig.TopDetail;
        if (MathF.Max(deckTop, spikeTop) + 2f > ceiling) return null;

        var pillars = new SweptForm[Count];
        var stretch = Roof.Style == MegaArchTop.Overhang ? MegaArchConfig.OverhangPillarStretch : MegaArchConfig.PillarStretch;
        for (var i = 0; i < Count; i++)
        {
            var (px, pz) = (CenterX + AxisX * _u[i] - AxisZ * _v[i], CenterZ + AxisZ * _u[i] + AxisX * _v[i]);
            var pillarHash = SplitMix64.Hash(i, (int)_hash, (int)(_hash >> 32));
            // Each leg leans a little toward the roof's middle, so the row reads as legs rather than posts, and a
            // little to one side
            var lean = MegaArchConfig.PillarMaxLean * SplitMix64.Unit(pillarHash, 0) * -MathF.Sign(_u[i]);
            var side = MegaArchConfig.PillarMaxSideLean * (2f * SplitMix64.Unit(pillarHash, 1) - 1f);
            var spike = i == _spike;
            var top = spike ? spikeTop : baseUnder + row.LiftAt(_u[i]) + MegaArchConfig.PillarOverlap;
            var height = Math.Max(4, (int)MathF.Ceiling(top - floors[i]));
            var r = _radius[i];
            pillars[i] = new SweptForm(px, pz, floors[i], height, AxisX * lean - AxisZ * side,
                AxisZ * lean + AxisX * side, 1f, r, spike ? MathF.Min(_spikeTip, r) : r * MegaArchConfig.PillarTopShare,
                spike ? MegaArchConfig.SpikeTaper : 1f, MegaArchConfig.PillarSkirt,
                // Stretched across the axis, so a leg fills the wall's thickness
                -AxisZ, AxisX, stretch, stretch, pillarHash);
        }
        return new MegaArch(CenterX, CenterZ, AxisX, AxisZ, Size, wet, floorY, crownY, pillars, row, RoofMinU,
            RoofMaxU, Roof, Vines, VineDensity, _hash);
    }

    // The row with each span's rise and the deck's lift raised, where needed, so every span's crown stands
    // MinOpening over the floor and every seat SeatClearance over it
    private MegaArchRow Lifted(int floorY, float baseUnder, float rise)
    {
        var spanRise = new float[Count - 1];
        for (var k = 0; k < Count - 1; k++) spanRise[k] = rise * _riseShare[k];
        var half = PillarHalves(_radius);
        var row = new MegaArchRow(_u, _line, half, _lift, _tilt, spanRise, _power);

        var deficit = 0f;
        for (var k = 0; k < Count - 1; k++)
        {
            var u = row.MidU(k);
            deficit = MathF.Max(deficit, floorY + MegaArchConfig.MinOpening - (baseUnder + row.LiftAt(u) + row.VaultAt(u)));
        }
        foreach (var u in new[] { RoofMinU, RoofMaxU })
            deficit = MathF.Max(deficit, floorY + MegaArchConfig.SeatClearance - (baseUnder + row.LiftAt(u)));
        foreach (var u in _u)
            deficit = MathF.Max(deficit, floorY + MegaArchConfig.SeatClearance - (baseUnder + row.LiftAt(u)));
        if (deficit <= 0f) return row;
        var lift = new float[Count];
        for (var i = 0; i < Count; i++) lift[i] = _lift[i] + deficit;
        return new MegaArchRow(_u, _line, half, lift, _tilt, spanRise, _power);
    }

    // How far along the axis the roof stays down over each leg: a little inside its face, so the leg always reaches
    // into the roof
    private static float[] PillarHalves(float[] radius)
    {
        var halves = new float[radius.Length];
        for (var i = 0; i < radius.Length; i++) halves[i] = radius[i] * MegaArchConfig.PillarSeatShare;
        return halves;
    }

    // The top profile and the roof proportions it brings
    private static MegaArchRoof RollRoof(ulong hash, float halfWidth, float thickness, float dome)
    {
        var roll = SplitMix64.Unit(hash, 61);
        const float flat = MegaArchConfig.RuggedShare + MegaArchConfig.FlatShare;
        const float domed = flat + MegaArchConfig.DomedShare;
        const float overhang = domed + MegaArchConfig.OverhangShare;
        var style = roll < MegaArchConfig.RuggedShare ? MegaArchTop.Rugged
            : roll < flat ? MegaArchTop.Flat
            : roll < domed ? MegaArchTop.Domed
            : roll < overhang ? MegaArchTop.Overhang
            : MegaArchTop.Tapered;
        // A little of each site's own on top of its style
        var jitter = 0.85f + 0.3f * SplitMix64.Unit(hash, 62);
        return style switch
        {
            MegaArchTop.Flat => new MegaArchRoof(style, halfWidth * 1.05f, thickness, dome * 0.15f, 0.45f, 1.5f, 2f, 0f),
            MegaArchTop.Domed => new MegaArchRoof(style, halfWidth * 0.95f, thickness, dome * 1.9f * jitter + 1.5f, 0.8f,
                6f, MegaArchConfig.RimLift, 0f),
            MegaArchTop.Overhang => new MegaArchRoof(style, halfWidth * MegaArchConfig.MaxRoofWidthScale, thickness,
                dome * 0.5f, 0.8f, 2f, MegaArchConfig.RimLift + 0.45f * thickness * jitter, 0f),
            MegaArchTop.Tapered => new MegaArchRoof(style, halfWidth * 1.05f, thickness, dome * 0.8f, 0.8f, 3f, 2.5f,
                0.55f * thickness * jitter),
            _ => new MegaArchRoof(style, halfWidth, thickness, dome * jitter, 1f, MegaArchConfig.RimDrop,
                MegaArchConfig.RimLift, 0f),
        };
    }

    // Vines only where the site is neither cold nor dry, and then only with the site roll
    private static (MegaArchVineKind Kind, float Density) RollVines(float cx, float cz, ulong hash)
    {
        BiomeClassifier.SampleClimate(cx, cz, out var temperature, out var humidity);
        if (!VineClimate(temperature, humidity) || SplitMix64.Unit(hash, 90) >= MegaArchConfig.VineSiteChance)
            return (MegaArchVineKind.None, 0f);
        var kind = BiomeClassifier.JungleOf(temperature, humidity) >= MegaArchConfig.JungleVineMin
            ? MegaArchVineKind.Jungle
            : MegaArchVineKind.Moss;
        return (kind, MathUtils.Lerp(MegaArchConfig.MinVineDensity, MegaArchConfig.MaxVineDensity, SplitMix64.Unit(hash, 91)));
    }

    /// <summary>Whether a climate sample (<see cref="BiomeClassifier.SampleClimate"/>) is mild and moist enough for vines.</summary>
    internal static bool VineClimate(float temperature, float humidity) =>
        BiomeClassifier.ColdOf(temperature) < MegaArchConfig.VineMaxCold
        && BiomeClassifier.DryOf(humidity) < MegaArchConfig.VineMaxDry;

    private (int X, int Z) At(float u, float v) =>
        ((int)MathF.Floor(CenterX + AxisX * u - AxisZ * v), (int)MathF.Floor(CenterZ + AxisZ * u + AxisX * v));

    // A signed -1..1 roll
    private static float Signed(ulong hash, int index) => 2f * SplitMix64.Unit(hash, index) - 1f;
}
