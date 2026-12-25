using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The small flyers' rules: a cave bat roosts under a dark ceiling and whoever comes near (or a blow) bursts
/// it into flight, a surface bat never roosts; a hummingbird goes from flower to flower; the wind seed is the sky
/// meadows' own.</summary>
public sealed class SmallFlyerTests
{
    private const float Dt = 1f / 60f;
    private const int CeilingY = 6;

    public SmallFlyerTests() => TestContent.EnsureLoaded();

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);

    // A stone floor at y = 0 under a stone ceiling at CeilingY
    private static ChunkManager Cave()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = MobTestWorld.WideFloor(stone);
        foreach (var chunk in chunks.Chunks.Values)
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, CeilingY, z, stone, 0);
        return chunks;
    }

    [Fact]
    public void ACaveBatRoostsUnderACeilingAndWhoeverComesNearWakesIt()
    {
        var chunks = Cave();
        var manager = NewManager();
        var drops = new DropManager();
        var bat = Assert.IsType<Bat>(manager.Spawn(Bat.CaveBatName, new Vector3(8.5f, 3f, 8.5f), spawnIn: false));
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(8.5f, 1f, 8.5f))) { IsFlying = true };
        var targets = new List<IMobTarget> { player };
        bool Run(float seconds, Func<bool> done)
        {
            for (var t = 0f; t < seconds && !done(); t += Dt) manager.Update(Dt, chunks, drops, targets);
            return done();
        }

        // Its flight over, it goes up and hangs just under the ceiling; a flying player below is nothing to it
        Assert.True(Run(WildlifeConfig.BatFlightMaxSeconds + 30f, () => bat.IsHanging),
            $"it never roosted: at {bat.Position}, roost {bat.Roost}");
        Assert.InRange(bat.Position.Y, CeilingY - 1f, CeilingY);
        var mirror = (Bat)WildlifeSpecies.Create(bat.Type, bat.Position, spawnIn: false)!;
        mirror.MirrorNetPosture(bat.NetPosture);
        Assert.True(mirror.IsHanging);
        Assert.False(Run(2f, () => !bat.IsHanging), "a flying player woke it");

        // On foot under it they wake it
        player.IsFlying = false;
        player.Eye = StubTarget.EyeAt(new Vector3(bat.Position.X + 1f, 1f, bat.Position.Z));
        Assert.True(Run(1f, () => !bat.IsHanging), "a player beside it left it hanging");
        mirror.MirrorNetPosture(bat.NetPosture);
        Assert.False(mirror.IsHanging);
        Assert.Equal(0, player.DamageTaken);
    }

    [Fact]
    public void ABatOnlyRoostsUnderADarkCeilingAndTheSurfaceBatNever()
    {
        var open = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        Assert.Null(Bat.FindRoost(open, new Vector3(8.5f, 3f, 8.5f), WildlifeConfig.BatHeight));

        var cave = Cave();
        var roost = Bat.FindRoost(cave, new Vector3(8.5f, 3f, 8.5f), WildlifeConfig.BatHeight);
        Assert.NotNull(roost);
        Assert.True(roost.Value.Y + WildlifeConfig.BatHeight * 0.5f < CeilingY, "the roost is inside the ceiling");
        Assert.Null(Bat.FindRoost(cave, new Vector3(8.5f, CeilingY - WildlifeConfig.BatRoostScanBlocks - 2f, 8.5f),
            WildlifeConfig.BatHeight));

        Assert.True(Bat.Roosts(WildlifeKind.CaveBat));
        Assert.False(Bat.Roosts(WildlifeKind.Bat));
    }

    [Fact]
    public void AHummingbirdGoesFromFlowerToFlower()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var from = new Vector3(8.5f, 2.5f, 8.5f);
        var random = new Random(4);
        Assert.Null(NectarVisit.Next(chunks, from, null, random));

        var flower = ContentRegistry.RequireBlock("rose").Id;
        var origin = chunks.Chunks[Vector3.Zero];
        origin.SetBlockRaw(6, 1, 8, flower, 0);
        Assert.Equal((6, 1, 8), NectarVisit.Next(chunks, from, null, random));
        // The only one in bloom is visited again
        Assert.Equal((6, 1, 8), NectarVisit.Next(chunks, from, (6, 1, 8), random));

        // With another about, never the one it just left
        origin.SetBlockRaw(11, 1, 9, flower, 0);
        for (var i = 0; i < 20; i++)
            Assert.Equal((11, 1, 9), NectarVisit.Next(chunks, from, (6, 1, 8), random));

        // A plain plant is no flower
        Assert.False(BlockType.ById[ContentRegistry.RequireBlock("tall_grass").Id]!.Nectar);

        // The bird itself ends up hovering over one of them
        var manager = NewManager();
        var drops = new DropManager();
        var bird = Assert.IsType<Hummingbird>(manager.Spawn(Hummingbird.EntityName, from, spawnIn: false));
        var far = new StubTarget(StubTarget.EyeAt(new Vector3(-30.5f, 1f, -30.5f)));
        var hovered = false;
        for (var t = 0f; t < 20f && !hovered; t += Dt)
        {
            manager.Update(Dt, chunks, drops, [far]);
            hovered = bird.Flower is { } cell
                      && Vector2.Distance(new Vector2(bird.Position.X, bird.Position.Z), new Vector2(cell.X + 0.5f, cell.Z + 0.5f)) < 0.6f;
        }
        Assert.True(hovered, "it never reached a flower");
    }

    [Fact]
    public void AHummingbirdOutOfItsStoneClimbsAndHangsThereAtAnyHourBeforeItFliesOff()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var drops = new DropManager();
        var from = new Vector3(8.5f, 2.5f, 8.5f);
        var bird = Assert.IsType<Hummingbird>(manager.Spawn(Hummingbird.EntityName, from));
        bird.RiseFromStone();
        // Something to fly off to
        chunks.Chunks[Vector3.Zero].SetBlockRaw(12, 1, 8, ContentRegistry.RequireBlock("rose").Id, 0);
        var far = new StubTarget(StubTarget.EyeAt(new Vector3(-30.5f, 1f, -30.5f)));
        float Aside() => Vector2.Distance(new Vector2(bird.Position.X, bird.Position.Z), new Vector2(from.X, from.Z));

        for (var t = 0f; t < GardenPlayConfig.RestoredRiseSeconds + GardenPlayConfig.RestoredHoverSeconds - Dt; t += Dt)
        {
            manager.Update(Dt, chunks, drops, [far], night: 1f);
            Assert.True(Aside() < 0.1f, "it left before it had woken");
        }
        Assert.True(bird.Position.Y > from.Y + 0.5f, $"it only climbed to {bird.Position.Y}");

        var farthest = 0f;
        for (var t = 0f; t < 5f; t += Dt)
        {
            manager.Update(Dt, chunks, drops, [far], night: 1f);
            farthest = MathF.Max(farthest, Aside());
        }
        Assert.False(bird.IsDying);
        Assert.True(farthest > 1f, "it never flew off");
    }

    [Fact]
    public void TheWindSeedIsTheSkyMeadowsOwn()
    {
        Assert.Equal(WildlifeKind.WindSeed, CritterSpawnRules.Pick(CritterSpawnRules.Sky, SkyBiome.Meadow, 0f, 0.5f, _ => true));
        Assert.Null(CritterSpawnRules.Pick(CritterSpawnRules.Sky, SkyBiome.FrostHighland, 0f, 0.5f, _ => true));
        Assert.Null(CritterSpawnRules.Pick(CritterSpawnRules.Sky, SkyBiome.Meadow, 0f, 0.5f, _ => false));
    }
}
