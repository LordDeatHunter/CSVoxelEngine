using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Tests.Entities.Hazards;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>
/// The rule of a land mob in the water (<see cref="FloatDepth"/>): it floats in it, belly under and head out, whether it
/// rose from the bottom or came down from above; it stands on the bottom where the water is shallow; and it walks off a
/// beach into the deep and out again on the far side.
/// </summary>
public sealed class FloatDepthTests
{
    private const float Dt = 1f / 60f;
    private const int PoolCells = 7;
    private const float PoolSurface = PoolCells + FluidTop;
    // A source's surface in its cell
    private const float FluidTop = 8f / 9f;

    public FloatDepthTests() => TestContent.EnsureLoaded();

    /// <summary>Every land animal, a goblin and the smallest and the biggest slime.</summary>
    public static TheoryData<string> Floaters()
    {
        TestContent.EnsureLoaded();
        var data = new TheoryData<string>();
        foreach (var name in WildlifeSpecies.Names)
            if (name != WaterStrider.EntityName && Walker(name, Vector3.Zero) is { Flies: false, Swims: false })
                data.Add(name);
        data.Add("goblin");
        data.Add("slime");
        data.Add("slime:" + SlimeSize.Max);
        return data;
    }

    private static Mob Walker(string name, Vector3 at) => name switch
    {
        "goblin" => new Goblin(EntityRegistry.Require(name), at, 0, spawnIn: false),
        _ when name.StartsWith("slime") => new Slime(EntityRegistry.Require("slime"), at,
            name.Contains(':') ? int.Parse(name.Split(':')[1]) : SlimeSize.Min),
        _ => WildlifeSpecies.Create(EntityRegistry.Require(name), at, spawnIn: false)!,
    };

    // One with its feet at the height
    private static Mob Standing(string name, float x, float feetY) =>
        Walker(name, new Vector3(x, feetY + Walker(name, Vector3.Zero).BodyHalfHeight, 8.5f));

    // One frame, on its way to a point of the world (the eye of somebody it is after, or where it strolls)
    private static void Step(Mob mob, ChunkManager chunks, Vector3? goal)
    {
        switch (mob)
        {
            case Goblin goblin:
                goblin.Update(Dt, chunks, goal is { } eye ? new StubTarget(StubTarget.EyeAt(eye)) : null);
                break;
            case Slime slime:
                slime.Update(Dt, chunks, goal);
                break;
            case Animal animal:
                animal.Update(Dt, chunks, null, goal);
                break;
        }
    }

    private static float FeetOf(Mob mob) => mob.Position.Y - mob.BodyHalfHeight;

    private static void AssertAfloat(Mob mob, float surface, string when)
    {
        var share = (surface - FeetOf(mob)) / (mob.BodyHalfHeight * 2f);
        Assert.True(share is > 0.4f and < 0.75f, $"{when}: {share:P0} of its height is under water, feet at {FeetOf(mob)}");
    }

    [Theory]
    [MemberData(nameof(Floaters))]
    public void AFloatingBodySitsInTheWaterWithItsHeadOut(string name)
    {
        var pool = MobTestWorld.Pool(PoolCells);
        foreach (var from in new[] { 1f, PoolSurface + 1f })
        {
            var mob = Standing(name, 8.5f, from);
            for (var t = 0f; t < 8f; t += Dt) Step(mob, pool, null);
            // At rest, not bobbing in and out
            for (var t = 0f; t < 2f; t += Dt)
            {
                Step(mob, pool, null);
                AssertAfloat(mob, PoolSurface, $"from {from}");
            }
        }
    }

    [Theory]
    [InlineData("deer")]
    [InlineData("boar")]
    [InlineData("goblin")]
    public void InShallowWaterItStandsOnTheBottom(string name)
    {
        // Water no deeper than its legs: a film left by a flow
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 1, z, ContentRegistry.RequireBlock("water").Id, 6);
        var mob = Walker(name, new Vector3(8.5f, 5f, 8.5f));
        for (var t = 0f; t < 4f; t += Dt) Step(mob, chunks, null);
        Assert.InRange(FeetOf(mob), 0.99f, 1.05f);
    }

    [Theory]
    [InlineData("deer")]
    [InlineData("boar")]
    [InlineData("mountain_goat")]
    [InlineData("goblin")]
    [InlineData("slime")]
    [InlineData("slime:3")]
    public void ItWalksOffABeachIntoTheDeepAndOutAgain(string name)
    {
        var world = new HazardWorld();
        world.Lay("water", 8, 15, HazardWorld.Min, HazardWorld.Max);
        world.Fill("water", 8, 15, HazardWorld.Min, HazardWorld.Max, 1, HazardWorld.FeetY - 1);
        const float surface = HazardWorld.FeetY - 1 + FluidTop;
        var mob = Standing(name, 4.5f, HazardWorld.FeetY + 0.02f);

        var deepest = float.NegativeInfinity;
        var far = new Vector3(24.5f, HazardWorld.FeetY, 8.5f);
        for (var t = 0f; t < 90f && !(mob.Position.X > 17f && FeetOf(mob) > HazardWorld.FeetY - 0.05f); t += Dt)
        {
            Step(mob, world.Chunks, far);
            if (mob.Position.X is > 9.5f and < 14.5f)
                deepest = MathF.Max(deepest, (surface - FeetOf(mob)) / (mob.BodyHalfHeight * 2f));
        }

        Assert.True(deepest > 0.4f, $"it crossed on top of the water: at most {deepest:P0} of it was under");
        Assert.True(mob.Position.X > 17f, $"it never got out: at {mob.Position}");
    }

    [Fact]
    public void WhatLivesOnTheWaterStaysOnIt()
    {
        var pool = MobTestWorld.Pool(PoolCells);
        var strider = Walker(WaterStrider.EntityName, new Vector3(8.5f, PoolSurface + 0.5f, 8.5f));
        for (var t = 0f; t < 5f; t += Dt) Step(strider, pool, null);
        Assert.InRange(FeetOf(strider), PoolSurface - 0.05f, PoolSurface + 0.05f);
    }
}
