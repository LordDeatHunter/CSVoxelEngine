using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>
/// The power networks (plans/TODO.md P-19): blocks join end to end along a shared axis and never side by side or across;
/// a network's key is its lowest cell whatever order the cells come in; a turned crank spins its network up and the spin
/// runs down to still; a water wheel turns only while water is in its rim; and the speeds a server writes are what a client
/// reads back by key.
/// </summary>
public sealed class PowerTests
{
    public PowerTests() => TestContent.EnsureLoaded();

    private static BlockType Shaft => ContentRegistry.RequireBlock("shaft");
    private static BlockType Crank => ContentRegistry.RequireBlock("hand_crank");
    private static BlockType Wheel => ContentRegistry.RequireBlock("water_wheel");

    // Lying west-east (a facing of west), north-south (north) or upright
    private const byte AlongX = 2;
    private const byte AlongZ = 0;
    private const byte Upright = Placement.UprightHollow;

    private static PowerCell Cell(int x, int y, int z, BlockType type, byte state) =>
        new((x, y, z), type.Id, type.Power!, PowerNetworks.AxisOf(state), state);

    [Fact]
    public void BlocksJoinEndToEndAlongASharedAxisOnly()
    {
        var cells = new Dictionary<(int X, int Y, int Z), PowerCell>();
        void Add(PowerCell c) => cells[c.Cell] = c;
        // A west-east run of a crank and two shafts
        Add(Cell(0, 0, 0, Crank, AlongX));
        Add(Cell(1, 0, 0, Shaft, AlongX));
        Add(Cell(2, 0, 0, Shaft, AlongX));
        // Beside it, north-south: touching but across, so apart
        Add(Cell(1, 0, 1, Shaft, AlongZ));
        // An upright shaft on top of the run's end: across again
        Add(Cell(2, 1, 0, Shaft, Upright));
        // And a second west-east shaft one gap further on: apart
        Add(Cell(4, 0, 0, Shaft, AlongX));

        var networks = PowerNetworks.Build(cells);
        Assert.Equal(4, networks.Count);
        var run = Assert.Single(networks, n => n.Cells.Count == 3);
        Assert.Equal((0, 0, 0), run.Key);

        // The same cells in any order make the same networks under the same keys
        var reversed = new Dictionary<(int X, int Y, int Z), PowerCell>(cells.Reverse());
        Assert.Equal(networks.Select(n => (n.Key, n.Cells.Count)), PowerNetworks.Build(reversed).Select(n => (n.Key, n.Cells.Count)));
    }

    [Fact]
    public void AMachineTakesAShaftEndAgainstAnySideWhateverItsOwnAxis()
    {
        var machine = ContentRegistry.RequireBlock("ore_washer");
        var cells = new Dictionary<(int X, int Y, int Z), PowerCell>();
        void Add(PowerCell c) => cells[c.Cell] = c;
        // An upright machine (placed on a floor) with a west-east shaft's end against its east side
        Add(Cell(0, 0, 0, machine, Upright));
        Add(Cell(1, 0, 0, Shaft, AlongX));
        // A north-south shaft's end against its south side: the machine links the two runs
        Add(Cell(0, 0, 1, Shaft, AlongZ));
        // A shaft lying across the machine's north side (along X) shows no end to it: apart
        Add(Cell(0, 0, -1, Shaft, AlongX));
        // A second machine beside the first on a different axis: machines do not join each other across
        Add(Cell(-1, 0, 0, machine, AlongZ));

        var networks = PowerNetworks.Build(cells);
        var joined = Assert.Single(networks, n => n.Cells.Any(c => c.Cell == (0, 0, 0)));
        Assert.Equal(new[] { (0, 0, 0), (0, 0, 1), (1, 0, 0) }, joined.Cells.Select(c => c.Cell).OrderBy(c => c));
    }

    private static (ChunkManager Manager, Chunk Chunk) Area() => MeshTestWorld.WalledArea();

