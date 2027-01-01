using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// Lays out an island's lobes and tubes from its roll: which <see cref="SkyIslandForm"/> it takes and how that form's
/// parts are sized and placed. Every length is a share of the island's size, so a form looks alike at no two sizes only
/// through its rolls. The parts are bent and roughened by noise when the body is built (<see cref="SkyIslandBuilder"/>),
/// which never carries land past <see cref="SkyIslandPlan.NoiseReach"/> of a part. To add a form, give it its shares in
/// <see cref="Shares"/> and its case in <see cref="Lay"/>. Pure, GL-free.
/// </summary>
internal static class SkyIslandForms
{
    /// <summary>The share of each form in the roll by tier, biggest first, in <see cref="SkyIslandForm"/> order. The last
    /// five, from <see cref="SkyIslandForm.Pierced"/> on, are the strange minority.</summary>
    private static readonly float[][] Shares =
    [
        [0.27f, 0.12f, 0.05f, 0.30f, 0.09f, 0.06f, 0.05f, 0.05f, 0.01f, 0f],
        [0.16f, 0.18f, 0.06f, 0.25f, 0.10f, 0.07f, 0.07f, 0.06f, 0.04f, 0.01f],
        [0.20f, 0.20f, 0.09f, 0.20f, 0.08f, 0.06f, 0.06f, 0.05f, 0.04f, 0.02f],
        [0.40f, 0.28f, 0.12f, 0.15f, 0f, 0f, 0f, 0f, 0f, 0.05f],
    ];

    /// <summary>The share of an island's size its parts keep inside, before the noise.</summary>
    private const float Inner = 0.85f;

    /// <summary>The most one lobe's land rises and its hull hangs, in blocks.</summary>
    private const float MaxTop = 34f, MaxBottom = 82f;

    /// <summary>The farthest an island's land lies from its center as a share of its size, the noise included.</summary>
    internal const float FullReach = Inner * (1f + SkyIslandPlan.NoiseReach);

    /// <summary>The most an island of <paramref name="size"/> reaches over and under its ground level: a body is cut
    /// there.</summary>
    internal static int MaxRise(float size) => Math.Min(SkyIslandBodyConfig.MaxRise, (int)(1.5f * size) + 8);
    internal static int MaxDrop(float size) => Math.Min(SkyIslandBodyConfig.MaxDrop, (int)(2.2f * size) + 12);

    /// <summary>The most the knolls lift or drop the land of an island of <paramref name="size"/>.</summary>
    internal static float KnollsOf(float size) =>
        SkyIslandBodyConfig.KnollBlocks
        * MathUtils.Lerp(0.3f, 1f, MathF.Min(1f, size / SkyIslandBodyConfig.MaxReach[SkyIslandBodyConfig.GreatTier]));

    /// <summary>The farthest under its ground level an island of <paramref name="tier"/> and what hangs from it can reach,
    /// its vines aside: how far up a query looks for islands over it.</summary>
    internal static int DeepestOf(int tier) => MaxDrop(SkyIslandBodyConfig.MaxReach[tier]) + SkyIslandBodyConfig.MaxHang;

    /// <summary>The form an island of <paramref name="tier"/> takes for a 0..1 <paramref name="roll"/>.</summary>
    internal static SkyIslandForm Pick(int tier, float roll)
    {
        var shares = Shares[tier];
        for (var form = 0; form < shares.Length - 1; form++)
        {
            roll -= shares[form];
            if (roll < 0f) return (SkyIslandForm)form;
        }

        return SkyIslandForm.Shard;
    }

