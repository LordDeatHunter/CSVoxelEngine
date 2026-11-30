using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The rules of the water's surface: a duck comes down on water, floats there and flies from whoever comes
/// near; only open water is a floater's perch; a water strider skates the water and never leaves it.</summary>
public sealed class WaterSurfaceTests
{
    private const float Dt = 1f / 60f;
    private const int WaterCells = 3;

    public WaterSurfaceTests() => TestContent.EnsureLoaded();

    // Nine chunks on a side of stone floor under WaterCells of water: room for a duck to fly its air time out and
    // paddle about without meeting the world's edge
    private static ChunkManager Lake()
    {
        const int reach = 4;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var water = ContentRegistry.RequireBlock("water").Id;
        var chunks = new ChunkManager(null!);
        for (var cx = -reach; cx <= reach; cx++)
        for (var cz = -reach; cz <= reach; cz++)
        {
            var chunk = new Chunk(null!, new Vector3(cx, 0, cz), generateBlockData: false) { IsBlockDataReady = true };
            chunks.Chunks[new Vector3(cx, 0, cz)] = chunk;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                chunk.SetBlockRaw(x, 0, z, stone, 0);
                for (var y = 1; y <= WaterCells; y++) chunk.SetBlockRaw(x, y, z, water, 0);
            }
        }
        return chunks;
    }

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);

    [Fact]
    public void ADuckComesDownOnWaterFloatsAndFliesFromWhoeverComesNear()
    {
        var chunks = Lake();
        var manager = NewManager();
        var drops = new DropManager();
        var duck = Assert.IsType<Bird>(manager.Spawn(Bird.DuckName, new Vector3(8.5f, WaterCells + 4f, 8.5f), spawnIn: false));
        Assert.True(duck.Floats);
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(8.5f, WaterCells + 1f, 8.5f))) { IsFlying = true };
        var targets = new List<IMobTarget> { player };
        bool Run(float seconds, Func<bool> done)
        {
            for (var t = 0f; t < seconds && !done(); t += Dt) manager.Update(Dt, chunks, drops, targets);
            return done();
        }

        // Its air time over, it comes down on the pool and settles afloat at the surface
        Assert.True(Run(WildlifeConfig.FlyerAirMaxSeconds + WildlifeConfig.FlyerPerchSeekSeconds + 20f, () => duck.IsPerched),
            $"it never came down: at {duck.Position}");
        Assert.True(Run(6f, () => duck.Position.Y >= WaterCells && duck.Position.Y <= WaterCells + 1.5f
                                  && duck.Velocity.Y is > -0.5f and < 0.5f),
            $"it did not settle at the surface: at {duck.Position}");
        Assert.True(duck.IsPerched);
        Assert.InRange(duck.Position.Y, WaterCells, WaterCells + 1.5f);

        // Somebody on foot beside it puts it to flight
        player.IsFlying = false;
        player.Eye = StubTarget.EyeAt(new Vector3(duck.Position.X + 1.5f, WaterCells + 1f, duck.Position.Z));
        Assert.True(Run(1.5f, () => !duck.IsPerched), "it sat the player out");
        Assert.Equal(0, player.DamageTaken);
    }

    [Fact]
    public void OnlyOpenWaterIsAFloatersPerch()
    {
        var pool = MobTestWorld.Pool(WaterCells);
        var dry = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var over = new Vector3(8.5f, WaterCells + 3f, 8.5f);

        var spot = PerchSearch.Water(pool, over);
        Assert.NotNull(spot);
        Assert.True(spot.Value.Y > WaterCells, "the spot is under the surface");
        Assert.Null(PerchSearch.Water(dry, over));
        Assert.Null(PerchSearch.Tree(pool, over));

        Assert.True(PerchSearch.IsCalmWater(ContentRegistry.RequireBlock("water").Id));
        Assert.False(PerchSearch.IsCalmWater(ContentRegistry.RequireBlock("lava").Id));
        Assert.False(PerchSearch.IsCalmWater(ContentRegistry.RequireBlock("stone").Id));
    }

    [Fact]
    public void AWaterStriderSkatesTheWaterAndNeverLeavesIt()
    {
        var pool = MobTestWorld.Pool(WaterCells);
        var name = WaterStrider.EntityName;
        var half = WildlifeSpecies.HeightOf(name) * 0.5f;
        var strider = (WaterStrider)WildlifeSpecies.Create(EntityRegistry.Require(name),
            new Vector3(8.5f, WaterCells + 1f + half, 8.5f), spawnIn: false)!;

        // Sent toward the shore it skates there, in strokes, and stops at the water's edge
        var goal = new Vector3(40.5f, WaterCells + 1f, 8.5f);
        var start = strider.Position;
        for (var t = 0f; t < 30f; t += Dt)
        {
            strider.Update(Dt, pool, null, goal);
            Assert.InRange(strider.Position.X, 0f, Chunk.Size + 0.5f);
        }
        Assert.True(strider.Position.X - start.X > 2f, $"it only skated {strider.Position.X - start.X:0.00} blocks");
        Assert.InRange(strider.Position.Y, WaterCells, WaterCells + 1.5f);

        // A stroke needs water ahead
        var surface = new Vector3(8.5f, WaterCells + 1f + half, 8.5f);
        Assert.True(WaterStrider.WaterAhead(pool, surface, Vector3.UnitX, half));
        Assert.False(WaterStrider.WaterAhead(pool, surface with { X = Chunk.Size - 0.2f }, Vector3.UnitX, half));

        // On dry ground it goes nowhere
        var dry = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var stranded = (WaterStrider)WildlifeSpecies.Create(EntityRegistry.Require(name), new Vector3(8.5f, 1f + half, 8.5f),
            spawnIn: false)!;
        for (var t = 0f; t < 5f; t += Dt) stranded.Update(Dt, dry, null, new Vector3(2.5f, 1f, 8.5f));
        Assert.True(Vector2.Distance(new Vector2(stranded.Position.X, stranded.Position.Z), new Vector2(8.5f, 8.5f)) < 0.05f);
    }

    [Fact]
    public void TheWaterStriderIsOfFreshWaterAndNoLandSpawn()
    {
        Assert.Equal(WildlifeKind.WaterStrider,
            CritterSpawnRules.Pick(CritterSpawnRules.WaterSurface, Biome.Forest, 0f, 0.5f, _ => true));
        Assert.Null(CritterSpawnRules.Pick(CritterSpawnRules.WaterSurface, Biome.Ocean, 0f, 0.5f, _ => true));
        Assert.True(WildlifeSpecies.LivesOnWater(WildlifeKind.WaterStrider));
        Assert.DoesNotContain(WildlifeSpawnRules.All, rule => WildlifeSpecies.LivesOnWater(rule.Kind));
    }
}
