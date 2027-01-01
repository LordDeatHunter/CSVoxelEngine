using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Electricity;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Electricity;

/// <summary>
/// Birds on wires (docs/agents/entities.md "Footholds and wires"): a rubber wire never hurts one, a live bare one does once,
/// and the bird it hurt keeps off every wire for good, a save and a load later too.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BirdWireTests : IDisposable
{
    private const float Step = 0.05f;

    private readonly SupportTestWorld _test;
    private readonly int _y;

    public BirdWireTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _test = new SupportTestWorld();
        _y = _test.Top + 1;
        _test.Load(8, _y, 8);
    }

    public void Dispose() => _test.Dispose();

    private WildlifeManager Wildlife => _test.World.Populations.WildlifeManager!;

    private void HangLive(string item, int z)
    {
        var wire = ContentRegistry.RequireItem(item).Id;
        var connector = ContentRegistry.RequireBlock("wire_connector").Id;
        var (a, b) = ((4, _y + 3, z), (12, _y + 3, z));
        _test.Set(4, _y + 2, z, ContentRegistry.RequireBlock("battery").Id);
        _test.Set(4, _y + 3, z, connector, FaceMount.Up);
        _test.Set(12, _y + 3, z, connector, FaceMount.Up);
        _test.World.Electricity.Batteries.Set((4, _y + 2, z), 1000f);
        var graph = _test.World.Electricity.Graph;
        graph.Hang(a, b, wire, WireRules.Plan(_test.Manager, graph, a, b, wire).Curve);
    }

    private Crow Spawn() => (Crow)Wildlife.Spawn(Crow.EntityName, new Vector3(8.5f, _y + 4, 8.5f), spawnIn: false)!;

    // Ticks the birds and the electricity until `done`, for at most the seconds given
    private bool Run(float seconds, Func<bool> done)
    {
        for (var t = 0f; t < seconds; t += Step)
        {
            Wildlife.Update(Step, _test.Manager, _test.World.DropSpawner, []);
            _test.World.Director.RefreshMobs();
            _test.World.Electricity.Update(Step);
            if (done()) return true;
        }
        return false;
    }

    private static bool OnWire(FlyingAnimal bird) => bird is { IsPerched: true, WireAtFeet: not null };

    [Fact]
    public void ARubberWireNeverHurtsTheBirdOnIt()
    {
        HangLive("insulated_copper_wire", 8);
        var crow = Spawn();
        Assert.True(Run(90f, () => OnWire(crow)), "the crow never sat on the wire");
        Run(3f, () => false);
        Assert.True(OnWire(crow));
        var curve = Assert.Single(_test.World.Electricity.Graph.Spans.Values).Curve;
        var feet = crow.Position - new Vector3(0f, crow.BodyHalfHeight, 0f);
        Assert.True(Enumerable.Range(0, 1001).Min(i => Vector3.Distance(curve.PointAt(i / 1000f), feet)) < 0.1f, "its feet are off the line");
        Assert.Equal(crow.MaxHealth, crow.Health);
        Assert.False(crow.FearsWires);
    }

    [Fact]
    public void AShockedBirdLivesAndKeepsOffEveryWireForGood()
    {
        HangLive("copper_wire", 8);
        var crow = Spawn();
        Assert.True(Run(90f, () => crow.FearsWires), "the live wire never shocked the crow");
        Assert.False(crow.IsPerched);
        Assert.False(crow.IsDead);

        var json = JsonSerializer.Serialize(MobSaveCodec.Capture(crow, null));
        var saved = JsonSerializer.Deserialize<EntitySaveData.MobData>(json)!;
        var back = Spawn();
        Assert.False(back.FearsWires, "another crow learned it too");
        back.RestoreHabit(saved.Habit!.Value);

        // A safe wire beside it, and it still will not
        HangLive("insulated_copper_wire", 6);
        Assert.False(Run(90f, () => back.WireAtFeet != null), "it went for a wire again");
    }
}