    /// <summary>The unplaced island of <paramref name="tier"/> rolled by <paramref name="hash"/>.</summary>
    internal static SkyIslandPlan Lay(ulong hash, int tier)
    {
        var rolls = new SplitMix64(hash);
        var size = MathUtils.Lerp(SkyIslandBodyConfig.MinReach[tier], SkyIslandBodyConfig.MaxReach[tier],
            MathF.Pow(rolls.NextFloat(), SkyIslandBodyConfig.SizeSkew));
        var form = Pick(tier, rolls.NextFloat());
        var turn = rolls.NextFloat() * MathF.Tau;
        var lobes = new List<SkyLobe>();
        var tubes = new List<SkyTube>();
        switch (form)
        {
            case SkyIslandForm.Hull: LayHull(lobes, rolls, size, turn); break;
            case SkyIslandForm.Flat: LayFlat(lobes, rolls, size, turn); break;
            case SkyIslandForm.Tall: LayTall(lobes, rolls, size, turn); break;
            case SkyIslandForm.Cluster: LayCluster(lobes, rolls, size, turn); break;
            case SkyIslandForm.Crescent: LayCrescent(lobes, rolls, size, turn); break;
            case SkyIslandForm.Pierced: LayPierced(lobes, tubes, rolls, size, turn); break;
            case SkyIslandForm.Arch: LayArch(lobes, tubes, rolls, size, turn); break;
            case SkyIslandForm.Ledge: LayLedge(lobes, rolls, size, turn); break;
            case SkyIslandForm.Neck: LayNeck(lobes, tubes, rolls, size, turn); break;
            default: LayShard(lobes, rolls, size); break;
        }

        SkyIslandKeel.Hang(lobes, rolls, form, size);

        // A tilted island tilts whole, so its lobes stay joined
        if (rolls.NextFloat() < SkyIslandBodyConfig.TiltChance && form is not (SkyIslandForm.Arch or SkyIslandForm.Neck or SkyIslandForm.Pierced))
        {
            var slope = rolls.NextFloat(SkyIslandBodyConfig.MinTilt, SkyIslandBodyConfig.MaxTilt);
            var toward = rolls.NextFloat() * MathF.Tau;
            float tiltX = MathF.Cos(toward) * slope, tiltZ = MathF.Sin(toward) * slope;
            for (var i = 0; i < lobes.Count; i++)
                lobes[i] = lobes[i] with { Y = lobes[i].Y + lobes[i].X * tiltX + lobes[i].Z * tiltZ, TiltX = tiltX, TiltZ = tiltZ };
        }

        return Bounded(hash, tier, form, size, lobes, tubes, rolls);
    }

    private static void LayHull(List<SkyLobe> lobes, SplitMix64 rolls, float size, float turn)
    {
        var main = size * rolls.NextFloat(0.62f, 0.8f);
        lobes.Add(Lobe(rolls, 0f, 0f, 0f, main, turn, rolls.NextFloat(0.14f, 0.3f), rolls.NextFloat(0.36f, 0.72f)));
        var sides = rolls.NextInt(3);
        for (var i = 0; i < sides; i++)
        {
            var side = size * rolls.NextFloat(0.26f, 0.42f);
            var angle = turn + (i + rolls.NextFloat(0.1f, 0.6f)) * MathF.PI;
            var at = MathF.Min(main * 0.95f, size * Inner - side);
            lobes.Add(Lobe(rolls, MathF.Cos(angle) * at, size * rolls.NextFloat(-0.22f, 0.16f), MathF.Sin(angle) * at, side, angle,
                rolls.NextFloat(0.16f, 0.4f), rolls.NextFloat(0.45f, 0.9f)));
        }
    }

    private static void LayFlat(List<SkyLobe> lobes, SplitMix64 rolls, float size, float turn)
    {
        var main = size * rolls.NextFloat(0.68f, 0.84f);
        lobes.Add(Lobe(rolls, 0f, 0f, 0f, main, turn, rolls.NextFloat(0.06f, 0.13f), rolls.NextFloat(0.18f, 0.34f)) with
        {
            Belly = rolls.NextFloat(3f, 4.5f),
        });
        if (rolls.NextFloat() < 0.5f) return;
        var side = size * rolls.NextFloat(0.3f, 0.42f);
        var at = size * Inner - side;
        lobes.Add(Lobe(rolls, MathF.Cos(turn) * at, size * rolls.NextFloat(-0.08f, 0.1f), MathF.Sin(turn) * at, side, turn,
            rolls.NextFloat(0.15f, 0.35f), rolls.NextFloat(0.5f, 0.9f)));
    }

