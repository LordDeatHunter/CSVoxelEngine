using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// A thick fluid's drag (its <c>flow.swimSpeed</c>, <see cref="PlayerBodyProbe.SwimFactor"/>): a body wading through a
/// shallow pool of lava or oil covers far less ground than the same sprint on stone, so a run cannot carry through a dip,
/// while water, which drags nothing, leaves the wade as it was.
/// </summary>
public sealed class ThickFluidMovementTests
{
    public ThickFluidMovementTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const int Frames = 30;

    private static ChunkManager FloorWith(string? fluid)
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        if (fluid == null) return chunks;
        var chunk = chunks.Chunks[Vector3.Zero];
        var id = ContentRegistry.RequireBlock(fluid).Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 1, z, id, 0);
        return chunks;
    }

    private static Camera SprintAcross(ChunkManager chunks, out float distance)
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(2.5f, 1f + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: 0f);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W, Key.ShiftLeft]);
        var start = camera.Position.X;
        for (var i = 0; i < Frames; i++)
            camera.Update(Dt, keys, chunks);
        distance = camera.Position.X - start;
        return camera;
    }

    [Theory]
    [InlineData("lava")]
    [InlineData("oil")]
    public void SprintingThroughAShallowThickFluidIsMuchSlowerThanSprintingOnStone(string fluid)
    {
        SprintAcross(FloorWith(null), out var dryDistance);
        var wading = SprintAcross(FloorWith(fluid), out var wadeDistance);

        Assert.True(wading.FluidSwimFactor < 1f);
        Assert.True(wadeDistance < dryDistance * 0.6f, $"{fluid} covered {wadeDistance} against {dryDistance} on stone");
    }

    [Fact]
    public void WaterDragsNothing()
    {
        var wading = SprintAcross(FloorWith("water"), out _);
        Assert.Equal(1f, wading.FluidSwimFactor);
    }

    [Fact]
    public void LavaBurnsAndOilDoesNot()
    {
        Assert.True(SprintAcross(FloorWith("lava"), out _).IsInLava);
        Assert.False(SprintAcross(FloorWith("oil"), out _).IsInLava);
    }
}
