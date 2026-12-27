using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Player;
using VoxelEngine.Player.Swimming;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The lily pad rules: a pad is a thin floor a walker steps onto and stands on without sinking, a swimmer well under
/// it goes through it, and a swimmer breaks the pads it swims into unless it is surfacing gently (rising, no sprint).
/// </summary>
public sealed class LilyPadTests
{
    public LilyPadTests() => TestContent.EnsureLoaded();

    private const float Dt = 0.05f;

    // A dirt bank (x &lt; 4) topped at y = 5 and a pond (x &gt;= 4) whose water fills y = 4, the pad cells on the pond at y = 5
    private static ChunkManager Pond(out ushort pad)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        var water = ContentRegistry.RequireBlock("water").Id;
        pad = ContentRegistry.RequireBlock("lily_pad").Id;
        for (var x = 0; x < 12; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            chunk.SetBlockRaw(x, 3, z, dirt, 0);
            chunk.SetBlockRaw(x, 4, z, x < 4 ? dirt : water, 0);
        }
        for (var x = 4; x < 8; x++)
        for (var z = 6; z < 10; z++)
            chunk.SetBlockRaw(x, 5, z, pad, 0);
        manager.Chunks[Vector3.Zero] = chunk;
        return manager;
    }

    private static Vector3 EyeAt(float x, float feetY, float z) => new(x, feetY + Camera.EyeHeight, z);

    [Fact]
    public void AWalkerStepsOntoAPadFromTheBankAndStandsOnItWithoutSinking()
    {
        var manager = Pond(out var pad);
        var camera = new Camera(null, null);
        camera.TestTeleport(EyeAt(3.5f, 5f, 7.5f), yaw: 0f, pitch: 0f);
        var keys = new ScriptedKeyboard();
        for (var i = 0; i < 10; i++) camera.Update(Dt, keys, manager);
        keys.Press([Key.W]);
        for (var i = 0; i < 8; i++) camera.Update(Dt, keys, manager);
        keys.ReleaseAll();
        for (var i = 0; i < 60; i++) camera.Update(Dt, keys, manager);

        Assert.True(camera.Position.X > 4.3f, "the walker never got onto the pad");
        Assert.True(camera.IsGrounded);
        Assert.False(camera.IsInWater, "standing on a pad is not swimming");
        var feet = camera.Position.Y - Camera.EyeHeight;
        var padTop = 5f + BlockType.ById[pad]!.Hitboxes[0].Max.Y;
        Assert.InRange(feet, padTop - 0.01f, padTop + 0.06f);
        Assert.Equal(pad, manager.GetBlockGlobal(4, 5, 7));
    }

    [Fact]
    public void ABodyWellUnderAPadPassesThroughItWhileOneAtItsLevelMeetsItAsAFloor()
    {
        var manager = Pond(out _);
        Assert.False(BodyCollision.BodyCollides(EyeAt(5.5f, 5f - 0.5f, 7.5f), manager));
        Assert.True(BodyCollision.BodyCollides(EyeAt(5.5f, 5f, 7.5f), manager));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void ASwimmerBreaksThePadItSwimsIntoUnlessItIsSurfacingGently(bool rising, bool sprinting, bool breaks)
    {
        var manager = Pond(out _);
        var from = EyeAt(5.5f, 4.2f, 7.5f);
        var to = rising ? from + new Vector3(0f, 0.1f, 0f) : from;
        var cells = new List<(int X, int Y, int Z)>();
        LilyPads.CellsToBreak(manager, from, to, swimming: true, sprinting, cells);
        Assert.Equal(breaks, cells.Contains((5, 5, 7)));
    }

    [Theory]
    [InlineData(1f, false)]
    [InlineData(6f, true)]
    public void AFallFromHighUpGoesThroughAPadIntoTheWaterAndBreaksIt(float drop, bool through)
    {
        var manager = Pond(out _);
        var camera = new Camera(null, null);
        camera.TestTeleport(EyeAt(5.5f, 5.0625f + drop, 7.5f), yaw: 0f, pitch: 0f);
        var keys = new ScriptedKeyboard();
        var cells = new List<(int X, int Y, int Z)>();
        for (var i = 0; i < 40; i++)
        {
            var before = camera.Position;
            camera.Update(Dt, keys, manager);
            LilyPads.CellsToBreak(manager, before, camera.Position, PlayerBodyProbe.InWater(camera.Position, manager), false, cells);
        }
        Assert.Equal(through, cells.Contains((5, 5, 7)));
        Assert.Equal(through, camera.IsInWater);
    }

    [Fact]
    public void ABodyThatIsNotSwimmingOrStandsOnTopBreaksNothing()
    {
        var manager = Pond(out _);
        var cells = new List<(int X, int Y, int Z)>();
        var inside = EyeAt(5.5f, 4.2f, 7.5f);
        LilyPads.CellsToBreak(manager, inside, inside, swimming: false, sprinting: false, cells);
        Assert.Empty(cells);
        var onTop = EyeAt(5.5f, 5.0625f, 7.5f);
        LilyPads.CellsToBreak(manager, onTop, onTop, swimming: true, sprinting: true, cells);
        Assert.Empty(cells);
    }

    [Fact]
    public void AGentlySurfacingSwimmerStuckAroundAPadIsLiftedOntoIt()
    {
        var manager = Pond(out _);
        var stuck = EyeAt(5.5f, 4.8f, 7.5f);
        Assert.False(BodyCollision.BodyCollides(EyeAt(5.5f, 4.4f, 7.5f), manager));
        var lifted = LilyPads.ClimbOnto(manager, stuck);
        Assert.NotNull(lifted);
        Assert.False(BodyCollision.BodyCollides(lifted!.Value, manager));
        Assert.True(lifted.Value.Y - Camera.EyeHeight >= 5.0625f);
        Assert.Null(LilyPads.ClimbOnto(manager, EyeAt(1.5f, 5f, 7.5f)));
    }
}
