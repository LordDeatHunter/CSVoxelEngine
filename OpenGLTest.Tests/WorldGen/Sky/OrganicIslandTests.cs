using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Islands;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// The organic islands of a Dynamic world: each is one connected body inside its bounds and the sky's band, two never
/// touch, the sky holds small and great ones close together, every form does what it is named for (holes, arches and
/// ledges give a column several spans), lakes and pools hold their water, and what the ground and underside queries
/// answer is what the stamp wrote.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OrganicIslandTests
{
    public OrganicIslandTests() => TestContent.EnsureLoaded();

    private static readonly int[] Seeds = [WorldSeed.Default, WorldSeed.Default + 7];

    private static void ForEachSeed(Action<List<SkyIsland>> body, int reach = 450)
    {
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                var islands = new List<SkyIsland>();
                SkyIslands.CollectIslands(-reach, -reach, reach, reach, islands);
                islands.RemoveAll(i => i.Plan is null);
                body(islands);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void EveryIslandIsOneBodyInsideItsBoundsAndTheSky() => ForEachSeed(islands =>
    {
        foreach (var island in islands)
        {
            var plan = island.Plan!;
            var body = plan.Body;
            Assert.True(body.MinX >= plan.X - plan.Radius && body.MaxX <= plan.X + plan.Radius);
            Assert.True(body.MinZ >= plan.Z - plan.Radius && body.MaxZ <= plan.Z + plan.Radius);
            Assert.InRange(body.LowY, plan.Y - plan.Drop, plan.Y + plan.Rise);
            Assert.InRange(body.HighY, plan.Y - plan.Drop, plan.Y + plan.Rise);
            Assert.True(body.LowY - SkyIslandConfig.SkyVineMaxLength >= WorldGenerationConfig.SkyIslandBottomY);
            Assert.True(body.HighY + SkyIslandConfig.IslandFloraHeadroom <= WorldGenerationConfig.SkyIslandTopY);
            Assert.Equal(SpanCount(body), Connected(body));
        }
    }, reach: 250);

    private static int SpanCount(SkyIslandBody body)
    {
        var count = 0;
        for (var x = body.MinX; x <= body.MaxX; x++)
        for (var z = body.MinZ; z <= body.MaxZ; z++)
            count += body.At(x, z).Length;
        return count;
    }

    // How many spans a walk over touching spans reaches from the first
    private static int Connected(SkyIslandBody body)
    {
        var stack = new Stack<(int X, int Z, int Index)>();
        var seen = new HashSet<(int, int, int)>();
        for (var z = body.MinZ; z <= body.MaxZ && stack.Count == 0; z++)
            if (!body.At(body.MinX, z).IsEmpty) stack.Push((body.MinX, z, 0));
        while (stack.TryPop(out var at))
        {
            if (!seen.Add(at)) continue;
            var span = body.At(at.X, at.Z)[at.Index];
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var beside = body.At(at.X + dx, at.Z + dz);
                for (var i = 0; i < beside.Length; i++)
                    if (beside[i].Bottom <= span.Top && beside[i].Top >= span.Bottom) stack.Push((at.X + dx, at.Z + dz, i));
            }
        }

        return seen.Count;
    }

    [Fact]
    public void TwoIslandsNeverTouch() => ForEachSeed(islands =>
    {
        // Every cell of a coarse grid belongs to one island at most, and so do the cells round it
        var owner = new Dictionary<(int, int), List<(SkyIsland Island, SkySpan Span)>>();
        foreach (var island in islands)
        {
            var body = island.Plan!.Body;
            for (var x = body.MinX - 1; x <= body.MaxX + 1; x++)
            for (var z = body.MinZ - 1; z <= body.MaxZ + 1; z++)
            {
                if (((x + z) & 3) != 0) continue;
                foreach (ref readonly var span in body.At(x, z))
                {
                    if (!owner.TryGetValue((x, z), out var held)) owner[(x, z)] = held = [];
                    foreach (var (other, theirs) in held)
                        Assert.True(other == island || span.Bottom > theirs.Water + 1 || theirs.Bottom > span.Water + 1,
                            $"{span} of one island meets {theirs} of another at {x},{z}");
                    held.Add((island, span));
                }
            }
        }
    });

    [Fact]
    public void GreatAndSmallIslandsLieSideBySide() => ForEachSeed(islands =>
    {
        var widths = islands.Select(i => i.Plan!.Body.MaxX - i.Plan.Body.MinX + 1).ToList();
        Assert.True(widths.Max() > 4 * widths.Min(), $"widths {widths.Min()}..{widths.Max()}");
        // A great island has a small neighbor it could be jumped to from: closer than its own width
        foreach (var great in islands.Where(i => i.Plan!.Tier == 0 && MathF.Abs(i.CenterX) < 250 && MathF.Abs(i.CenterZ) < 250))
            Assert.Contains(islands, i => i.Plan!.Tier > 0
                && MathF.Abs(i.CenterX - great.CenterX) < 2 * great.Radius && MathF.Abs(i.CenterZ - great.CenterZ) < 2 * great.Radius
                && Math.Abs(i.BaseY - great.BaseY) < 2 * great.Radius);
    });

    [Fact]
    public void StrangeFormsPutLandUnderLand() => ForEachSeed(islands =>
    {
        SkyIslandForm[] open = [SkyIslandForm.Pierced, SkyIslandForm.Arch, SkyIslandForm.Ledge];
        foreach (var form in open)
        {
            var those = islands.Where(i => i.Plan!.Form == form).ToList();
            Assert.NotEmpty(those);
            Assert.True(those.Count < islands.Count / 4, $"{form} is not a minority");
            // Most of them have columns with air between two spans of the one island
            Assert.True(those.Count(i => HasStackedLand(i.Plan!.Body)) * 2 >= those.Count, $"most of the form {form} have no land under land");
        }
    });

    private static bool HasStackedLand(SkyIslandBody body)
    {
        for (var x = body.MinX; x <= body.MaxX; x++)
        for (var z = body.MinZ; z <= body.MaxZ; z++)
            if (body.At(x, z).Length > 1) return true;
        return false;
    }

    [Fact]
    public void NoWaterStandsBesideOrOverOpenAir() => ForEachSeed(islands =>
    {
        var wet = 0;
        foreach (var island in islands)
        {
            var body = island.Plan!.Body;
            // The stream of an island that spills is a fluid that never moves, and leaves the land on purpose
            var stream = (body.Spill?.Stream ?? []).Select(c => (c.X, c.Z)).ToHashSet();
            for (var x = body.MinX; x <= body.MaxX; x++)
            for (var z = body.MinZ; z <= body.MaxZ; z++)
                foreach (ref readonly var span in body.At(x, z))
                {
                    if (span.Water == span.Top || stream.Contains((x, z))) continue;
                    wet++;
                    foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        for (var y = span.Top + 1; y <= span.Water; y++)
                            Assert.True(Holds(body.At(x + dx, z + dz), y), $"water at {x},{y},{z} runs out");
                }
        }

        Assert.True(wet > 0, "no island holds water");
    }, reach: 900);

    private static bool Holds(ReadOnlySpan<SkySpan> column, int y)
    {
        foreach (ref readonly var span in column)
            if (y >= span.Bottom && y <= span.Water) return true;
        return false;
    }

    [Fact]
    public void LevelGroundIsLevelDryAndUnderOpenSkyAndTheUndersideIsTheLowestCell() => ForEachSeed(islands =>
    {
        const int half = 4, step = 2;
        var found = 0;
        foreach (var island in islands)
        {
            if (SkyIslandGround.TryFindLevel(island, half, step, 5, out var x, out var z, out var top))
            {
                found++;
                for (var dx = -half; dx <= half; dx++)
                for (var dz = -half; dz <= half; dz++)
                {
                    Assert.True(SkyIslandGenerator.TryGetColumn(island, x + dx, z + dz, out _, out var there, out var water));
                    Assert.Equal(there, water);
                    Assert.InRange(there, top - step, top + step);
                }
            }

            var plan = island.Plan!;
            if (!SkyIslandGround.TryUnderside(island, plan.X, plan.Z, out var bottom)) continue;
            Assert.True(BlockType.IsSolid(SkyIslandGenerator.BlockAt(plan.X, bottom, plan.Z)));
            Assert.False(BlockType.IsSolid(SkyIslandGenerator.BlockAt(plan.X, bottom - 1, plan.Z)));
        }

        Assert.True(found > islands.Count / 4, $"only {found} of {islands.Count} islands have a building spot");
    });

    [Fact]
    public void AnIslandIsTheSameWhicheverIsAskedFirst()
    {
        var first = new List<int>();
        ForEachSeed(islands => first.AddRange(islands.Select(Print)), reach: 200);
        var second = new List<int>();
        ForEachSeed(islands =>
        {
            // From the far end back, after another part of the sky was asked
            SkyIslands.CollectIslands(700, 700, 900, 900, new List<SkyIsland>());
            second.AddRange(islands.AsEnumerable().Reverse().Select(Print).Reverse());
        }, reach: 200);
        Assert.Equal(first, second);
    }

    private static int Print(SkyIsland island)
    {
        var hash = new HashCode();
        var body = island.Plan!.Body;
        for (var x = body.MinX; x <= body.MaxX; x++)
        for (var z = body.MinZ; z <= body.MaxZ; z++)
            foreach (ref readonly var span in body.At(x, z)) hash.Add((x, z, span));
        return hash.ToHashCode();
    }
}
