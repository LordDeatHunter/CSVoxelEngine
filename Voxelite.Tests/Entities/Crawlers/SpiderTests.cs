using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.Crawlers;

/// <summary>The spiders' rules, driven headless.</summary>
public sealed class SpiderTests
{
    public SpiderTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    // The plateau the climbing tests use: every column from PlateauX on is solid up to PlateauTop
    internal const int PlateauX = 8;
    internal const int PlateauTop = 4;

    private static EntityType TypeOf(bool broodmother) =>
        EntityRegistry.Require(broodmother ? Spider.BroodmotherEntityName : Spider.EntityName);

    private static Spider NewSpider(Vector3 center, bool broodmother = false) =>
        new(TypeOf(broodmother), center, tier: 0, broodmother ? SpiderKind.Broodmother : SpiderKind.Regular, spawnIn: false);

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    // A stone floor with a cliff: a plateau PlateauTop cells high over the far half of the chunk
    internal static ChunkManager Cliff()
    {
        var chunks = StoneFloor();
        var chunk = chunks.Chunks[Vector3.Zero];
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = PlateauX; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        for (var y = 1; y <= PlateauTop; y++)
            chunk.SetBlockRaw(x, y, z, stone, 0);
        return chunks;
    }

    private static Vector3 OnFloor(float x, float z, float floorTop = 1f) =>
        new(x, floorTop + SpiderConfig.SpiderBodySize * 0.5f, z);

    private static StubTarget PlayerOn(float x, float z, float floorTop) =>
        new(StubTarget.EyeAt(new Vector3(x, floorTop, z))) { Effects = new StatusEffectSet() };

    [Fact]
    public void TheStanceSurvivesTheWire()
    {
        // Every face and a spread of headings: the angle and the face index give the heading back
        for (var index = 1; index <= 6; index++)
        {
            var normal = CrawlFrame.NormalOf(index);
            Assert.Equal(index, CrawlFrame.IndexOf(normal));
            for (var angle = -3f; angle <= 3f; angle += 0.5f)
            {
                var heading = CrawlFrame.HeadingOf(normal, angle);
                Assert.True(MathF.Abs(Vector3.Dot(heading, normal)) < 1e-5f, "a heading left its face");
                Assert.True(Vector3.Distance(heading, CrawlFrame.HeadingOf(normal, CrawlFrame.AngleOf(normal, heading))) < 1e-4f);
            }
        }

        // A mirror told the server's surface and facing stands as the server's spider does
        var chunks = Cliff();
        var spider = new Spider(TypeOf(false), OnFloor(6.5f, 8.5f), tier: 2, SpiderKind.Regular, spawnIn: false);
        var target = PlayerOn(12.5f, 8.5f, PlateauTop + 1f);
        for (var i = 0; i < (int)(20f / Dt) && MathF.Abs(spider.SurfaceNormal.Y) > 0.5f; i++)
            spider.Update(Dt, chunks, target);
        Assert.True(MathF.Abs(spider.SurfaceNormal.Y) < 0.5f, "the spider never reached the cliff face");

        var packed = spider.PackStance();
        Assert.Equal(spider.Tier, CaveDifficulty.Clamp((byte)packed));
        var mirror = NewSpider(spider.Position);
        mirror.NetworkSetState(spider.Position, spider.Facing, spider.Health, spider.Velocity);
        mirror.MirrorSurface(CrawlerMob.SurfaceOf(packed));
        Assert.Equal(spider.SurfaceNormal, mirror.SurfaceNormal);
        Assert.Equal(spider.SurfaceIndex, mirror.SurfaceIndex);
    }
}
