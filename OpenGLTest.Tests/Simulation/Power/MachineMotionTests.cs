using System;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>
/// Where a machine's working parts are shown in their cycle (<see cref="MachineMotion"/>): a still machine holds its
/// place, a working one keeps the machine's own pace and closes in on the real cycle without ever running backward or
/// jumping, one that lost its work runs its stroke out and rests, and a client's mirror carries the server's stroke on
/// between snapshots so both show the same stroke.
/// </summary>
public sealed class MachineMotionTests
{
    public MachineMotionTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    // How far a is ahead of b round the cycle, -0.5..0.5
    private static float Ahead(float a, float b)
    {
        var d = a - b;
        return d - MathF.Round(d);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.9f)]
    public void AStillMachineHoldsItsPlace(float? real)
    {
        Assert.Equal(0.4f, MachineMotion.Step(0.4f, 0f, real, Dt));
    }

    [Theory]
    [InlineData(0.1f, 0.6f)]
    [InlineData(0.6f, 0.1f)]
    [InlineData(0.95f, 0.05f)]
    [InlineData(0.3f, 0.31f)]
    public void AWorkingMachineClosesInOnTheRealCycleWithoutJumpingOrRunningBackward(float shown, float real)
    {
        const float rate = 0.8f;
        var nominal = rate * Dt;
        var gap = MathF.Abs(Ahead(real, shown));
        for (var i = 0; i < 600; i++)
        {
            real = (real + nominal) % 1f;
            var next = MachineMotion.Step(shown, rate, real, Dt);
            var moved = Ahead(next, shown);
            Assert.True(moved > 0f, $"ran backward by {moved}");
            Assert.True(moved < nominal * 4f, $"jumped by {moved}");
            shown = next;
            var now = MathF.Abs(Ahead(real, shown));
            Assert.True(now <= gap + 1e-5f, "drifted away from the real cycle");
            gap = now;
        }
        Assert.True(gap < 1e-3f, $"still {gap} of a cycle off after ten seconds");
    }

    [Fact]
    public void AMachineInStepKeepsItsOwnPace()
    {
        const float rate = 0.5f;
        var next = MachineMotion.Step(0.25f, rate, 0.25f + rate * Dt, Dt);
        Assert.Equal(0.25f + rate * Dt, next, 5);
    }

    [Fact]
    public void AMachineThatLostItsWorkRunsItsStrokeOutAndRests()
    {
        var shown = 0.5f;
        var last = shown;
        var rested = false;
        for (var i = 0; i < 600; i++)
        {
            shown = MachineMotion.Step(shown, 1f, null, Dt);
            if (rested)
            {
                Assert.Equal(0f, shown);
                continue;
            }
            rested = shown == 0f;
            if (!rested) Assert.True(shown > last, "the stroke under way ran backward");
            last = shown;
        }
        Assert.True(rested, "the stroke never ran out");
    }

    [Fact]
    public void AStrokeBarelyBegunIsLetBackDownInsteadOfPlayedOut()
    {
        var shown = MachineMotion.BarelyBegun * 0.5f;
        for (var i = 0; i < 60; i++)
        {
            var next = MachineMotion.Step(shown, 1f, null, Dt);
            Assert.True(next <= shown);
            shown = next;
        }
        Assert.Equal(0f, shown);
    }

    private const byte AlongX = 2;
    private static readonly (int X, int Y, int Z) MachineCell = (4, 2, 2);

    // A machine on the end of a west-east shaft, driven by a row of hand cranks behind it: as many as its draw needs
    private static ChunkManager Powered(string machine)
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        var crank = ContentRegistry.RequireBlock("hand_crank");
        var cranks = (int)MathF.Ceiling(ContentRegistry.RequireBlock(machine).Power!.Draw / crank.Power!.Capacity);
        for (var i = 0; i < cranks; i++) chunk.SetBlockRaw(2 - i, 2, 2, crank.Id, AlongX);
        chunk.SetBlockRaw(3, 2, 2, ContentRegistry.RequireBlock("shaft").Id, AlongX);
        chunk.SetBlockRaw(4, 2, 2, ContentRegistry.RequireBlock(machine).Id, AlongX);
        return manager;
    }

    private static ChunkManager PoweredBellows() => Powered("mechanical_bellows");

    private static void TurnCranks(PowerManager power, ChunkManager manager)
    {
        for (var x = 2; power.Crank(manager, (x, 2, 2)); x--) { }
    }

    private static bool NoPump((int X, int Y, int Z) cell, float fall) => false;

    [Fact]
    public void AStrokingMachinesPartsFollowItsStrokeAndHoldTheirPlaceWhileItsNetworkStandsStill()
    {
        var manager = PoweredBellows();
        var profile = ContentRegistry.RequireBlock("mechanical_bellows").Power!;
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        void Run(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                power.Update(Dt, manager, authoritative: true);
                machines.Update(Dt, manager, power, drops, new ChestManager(), new PipeManager(), NoPump);
            }
        }

        Run(60);
        Assert.Equal(0f, machines.Motion.CycleAt(MachineCell));

        Assert.True(power.Crank(manager, (2, 2, 2)));
        Run(20);
        var shown = machines.Motion.CycleAt(MachineCell);
        Assert.True(shown > 0f, "the bellows never moved");
        Assert.True(MathF.Abs(Ahead(shown, machines.WorkCycle(MachineCell, profile, manager)!.Value)) < 0.02f,
            "the shown stroke is not the real one");

        // The spin runs down mid-stroke: the bag stays where it stopped
        var sw = 0;
        while (power.SpeedAt(MachineCell) > 0f && sw++ < 6000) Run(1);
        Assert.Equal(0f, power.SpeedAt(MachineCell));
        var stopped = machines.Motion.CycleAt(MachineCell);
        Run(120);
        Assert.Equal(stopped, machines.Motion.CycleAt(MachineCell));
    }

    [Fact]
    public void AClientsMirrorCarriesTheServersStrokeOnBetweenSnapshots()
    {
        var manager = PoweredBellows();
        var profile = ContentRegistry.RequireBlock("mechanical_bellows").Power!;
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var mirrorPower = new PowerManager();
        var mirror = new MachineManager();
        void Snapshot()
        {
            using var writer = new PacketWriter(NetMessage.StationState);
            power.WriteNet(writer);
            machines.WriteNet(writer);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirrorPower.ReadNet(reader);
            mirror.ReadNet(reader);
        }

        Assert.True(power.Crank(manager, (2, 2, 2)));
        for (var i = 0; i < 30; i++)
        {
            power.Update(Dt, manager, authoritative: true);
            machines.Update(Dt, manager, power, drops, new ChestManager(), new PipeManager(), NoPump);
        }
        Snapshot();
        mirrorPower.Update(Dt, manager, authoritative: false);
        var real = machines.WorkCycle(MachineCell, profile, manager);
        Assert.NotNull(real);
        Assert.Equal(real.Value, mirror.WorkCycle(MachineCell, profile, manager)!.Value, 4);

        // No snapshot for a while: the mirror runs on at the network's speed, as the server does
        for (var i = 0; i < 12; i++)
        {
            power.Update(Dt, manager, authoritative: true);
            machines.Update(Dt, manager, power, drops, new ChestManager(), new PipeManager(), NoPump);
            mirrorPower.Update(Dt, manager, authoritative: false);
            mirror.UpdateMirror(Dt, manager, mirrorPower);
        }
        var ahead = Ahead(mirror.WorkCycle(MachineCell, profile, manager)!.Value,
            machines.WorkCycle(MachineCell, profile, manager)!.Value);
        Assert.True(MathF.Abs(ahead) < 0.02f, $"the mirror is {ahead} of a stroke off the server");
        Assert.True(mirror.Motion.CycleAt(MachineCell) > 0f, "the mirror's bellows never moved");
    }

    [Fact]
    public void ATripHammersHelveWorksOnlyWhileTheStationUnderItHasSomethingToHit()
    {
        var manager = Powered("trip_hammer");
        var profile = ContentRegistry.RequireBlock("trip_hammer").Power!;
        Assert.Equal(MachineKind.Hammer, profile.Machine);
        var hasWork = false;
        var power = new PowerManager();
        var machines = new MachineManager(strike: (_, _) => { }, hammerHasWork: _ => hasWork);
        var drops = new DropManager();
        void Run(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                if (i % 10 == 0) TurnCranks(power, manager);
                power.Update(Dt, manager, authoritative: true);
                machines.Update(Dt, manager, power, drops, new ChestManager(), new PipeManager(), NoPump);
            }
        }

        // The network turns, but there is nothing on the station: the helve rests
        Run(60);
        Assert.True(power.SpeedAt(MachineCell) > 0f, "the hammer's network never turned");
        Assert.Null(machines.WorkCycle(MachineCell, profile, manager));
        Assert.Equal(0f, machines.Motion.CycleAt(MachineCell));

        hasWork = true;
        Run(40);
        Assert.NotNull(machines.WorkCycle(MachineCell, profile, manager));
        Assert.True(machines.Motion.CycleAt(MachineCell) > 0f, "the helve never lifted");
    }
}