    private static void LayTall(List<SkyLobe> lobes, SplitMix64 rolls, float size, float turn)
    {
        var main = size * rolls.NextFloat(0.5f, 0.66f);
        lobes.Add(Lobe(rolls, 0f, 0f, 0f, main, turn, rolls.NextFloat(0.3f, 0.55f), rolls.NextFloat(1.1f, 1.7f)) with
        {
            Belly = rolls.NextFloat(2.2f, 3.4f),
        });
        // A shoulder lower down its flank and a crown over it
        var shoulder = size * rolls.NextFloat(0.28f, 0.4f);
        lobes.Add(Lobe(rolls, MathF.Cos(turn) * (size * 0.8f - shoulder), -size * rolls.NextFloat(0.2f, 0.5f),
            MathF.Sin(turn) * (size * 0.8f - shoulder), shoulder, turn, rolls.NextFloat(0.2f, 0.4f), rolls.NextFloat(0.8f, 1.3f)));
        if (rolls.NextFloat() < 0.45f) return;
        var crown = main * rolls.NextFloat(0.45f, 0.65f);
        lobes.Add(Lobe(rolls, -MathF.Cos(turn) * (main - crown) * 0.8f, High(main * rolls.NextFloat(0.3f, 0.6f)),
            -MathF.Sin(turn) * (main - crown) * 0.8f, crown, turn, rolls.NextFloat(0.3f, 0.6f), 1.1f));
    }

    private static void LayCluster(List<SkyLobe> lobes, SplitMix64 rolls, float size, float turn)
    {
        var first = size * rolls.NextFloat(0.36f, 0.5f);
        var reach = size * Inner;
        lobes.Add(Lobe(rolls, MathF.Cos(turn) * size * 0.2f, 0f, MathF.Sin(turn) * size * 0.2f, first, turn,
            rolls.NextFloat(0.15f, 0.4f), rolls.NextFloat(0.42f, 0.8f)));
        var more = 2 + rolls.NextInt(4);
        for (var i = 0; i < more; i++)
        {
            // Against the flank of an earlier lobe, so the bodies always run into each other
            var host = lobes[rolls.NextInt(lobes.Count)];
            var radius = size * rolls.NextFloat(0.2f, 0.4f);
            var angle = rolls.NextFloat() * MathF.Tau;
            var step = (host.Radius + radius) * rolls.NextFloat(0.6f, 0.78f);
            float x = host.X + MathF.Cos(angle) * step, z = host.Z + MathF.Sin(angle) * step;
            var d = MathF.Sqrt(x * x + z * z);
            if (d + radius > reach) (x, z) = (x * (reach - radius) / d, z * (reach - radius) / d);
            var y = MathF.Max(-0.45f * size, High(MathF.Min(0.45f * size, host.Y + size * rolls.NextFloat(-0.24f, 0.24f))));
            lobes.Add(Lobe(rolls, x, y, z, radius, angle, rolls.NextFloat(0.15f, 0.5f), rolls.NextFloat(0.45f, 1f)));
        }
    }

    private static void LayCrescent(List<SkyLobe> lobes, SplitMix64 rolls, float size, float turn)
    {
        const int Pieces = 5;
        var sweep = rolls.NextFloat(2.7f, 4.4f);
        var climb = size * rolls.NextFloat(-0.3f, 0.3f);
        for (var i = 0; i < Pieces; i++)
        {
            var t = i / (Pieces - 1f);
            // Fullest off its middle, thin at its horns
            var radius = size * (0.18f + 0.2f * MathF.Sin(MathF.PI * MathF.Pow(t, 0.8f))) * rolls.NextFloat(0.9f, 1.1f);
            var angle = turn + (t - 0.5f) * sweep;
            var at = MathF.Min(size * 0.56f, size * Inner - radius);
            lobes.Add(Lobe(rolls, MathF.Cos(angle) * at, climb * (t - 0.5f), MathF.Sin(angle) * at, radius, angle,
                rolls.NextFloat(0.2f, 0.45f), rolls.NextFloat(0.5f, 0.95f)));
        }
    }

