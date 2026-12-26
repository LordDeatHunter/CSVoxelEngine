using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Particles.Heave;
using Xunit;

namespace VoxelEngine.Tests.Particles.Heave;

/// <summary>
/// The Skeleton King's slam heave: only the exposed full-cube ground inside its radius heaves (never a pillar's top under
/// another block), the ring ripples outward and stands highest near the strike, every block settles back, and the world
/// itself never changes. A garden boss's shockwave is the same ground raised where its crest is.
/// </summary>
public sealed class GroundHeaveTests
{
    public GroundHeaveTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ASlamHeavesTheExposedGroundInItsRadiusRipplingOutAndSettlingWithoutAWrite()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = MobTestWorld.Floor(stone);
        var chunk = chunks.Chunks[Vector3.Zero];
        // A two-block pillar beside the strike: its column is a wall, not ground
        chunk.SetBlockRaw(8, 1, 11, stone, 0);
        chunk.SetBlockRaw(8, 2, 11, stone, 0);
        var impact = new Vector3(8.5f, 1f, 8.5f);

        var heave = new GroundHeave();
        heave.Raise(chunks, impact);

        var blocks = heave.Blocks.ToList();
        Assert.NotEmpty(blocks);
        foreach (var block in blocks)
        {
            var reach = new Vector2(block.Center.X - impact.X, block.Center.Z - impact.Z).Length();
            Assert.True(reach <= JuiceConfig.SlamHeaveRadiusBlocks, $"a block {reach} blocks out heaved");
            Assert.Equal(0.5f, block.Center.Y);
            Assert.Equal(stone, block.BlockId);
        }
        Assert.DoesNotContain(blocks, b => (int)b.Center.X == 8 && (int)b.Center.Z == 11);

        // Nearer blocks start no later and rise no lower than farther ones
        var byReach = blocks.OrderBy(b => new Vector2(b.Center.X - impact.X, b.Center.Z - impact.Z).Length()).ToList();
        for (var i = 1; i < byReach.Count; i++)
        {
            Assert.True(byReach[i - 1].Start <= byReach[i].Start + 1e-5f);
            Assert.True(byReach[i - 1].Height >= byReach[i].Height - 1e-5f);
        }

        // The nearest block rises and comes back down; then every block has settled
        var nearest = byReach[0];
        var peak = 0f;
        for (var t = 0f; t < JuiceConfig.SlamHeaveSeconds; t += 0.02f)
        {
            heave.Update(0.02f);
            peak = MathF.Max(peak, heave.LiftOf(nearest));
        }
        Assert.True(peak > nearest.Height * 0.8f, $"the nearest block rose only {peak}");
        for (var t = 0f; t < 3f && heave.Blocks.Count > 0; t += 0.02f)
            heave.Update(0.02f);
        Assert.Empty(heave.Blocks);
        Assert.Equal(0f, heave.LiftOf(nearest));

