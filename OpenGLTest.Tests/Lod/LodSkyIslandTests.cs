using System;
using System.Linq;
using VoxelEngine.Lod;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// The far LOD draws the sky islands (<c>LodTreeProxyEmitter</c>): on every level, a region over an island's or a
/// landmass's center holds island boxes inside the island band that stand over the island's own columns, and the
/// region's height bounds take them in, so they are culled and covered like the rest of the region.
/// </summary>
[Collection("Worldgen seed")]
public sealed class LodSkyIslandTests
{
    public LodSkyIslandTests() => TestContent.EnsureLoaded();

    private static SkyIsland Nearest(Func<SkyIsland, bool> wanted)
    {
        for (var r = 0; r < 12; r++)
        for (var gx = -r; gx <= r; gx++)
        for (var gz = -r; gz <= r; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != r) continue;
            if (SkyLandmasses.TryGetLandmass(gx, gz, out var landmass) && wanted(landmass)) return landmass;
            for (var layer = 0; layer < SkyIslands.Layers; layer++)
                if (SkyIslands.TryGetIsland(gx, gz, out var island, layer) && wanted(island)) return island;
        }

        throw new InvalidOperationException("no such sky island near the origin");
    }

    [Fact]
    public void EveryLevelDrawsTheSkyIslandsInsideTheBand()
    {
        var lake = Nearest(i => i.Shape == SkyIslandShape.Lake && i.Radius > 25f);
        var landmass = Nearest(i => i.IsLandmass);
        for (var level = 0; level < LodRegion.Levels.Length; level++)
        foreach (var island in new[] { lake, landmass })
        {
            var span = LodRegion.Levels[level].RegionBlocks;
            var x = (int)MathF.Floor(island.CenterX);
            var z = (int)MathF.Floor(island.CenterZ);
            // A landmass's center may fall in a rift or a missing plate: take the first of its columns out from there
            for (var d = 0; d < 200 && !SkyIslandGenerator.TryGetColumn(island, x, z, out _, out _); d += 4) x++;
            Assert.True(SkyIslandGenerator.TryGetColumn(island, x, z, out _, out var top), $"{island} has no column found");

            var mesh = LodRegion.BuildMeshData(level, (int)Math.Floor((double)x / span), (int)Math.Floor((double)z / span));
            var sky = mesh.Trees.Instances.Where(t => t.CrownTop > WorldGenerationConfig.SkyIslandBottomY).ToArray();
            Assert.True(sky.Length > 0, $"level {level} draws no island over {island}");
            Assert.All(sky, t => Assert.InRange(t.BaseY, WorldGenerationConfig.SkyIslandBottomY, WorldGenerationConfig.SkyIslandTopY));
            Assert.True(mesh.YMax >= top, $"level {level}'s bounds stop at {mesh.YMax}, under the island's top {top}");
        }
    }
}
