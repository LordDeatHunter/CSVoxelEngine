using System;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// The shrine on the surface: stepped tiers of weathered stone with a fretted edge and masks set in their sides, a stair up
/// the front between two serpents, and on top a chamber with a dark doorway where the way down begins. Roots and vines hang
/// over it, and some have partly fallen in, never on the way. In the frame of <see cref="ShrineTempleShape"/>.
/// </summary>
internal static class ShrineTemple
{
    private const int SampleStep = 4;

    /// <summary>The ground a shrine stands on is higher than this, off the shores.</summary>
    internal const int LowestGround = WorldGenerationConfig.SeaLevel + WorldGenerationConfig.BeachAboveSeaLevel;

    /// <summary>Everything it writes, in the world.</summary>
    internal static ShrineBox Bounds(ShrineTempleShape shape, in ShrineFrame frame) =>
        frame.Box(-shape.Half - 1, -shape.Rise - 2, shape.Back - 1, shape.Half + 1, shape.Top, shape.StairFoot + 2);

    /// <summary>The level the shrine stands on when its last stair ends in the column of <paramref name="frame"/>: the
    /// middle of the ground under it, when all of it is dry jungle nearly on one level.</summary>
    internal static bool TryLevel(ShrineLand land, ShrineTempleShape shape, in ShrineFrame frame, out int ground)
    {
        ground = 0;
        int half = shape.Half + SampleStep, back = shape.Back - SampleStep, front = shape.StairFoot + SampleStep + 2;
        // The corners first: most places fail there
        if (Spread(land, frame, half, back, front, Math.Max(half, front - back)) > JungleShrineConfig.MaxGroundSpread) return false;
        if (Spread(land, frame, half, back, front, SampleStep) > JungleShrineConfig.MaxGroundSpread) return false;

        Span<int> heights = stackalloc int[128];
        var count = 0;
        for (var u = -half; u <= half; u += SampleStep)
        for (var v = back; v <= front; v += SampleStep)
        {
            var (x, _, z) = frame.At(u, 0, v);
            if (TerrainGenerator.BiomeWeights(x, z, out _, out _) != Biome.Jungle) return false;
            if (count < heights.Length) heights[count++] = land.GroundAt(x, z);
        }
        heights[..count].Sort();
        ground = heights[count / 2];
        if (ground <= LowestGround) return false;

        // No water under it or under the ground eased round it, whose bank would open
        const int eased = JungleShrineConfig.GroundBlend + 2;
        for (var u = -shape.Half - eased; u <= shape.Half + eased; u += SampleStep)
        for (var v = shape.Back - eased; v <= shape.StairFoot + eased + 2; v += SampleStep)
        {
            var (x, _, z) = frame.At(u, 0, v);
            if (ShrineLand.IsWet(x, z)) return false;
        }

        var body = Bounds(shape, frame with { Y = ground + 1 + shape.Rise });
        const int clear = JungleShrineConfig.SpawnClear;
        return !body.MeetsColumns(-clear, -clear, clear, clear)
               && Features.SurfaceClearance.Allows(ground, shape.Rise + shape.Top + 1)
               && !TerrainErg.Intersects(body.MinX, body.MinZ, body.MaxX, body.MaxZ)
               && !Volcanoes.VolcanoSites.IntersectsGuard(body.MinX, body.MinZ, body.MaxX, body.MaxZ);
    }

    private static int Spread(ShrineLand land, in ShrineFrame frame, int half, int back, int front, int step)
    {
        int low = int.MaxValue, high = int.MinValue;
        for (var u = -half; u <= half; u += Math.Min(step, 2 * half))
        for (var v = back; v <= front; v += Math.Min(step, front - back))
        {
            var (x, _, z) = frame.At(u, 0, v);
            var ground = land.GroundAt(x, z);
            low = Math.Min(low, ground);
            high = Math.Max(high, ground);
            if (high - low > JungleShrineConfig.MaxGroundSpread) return high - low;
        }
        return high - low;
    }