    [Fact]
    public void ATurnedCrankSpinsItsNetworkUpAndTheSpinRunsDownToStill()
    {
        var (manager, chunk) = Area();
        chunk.SetBlockRaw(2, 2, 2, Crank.Id, AlongX);
        chunk.SetBlockRaw(3, 2, 2, Shaft.Id, AlongX);
        chunk.SetBlockRaw(4, 2, 2, Shaft.Id, AlongX);
        var power = new PowerManager();
        power.Update(0.05f, manager, authoritative: true);
        Assert.Equal(0f, power.SpeedAt((4, 2, 2)));

        Assert.True(power.Crank(manager, (2, 2, 2)));
        Assert.False(power.Crank(manager, (3, 2, 2)));
        power.Update(0.05f, manager, authoritative: true);
        var started = power.SpeedAt((4, 2, 2));
        Assert.True(started > 0f, "the far shaft never turned");

        var last = started;
        for (var t = 0f; t < PowerConfig.CrankSpinSeconds + 1f; t += 0.25f)
        {
            power.Update(0.25f, manager, authoritative: true);
            var now = power.SpeedAt((4, 2, 2));
            Assert.True(now <= last + 1e-4f, "the spin picked up with nobody turning it");
            last = now;
        }
        Assert.Equal(0f, last);
    }

    [Theory]
    [InlineData(AlongX)]
    [InlineData(AlongZ)]
    [InlineData(Upright)]
    public void AWaterWheelTurnsAtOneSpeedWhileAnyRimCellHoldsWater(byte state)
    {
        var (manager, chunk) = Area();
        var hub = (X: 6, Y: 6, Z: 6);
        var dry = TestWheels.Raise(chunk, hub, state, inWater: false);
        var power = new PowerManager();
        float Speed()
        {
            power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
            return power.SpeedAt(hub);
        }
        Assert.Equal(0f, Speed());

        // Still, flowing or falling, in any one cell of the rim alone, and no faster in all of them
        foreach (var level in new byte[] { FluidState.Source, 3, FluidState.Falling })
        foreach (var (cell, own) in dry)
        {
            TestWheels.Fill(chunk, cell, own, level);
            Assert.Equal(Wheel.Power!.Output, Speed(), 3);
            TestWheels.Fill(chunk, cell, own, null);
            Assert.Equal(0f, Speed());
        }
        foreach (var (cell, own) in dry) TestWheels.Fill(chunk, cell, own, FluidState.Source);
        Assert.Equal(Wheel.Power!.Output, Speed(), 3);
    }

    [Theory]
    [InlineData("water")]
    [InlineData("lava")]
    [InlineData("oil")]
    public void FluidBesideOrBelowAWaterWheelNeverTurnsIt(string fluid)
    {
        var (manager, chunk) = Area();
        var disc = TestWheels.Raise(chunk, (6, 6, 6), AlongX, inWater: false).Select(c => c.Cell).ToHashSet();
        disc.Add((6, 6, 6));
        // Every cell round the disc, on all sides, over and under it
        for (var x = 5; x <= 7; x++)
        for (var y = 4; y <= 8; y++)
        for (var z = 4; z <= 8; z++)
            if (!disc.Contains((x, y, z)))
                chunk.SetBlockRaw(x, y, z, ContentRegistry.RequireBlock(fluid).Id, FluidState.Source);
        var power = new PowerManager();
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        Assert.Equal(0f, power.SpeedAt((6, 6, 6)));
    }

