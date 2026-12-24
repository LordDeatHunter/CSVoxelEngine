using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>A small animal on its way somewhere is not held up by a one-block step: it jumps onto it.</summary>
public sealed class WildlifeStepTests
{
    private const float Dt = 1f / 60f;
    private const int WallX = 6;

    public WildlifeStepTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData(WildlifeKind.CaveRat)]
    [InlineData(WildlifeKind.PlagueRat)]
    [InlineData(WildlifeKind.Mouse)]
    [InlineData(WildlifeKind.Lizard)]
    [InlineData(WildlifeKind.Grasshopper)]
    [InlineData(WildlifeKind.Jerboa)]
    [InlineData(WildlifeKind.Squirrel)]
    [InlineData(WildlifeKind.Crab)]
    [InlineData(WildlifeKind.FireSalamander)]
    [InlineData(WildlifeKind.VenomSpitter)]
    [InlineData(WildlifeKind.Frog)]
    public void ASmallAnimalClimbsAOneBlockStep(WildlifeKind kind)
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = MobTestWorld.Floor(stone);
        for (var x = WallX; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunks.Chunks[Vector3.Zero].SetBlockRaw(x, 1, z, stone, 0);

        var name = WildlifeSpecies.NameOf(kind);
        var height = WildlifeSpecies.HeightOf(name);
        var animal = (RealmMob)WildlifeSpecies.Create(EntityRegistry.Require(name),
            new Vector3(WallX - 2f, 1.01f + height * 0.5f, 8.5f), spawnIn: false)!;
        var goal = new Vector3(WallX + 5f, 2f, 8.5f);

        // Long enough for the pauses of an animal that only strolls
        for (var t = 0f; t < 60f && animal.Position.X < WallX + 0.5f; t += Dt)
            animal.Update(Dt, chunks, null, goal);

        Assert.True(animal.Position.X >= WallX + 0.5f, $"the {name} is stuck at the step, x = {animal.Position.X}");
        Assert.True(animal.Position.Y - height * 0.5f > 1.9f, $"the {name} is not on top of the step");
    }
}
