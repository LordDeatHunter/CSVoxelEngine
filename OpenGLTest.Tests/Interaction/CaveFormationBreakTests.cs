using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// A tall cave formation comes down as a chain: mining its rock clears every part, mining a part clears the parts it
/// held and leaves the ones holding it; a part is held by rock or the part next to it on its own side, never by the
/// other kind's; and only a support-fragile block may name a support family.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveFormationBreakTests : IDisposable
{
    private SupportTestWorld? _world;

    public CaveFormationBreakTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Hanging(FormationPart part) => CaveFormationGenerator.HangingPart(Stone, part);
    private static ushort Standing(FormationPart part) => CaveFormationGenerator.StandingPart(Stone, part);

    // A stone ceiling over a three-part stalactite in column (8, 8); returns the ceiling's y
    private int HangChain()
    {
        _world = new SupportTestWorld();
        var ceiling = _world.Top + 8;
        _world.Load(8, ceiling, 8);
        _world.Set(8, ceiling, 8, _world.Stone);
        _world.Set(8, ceiling - 1, 8, Hanging(FormationPart.Base));
        _world.Set(8, ceiling - 2, 8, Hanging(FormationPart.Middle));
        _world.Set(8, ceiling - 3, 8, Hanging(FormationPart.Tip));
        return ceiling;
    }

    [Fact]
    public void MiningTheRockAFormationHangsFromClearsTheWholeChain()
    {
        var ceiling = HangChain();
        Assert.True(_world!.Break(8, ceiling, 8));
        for (var y = ceiling - 3; y <= ceiling; y++)
            Assert.Equal(BlockType.Air, _world.IdAt(8, y, 8));
    }

    [Fact]
    public void MiningAPartClearsWhatItHeldAndLeavesWhatHeldIt()
    {
        var ceiling = HangChain();
        Assert.True(_world!.Break(8, ceiling - 2, 8));
        Assert.Equal(Hanging(FormationPart.Base), _world.IdAt(8, ceiling - 1, 8));
        Assert.Equal(BlockType.Air, _world.IdAt(8, ceiling - 3, 8));
    }

    [Fact]
    public void APartIsHeldByRockOrItsOwnSidesPartsOnly()
    {
        foreach (var part in Enum.GetValues<FormationPart>())
        {
            Assert.True(BlockSupport.CanHold(Hanging(part), Stone, 0));
            Assert.True(BlockSupport.CanHold(Hanging(part), Hanging(FormationPart.Base), 0));
            Assert.True(BlockSupport.CanHold(Standing(part), Standing(FormationPart.Middle), 0));
            Assert.False(BlockSupport.CanHold(Hanging(part), Standing(FormationPart.Middle), 0));
            Assert.False(BlockSupport.CanHold(Standing(part), Hanging(FormationPart.Middle), 0));
        }
    }

    [Fact]
    public void OnlyASupportFragileBlockNamesASupportFamily()
    {
        Assert.Throws<InvalidOperationException>(() =>
            BlockFieldRules.ParseSupportKin(new BlockDefinition { SupportKin = "stalactite" }, needsSupport: false, "test"));
        Assert.Equal("stalactite",
            BlockFieldRules.ParseSupportKin(new BlockDefinition { SupportKin = "stalactite" }, needsSupport: true, "test"));
    }
}