    [Fact]
    public void AClientReadsBackEachNetworksSpeedByItsKey()
    {
        var (manager, chunk) = Area();
        chunk.SetBlockRaw(2, 2, 2, Crank.Id, AlongX);
        chunk.SetBlockRaw(3, 2, 2, Shaft.Id, AlongX);
        var server = new PowerManager();
        server.Update(0.6f, manager, authoritative: true);
        server.Crank(manager, (2, 2, 2));
        server.Update(0.05f, manager, authoritative: true);

        using var writer = new PacketWriter(NetMessage.StationState);
        server.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        var client = new PowerManager();
        client.ReadNet(reader);
        client.Update(0.6f, manager, authoritative: false);

        var network = Assert.Single(server.Networks);
        Assert.Equal(network.Speed, client.MirroredSpeedOf(network.Key), 1);
        Assert.Equal(client.MirroredSpeedOf(network.Key), client.SpeedAt((3, 2, 2)), 3);
        // And its load: the capacity the server's running sources carry and whether it stalled
        var mirrored = Assert.Single(client.Networks);
        Assert.Equal(network.Capacity, mirrored.Capacity, 3);
        Assert.True(mirrored.Capacity > 0f);
        Assert.Equal(network.Stalled, mirrored.Stalled);
    }

    [Fact]
    public void AWindmillTurnsOnlyWhileItsSweepIsOpenAirAndFasterTheHigherItStands()
    {
        var windmill = ContentRegistry.RequireBlock("windmill");
        var (manager, chunk) = Area();
        chunk.SetBlockRaw(8, 6, 8, windmill.Id, AlongX);
        chunk.SetBlockRaw(9, 6, 8, Shaft.Id, AlongX);
        var power = new PowerManager();
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        power.Update(0.05f, manager, authoritative: true);
        Assert.True(power.SpeedAt((9, 6, 8)) > 0f, "a windmill in open air stood still");

        // A block in the disc its sails sweep stops it
        chunk.SetBlockRaw(8, 6 + PowerConfig.WindmillSweepRadius, 8, ContentRegistry.RequireBlock("stone").Id, 0);
        power.Update(0.05f, manager, authoritative: true);
        Assert.Equal(0f, power.SpeedAt((9, 6, 8)));
        chunk.SetBlockRaw(8, 6 + PowerConfig.WindmillSweepRadius, 8, 0, 0);

        // The same windmill higher up catches more wind
        var low = PowerManager.WindStrength(manager, Cell(8, 6, 8, windmill, AlongX));
        chunk.SetBlockRaw(8, 11, 8, windmill.Id, AlongX);
        var high = PowerManager.WindStrength(manager, Cell(8, 11, 8, windmill, AlongX));
        Assert.True(high > low && low > 0f, $"wind {low} low, {high} high");
    }

    private static BlockType Machine => ContentRegistry.RequireBlock("ore_washer");
    private static BlockType Gearbox => ContentRegistry.RequireBlock("gearbox");
    private static BlockType Clutch => ContentRegistry.RequireBlock("clutch");

    [Fact]
    public void ANetworkStallsWhenItsMachinesDrawMoreThanItsRunningSourcesCarry()
    {
        // A crank driving a west-east run of machines end to end, as many as its capacity carries
        var fits = (int)(Crank.Power!.Capacity / Machine.Power!.Draw);
        Assert.True(fits >= 1, "one crank carries no machine at all");
        var (manager, chunk) = Area();
        chunk.SetBlockRaw(1, 2, 2, Crank.Id, AlongX);
        for (var i = 0; i < fits; i++) chunk.SetBlockRaw(2 + i, 2, 2, Machine.Id, AlongX);
        var power = new PowerManager();
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        power.Crank(manager, (1, 2, 2));
        power.Update(0.05f, manager, authoritative: true);
        Assert.True(power.SpeedAt((2, 2, 2)) > 0f, "a crank carrying what it can stood still");
        Assert.False(power.NetworkAt((2, 2, 2))!.Stalled);

        // One more machine is more than it carries: the whole run stands still, the sources' turn spent on nothing
        chunk.SetBlockRaw(2 + fits, 2, 2, Machine.Id, AlongX);
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        power.Crank(manager, (1, 2, 2));
        power.Update(0.05f, manager, authoritative: true);
        Assert.True(power.NetworkAt((2, 2, 2))!.Stalled);
        Assert.Equal(0f, power.SpeedAt((2, 2, 2)));
        Assert.Equal(0f, power.SpeedAt((1, 2, 2)));
    }