    /// <summary>Eases the land's height at column (<paramref name="x"/>, <paramref name="z"/>) to the shrine's level under
    /// and round it; whether the column is one of these.</summary>
    internal static bool Shape(JungleShrineSite site, int x, int z, ref int height)
    {
        var shape = site.Shape;
        var (u, v) = site.Temple.Local(x, z);
        var du = Math.Max(0, Math.Abs(u) - shape.Half - 1);
        var dv = Math.Max(0, Math.Max(shape.Back - 1 - v, v - shape.StairFoot - 3));
        var away = Math.Max(du, dv);
        if (away > JungleShrineConfig.GroundBlend) return false;
        var ground = site.Temple.Y - shape.Rise - 1;
        var share = MathUtils.SmoothStep(0f, JungleShrineConfig.GroundBlend + 1, away);
        height = (int)MathF.Round(MathUtils.Lerp(ground, height, share));
        return true;
    }

    /// <summary>Builds the stone of it. The chamber's inside is cleared by <see cref="Hollow"/>, after the way's walls.</summary>
    internal static void Build(ShrineCanvas canvas, ShrineTempleShape shape, ShrineFrame frame)
    {
        for (var tier = 0; tier < shape.Tiers; tier++) BuildTier(canvas, shape, frame, tier);
        BuildStairs(canvas, shape, frame);
        BuildChamber(canvas, shape, frame);
    }

    private static void BuildTier(ShrineCanvas canvas, ShrineTempleShape shape, ShrineFrame frame, int tier)
    {
        const int run = ShrineTempleShape.TierRun, rows = ShrineTempleShape.TierHeight;
        int half = ShrineTempleShape.TopHalf + tier * run, back = ShrineTempleShape.TopBack - tier * run,
            front = ShrineTempleShape.TopFront + tier * run;
        var middle = (back + front) / 2;
        int top = -tier * rows - 1, bottom = -(tier + 1) * rows;
        // The lowest tier's foot goes one row into the ground
        if (tier == shape.Tiers - 1) bottom--;
        for (var h = bottom; h <= top; h++)
        for (var u = -half; u <= half; u++)
        for (var v = back; v <= front; v++)
        {
            var at = frame.At(u, h, v);
            var side = Math.Abs(u) == half;
            var end = v == back || v == front;
            if (side && end) canvas.Set(at, ShrinePalette.Pillar);
            else if ((side || end) && h == top) canvas.Set(at, ShrinePalette.Fret);
            else if (end && h == top - 2 && u % 4 == 0) ShrineCarvings.InRow(canvas, frame, u, h, v, back: v == back);
            else if (side && h == top - 2 && (v - middle) % 4 == 0) CarveSide(canvas, frame, u, h, v, middle);
            else canvas.Wall(at, h == top ? 0.42f : side || end ? 0.24f : 0f);
        }
        // Fires at the front corners of each tier
        foreach (var u in (ReadOnlySpan<int>)[-half, half])
        {
            canvas.Set(frame.At(u, top + 1, front), ShrinePalette.Pillar);
            canvas.Set(frame.At(u, top + 2, front), ShrinePalette.Brazier);
        }
    }

    // A stone of the row along a tier's side, like those of its front: the middle one a mask, the others looking to it
    private static void CarveSide(ShrineCanvas canvas, in ShrineFrame frame, int u, int h, int v, int middle)
    {
        var (outX, outZ) = (-frame.DZ * Math.Sign(u), frame.DX * Math.Sign(u));
        var toMiddle = Math.Sign(middle - v);
        if (toMiddle == 0) ShrineCarvings.Mask(canvas, frame.At(u, h, v), outX, outZ);
        else ShrineCarvings.Serpent(canvas, frame.At(u, h, v), outX, outZ, frame.DX * toMiddle, frame.DZ * toMiddle);
    }

