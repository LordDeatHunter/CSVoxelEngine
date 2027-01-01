using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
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

    private static BlockType RackBlock => BlockType.Types.Values.Where(b => b.Drying != null).MaxBy(b => b.Drying!.Capacity)!;

    private static DryingProfile Profile => RackBlock.Drying!;

    // A kind that takes a catalyst, more than one a piece and more than one piece a rack
    private static DryingRecipe Salted => Profile.Recipes.First(r => r.CatalystCount > 1 && Profile.FitsOf(r) > 1);

    private static DryingRecipe Plain => Profile.Recipes.First(r => r.CatalystCount == 0);

    private static DryingRackManager Ready()
    {
        var racks = new DryingRackManager();
        Assert.True(racks.Ensure(Cell, RackBlock.Id));
        return racks;
    }

    private static RackState State(DryingRackManager racks) => racks.StateAt(4, 2, 4)!;

    private static void Put(DryingRackManager racks, ushort item, int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            Assert.True(racks.TryUse(Cell, item, out var use));
            Assert.True(use.Consume);
            Assert.Empty(use.Gives);
        }
    }

    [Fact]
    public void ARackTakesOneKindUpToWhatFits()
    {
        var racks = Ready();
        Put(racks, Salted.InputId);
        Assert.False(racks.TryUse(Cell, Plain.InputId, out _));
        Put(racks, Salted.InputId, Profile.FitsOf(Salted) - 1);
        Assert.False(racks.TryUse(Cell, Salted.InputId, out _));
    }

    [Fact]
    public void EveryRackBearsItsCapacityAndRefusesWhatIsTooHeavyForIt()
    {
        foreach (var rack in BlockType.Types.Values.Where(b => b.Drying != null))
            foreach (var recipe in Profile.Recipes)
            {
                var racks = new DryingRackManager();
                Assert.True(racks.Ensure(Cell, rack.Id));
                var hung = 0;
                while (racks.TryUse(Cell, recipe.InputId, out var use) && use.Consume) hung++;
                Assert.True(hung * recipe.Weight <= rack.Drying!.Capacity);
                Assert.True((hung + 1) * recipe.Weight > rack.Drying.Capacity);
            }
    }

    [Fact]
    public void APieceStartsAtItsFullSaltAndGivesBackWhatNeverStarted()
    {
        var racks = Ready();
        Assert.False(racks.TryUse(Cell, Salted.CatalystId, out _));
        Put(racks, Salted.InputId, 2);
        Put(racks, Salted.CatalystId, Salted.CatalystCount - 1);
        DryingRules.Step(State(racks), Salted.Seconds);
        Assert.All(State(racks).Pegs, p => Assert.Equal(0f, p.Seconds));

        // The last of its salt starts the first piece alone; the next one waits for its own
        Put(racks, Salted.CatalystId, 2);
        DryingRules.Step(State(racks), Salted.Seconds * 0.5f);
        Assert.Equal([true, false], [State(racks).Pegs[0].Seconds > 0f, State(racks).Pegs[1].Seconds > 0f]);

        // Both come down: the started one's salt is spent, the other's comes back, and the rack is bare
        Assert.True(racks.TryUse(Cell, 0, out var use));
        Assert.False(use.Consume);
        Assert.Equal(2, use.Gives.Count(id => id == Salted.InputId));
        Assert.Equal(1, use.Gives.Count(id => id == Salted.CatalystId));
        Assert.Equal(3, use.Gives.Count);
        Assert.True(State(racks).IsEmpty);

        // Fully salted, a rack takes no more
        Put(racks, Salted.InputId);
        Put(racks, Salted.CatalystId, Salted.CatalystCount);
        Assert.False(racks.TryUse(Cell, Salted.CatalystId, out _));
    }

    [Fact]
    public void AGoneRackDropsWhatHungOnItAsItWas()
    {
        var racks = Ready();
        Put(racks, Salted.InputId);
        Put(racks, Salted.CatalystId, Salted.CatalystCount);
        DryingRules.Step(State(racks), Salted.Seconds);
        Put(racks, Salted.InputId);
        Put(racks, Salted.CatalystId);

        var (chunks, _) = MeshTestWorld.WalledArea();
        var drops = new DropManager();
        racks.Update(0.1f, chunks, drops, WeatherState.Clear);

        Assert.Equal(1, drops.Drops.CountOf(Salted.ResultId));
        Assert.Equal(1, drops.Drops.CountOf(Salted.InputId));
        Assert.Equal(1, drops.Drops.CountOf(Salted.CatalystId));
        Assert.Null(racks.StateAt(4, 2, 4));
    }

    [Fact]
    public void ARackSurvivesASaveAndTheWire()
    {
        var racks = Ready();
        Put(racks, Salted.InputId, 2);
        Put(racks, Salted.CatalystId, Salted.CatalystCount + 1);
        DryingRules.Step(State(racks), Salted.Seconds * 0.25f);

        var saved = new DryingRackManager();
        Assert.Equal(0, saved.Restore(racks.Capture()));
        Assert.Equal(State(racks).Pegs, State(saved).Pegs);

        using var writer = new PacketWriter(NetMessage.StationState);
        racks.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        var mirror = new DryingRackManager();
        mirror.ReadNet(reader);
        Assert.Equal(State(racks).Pegs, State(mirror).Pegs);
    }

    /// <summary>Before racks held one kind and took salt, every peg held anything.</summary>
    [Fact]
    public void AMixedRackOfAnOldSaveDriesWithoutSaltAndGivesEverythingBack()
    {
        var hung = Enumerable.Range(0, Profile.PegCount).Select(i => i == 0 ? Plain.InputId : Salted.InputId).ToArray();
        var racks = new DryingRackManager();
        Assert.Equal(0, racks.Restore([new StationSaveData.RackData
        {
            Cell = [4, 2, 4],
            Block = SaveNames.NameOf(RackBlock.Id),
            Hung = hung.Select(SaveNames.NameOf).ToArray(),
            Seconds = new float[hung.Length],
        }]));
        Assert.False(racks.TryUse(Cell, Salted.InputId, out _));
        Assert.False(racks.TryUse(Cell, Salted.CatalystId, out _));

        DryingRules.Step(State(racks), Profile.Recipes.Max(r => r.Seconds));
        var given = new List<ushort>();
        while (racks.TryUse(Cell, 0, out var use)) given.AddRange(use.Gives);
        Assert.Equal(hung.Select(id => Profile.RecipeFor(id)!.ResultId).Order(), given.Order());
    }
}
