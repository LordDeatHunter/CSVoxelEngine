using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Leatherwork;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Leatherwork;

/// <summary>The tanning vat's rules.</summary>
public sealed class TanningVatTests
{
    public TanningVatTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Cell = new(4, 2, 4);

    private static BlockType VatBlock => BlockType.Types.Values.First(b => b.Tanning != null);

    private static TanningProfile Profile => VatBlock.Tanning!;

    private static ushort Bucket => ItemRegistry.TryGet(Profile.WaterId)!.UseResultId;

    private static TanningVatManager Ready()
    {
        var vats = new TanningVatManager();
        vats.Ensure(Cell, VatBlock.Id);
        return vats;
    }

    private static TanningVatManager.VatState State(TanningVatManager vats) => vats.StateAt(4, 2, 4)!;

    private static bool Use(TanningVatManager vats, ushort held, out VatUse use) =>
        vats.TryUse(Cell, held, held == Profile.WaterId ? Bucket : (ushort)0, out use);

    // A vat with water, tannin for every input and the batch of hides
    private static TanningVatManager Loaded(int hides)
    {
        var vats = Ready();
        Assert.True(Use(vats, Profile.WaterId, out _));
        for (var i = 0; i < hides; i++)
        {
            Assert.True(Use(vats, Profile.TanninId, out _));
            Assert.True(Use(vats, Profile.First.InputId, out _));
        }
        return vats;
    }

    [Fact]
    public void AFinishedBatchTurnsEveryInputIntoItsResultAndSpendsItsTanninAndWater()
    {
        var vats = Loaded(Profile.Capacity);
        var state = State(vats);
        // One spare tannin unit that the batch must not spend
        state.Bark++;

        Assert.False(TanningRules.Step(state, Profile.First.Seconds * 0.99f));
        Assert.True(TanningRules.Step(state, Profile.First.Seconds * 0.02f));
        Assert.Equal(Profile.Capacity * Profile.First.ResultPerInput, state.Leather);
        Assert.Equal((0, 1, false, 0f), (state.Hides, state.Bark, state.Water, state.Progress));
    }

    [Fact]
    public void AnEmptyHandCollectsTheResultOrTakesBackABatchThatHasNotStarted()
    {
        var vats = Ready();
        Assert.True(Use(vats, Profile.First.InputId, out _));
        Assert.True(Use(vats, Profile.First.InputId, out _));
        Assert.True(Use(vats, 0, out var back));
        Assert.Equal(new VatUse(false, Profile.First.InputId, 2), back);
        Assert.False(Use(vats, 0, out _));

        var done = Loaded(2);
        TanningRules.Step(State(done), Profile.First.Seconds);
        Assert.True(Use(done, 0, out var leather));
        Assert.Equal(new VatUse(false, Profile.First.ResultId, 2 * Profile.First.ResultPerInput), leather);
        Assert.True(State(done).IsEmpty);
    }

    [Fact]
    public void AGoneVatDropsItsBatchTanninAndResult()
    {
        var vats = Loaded(2);
        State(vats).Leather = 3;
        var (manager, _) = MeshTestWorld.WalledArea();
        var drops = new DropManager();
        vats.Update(0.1f, manager, drops);
        Assert.Equal(2, drops.Drops.CountOf(Profile.First.InputId));
        Assert.Equal(2, drops.Drops.CountOf(Profile.TanninId));
        Assert.Equal(3, drops.Drops.CountOf(Profile.First.ResultId));
        Assert.Null(vats.StateAt(4, 2, 4));
    }

    // A bath other than the first: a tougher hide's
    private static TanningBath Other => Profile.Baths.First(b => b != Profile.First);

    [Fact]
    public void ABatchsKindSurvivesASaveAndTheWire()
    {
        var bath = Other;
        var vats = Ready();
        Assert.True(Use(vats, Profile.WaterId, out _));
        Assert.True(Use(vats, bath.InputId, out _));
        var saved = new TanningVatManager();
        Assert.Equal(0, saved.Restore(vats.Capture()));
        Assert.Same(bath, saved.StateAt(4, 2, 4)!.Bath);

        using var writer = new PacketWriter(NetMessage.StationState);
        vats.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        _ = reader.Message;
        var mirror = new TanningVatManager();
        mirror.ReadNet(reader);
        Assert.Same(bath, mirror.StateAt(4, 2, 4)!.Bath);
    }
}
