using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Electricity;
using VoxelEngine.Electricity.Saves;
using VoxelEngine.Tests.Interaction;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Electricity;

/// <summary>
/// The electric networks where a mistake would hurt (docs/agents/electricity.md): a wire is paid once and comes back once;
/// a battery's charge survives being broken, saved and set down again and is never doubled; wires and charges survive the
/// save; a dynamo and a motor turning each other run down; and nothing hangs further than the reach or from nothing.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ElectricityTests : IDisposable
{
    private const byte OnFloor = FaceMount.Up;

    // Lying west-east
    private const byte AlongX = 2;

    private readonly SupportTestWorld _test;
    private readonly int _y;

    public ElectricityTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _test = new SupportTestWorld();
        _y = _test.Top + 1;
        _test.Load(4, _y, 4);
    }

    public void Dispose() => _test.Dispose();

    private ElectricitySystem Electricity => _test.World.Electricity;
    private Inventory Inventory => _test.Player.Inventory;
    private static ushort Copper => ContentRegistry.RequireItem("copper_wire").Id;
    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    private (int X, int Y, int Z) Connector(int x, int z, int up = 0)
    {
        _test.Set(x, _y + up, z, Block("wire_connector"), OnFloor);
        return (x, _y + up, z);
    }

    private int Dropped(ushort id) => _test.World.Drops.Where(d => d.BlockId == id).Sum(d => d.Count);

    [Fact]
    public void AWireIsPaidOnceAndFallsOnceWithItsConnector()
    {
        var (a, b) = (Connector(4, 4, up: 1), Connector(10, 4, up: 1));
        _test.Set(4, _y, 4, _test.Stone);
        Inventory.Add(Copper, 10);
        var had = Inventory.CountFor(Copper);
        Assert.True(Electricity.Hang(_test.Player.Context, a, b, Copper));
        var wire = Assert.Single(Electricity.Graph.Spans.Values);
        Assert.Equal(had - wire.Items, Inventory.CountFor(Copper));
        // The same two, either way round, hold one wire
        Assert.False(Electricity.Hang(_test.Player.Context, b, a, Copper));
        Assert.Equal(had - wire.Items, Inventory.CountFor(Copper));

        // The block under one of them goes, and the connector and the wire with it, once
        Assert.True(_test.Break(4, _y, 4));
        Assert.Equal(BlockType.Air, _test.IdAt(a.X, a.Y, a.Z));
        for (var i = 0; i < 5; i++) Electricity.Update(0.1f);
        Assert.Empty(Electricity.Graph.Spans);
        Assert.Equal(wire.Items, Dropped(Copper));
    }

    [Fact]
    public void NoWireHangsPastItsReachOrThroughABlock()
    {
        var chunks = _test.Manager;
        var (a, far, near) = (Connector(1, 4, up: 1), Connector(1 + (int)ElectricConfig.MaxWireBlocks + 1, 4, up: 1), Connector(7, 4, up: 1));
        Assert.Equal(WireVerdict.TooFar, WireRules.Plan(chunks, Electricity.Graph, a, far, Copper).Verdict);
        Assert.Equal(WireVerdict.Ok, WireRules.Plan(chunks, Electricity.Graph, a, near, Copper).Verdict);
        // A wall at its middle, over the sag's whole depth
        _test.Set(4, _y, 4, _test.Stone);
        _test.Set(4, _y + 1, 4, _test.Stone);
        Assert.Equal(WireVerdict.Blocked, WireRules.Plan(chunks, Electricity.Graph, a, near, Copper).Verdict);
    }

    [Fact]
    public void ABatteryKeepsItsChargeWhenItIsBrokenAndSetDownAgain()
    {
        var battery = Block("battery");
        Assert.True(_test.Place(battery, new Vector3(4, _test.Top, 4), Vector3.UnitY));
        var charge = BatteryCharges.ProfileOf(battery)!.Capacity / 3f;
        Electricity.Batteries.Set((4, _y, 4), charge);

        Assert.True(_test.Break(4, _y, 4));
        Assert.Equal(0f, Electricity.Batteries.At((4, _y, 4)));
        var drop = Assert.Single(_test.World.Drops, d => d.BlockId == battery);
        _test.Player.Position = drop.Position + new Vector3(0f, 1f, 0f);
        for (var i = 0; i < 240 && _test.World.Drops.Count > 0; i++) _test.World.Pickup.Update(1d / 60);
        Assert.DoesNotContain(_test.World.Drops, d => d.BlockId == battery);

        // Through the pack's own save, too
        Inventory.Import(JsonSerializer.Deserialize<VoxelEngine.Saves.PlayerSaveData.InventoryData>(JsonSerializer.Serialize(Inventory.Export()))!);
        Assert.True(Inventory.PickBlock(battery));
        Assert.True(_test.World.Actions.TryPlaceSelectedBlockAt(_test.Player.Context, new Vector3(6, _test.Top, 4), Vector3.UnitY));
        Assert.Equal(charge, Electricity.Batteries.At((6, _y, 4)), 2);
        Assert.Equal(0, Inventory.CountFor(battery));
    }

    [Fact]
    public void WiresAndChargesSurviveTheSave()
    {
        var (a, b) = (Connector(4, 4), Connector(9, 6, up: 2));
        var plan = WireRules.Plan(_test.Manager, Electricity.Graph, a, b, Copper);
        var span = Electricity.Graph.Hang(a, b, Copper, plan.Curve);
        Electricity.Batteries.Set((2, _y, 2), 123.5f);

        var json = JsonSerializer.Serialize(ElectricSaves.Capture(Electricity.Graph, Electricity.Batteries));
        var (graph, batteries) = (new WireGraph(), new BatteryCharges());
        Assert.Equal(0, ElectricSaves.Restore(JsonSerializer.Deserialize<ElectricSaveData>(json), graph, batteries));
        var back = Assert.Single(graph.Spans.Values);
        Assert.Equal((span.Id, a, b, Copper), (back.Id, back.A, back.B, back.ItemId));
        Assert.Equal(span.Curve.PointAt(0.5f), back.Curve.PointAt(0.5f));
        Assert.Equal(123.5f, batteries.At((2, _y, 2)));
        // The next wire hung never takes a restored one's id
        Assert.NotEqual(back.Id, graph.Hang((0, 0, 0), (3, 0, 0), Copper, plan.Curve).Id);
    }

    [Fact]
    public void ADynamoAndAMotorTurningEachOtherRunDown()
    {
        // Two motors - shaft - dynamo, wired back to the motors, with a battery to set it going
        _test.Set(3, _y, 4, Block("electric_motor"), AlongX);
        _test.Set(4, _y, 4, Block("electric_motor"), AlongX);
        _test.Set(5, _y, 4, Block("shaft"), AlongX);
        _test.Set(6, _y, 4, Block("dynamo"), AlongX);
        _test.Set(8, _y, 4, Block("battery"));
        var (first, second, dynamo, battery) = (Connector(3, 4, up: 1), Connector(4, 4, up: 1), Connector(6, 4, up: 1), Connector(8, 4, up: 1));
        foreach (var (a, b) in new[] { (first, second), (second, dynamo), (dynamo, battery) })
            Electricity.Graph.Hang(a, b, Copper, WireRules.Plan(_test.Manager, Electricity.Graph, a, b, Copper).Curve);
        Electricity.Batteries.Set((8, _y, 4), 100f);

        var turned = 0f;
        for (var i = 0; i < 2400; i++)
        {
            _test.World.Stations.Power.Update(0.05f, _test.Manager, authoritative: true);
            Electricity.Networks.Update(0.05f, _test.Manager);
            turned = Math.Max(turned, _test.World.Stations.Power.SpeedAt((6, _y, 4)));
        }
        Assert.True(turned > 0f, "the battery never set the motors going");
        Assert.True(_test.World.Stations.Power.SpeedAt((6, _y, 4)) < 0.05f, "the loop still turns itself");
        Assert.True(Electricity.Batteries.At((8, _y, 4)) < 1f, "the loop charged its own battery");
    }
}