    private static void BuildStairs(ShrineCanvas canvas, ShrineTempleShape shape, ShrineFrame frame)
    {
        const int half = ShrineTempleShape.StairHalf;
        for (var step = 0; step < shape.Rise; step++)
        {
            var v = ShrineTempleShape.TopFront + 1 + step;
            var h = -1 - step;
            for (var u = -half - 1; u <= half + 1; u++)
            {
                for (var below = -shape.Rise - 1; below < h; below++) canvas.Wall(frame.At(u, below, v));
                if (Math.Abs(u) > half)
                {
                    canvas.Set(frame.At(u, h, v), ShrinePalette.Stone);
                    canvas.Set(frame.At(u, h + 1, v), ShrinePalette.Slab);
                    continue;
                }
                canvas.Set(frame.At(u, h, v), ShrinePalette.Stairs, frame.Back);
                for (var above = 1; above <= 4; above++) canvas.Clear(frame.At(u, h + above, v));
            }
        }
        // The serpents whose bodies the sides of the stair are, their heads turned to each other over its foot
        foreach (var u in (ReadOnlySpan<int>)[-half - 1, half + 1])
        {
            canvas.Set(frame.At(u, -shape.Rise - 1, shape.StairFoot + 1), ShrinePalette.Stone);
            for (var h = -shape.Rise; h <= -shape.Rise + 1; h++) ShrineCarvings.InRow(canvas, frame, u, h, shape.StairFoot + 1);
        }
        for (var u = -half; u <= half; u++) canvas.Wall(frame.At(u, -shape.Rise - 1, shape.StairFoot + 1), 0.5f);
    }

    private static void BuildChamber(ShrineCanvas canvas, ShrineTempleShape shape, ShrineFrame frame)
    {
        const int half = ShrineTempleShape.ChamberHalf + 1, back = ShrineTempleShape.ChamberBack - 1,
            front = ShrineTempleShape.ChamberFront + 1, height = ShrineTempleShape.ChamberHeight;
        for (var u = -half; u <= half; u++)
        for (var v = back; v <= front; v++)
        for (var h = 0; h < height; h++)
        {
            var side = Math.Abs(u) == half;
            var end = v == back || v == front;
            if (!side && !end) continue;
            var post = side && end || v == front && Math.Abs(u) == 2 || shape.OpenTop && (side ? (v - back) % 3 == 0 : Math.Abs(u) == 2);
            if (post) canvas.Set(frame.At(u, h, v), ShrinePalette.Pillar);
            else if (h == height - 1 && v == front && u == 0) ShrineCarvings.InRow(canvas, frame, u, h, v);
            else if (h == height - 1) canvas.Set(frame.At(u, h, v), ShrinePalette.Fret);
            else if (v == front && Math.Abs(u) < 2) canvas.Clear(frame.At(u, h, v));
            else if (shape.OpenTop && h > 0 && v != back) canvas.Clear(frame.At(u, h, v));
            else if (h == 2 && side && v % 3 == 0) ShrineCarvings.Mask(canvas, frame.At(u, h, v), -frame.DZ, frame.DX);
            else canvas.Wall(frame.At(u, h, v), 0.2f);
        }

        // The roof, one block out over the walls; an open one has only its rim left
        for (var u = -half - 1; u <= half + 1; u++)
        for (var v = back - 1; v <= front + 1; v++)
        {
            var rim = Math.Abs(u) >= half || v <= back || v >= front;
            if (shape.OpenTop && !rim) continue;
            var outer = Math.Abs(u) > half || v < back || v > front;
            canvas.Set(frame.At(u, height, v), outer ? ShrinePalette.Slab : ShrinePalette.Stone);
            if (!outer && !shape.OpenTop) canvas.Wall(frame.At(u, height + 1, v), 0.45f);
        }
        if (shape.OpenTop) return;
        // The comb: a row of masks standing on the roof
        for (var u = -half + 1; u <= half - 1; u++)
        for (var h = 2; h <= 4; h++)
        {
            if (h == 3 && (u & 1) != 0 || h == 4 && Math.Abs(u) > 2) continue;
            if (h == 3) ShrineCarvings.Mask(canvas, frame.At(u, height + h, -2), frame.DX, frame.DZ);
            else canvas.Set(frame.At(u, height + h, -2), ShrinePalette.Fret);
        }
    }

    /// <summary>Clears the chamber's inside, then lets the years at it: what has fallen in, and what grows over it.</summary>
    internal static void Hollow(ShrineCanvas canvas, ShrineTempleShape shape, ShrineFrame frame)
    {
        for (var u = -ShrineTempleShape.ChamberHalf; u <= ShrineTempleShape.ChamberHalf; u++)
        for (var v = ShrineTempleShape.ChamberBack; v <= ShrineTempleShape.ChamberFront; v++)
        for (var h = 0; h < ShrineTempleShape.ChamberHeight; h++)
            canvas.Clear(frame.At(u, h, v));
        if (shape.Fallen) Fall(canvas, shape, frame);
        Overgrow(canvas, shape, frame);
    }

