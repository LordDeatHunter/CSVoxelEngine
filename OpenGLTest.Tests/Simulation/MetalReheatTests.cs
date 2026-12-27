using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.Simulation.WorkStations;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// Heat at the stations' edges (<see cref="HotMetals"/>): an anvil refuses cold metal, a lit kiln, alloy furnace or
/// bloomery turns it into its hot form by hand and by pipe, and metal that melts goes into the crucible standing in the
/// hearth before it is only heated.
/// </summary>
public sealed class MetalReheatTests
{
    public MetalReheatTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Anchor = new(2, 2, 2);

    private static BlockType BloomeryBlock => ContentRegistry.RequireBlock("bloomery");

    private static ushort Meltable => HotMetals.Pairs.Keys.First(id => ContentRegistry.MeltRecipeForInput(id) != null);

    private static ushort NeverMelts => BloomeryBlock.Bloomery!.BloomId;

    private static (ChunkManager Chunks, KilnManager Kilns) BuiltKiln(BlockType kiln)
    {
        var (chunks, _) = MeshTestWorld.WalledArea();
        Multiblock.Convert(chunks, Anchor, 0, kiln, new HashSet<Vector3>());
        var kilns = new KilnManager();
        kilns.Ensure(Anchor, 0, kiln.Id);
        return (chunks, kilns);
    }

    private static Item FuelFor(string? tag) =>
        ItemRegistry.All.Where(i => i.FuelSeconds > 0f && (tag == null || ContentRegistry.IsInTag(tag, i.Id))).MaxBy(i => i.FuelSeconds)!;

    [Fact]
    public void AnAnvilRefusesColdMetalAndTakesTheSameMetalHot()
    {
        var anvil = ContentRegistry.RequireBlock("anvil");
        foreach (var recipe in ContentRegistry.WorkRecipes.Where(r => r.Station == anvil.WorkStation!.Recipes))
        {
            var stations = new WorkStationManager();
            stations.Ensure(Anchor, anvil.Id);
            Assert.False(stations.TryStack(Anchor, recipe.InputId), $"{recipe.Name} was stacked cold");
            Assert.True(stations.TryStack(Anchor, HotMetals.HotOf(recipe.InputId)), $"{recipe.Name} was refused hot");
        }
    }

    [Fact]
    public void EveryFiredStructureThatReheatsTurnsAStackOfColdMetalHotOnlyWhileItBurns()
    {
        var reheaters = BlockType.Types.Values.Where(t => t.Kiln is { ReheatCap: > 0 }).ToList();
        Assert.NotEmpty(reheaters);
        foreach (var block in reheaters)
        {
            var (chunks, kilns) = BuiltKiln(block);
            Assert.True(kilns.TryLoadBake(Anchor, NeverMelts), $"{block.Name} takes no cold metal");
            Assert.True(kilns.TryLoadBake(Anchor, NeverMelts));
            var drops = new DropManager();
            var output = new List<ushort>();
            kilns.Update(HeatConfig.ReheatSeconds * 4f, chunks, drops);
            Assert.False(kilns.TryCollectBake(Anchor, output), $"{block.Name} heats without a fire");

            Assert.True(kilns.TryAddFuel(Anchor, FuelFor(block.Kiln!.FuelTag)));
            Assert.True(kilns.Ignite(Anchor));
            for (var t = 0f; t < HeatConfig.ReheatSeconds * 2f + 1f; t += 0.25f) kilns.Update(0.25f, chunks, drops);
            Assert.True(kilns.TryCollectBake(Anchor, output));
            Assert.Equal(Enumerable.Repeat(HotMetals.HotOf(NeverMelts), 2), output);
        }
    }

    [Fact]
    public void MetalThatMeltsIsHeatedOnlyWhileNoCrucibleStandsInTheHearth()
    {
        var kiln = BlockType.Types.Values.First(t => t.Kiln is { ReheatCap: > 0, IsVessel: false });
        var (_, kilns) = BuiltKiln(kiln);
        Assert.True(kilns.TryLoadBake(Anchor, Meltable));

        (_, kilns) = BuiltKiln(kiln);
        Assert.True(kilns.TryPlaceCrucible(Anchor, ContentRegistry.RequireItem("crucible").Id, default));
        Assert.False(kilns.TryLoadBake(Anchor, Meltable));
        Assert.True(kilns.TryLoadBake(Anchor, NeverMelts));
        // The crucible takes it hot or cold
        Assert.True(kilns.TryInsertMelt(Anchor, HotMetals.HotOf(Meltable)));
    }

    [Fact]
    public void ABloomeryHeatsColdMetalWithNoOreInIt()
    {
        var (chunks, _) = MeshTestWorld.WalledArea();
        Multiblock.Convert(chunks, Anchor, 0, BloomeryBlock, new HashSet<Vector3>());
        var bloomeries = new BloomeryManager();
        bloomeries.Ensure(Anchor, 0, BloomeryBlock.Id);
        Assert.True(bloomeries.TryAddMetal(Anchor, Meltable));
        Assert.True(bloomeries.TryAddFuel(Anchor, FuelFor(BloomeryBlock.Bloomery!.FuelTag)));
        Assert.True(bloomeries.Ignite(Anchor));
        for (var t = 0f; t < HeatConfig.ReheatSeconds + 1f; t += 0.25f) bloomeries.Update(0.25f, chunks, new DropManager());

        var output = new List<ushort>();
        Assert.True(bloomeries.TryCollectHeated(Anchor, output));
        Assert.Equal([HotMetals.HotOf(Meltable)], output);
    }

    // A kiln that bakes heats metal in its bake chamber, by that chamber's ports; the others have ports of their own for it
    [Theory]
    [InlineData(true, StationPort.Bake, StationPort.Baked)]
    [InlineData(false, StationPort.Heat, StationPort.Heated)]
    public void APipeFeedsColdMetalInAndTakesHotMetalOut(bool bakes, StationPort into, StationPort from)
    {
        var kiln = BlockType.Types.Values.First(t => t.Kiln is { ReheatCap: > 0 } k && k.BakeCap > 0 == bakes);
        var (chunks, kilns) = BuiltKiln(kiln);
        var ports = new StationPorts(kilns, new SmithingStations(), new CampfireManager(), new QuernManager(), new CastingManager());
        Assert.Contains(into, StationPortCatalog.PortsOf(kiln.Id));
        Assert.Contains(from, StationPortCatalog.PortsOf(kiln.Id));
        Assert.Equal(3, ports.Insert(Anchor, into, NeverMelts, 3));
        Assert.True(kilns.TryAddFuel(Anchor, FuelFor(kiln.Kiln!.FuelTag)));
        Assert.True(kilns.Ignite(Anchor));
        for (var t = 0f; t < HeatConfig.ReheatSeconds * 3f + 1f; t += 0.25f) kilns.Update(0.25f, chunks, new DropManager());

        var output = new List<ushort>();
        Assert.True(ports.Extract(Anchor, from, output));
        Assert.Equal(Enumerable.Repeat(HotMetals.HotOf(NeverMelts), 3), output);
    }
}
