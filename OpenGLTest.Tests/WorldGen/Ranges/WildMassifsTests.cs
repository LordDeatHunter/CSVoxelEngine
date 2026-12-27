using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>The wild massifs' rules (<see cref="WildMassifs"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WildMassifsTests
{
    private const int CellSpan = 14;

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<WildMassifSite> Sites()
    {
        var sites = new List<WildMassifSite>();
        for (var gx = -CellSpan; gx < CellSpan; gx++)
        for (var gz = -CellSpan; gz < CellSpan; gz++)
            if (WildMassifs.SiteAt(gx, gz) is { } site) sites.Add(site);
        return sites;
    }

    [Fact]
    public void ColumnsArePureWhateverTheOrder()
    {
        WithDynamic(() =>
        {
            var points = new List<(float X, float Z)>();
            var random = new Random(5);
            foreach (var site in Sites())
                for (var i = 0; i < 60; i++)
                    points.Add((site.CenterX + (random.NextSingle() - 0.5f) * 2f * site.Reach,
                        site.CenterZ + (random.NextSingle() - 0.5f) * 2f * site.Reach));
            var first = points.Select(p => WildMassifs.Sample(p.X, p.Z)).ToArray();

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = points.Count - 1; i >= 0; i--)
            {
                var again = WildMassifs.Sample(points[i].X, points[i].Z);
                Assert.Equal(BitConverter.SingleToInt32Bits(first[i].Target), BitConverter.SingleToInt32Bits(again.Target));
                Assert.Equal(BitConverter.SingleToInt32Bits(first[i].Fade), BitConverter.SingleToInt32Bits(again.Fade));
                Assert.Equal(first[i].Bare, again.Bare);
            }
        });
    }
}