    private static void LayPierced(List<SkyLobe> lobes, List<SkyTube> tubes, SplitMix64 rolls, float size, float turn)
    {
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        if (rolls.NextFloat() < 0.4f)
        {
            // From top to bottom: a crooked ring of land round a shaft of sky
            LayHull(lobes, rolls, size, turn);
            var hole = size * rolls.NextFloat(0.2f, 0.3f);
            var off = size * rolls.NextFloat(0f, 0.16f);
            tubes.Add(new SkyTube(cos * off, -2f * size, sin * off, cos * off * 0.4f, size, sin * off * 0.4f, 0f, hole, true));
            return;
        }

        // From side to side: a tall body with a window under its land
        var main = size * rolls.NextFloat(0.6f, 0.74f);
        var drop = rolls.NextFloat(1f, 1.35f);
        lobes.Add(Lobe(rolls, 0f, 0f, 0f, main, turn, rolls.NextFloat(0.2f, 0.36f), drop) with { Belly = rolls.NextFloat(3f, 4.2f) });
        var window = MathF.Max(5f, main * rolls.NextFloat(0.3f, 0.4f));
        var level = -window - MathF.Max(4f, main * 0.16f);
        var tip = size * rolls.NextFloat(-0.14f, 0.14f);
        var beside = size * rolls.NextFloat(-0.14f, 0.14f);
        tubes.Add(new SkyTube(-cos * 1.5f * size - sin * beside, level - tip, -sin * 1.5f * size + cos * beside,
            cos * 1.5f * size - sin * beside, level + tip, sin * 1.5f * size + cos * beside, 0f, window, true));
    }

    private static void LayArch(List<SkyLobe> lobes, List<SkyTube> tubes, SplitMix64 rolls, float size, float turn)
    {
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        var first = size * rolls.NextFloat(0.3f, 0.38f);
        var second = size * rolls.NextFloat(0.22f, 0.32f);
        var rise = size * rolls.NextFloat(-0.16f, 0.16f);
        float a = size * Inner - first, b = size * Inner - second;
        lobes.Add(Lobe(rolls, -cos * a, 0f, -sin * a, first, turn, rolls.NextFloat(0.2f, 0.4f), rolls.NextFloat(0.8f, 1.4f)));
        lobes.Add(Lobe(rolls, cos * b, rise, sin * b, second, turn, rolls.NextFloat(0.2f, 0.4f), rolls.NextFloat(0.9f, 1.5f)));
        var rock = MathF.Min(9f, MathF.Max(4.5f, size * rolls.NextFloat(0.09f, 0.13f)));
        tubes.Add(new SkyTube(-cos * a, -rock, -sin * a, cos * b, rise - rock, sin * b,
            MathF.Min(1.4f * SkyIslandBodyConfig.MaxPartRise, size * rolls.NextFloat(0.4f, 0.62f)), rock, false));
    }

    private static void LayLedge(List<SkyLobe> lobes, SplitMix64 rolls, float size, float turn)
    {
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        var main = size * rolls.NextFloat(0.6f, 0.76f);
        lobes.Add(Lobe(rolls, 0f, 0f, 0f, main, turn, rolls.NextFloat(0.08f, 0.16f), rolls.NextFloat(0.4f, 0.7f)));

        // The stem stands by the rim and carries the shelf back over the land and out over the drop
        var height = MathF.Max(13f, High(size * rolls.NextFloat(0.34f, 0.5f)));
        var stem = MathF.Max(5f, size * rolls.NextFloat(0.15f, 0.21f));
        var at = main * rolls.NextFloat(0.5f, 0.75f);
        lobes.Add(new SkyLobe(cos * at, height * 0.5f, sin * at, stem, stem * 1.2f, turn, height * 0.75f, height * 0.9f, 4f));
        var shelf = size * rolls.NextFloat(0.36f, 0.46f);
        var lean = MathF.Min(size * Inner - shelf, at * rolls.NextFloat(0.5f, 1.1f));
        lobes.Add(Lobe(rolls, cos * lean, height, sin * lean, shelf, turn, rolls.NextFloat(0.12f, 0.22f), 0.16f) with { Belly = 3.4f });
        if (rolls.NextFloat() < 0.5f) return;

        // A second shelf out of the flank, under the rim on the far side
        var low = size * rolls.NextFloat(0.24f, 0.32f);
        lobes.Add(Lobe(rolls, -cos * (size * Inner - low), -height * 0.7f, -sin * (size * Inner - low), low, turn, 0.16f, 0.24f));
    }

