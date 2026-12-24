using System;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Signs;
using VoxelEngine.UI.Sign;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// Signs: a crouched click sets one on a chest's top or side instead of opening the chest, its front facing the player or
/// away from the side it hangs on; an empty hand's click opens it to write and any other hand's does not; only a sign
/// within reach takes writing, cleaned to what the font draws; its words go with the block and come back from a save.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SignTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly BlockType _sign;

    public SignTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _sign = ContentRegistry.RequireBlock("sign");
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private SignManager Signs => _world.World.Signs;

    private bool Click(Vector3 eye, Vector3 target, bool sneaking, out RightClickOutcome outcome)
    {
        _world.Player.Aim(eye, Vector3.Normalize(target - eye));
        // Aim copies the player's sneaking flag from its last movement; this click is crouched or not
        _world.Player.Context.RemoteSneaking = sneaking;
        return _world.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out outcome,
            beginTimedUse: true);
    }

    // A sign standing on the plateau, and the middle of its board
    private ((int X, int Y, int Z) Cell, Vector3 Board) StandingSign()
    {
        var cell = (X: 6, Y: _world.Top + 1, Z: 6);
        _world.Load(cell.X, cell.Y, cell.Z);
        _world.Set(cell.X, cell.Y, cell.Z, _sign.Id);
        return (cell, new Vector3(cell.X, cell.Y, cell.Z) + _sign.SignFaceAt(0)!.Value);
    }

    [Fact]
    public void ACrouchedClickSetsASignOnAChestsTopAndSide()
    {
        var chest = ContentRegistry.RequireBlock("wooden_chest").Id;
        var at = new Vector3(4, _world.Top + 1, 4);
        _world.Load(4, _world.Top, 4);
        _world.Set(4, _world.Top + 1, 4, chest);
        _world.Player.Inventory.Add(_sign.Id, 2);
        Assert.True(_world.Player.Inventory.PickBlock(_sign.Id));
        var middle = at + new Vector3(0.5f);

        Assert.True(Click(middle + new Vector3(0f, 2.5f, 1f), middle, sneaking: true, out var outcome));
        Assert.Equal(RightClickOutcome.Place, outcome);
        Assert.Equal(_sign.Id, _world.IdAt(4, _world.Top + 2, 4));

        Assert.True(Click(middle + new Vector3(0f, 0f, 3f), middle, sneaking: true, out outcome));
        Assert.Equal(RightClickOutcome.Place, outcome);
        Assert.Equal(_sign.WallBlockId, _world.IdAt(4, _world.Top + 1, 5));
        Assert.Equal(Vector3.UnitZ, HorizontalFacing.FrontOf(_world.StateAt(4, _world.Top + 1, 5) & 3));
        Assert.Equal(chest, _world.IdAt(4, _world.Top + 1, 4));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(1f)]
    public void AStandingSignFacesWhoeverSetItDown(float side)
    {
        _world.Load(6, _world.Top, 6);
        _world.Player.Inventory.Add(_sign.Id);
        Assert.True(_world.Player.Inventory.PickBlock(_sign.Id));
        var top = new Vector3(6.5f, _world.Top + 1, 6.5f);

        Assert.True(Click(top + new Vector3(0f, 1.5f, side * 2f), top, sneaking: false, out _));
        Assert.Equal(new Vector3(0f, 0f, side), HorizontalFacing.FrontOf(_world.StateAt(6, _world.Top + 1, 6) & 3));
    }

    [Fact]
    public void OnlyAnEmptyHandOpensASign()
    {
        var (cell, board) = StandingSign();
        var eye = board - Vector3.UnitZ * 2f;
        Assert.Null(_world.Player.Inventory.HeldItem);
        Assert.True(Click(eye, board, sneaking: false, out var outcome));
        Assert.Equal(RightClickOutcome.Sign, outcome);
        Assert.Equal(cell, _world.World.RightClick.LastSignCell);

        var coal = ContentRegistry.RequireItem("coal").Id;
        _world.Player.Inventory.Add(coal);
        Assert.True(_world.Player.Inventory.PickBlock(coal));
        Click(eye, board, sneaking: false, out outcome);
        Assert.NotEqual(RightClickOutcome.Sign, outcome);
    }

    [Fact]
    public void AMagnifyingGlassSearchesFromAChestInsteadOfOpeningIt()
    {
        _world.Load(4, _world.Top + 1, 4);
        _world.Set(4, _world.Top + 1, 4, ContentRegistry.RequireBlock("wooden_chest").Id);
        var middle = new Vector3(4.5f, _world.Top + 1.5f, 4.5f);
        var eye = middle + Vector3.UnitZ * 3f;
        Assert.True(Click(eye, middle, sneaking: false, out var outcome));
        Assert.Equal(RightClickOutcome.Container, outcome);

        var glass = ContentRegistry.RequireItem("magnifying_glass").Id;
        _world.Player.Inventory.Add(glass);
        Assert.True(_world.Player.Inventory.PickBlock(glass));
        Assert.True(Click(eye, middle, sneaking: false, out outcome));
        Assert.Equal(RightClickOutcome.ChestFilter, outcome);
        Assert.True(Click(eye, eye + Vector3.UnitY, sneaking: false, out outcome));
        Assert.Equal(RightClickOutcome.ChestFilter, outcome);
    }

    [Fact]
    public void ASignTakesWritingFromWithinReachAndLosesItWithItsBlock()
    {
        var (cell, board) = StandingSign();
        var near = board - Vector3.UnitZ * 2f;
        _world.Player.Aim(board - Vector3.UnitZ * (World.InteractionReach * 3f), Vector3.UnitZ);
        Assert.False(Signs.TryWrite(_world.Player.Context, _world.Manager, cell, ["Far"]));
        _world.Player.Aim(near, Vector3.UnitZ);
        Assert.False(Signs.TryWrite(_world.Player.Context, _world.Manager, (cell.X + 1, cell.Y, cell.Z), ["No sign"]));
        Assert.Empty(Signs.Texts);

        Assert.True(Signs.TryWrite(_world.Player.Context, _world.Manager, cell, ["Mine", "", "Keep out"]));
        Assert.Equal("Keep out", Signs.WritingAt(cell).Lines[2]);
        Assert.True(_world.Break(cell.X, cell.Y, cell.Z));
        Assert.Empty(Signs.Texts);
    }

    [Fact]
    public void WipingEveryLineLeavesNothingToKeep()
    {
        var (cell, board) = StandingSign();
        _world.Player.Aim(board - Vector3.UnitZ * 2f, Vector3.UnitZ);
        Assert.True(Signs.TryWrite(_world.Player.Context, _world.Manager, cell, ["Ore"]));
        Assert.True(Signs.TryWrite(_world.Player.Context, _world.Manager, cell, ["  ", ""]));
        Assert.Empty(Signs.Texts);
    }

    [Fact]
    public void WritingIsCutToWhatASignHoldsAndTheFontDraws()
    {
        var tooLong = new string('w', SignConfig.MaxLineLength + 5);
        var clean = SignText.Clean(["a\n\tb\u00e9c  ", tooLong, null, "d", "one line too many"]);

        Assert.Equal(SignConfig.Lines, clean.Length);
        Assert.Equal("abc", clean[0]);
        Assert.Equal(SignConfig.MaxLineLength, clean[1].Length);
        Assert.Equal("", clean[2]);
        Assert.Equal("d", clean[3]);
        Assert.Equal(clean, SignText.Clean(clean));
    }

    [Theory]
    [InlineData(SignAlign.Left)]
    [InlineData(SignAlign.Center)]
    [InlineData(SignAlign.Right)]
    public void AWrittenSignComesBackFromTheSaveAndABadEntryIsDropped(SignAlign align)
    {
        var (cell, board) = StandingSign();
        _world.Player.Aim(board - Vector3.UnitZ * 2f, Vector3.UnitZ);
        Assert.True(Signs.TryWrite(_world.Player.Context, _world.Manager, cell, ["Copper", "and tin"], align));
        var saved = Signs.Capture();
        saved.Add(new StationSaveData.SignData { Lines = ["Nowhere"] });
        var parsed = StationSaveCodec.TryParse(StationSaveCodec.ToBytes(new StationSaveData { Signs = saved }));

        var restored = new SignManager();
        Assert.Equal(1, restored.Restore(parsed!.Signs));
        Assert.Equal(cell, Assert.Single(restored.Texts).Key);
        Assert.Equal(Signs.WritingAt(cell).Lines, restored.WritingAt(cell).Lines);
        Assert.Equal(align, restored.WritingAt(cell).Align);
    }

    [Fact]
    public void ASignOpensOnWhatItSaysAndASaveWithoutAnAlignmentReadsCentered()
    {
        var signs = new SignManager();
        signs.Restore([new StationSaveData.SignData { Cell = [1, 2, 3], Lines = ["Old"] },
            new StationSaveData.SignData { Cell = [4, 5, 6], Lines = ["Odd"], Align = "sideways" }]);
        Assert.All(signs.Texts.Values, writing => Assert.Equal(SignAlign.Center, writing.Align));

        var view = new SignView { Align = SignAlign.Right };
        view.Open((1, 2, 3), signs.WritingAt((1, 2, 3)));
        Assert.Equal(SignAlign.Center, view.Align);
        Assert.Equal("Old", view.Lines[0]);
    }

    [Fact]
    public void EachAlignmentHasAButtonOfItsOwn()
    {
        var canvas = new Vector2(1920f, 1080f);
        foreach (var align in Enum.GetValues<SignAlign>())
            Assert.Equal(align, SignLayout.AlignAt(SignLayout.AlignButton(align, canvas).Center, canvas));
    }
}
