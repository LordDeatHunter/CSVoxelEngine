using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Drying;

/// <summary>The drying rack's rules.</summary>
public sealed class DryingRackTests
{
    public DryingRackTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Cell = new(4, 2, 4);

    private static BlockType RackBlock => BlockType.Types.Values.First(b => b.Drying != null);

    private static DryingProfile Profile => RackBlock.Drying!;

    private static DryingRecipe Recipe => Profile.Recipes[0];

    private static DryingRackManager Ready()
    {
        var racks = new DryingRackManager();
        Assert.True(racks.Ensure(Cell, RackBlock.Id));
        return racks;
    }

    private static RackState State(DryingRackManager racks) => racks.StateAt(4, 2, 4)!;

    private static DryingRackManager Hung(int count)
    {
        var racks = Ready();
        for (var i = 0; i < count; i++)
        {
            Assert.True(racks.TryUse(Cell, Recipe.InputId, out var use));
            Assert.Equal(new RackUse(true), use);
        }
        return racks;
    }

    [Fact]
    public void EveryPegTakesOneThingAndAFullRackRefusesMore()
    {
        var racks = Hung(Profile.PegCount);
        Assert.All(State(racks).Pegs, p => Assert.Equal(Recipe.InputId, p.InputId));
        Assert.False(racks.TryUse(Cell, Recipe.InputId, out _));
    }

    [Fact]
    public void AGoneRackDropsWhatHungOnItAsItWas()
    {
        var racks = Hung(2);
        DryingRules.Step(State(racks), Recipe.Seconds);
        Assert.True(racks.TryUse(Cell, Recipe.InputId, out _));

        var (chunks, _) = MeshTestWorld.WalledArea();
        var drops = new DropManager();
        racks.Update(0.1f, chunks, drops, WeatherState.Clear);

        Assert.Equal(2, drops.Drops.CountOf(Recipe.ResultId));
        Assert.Equal(1, drops.Drops.CountOf(Recipe.InputId));
        Assert.Null(racks.StateAt(4, 2, 4));
    }

    [Fact]
    public void ARackSurvivesASaveAndTheWire()
    {
        var racks = Hung(1);
        DryingRules.Step(State(racks), Recipe.Seconds);
        Assert.True(racks.TryUse(Cell, Recipe.InputId, out _));
        DryingRules.Step(State(racks), Recipe.Seconds * 0.25f);
        var expected = Enumerable.Range(0, Profile.PegCount).Select(State(racks).ItemOn).ToArray();

        var saved = new DryingRackManager();
        Assert.Equal(0, saved.Restore(racks.Capture()));
        Assert.Equal(expected, Enumerable.Range(0, Profile.PegCount).Select(State(saved).ItemOn));
        Assert.Equal(State(racks).Pegs[1], State(saved).Pegs[1]);

        using var writer = new PacketWriter(NetMessage.StationState);
        racks.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        var mirror = new DryingRackManager();
        mirror.ReadNet(reader);
        Assert.Equal(State(racks).Pegs, State(mirror).Pegs);
    }
}