    [Fact]
    public void AGearboxDoublesTheSpeedAndTheDrawPastItsFastEndAndHalvesThemPastItsSlowEnd()
    {
        // crank, shaft, gearbox, shaft, machine along X; the gearbox's fast end (its facing) east, toward the machine
        const byte facingEast = 3, facingWest = 2;
        PowerNetwork Run(byte gearboxFacing)
        {
            var cells = new Dictionary<(int X, int Y, int Z), PowerCell>();
            void Add(PowerCell c) => cells[c.Cell] = c;
            Add(Cell(0, 0, 0, Crank, AlongX));
            Add(Cell(1, 0, 0, Shaft, AlongX));
            Add(Cell(2, 0, 0, Gearbox, gearboxFacing));
            Add(Cell(3, 0, 0, Shaft, AlongX));
            Add(Cell(4, 0, 0, Machine, AlongX));
            return Assert.Single(PowerNetworks.Build(cells));
        }

        var up = Run(facingEast);
        Assert.False(up.Jammed);
        Assert.Equal(up.RatioOf((1, 0, 0)), up.RatioOf((2, 0, 0)));
        Assert.Equal(PowerProfile.GearboxRatio * up.RatioOf((1, 0, 0)), up.RatioOf((3, 0, 0)));
        Assert.Equal(Machine.Power!.Draw * up.RatioOf((4, 0, 0)), up.Draw, 3);

        var down = Run(facingWest);
        Assert.Equal(1f / PowerProfile.GearboxRatio, down.RatioOf((3, 0, 0)) / down.RatioOf((1, 0, 0)), 4);
        Assert.True(down.Draw < up.Draw);

        // In the world: past the fast end a cell turns twice as fast as the crank's side
        var (manager, chunk) = Area();
        chunk.SetBlockRaw(2, 2, 2, Crank.Id, AlongX);
        chunk.SetBlockRaw(3, 2, 2, Gearbox.Id, facingEast);
        chunk.SetBlockRaw(4, 2, 2, Shaft.Id, AlongX);
        var power = new PowerManager();
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        power.Crank(manager, (2, 2, 2));
        power.Update(0.05f, manager, authoritative: true);
        Assert.True(power.SpeedAt((2, 2, 2)) > 0f);
        Assert.Equal(PowerProfile.GearboxRatio * power.SpeedAt((2, 2, 2)), power.SpeedAt((4, 2, 2)), 3);
    }

    [Fact]
    public void ALoopWhoseGearboxesBringItBackAtAnotherSpeedJams()
    {
        // A square of four machines at the corners joined by shafts, flat on the ground
        Dictionary<(int X, int Y, int Z), PowerCell> Ring(bool gearbox)
        {
            var cells = new Dictionary<(int X, int Y, int Z), PowerCell>();
            void Add(PowerCell c) => cells[c.Cell] = c;
            Add(Cell(0, 0, 0, Machine, AlongX));
            Add(Cell(2, 0, 0, Machine, AlongX));
            Add(Cell(2, 0, 2, Machine, AlongX));
            Add(Cell(0, 0, 2, Machine, AlongX));
            Add(Cell(1, 0, 0, Shaft, AlongX));
            Add(Cell(2, 0, 1, Shaft, AlongZ));
            Add(Cell(1, 0, 2, Shaft, AlongX));
            Add(gearbox ? Cell(0, 0, 1, Gearbox, AlongZ) : Cell(0, 0, 1, Shaft, AlongZ));
            return cells;
        }

        Assert.False(Assert.Single(PowerNetworks.Build(Ring(gearbox: false))).Jammed);
        Assert.True(Assert.Single(PowerNetworks.Build(Ring(gearbox: true))).Jammed);
    }

    private static BlockType Hub => ContentRegistry.RequireBlock("power_hub");
    private static BlockType Sawmill => ContentRegistry.RequireBlock("sawmill");

