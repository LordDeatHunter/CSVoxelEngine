using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Logistics;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Logistics;

/// <summary>Item pipes into stations (plans/TODO.md P-20).</summary>
public sealed class StationPortTests
{
    public StationPortTests() => TestContent.EnsureLoaded();
    private const int West = 2;
    private const int East = 3;

    [Fact]
    public void ASidesPortRidesTheSnapshotTheSaveAndTheIntent()
    {
        var roles = new SideRoles(SideRoles.PipeDefault);
        roles.Set((1, 2, 3), East, SideRole.Input, 2);
        using (var writer = new PacketWriter(NetMessage.StationState))
        {
            roles.WriteNet(writer);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.StationState, reader.Message);
            var mirror = new SideRoles(SideRoles.PipeDefault);
            mirror.ReadNet(reader);
            Assert.Equal((SideRole.Input, 2), (mirror.RoleOf((1, 2, 3), East), mirror.PortOf((1, 2, 3), East)));
            Assert.Equal(SideRoles.AutoPort, mirror.PortOf((1, 2, 3), West));
        }

        var restored = new SideRoles(SideRoles.PipeDefault);
        Assert.Equal(0, restored.Restore(roles.Capture()));
        Assert.Equal(2, restored.PortOf((1, 2, 3), East));

        var intent = WorldIntent.SideConfig(Vector3.Zero, Vector3.UnitX, new Vector3(1, 2, 3), East, SideRole.Input,
            connected: true, port: 2);
        using (var writer = new PacketWriter(NetMessage.WorldIntent))
        {
            WorldIntentCodec.Write(writer, 3, intent);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.WorldIntent, reader.Message);
            Assert.Equal(2, WorldIntentCodec.Read(reader, out _).SidePort);
        }
    }
}