    private static void LayNeck(List<SkyLobe> lobes, List<SkyTube> tubes, SplitMix64 rolls, float size, float turn)
    {
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        var first = size * rolls.NextFloat(0.34f, 0.42f);
        var second = size * rolls.NextFloat(0.2f, 0.32f);
        var rise = High(size * rolls.NextFloat(-0.34f, 0.34f));
        float a = size * Inner - first, b = size * Inner - second;
        lobes.Add(Lobe(rolls, -cos * a, 0f, -sin * a, first, turn, rolls.NextFloat(0.15f, 0.4f), rolls.NextFloat(0.7f, 1.2f)));
        lobes.Add(Lobe(rolls, cos * b, rise, sin * b, second, turn, rolls.NextFloat(0.2f, 0.5f), rolls.NextFloat(0.8f, 1.4f)));
        var rock = MathF.Min(7f, MathF.Max(4f, size * rolls.NextFloat(0.06f, 0.1f)));
        tubes.Add(new SkyTube(-cos * a, -rock, -sin * a, cos * b, rise - rock, sin * b, 0f, rock, false));
    }

    private static void LayShard(List<SkyLobe> lobes, SplitMix64 rolls, float size)
    {
        var main = size * rolls.NextFloat(0.55f, 0.75f);
        lobes.Add(Lobe(rolls, 0f, 0f, 0f, main, 0f, rolls.NextFloat(0.1f, 0.25f), rolls.NextFloat(1.4f, 2f)) with { Belly = 1.5f });
    }

    // The height of a part, kept where its land stays under the most an island rises
    private static float High(float y) => MathF.Min(SkyIslandBodyConfig.MaxPartRise, y);

    // A lobe of a radius, squeezed a little across, its land and hull given as shares of that radius
    private static SkyLobe Lobe(SplitMix64 rolls, float x, float y, float z, float radius, float turn, float top, float bottom) =>
        new(x, y, z, radius, radius * rolls.NextFloat(0.58f, 1f), turn + rolls.NextFloat(-0.8f, 0.8f), MathF.Max(3f, MathF.Min(MaxTop, radius * top)),
            MathF.Max(5f, MathF.Min(MaxBottom, radius * bottom)), rolls.NextFloat(2.1f, 3.2f));