        // Cosmetic only: the ground under it is unchanged
        Assert.Equal(stone, chunk.GetLocalBlock(8, 0, 8));
        Assert.Equal(BlockType.Air, chunk.GetLocalBlock(8, 1, 8));
    }

    [Fact]
    public void AMoundRunsAlongWithWhatPassesUnderTheGroundAndNeverStartsAColumnOverAndOver()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        const float radius = 1.5f, height = 0.6f, seconds = 0.5f, dt = 1f / 60f;
        var heave = new GroundHeave();

        // The highest the ground stands within reach of a point now
        float Up(Vector3 at) => heave.Blocks
            .Where(b => new Vector2(b.Center.X - at.X, b.Center.Z - at.Z).Length() <= 1f)
            .Select(b => heave.LiftOf(b)).DefaultIfEmpty(0f).Max();

        var start = new Vector3(3.5f, 1f, 8.5f);
        var at = start;
        for (var step = 0; step < 60; step++)
        {
            at += Vector3.UnitX * 9f * dt;
            heave.Swell(chunks, at, radius, height, seconds);
            heave.Update(dt);
            Assert.All(heave.Blocks, b => Assert.InRange(heave.LiftOf(b), 0f, height));
            Assert.All(heave.Blocks.GroupBy(b => b.Center), column => Assert.True(column.Count() <= 3, "a column was started over and over"));
        }
        Assert.True(Up(at) > height * 0.3f, "no mound where it is now");
        Assert.True(Up(start) < 0.01f, "the ground it left still stands up");

        for (var t = 0f; t < 1f; t += dt) heave.Update(dt);
        Assert.Empty(heave.Blocks);
    }

    [Fact]
    public void AWindUpTrembleShakesEachColumnOnceGrowingUntilItEndsAndARiseSpikesHigherThanItShakes()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = MobTestWorld.Floor(stone);
        var at = new Vector3(8.5f, 1f, 8.5f);
        const float seconds = 1f;

        var heave = new GroundHeave();
        // Two points in one column and one beside it: two shaking blocks
        heave.Tremble(chunks, [at, at + new Vector3(0.2f, 0f, 0.2f), at + Vector3.UnitX], seconds);
        Assert.Equal(2, heave.Blocks.Count);
        Assert.All(heave.Blocks, b => Assert.True(b.Trembles));

        var block = heave.Blocks[0];
        float early = 0f, late = 0f;
        for (var t = 0f; t < seconds; t += 0.01f)
        {
            heave.Update(0.01f);
            var lift = heave.LiftOf(block);
            Assert.True(lift >= 0f && lift <= block.Height + 1e-5f);
            if (t < seconds * 0.3f) early = MathF.Max(early, lift);
            else if (t > seconds * 0.7f && t < seconds * 0.98f) late = MathF.Max(late, lift);
        }
        Assert.True(late > early, $"the shiver did not grow ({early} then {late})");
        heave.Update(0.05f);
        Assert.Empty(heave.Blocks);

        heave.Spike(chunks, at);
        var spike = Assert.Single(heave.Blocks);
        Assert.False(spike.Trembles);
        Assert.True(spike.Height > block.Height);
        for (var t = 0f; t < 3f && heave.Blocks.Count > 0; t += 0.02f) heave.Update(0.02f);
        Assert.Empty(heave.Blocks);
    }

    [Fact]
    public void AWavesHighestBlocksStandAtItsCrestAndItGoesRoundAPillarButNotThroughAWall()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = MobTestWorld.WideFloor(stone);
        void Set(int x, int y, int z) =>
            chunks.Chunks[new Vector3(MathF.Floor(x / (float)Chunk.Size), 0f, MathF.Floor(z / (float)Chunk.Size))]
                .SetBlockRaw((x % Chunk.Size + Chunk.Size) % Chunk.Size, y, (z % Chunk.Size + Chunk.Size) % Chunk.Size, stone, 0);
        // A pillar three square to the west and a wall right across to the east, with floor beyond it
        for (var y = 1; y <= 3; y++)
        {
            for (var x = -1; x <= 1; x++)
            for (var z = 7; z <= 9; z++)
                Set(x, y, z);
            for (var z = -Chunk.Size; z < Chunk.Size * 2; z++) Set(18, y, z);
        }
        var origin = new Vector3(8.5f, 1f, 8.5f);
        float Reach(HeavedBlock block) => new Vector2(block.Center.X - origin.X, block.Center.Z - origin.Z).Length();

        const float reach = 22f;
        var heave = new GroundHeave();
        var wave = GroundHeave.StartWave(chunks, origin, reach);
        for (var radius = 0f; radius <= reach; radius += 0.15f)
        {
            heave.MoveWave(wave, radius);
            heave.Update(0.015f);
            foreach (var block in heave.Blocks)
            {
                Assert.True(block.Center.X < 18f, "it went through the wall");
                Assert.False(block.Center is { X: > -1f and < 2f, Z: > 7f and < 10f }, "it raised the pillar's foot");
                if (heave.LiftOf(block) > 0f)
                    Assert.InRange(MathF.Abs(Reach(block) - radius), 0f, JuiceConfig.GardenWaveHalfWidth);
            }
            if (radius < 1f) continue;
            var highest = heave.Blocks.MaxBy(block => heave.LiftOf(block));
            Assert.Equal(radius, Reach(highest), 0.5f);
            Assert.True(heave.LiftOf(highest) > JuiceConfig.GardenWaveHeight * 0.5f);
        }
        Assert.True(wave.HasReached(new Vector3(-3.5f, 1f, 8.5f)), "it left out the floor behind the pillar");
        Assert.False(wave.HasReached(new Vector3(20.5f, 1f, 8.5f)));

        wave.End();
        heave.Update(0.015f);
        Assert.Empty(heave.Blocks);
    }
    [Fact]
    public void AWaveOverASectorRaisesAllOfItsOpenFloorAndNoneOutsideIt()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var origin = new Vector3(8.5f, 1f, 8.5f);
        const float start = 1.8f, reach = 14f, halfAngle = MathF.PI / 3f;
        for (var yaw = -3f; yaw <= 3f; yaw += 0.35f)
        {
            float Off(float x, float z) => MathF.Abs(MathF.IEEERemainder(MathF.Atan2(z - origin.Z, x - origin.X) - yaw, MathF.Tau));
            var heave = new GroundHeave();
            var wave = GroundHeave.StartWave(chunks, origin, reach, yaw, halfAngle);
            for (var radius = start; radius <= reach; radius += 0.15f)
            {
                heave.MoveWave(wave, radius);
                heave.Update(0.015f);
                Assert.All(heave.Blocks, block => Assert.InRange(Off(block.Center.X, block.Center.Z), 0f, halfAngle + 0.001f));
            }
            for (var x = -5.5f; x <= 22.5f; x++)
            for (var z = -5.5f; z <= 22.5f; z++)
            {
                var distance = new Vector2(x - origin.X, z - origin.Z).Length();
                if (distance < start || distance > reach || MathF.Abs(Off(x, z) - halfAngle) < 0.001f) continue;
                Assert.Equal(Off(x, z) < halfAngle, wave.HasReached(new Vector3(x, 1f, z)));
            }
        }
    }
}
