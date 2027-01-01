using System.Collections.Generic;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>The power networks (plans/TODO.md P-19).</summary>
public sealed class PowerTests
{
    public PowerTests() => TestContent.EnsureLoaded();

    private static BlockType Shaft => ContentRegistry.RequireBlock("shaft");
    private static BlockType Crank => ContentRegistry.RequireBlock("hand_crank");

    // Lying west-east (a facing of west), north-south (north) or upright
    private const byte AlongX = 2;
    private const byte AlongZ = 0;

    private static PowerCell Cell(int x, int y, int z, BlockType type, byte state) =>
        new((x, y, z), type.Id, type.Power!, PowerNetworks.AxisOf(state), state);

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

    private static BlockType Machine => ContentRegistry.RequireBlock("ore_washer");
    private static BlockType Gearbox => ContentRegistry.RequireBlock("gearbox");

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
}
