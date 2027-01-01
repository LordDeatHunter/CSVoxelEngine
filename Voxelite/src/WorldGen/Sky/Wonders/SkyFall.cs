using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures.Citadels;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// The water of an island that spills (<see cref="FallDigger"/>): the stream in its bed and the fall over the rim, which
/// frays into spray far below and ends in the air, clear of any land under it. All of it is the still fluid
/// <c>skyfall</c>, which the simulation never touches: it costs nothing once laid, no block broken beside it lets it out,
/// and what lies under it stays dry. A falling cell's state holds how thin the water has become (<see cref="Veil"/>), which
/// the mesher hands to the shader. Pure.
/// </summary>
internal static class SkyFall
{
    internal static readonly ushort Water = ContentRegistry.RequireBlock("skyfall").Id;

    /// <summary>The state of a falling cell thinned out by <paramref name="veil"/>, 0 whole to 7 the last of the spray.</summary>
    internal static byte Veil(int veil) => (byte)(FluidState.Falling | Math.Clamp(veil, 0, FluidState.MaxLevel));

    /// <summary>How thin a fall is at a share of its way down, 0 whole to 1 gone.</summary>
    internal static float ThinnessAt(float down) => MathUtils.SmoothStep(0.3f, 1f, down);

    internal static SkyGrowth Grow(SkyIslandPlan plan)
    {
        var body = plan.Body;
        if (body.Spill is not { } spill) return SkyGrowth.None;
        var cells = new List<TreeCell>();
        LayStream(cells, spill);
        Fall(cells, plan, body, spill);
        return new SkyGrowth(cells);
    }

    // The stream's surface sinks a little along each level run, so it is seen to flow, and tumbles where the bed steps down
    private static void LayStream(List<TreeCell> cells, SkySpill spill)
    {
        var run = 0;
        var row = int.MaxValue;
        (int X, int Z) last = default;
        foreach (var (x, z, water, from) in spill.Stream)
        {
            var along = (x * spill.Out.X, z * spill.Out.Z);
            if (water != row) (row, run) = (water, 0);
            else if (along != last) run++;
            last = along;
            cells.Add(new TreeCell(x, water, z, Water, from > water ? FluidState.Falling : FluidState.Flowing(Math.Min(1 + run / 2, 4))));
            for (var y = water + 1; y <= from; y++) cells.Add(new TreeCell(x, y, z, Water, y == from ? FluidState.Flowing(3) : FluidState.Falling));
        }
    }

    private static void Fall(List<TreeCell> cells, SkyIslandPlan plan, SkyIslandBody body, SkySpill spill)
    {
        var hash = SplitMix64.Mix(plan.Hash + 130);
        var half = spill.Lanes.Length / 2;
        var lip = spill.Lanes[half];
        var wanted = MathUtils.Lerp(SkyWonderConfig.FallMaxLength * 0.65f, SkyWonderConfig.FallMaxLength, SplitMix64.Unit(hash, 0));
        var end = Math.Max(lip.Row - (int)wanted, HighestEnd(plan, body, spill, half + 2));
        var length = lip.Row - end;
        if (length < 4) return;

        // The spray drifts out past the lanes it left the land in, on both sides and before it
        for (var lane = -half - 1; lane <= half + 1; lane++)
        for (var deep = 0; deep < 3; deep++)
        {
            var edge = Math.Abs(lane) > half;
            var from = spill.Lanes[Math.Clamp(lane + half, 0, spill.Lanes.Length - 1)];
            int x = from.X + spill.Out.X * deep + (edge ? spill.Across.X * Math.Sign(lane) : 0);
            int z = from.Z + spill.Out.Z * deep + (edge ? spill.Across.Z * Math.Sign(lane) : 0);
            var roll = SplitMix64.Unit(hash, 10 + (lane + 4) * 3 + deep);
            // The middle of the sheet is thick from the lip on; its edges and its face only start lower down, as spray
            var spray = edge || deep == 2 || deep == 1 && Math.Abs(lane) == half;
            var start = spray ? (int)(length * MathUtils.Lerp(0.18f, 0.4f, roll)) : deep;
            var stop = (int)(length * (edge || deep == 2 ? MathUtils.Lerp(0.55f, 0.85f, roll) : lane == 0 ? 1f : MathUtils.Lerp(0.78f, 0.98f, roll)));
            for (var i = start; i <= stop; i++)
            {
                var y = from.Row - i;
                if (!IsAir(body, x, y, z)) continue;
                var whole = ThinnessAt(i / (float)stop);
                var thin = spray ? MathF.Max(whole, 1f - MathUtils.SmoothStep(0f, 0.25f, (i - start) / (float)Math.Max(1, stop - start)) * 0.45f) : whole;
                var state = i == 0 ? FluidState.Flowing(3) : Veil((int)(thin * 7.99f));
                cells.Add(new TreeCell(x, y, z, Water, state));
            }
        }
    }

    // The row the fall must end over: clear of the trees and roofs of any land under it, and of a citadel
    private static int HighestEnd(SkyIslandPlan plan, SkyIslandBody body, SkySpill spill, int beside)
    {
        var lip = spill.Lanes[spill.Lanes.Length / 2];
        var low = Math.Max(WorldGenerationConfig.SkyIslandBottomY + 1, plan.Y - plan.Drop - plan.Hang);
        var end = low;
        Span<(int Bottom, int Top)> spans = stackalloc (int, int)[SkyIslandGenerator.MaxSpans];
        int midX = lip.X + spill.Out.X * 2, midZ = lip.Z + spill.Out.Z * 2;
        var land = new NearbyLand(midX - beside, midZ - beside, midX + beside, midZ + beside, low - SkyWonderConfig.FallClearance, lip.Row);
        for (var dx = -beside; dx <= beside; dx++)
        for (var dz = -beside; dz <= beside; dz++)
        {
            int x = midX + dx, z = midZ + dz;
            foreach (var (bottom, top) in spans[..land.CollectSpans(x, z, spans)])
                if (top < lip.Row - 3 && !IsOwn(body, x, z, bottom)) end = Math.Max(end, top + SkyWonderConfig.FallClearance);
        }

        while (end < lip.Row && WorldFeatureConfig.CitadelsEnabled
               && SkyCitadels.Meets(lip.X - beside, end, lip.Z - beside, lip.X + beside, lip.Row, lip.Z + beside)) end += 16;
        return end;
    }

    private static bool IsOwn(SkyIslandBody body, int x, int z, int bottom)
    {
        foreach (ref readonly var span in body.At(x, z))
            if (span.Bottom == bottom) return true;
        return false;
    }

    private static bool IsAir(SkyIslandBody body, int x, int y, int z)
    {
        foreach (ref readonly var span in body.At(x, z))
            if (y >= span.Bottom && y <= span.Top) return false;
        return true;
    }
}