    [Fact]
    public void AHubGivesTheTurnOutOfEverySideToWhatLiesTowardItAtTheSameSpeed()
    {
        // A hub at the origin, whichever way it was placed: a crank on its west, a shaft along each other axis on the
        // other five sides, and a machine on top of one of those shafts' far end
        foreach (var hubState in new[] { AlongX, AlongZ, Upright })
        {
            var cells = new Dictionary<(int X, int Y, int Z), PowerCell>();
            void Add(PowerCell c) => cells[c.Cell] = c;
            Add(Cell(0, 0, 0, Hub, hubState));
            Add(Cell(-1, 0, 0, Crank, AlongX));
            Add(Cell(1, 0, 0, Shaft, AlongX));
            Add(Cell(0, 1, 0, Shaft, Upright));
            Add(Cell(0, -1, 0, Shaft, Upright));
            Add(Cell(0, 0, 1, Shaft, AlongZ));
            Add(Cell(0, 0, -1, Shaft, AlongZ));
            var network = Assert.Single(PowerNetworks.Build(cells));
            Assert.Equal(cells.Count, network.Cells.Count);
            Assert.False(network.Jammed);
            Assert.All(cells.Keys, c => Assert.Equal(network.RatioOf((-1, 0, 0)), network.RatioOf(c)));
        }

        // A shaft lying across a side (not pointing at the hub) still does not touch it; a machine or another hub on any
        // side does, whatever way they lie
        var across = new Dictionary<(int X, int Y, int Z), PowerCell>
        {
            [(0, 0, 0)] = Cell(0, 0, 0, Hub, AlongX),
            [(0, 0, 1)] = Cell(0, 0, 1, Shaft, AlongX),
        };
        Assert.Equal(2, PowerNetworks.Build(across).Count);
        var touching = new Dictionary<(int X, int Y, int Z), PowerCell>
        {
            [(0, 0, 0)] = Cell(0, 0, 0, Hub, AlongX),
            [(0, 0, 1)] = Cell(0, 0, 1, Sawmill, AlongX),
            [(0, 1, 0)] = Cell(0, 1, 0, Hub, AlongZ),
        };
        Assert.Single(PowerNetworks.Build(touching));

        // In the world: a crank on one side turns shafts leaving the hub on two others at its own speed
        var (manager, chunk) = Area();
        chunk.SetBlockRaw(2, 2, 2, Crank.Id, AlongX);
        chunk.SetBlockRaw(3, 2, 2, Hub.Id, Upright);
        chunk.SetBlockRaw(3, 3, 2, Shaft.Id, Upright);
        chunk.SetBlockRaw(3, 2, 3, Shaft.Id, AlongZ);
        var power = new PowerManager();
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        power.Crank(manager, (2, 2, 2));
        power.Update(0.05f, manager, authoritative: true);
        Assert.True(power.SpeedAt((2, 2, 2)) > 0f);
        Assert.Equal(power.SpeedAt((2, 2, 2)), power.SpeedAt((3, 3, 2)), 3);
        Assert.Equal(power.SpeedAt((2, 2, 2)), power.SpeedAt((3, 2, 3)), 3);
    }

    [Fact]
    public void ADisengagedClutchCutsItsRunInTwo()
    {
        Dictionary<(int X, int Y, int Z), PowerCell> Run(byte clutchState)
        {
            var cells = new Dictionary<(int X, int Y, int Z), PowerCell>();
            void Add(PowerCell c) => cells[c.Cell] = c;
            Add(Cell(0, 0, 0, Crank, AlongX));
            Add(Cell(1, 0, 0, Shaft, AlongX));
            Add(Cell(2, 0, 0, Clutch, clutchState));
            Add(Cell(3, 0, 0, Shaft, AlongX));
            return cells;
        }

        var engaged = Assert.Single(PowerNetworks.Build(Run(AlongX)));
        Assert.Contains(engaged.Cells, c => c.Cell == (3, 0, 0));
        var open = PowerNetworks.Build(Run((byte)(AlongX | PowerProfile.ClutchOpenBit)));
        Assert.DoesNotContain(open, n => n.Cells.Any(c => c.Cell == (0, 0, 0)) && n.Cells.Any(c => c.Cell == (3, 0, 0)));
    }
}