    // The finished plan: its parts with the drums and the bounds round them
    private static SkyIslandPlan Bounded(ulong hash, int tier, SkyIslandForm form, float size, List<SkyLobe> lobes,
        List<SkyTube> tubes, SplitMix64 rolls)
    {
        const float Reach = 1f + SkyIslandPlan.NoiseReach;
        // The rise of the land is flatter than a ball, so the noise carries it farther (SkyLobe.DensityAt)
        var upReach = MathF.Pow(Reach, 4f / 3f) * SkyIslandPlan.MaxRelief;
        float radius = 0f, rise = 0f, drop = 0f;
        var discs = new List<SkyDisc>();
        // No hull so deep that the bounds would cut it off flat
        var deepest = MaxDrop(size) - SkyIslandPlan.Margin - KnollsOf(size);
        foreach (ref var lobe in CollectionsMarshal.AsSpan(lobes))
        {
            lobe = lobe with { Bottom = MathF.Min(lobe.Bottom, MathF.Max(5f, (deepest + lobe.Y) / Reach)) };
            var tilt = lobe.TiltReach;
            radius = MathF.Max(radius, MathF.Sqrt(lobe.X * lobe.X + lobe.Z * lobe.Z) + lobe.Radius * Reach);
            rise = MathF.Max(rise, lobe.Y + lobe.Top * upReach + tilt * Reach);
            drop = MathF.Max(drop, lobe.Bottom * Reach + tilt * Reach - lobe.Y);
            AddDrums(discs, lobe, tilt * 0.8f);
        }

        foreach (var tube in tubes)
        {
            if (tube.Hollow) continue;
            var half = 0.5f * MathF.Sqrt((tube.X1 - tube.X0) * (tube.X1 - tube.X0) + (tube.Z1 - tube.Z0) * (tube.Z1 - tube.Z0));
            var low = MathF.Min(tube.Y0, tube.Y1) - tube.Radius;
            var high = MathF.Max(tube.Y0, tube.Y1) + tube.Bow + tube.Radius;
            radius = MathF.Max(radius, MathF.Max(MathF.Sqrt(tube.X0 * tube.X0 + tube.Z0 * tube.Z0), MathF.Sqrt(tube.X1 * tube.X1 + tube.Z1 * tube.Z1)) + tube.Radius * Reach);
            rise = MathF.Max(rise, high + tube.Radius * SkyIslandPlan.NoiseReach);
            drop = MathF.Max(drop, tube.Radius * SkyIslandPlan.NoiseReach - low);
            discs.Add(new SkyDisc((tube.X0 + tube.X1) * 0.5f, (tube.Z0 + tube.Z1) * 0.5f, half * 0.6f, low, high));
        }

        var stalactites = form == SkyIslandForm.Shard || rolls.NextFloat() < 0.06f;
        if (stalactites) drop += SkyIslandConfig.IslandStalactiteMax;
        var space = rolls.NextFloat();
        var rolled = SkyIslandFeatures.Roll(hash, tier, form, size);
        var depth = Math.Min(MaxDrop(size), (int)MathF.Ceiling(drop + KnollsOf(size)) + SkyIslandPlan.Margin);
        // Never past the lowest an island of the tier can reach, which is what every query looks for
        var hang = Math.Min(SkyIslandFeatures.HangOf(rolled), DeepestOf(tier) - depth);
        // The air a grove or a platform hangs in is its own; a fall takes the air it finds
        if (rolled is SkyIslandFeature.Grove || SkyIslandFeatures.HangsDecks(rolled))
            for (var i = 0; i < discs.Count; i++) discs[i] = discs[i] with { Low = discs[i].Low - hang * 0.8f };
        return new SkyIslandPlan
        {
            Hash = hash, Tier = tier, Form = form, Size = size, Lobes = lobes.ToArray(), Tubes = tubes.ToArray(), Discs = discs.ToArray(),
            Stalactites = stalactites, Rolled = rolled,
            Space = MathUtils.Lerp(SkyIslandBodyConfig.MinSpace, SkyIslandBodyConfig.MaxSpace, space * space),
            Radius = (int)MathF.Ceiling(radius) + SkyIslandPlan.Margin,
            Rise = Math.Min(MaxRise(size), (int)MathF.Ceiling(rise + KnollsOf(size)) + SkyIslandPlan.Margin),
            Drop = depth, Hang = hang,
        };
    }

    // The drums round a lobe: one, or two where its hull hangs deep, the lower one narrower as the hull is, so the air beside
    // a belly stays free for other islands
    private static void AddDrums(List<SkyDisc> discs, in SkyLobe lobe, float tilt)
    {
        const float deep = 24f, share = 0.6f, narrow = 0.84f;
        var radius = lobe.Radius * 1.05f;
        var high = lobe.Y + lobe.Top * 1.15f + tilt;
        var low = lobe.Y - lobe.Bottom * 1.02f - tilt;
        if (lobe.Bottom < deep)
        {
            discs.Add(new SkyDisc(lobe.X, lobe.Z, radius, low, high));
            return;
        }

        var waist = lobe.Y - lobe.Bottom * share - tilt;
        discs.Add(new SkyDisc(lobe.X, lobe.Z, radius, waist, high));
        discs.Add(new SkyDisc(lobe.X, lobe.Z, radius * narrow, low, waist));
    }
}
