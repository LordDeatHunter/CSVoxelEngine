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
/// runs down to still; a water wheel turns only while water touches it; and the speeds a server writes are what a client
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
        new((x, y, z), type.Id, type.Power!, PowerNetworks.AxisOf(state));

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
        var crusher = ContentRegistry.RequireBlock("crusher");
        var cells = new Dictionary<(int X, int Y, int Z), PowerCell>();
        void Add(PowerCell c) => cells[c.Cell] = c;
        // An upright crusher (placed on a floor) with a west-east shaft's end against its east side
        Add(Cell(0, 0, 0, crusher, Upright));
        Add(Cell(1, 0, 0, Shaft, AlongX));
        // A north-south shaft's end against its south side: the crusher links the two runs
        Add(Cell(0, 0, 1, Shaft, AlongZ));
        // A shaft lying across the crusher's north side (along X) shows no end to it: apart
        Add(Cell(0, 0, -1, Shaft, AlongX));
        // A second machine beside the first on a different axis: machines do not join each other across
        Add(Cell(-1, 0, 0, crusher, AlongZ));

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

    [Fact]
    public void AWaterWheelTurnsOnlyWhileWaterTouchesIt()
    {
        var (manager, chunk) = Area();
        chunk.SetBlockRaw(2, 3, 2, Wheel.Id, AlongX);
        chunk.SetBlockRaw(3, 3, 2, Shaft.Id, AlongX);
        var power = new PowerManager();
        power.Update(0.6f, manager, authoritative: true);
        Assert.Equal(0f, power.SpeedAt((3, 3, 2)));

        chunk.SetBlockRaw(2, 2, 2, ContentRegistry.RequireBlock("water").Id, FluidState.Source);
        power.Update(0.6f, manager, authoritative: true);
        Assert.Equal(Wheel.Power!.Output, power.SpeedAt((3, 3, 2)), 3);

        // Lava is a fluid, but no water
        chunk.SetBlockRaw(2, 2, 2, ContentRegistry.RequireBlock("lava").Id, FluidState.Source);
        power.Update(0.6f, manager, authoritative: true);
        Assert.Equal(0f, power.SpeedAt((3, 3, 2)));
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
    }
}