    // One upper back corner has come down: a round bite out of the chamber and the tier under it, rubble at its foot
    private static void Fall(ShrineCanvas canvas, ShrineTempleShape shape, ShrineFrame frame)
    {
        var side = (canvas.Hash & 1) == 0 ? 1 : -1;
        const int reach = 6;
        int cu = side * (ShrineTempleShape.ChamberHalf + 3), cv = ShrineTempleShape.ChamberBack - 1, ch = ShrineTempleShape.ChamberHeight;
        for (var u = cu - reach; u <= cu + reach; u++)
        for (var v = cv - reach; v <= cv + reach; v++)
        for (var h = 0; h <= shape.Top; h++)
        {
            var at = frame.At(u, h, v);
            if (canvas.BlockAt(at) is null or BlockType.Air) continue;
            float du = u - cu, dv = v - cv, dh = (h - ch) * 1.1f;
            if (MathF.Sqrt(du * du + dv * dv + dh * dh) < reach - 1.6f * canvas.Roll(at, 5)) canvas.Clear(at);
        }
        // What fell lies on the ledge behind and beside the chamber
        for (var u = 0; u <= 6; u++)
        for (var v = ShrineTempleShape.TopBack; v <= ShrineTempleShape.ChamberBack - 2; v++)
        {
            var at = frame.At(side * u, 0, v);
            if (canvas.BlockAt(at) is null or BlockType.Air && canvas.Roll(at, 6) < 0.4f)
                canvas.Set(at, canvas.Roll(at, 7) < 0.5f ? ShrinePalette.Cracked : ShrinePalette.Mossy);
        }
    }

    // Roots and vines down the walls of the tiers and the chamber
    private static void Overgrow(ShrineCanvas canvas, ShrineTempleShape shape, ShrineFrame frame)
    {
        for (var tier = -1; tier < shape.Tiers; tier++)
        {
            var chamber = tier < 0;
            var half = chamber ? ShrineTempleShape.ChamberHalf + 1 : ShrineTempleShape.TopHalf + tier * ShrineTempleShape.TierRun;
            var back = chamber ? ShrineTempleShape.ChamberBack - 1 : ShrineTempleShape.TopBack - tier * ShrineTempleShape.TierRun;
            var front = chamber ? ShrineTempleShape.ChamberFront + 1 : ShrineTempleShape.TopFront + tier * ShrineTempleShape.TierRun;
            var top = chamber ? ShrineTempleShape.ChamberHeight - 1 : -tier * ShrineTempleShape.TierHeight - 1;
            for (var v = back; v <= front; v++)
            {
                Hang(canvas, frame, half, top, v, 1, 0, frame.Right);
                Hang(canvas, frame, -half, top, v, -1, 0, frame.Left);
            }
            for (var u = -half; u <= half; u++)
            {
                Hang(canvas, frame, u, top, back, 0, -1, frame.Back);
                // The front's middle stays open: the stair and the doorway
                if (Math.Abs(u) > ShrineTempleShape.StairHalf + 1) Hang(canvas, frame, u, top, front, 0, 1, frame.Forward);
            }
        }
    }

    private static void Hang(ShrineCanvas canvas, in ShrineFrame frame, int u, int top, int v, int du, int dv, byte facing)
    {
        var head = frame.At(u, top, v);
        var roll = canvas.Roll(head, 3);
        if (roll > 0.42f) return;
        var id = roll < 0.24f ? ShrinePalette.Roots : ShrinePalette.Vine;
        var length = 1 + (int)(canvas.Roll(head, 4) * ShrineTempleShape.TierHeight);
        for (var h = top; h > top - length; h--)
        {
            var at = frame.At(u + du, h, v + dv);
            if (!canvas.IsWall(frame.At(u, h, v)) || canvas.BlockAt(at) is not (null or BlockType.Air)) return;
            canvas.Set(at, id, facing);
        }
    }
}
