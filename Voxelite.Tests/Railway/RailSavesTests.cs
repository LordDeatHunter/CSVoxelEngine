using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;
using VoxelEngine.Railway.Saves;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Chests;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>
/// The railway's save (<see cref="RailSaves"/>, written in the world's station file): track, switches, carts and their
/// loads, and the columns worldgen has laid come back as they were through the file's own JSON, and a damaged entry is
/// skipped without taking the rest with it.
/// </summary>
public sealed class RailSavesTests
{
    // A fork: a straight run and a branch curving off its far end, the switch set to the branch, a cart on each way
    private static (TrackGraph Graph, CartManager Carts, TrackGeneration Generated) Railway()
    {
        var graph = new TrackGraph();
        var a = graph.AddNode(new Vector3(0.5f, 70f, 0.5f), 0f, 0f);
        var fork = graph.AddNode(new Vector3(12.5f, 70f, 0.5f), 0f, 0f);
        var straight = graph.AddNode(new Vector3(24.5f, 70f, 0.5f), 0f, 0f);
        var bend = graph.AddNode(new Vector3(22.5f, 71f, 6.5f), TrackHeading.YawOf(new Vector3(1f, 0f, 1f)), 0.1f);
        var first = graph.AddSpan(a, 1, fork, -1, TrackLook.New, 6);
        graph.AddSpan(fork, 1, straight, -1, TrackLook.New, 6);
        var branch = graph.AddSpan(fork, 1, bend, -1, TrackLook.Old, 7);
        Assert.True(graph.SetSwitch(fork.Id, 1, branch.Id));
        var carts = new CartManager(mirror: false);
        carts.Add(CartKind.Plain, graph, first, 3.25f)!.Speed = 2.5f;
        var chest = carts.Add(CartKind.Chest, graph, branch, 4f)!;
        chest.Chest = new ChestState(RailConfig.ChestCartSlots);
        chest.Chest.Set(4, new ChestSlot(ContentRegistry.RequireItem("coal").Id, 9, null));
        var generated = new TrackGeneration(graph, carts);
        generated.MarkLaid(3, -2);
        return (graph, carts, generated);
    }

    private static RailSaveData? ThroughFile(RailSaveData? data) =>
        JsonSerializer.Deserialize<RailSaveData>(JsonSerializer.SerializeToUtf8Bytes(data, PlayerSaveCodec.Options),
            PlayerSaveCodec.Options);

    [Fact]
    public void TrackSwitchesCartsAndLoadsComeBackAsTheyWere()
    {
        TestContent.EnsureLoaded();
        var (graph, carts, generated) = Railway();
        var saved = ThroughFile(RailSaves.Capture(graph, carts, generated));

        var graph2 = new TrackGraph();
        var carts2 = new CartManager(mirror: false);
        var generated2 = new TrackGeneration(graph2, carts2);
        Assert.Equal(0, RailSaves.Restore(saved, graph2, carts2, generated2));

        Assert.Equal(graph.Spans.Keys.Order(), graph2.Spans.Keys.Order());
        foreach (var span in graph.Spans.Values)
        {
            var again = graph2.Span(span.Id)!;
            Assert.Equal(span.Look, again.Look);
            Assert.Equal(span.Rails, again.Rails);
            Assert.Equal(span.Curve.Length, again.Curve.Length, 4);
            for (var i = 0; i <= span.Curve.Segments; i += 7)
                Assert.True(Vector3.Distance(span.Curve.Sample(i), again.Curve.Sample(i)) < 1e-4f);
        }
        foreach (var node in graph.Nodes.Values.Where(n => n.Plus.Count > 1))
            Assert.Equal(node.Selected(1), graph2.Node(node.Id)!.Selected(1));

        Assert.Equal(carts.Carts.Count, carts2.Carts.Count);
        foreach (var cart in carts.Carts)
        {
            var again = carts2.Find(cart.Id)!;
            Assert.Equal((cart.Kind, cart.SpanId), (again.Kind, again.SpanId));
            Assert.Equal(cart.Distance, again.Distance, 4);
            Assert.Equal(cart.Speed, again.Speed, 4);
            Assert.True(Vector3.Distance(cart.Position, again.Position) < 1e-3f);
            if (cart.Chest == null) continue;
            for (var slot = 0; slot < cart.Chest.SlotCount; slot++)
                Assert.Equal((cart.Chest[slot].Id, cart.Chest[slot].Count), (again.Chest![slot].Id, again.Chest[slot].Count));
        }
        Assert.Equal(generated.Columns.Order(), generated2.Columns.Order());
    }

    [Fact]
    public void ADamagedEntryIsSkippedAndTheRestKept()
    {
        TestContent.EnsureLoaded();
        var (graph, carts, generated) = Railway();
        var saved = ThroughFile(RailSaves.Capture(graph, carts, generated))!;
        // A span no cart stands on, so its loss takes nothing else with it
        var lost = saved.Spans!.First(span => saved.Carts!.All(cart => cart.Span != span.Id));
        lost.SignA = 0;
        saved.Carts!.Add(new RailSaveData.CartData { Id = 99, Kind = "plain", Span = 12345, Distance = 1f, Speed = 0f });

        var graph2 = new TrackGraph();
        var carts2 = new CartManager(mirror: false);
        Assert.Equal(2, RailSaves.Restore(saved, graph2, carts2, new TrackGeneration(graph2, carts2)));
        Assert.Null(graph2.Span(lost.Id!.Value));
        Assert.Equal(graph.Spans.Count - 1, graph2.Spans.Count);
        Assert.Null(carts2.Find(99));
    }
}
