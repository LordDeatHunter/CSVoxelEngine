using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures.Citadels;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures.Citadels;

/// <summary>
/// The sky citadels (<see cref="SkyCitadels"/>): a site has its keep and at least one tower, each on its own island within
/// reach, its bridges no steeper than the limit; a bridge's deck is walkable all the way, never rising more than half a row
/// between neighboring columns, with head room over it; the keep holds the relic's vault chest; and the stamp equals the
/// point query across chunk seams.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyCitadelTests
{
    public SkyCitadelTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    private static List<CitadelSite> Sites(int want)
    {
        var sites = new List<CitadelSite>();
        for (var r = 0; r < 8 && sites.Count < want; r++)
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == r && SkyCitadels.SiteOf(cx, cz) is { } site)
                sites.Add(site);
        Assert.True(sites.Count > 0, "no citadel found");
        return sites;
    }

    private static float Walk(CitadelSite site, int x, int z)
    {
        // The walking surface of a bridge column: a full plank's top, or a half slab's
        for (var y = site.MaxY; y >= site.MinY; y--)
        {
            var cell = SkyCitadels.CellAt(site, x, y, z);
            if (cell <= 0) continue;
            var block = BlockType.ById[StructureCell.BlockOf(cell)]!;
            return block.Name.Contains("Slab", StringComparison.OrdinalIgnoreCase) ? y + 0.5f : y + 1f;
        }
        return float.NaN;
    }

    [Fact]
    public void ACitadelHasItsKeepAndATowerJoinedByBridgesNoSteeperThanTheLimit()
    {
        foreach (var site in Sites(3))
        {
            Assert.InRange(site.Towers.Count, 1, WorldFeatureConfig.CitadelMaxTowers);
            Assert.Equal(site.Towers.Count, site.Bridges.Count);
            foreach (var tower in site.Towers)
            {
                var d = MathF.Sqrt((tower.X - site.Keep.X) * (tower.X - site.Keep.X) + (tower.Z - site.Keep.Z) * (tower.Z - site.Keep.Z));
                Assert.True(d <= WorldFeatureConfig.CitadelLinkMaxDistance + 1);
            }
            foreach (var bridge in site.Bridges)
                Assert.True(Math.Abs(bridge.ToY - bridge.FromY) <= bridge.Steps * WorldFeatureConfig.CitadelMaxSlope);
            var vault = ContentRegistry.RequireBlock("citadel_vault_chest").Id;
            Assert.Contains(Enumerable.Range(0, site.Keep.Template.Height).SelectMany(y =>
                    Enumerable.Range(0, site.Keep.Template.Size).SelectMany(x =>
                        Enumerable.Range(0, site.Keep.Template.Size).Select(z => site.Keep.Template.CellAt(0, x, y, z)))),
                cell => cell >= 0 && StructureCell.BlockOf(cell) == vault);
        }
    }

    [Fact]
    public void ABridgeDeckIsWalkableHalfAStepAtATimeWithHeadRoom()
    {
        foreach (var site in Sites(3))
        foreach (var bridge in site.Bridges)
        {
            float? last = null;
            for (var i = 0; i <= bridge.Steps; i++)
            {
                var t = i / (float)Math.Max(1, bridge.Steps);
                var x = (int)MathF.Round(bridge.FromX + (bridge.ToX - bridge.FromX) * t);
                var z = (int)MathF.Round(bridge.FromZ + (bridge.ToZ - bridge.FromZ) * t);
                if (site.Buildings.Any(b => Math.Abs(x - b.X) <= b.Template.Half && Math.Abs(z - b.Z) <= b.Template.Half)) continue;
                var walk = Walk(site, x, z);
                Assert.False(float.IsNaN(walk), $"no deck at ({x}, {z})");
                if (last is { } previous) Assert.InRange(Math.Abs(walk - previous), 0f, 0.5f);
                last = walk;
                for (var dy = 0; dy < 2; dy++)
                    Assert.Equal(BlockType.Air, StructureCell.BlockOf(SkyCitadels.CellAt(site, x, (int)MathF.Ceiling(walk) + dy, z)));
            }
        }
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeams()
    {
        const ushort sentinel = 1;
        var site = Sites(1)[0];
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var wrote = 0;
        var bridge = site.Bridges[0];
        // The keep and its first bridge's start, chunk by chunk
        for (var x0 = (Math.Min(site.Keep.X, bridge.FromX) - 12) & ~Chunk.SizeMask; x0 <= Math.Max(site.Keep.X, bridge.FromX) + 12; x0 += Chunk.Size)
        for (var z0 = (Math.Min(site.Keep.Z, bridge.FromZ) - 12) & ~Chunk.SizeMask; z0 <= Math.Max(site.Keep.Z, bridge.FromZ) + 12; z0 += Chunk.Size)
        for (var y0 = (site.Keep.OriginY - 2) & ~Chunk.SizeMask; y0 <= site.Keep.OriginY + site.Keep.Template.Height; y0 += Chunk.Size)
        {
            Array.Fill(blocks, sentinel);
            byte[]? state = null;
            SkyCitadels.Stamp(blocks, ref state, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var expected = sentinel;
                // Another citadel never reaches this one's keep
                var cell = SkyCitadels.CellAt(site, x0 + x, y0 + y, z0 + z);
                if (cell >= 0)
                {
                    expected = StructureCell.BlockOf(cell);
                    wrote++;
                }
                Assert.Equal(expected, blocks[Chunk.Idx(x, y, z)]);
            }
        }
        Assert.True(wrote > 0);
    }
}
