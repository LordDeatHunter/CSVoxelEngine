using System;
using System.IO;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>What a client is told of a Lost Garden's gates and scenes comes back as it was sent, and a frame no garden could
/// send is refused.</summary>
public sealed class GardenNetCodecTests
{
    private static readonly (int, int, int) Garden = (-3, 12, 1);

    private static T Sent<T>(NetMessage message, Action<PacketWriter> write, Func<PacketReader, T> read)
    {
        using var writer = new PacketWriter(message);
        write(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(message, reader.Message);
        return read(reader);
    }

    [Fact]
    public void Every_show_and_scene_comes_back_as_it_was_sent()
    {
        foreach (var kind in Enum.GetValues<GardenShowKind>())
        {
            var show = new GardenShow(kind, Garden, 7, 3);
            Assert.Equal(show, Sent(NetMessage.GardenShow, w => GardenNetCodec.WriteShow(w, show), GardenNetCodec.ReadShow));
        }
        for (var floor = 1; floor <= GardenLayout.UpperFloors; floor++)
        {
            var on = floor;
            Assert.Equal((Garden, on, true),
                Sent(NetMessage.GardenScene, w => GardenNetCodec.WriteScene(w, Garden, on, true), GardenNetCodec.ReadScene));
        }
    }

    [Fact]
    public void An_unknown_show_a_negative_index_and_a_floor_without_a_symbol_gate_are_refused()
    {
        var unknown = Enum.GetValues<GardenShowKind>()[^1] + 1;
        foreach (var show in new[] { new GardenShow(unknown, Garden, 0), new GardenShow(GardenShowKind.GateRattle, Garden, -1) })
            Assert.Throws<InvalidDataException>(() =>
                Sent(NetMessage.GardenShow, w => GardenNetCodec.WriteShow(w, show), GardenNetCodec.ReadShow));
        foreach (var floor in new[] { 0, GardenLayout.UpperFloors + 1 })
            Assert.Throws<InvalidDataException>(() =>
                Sent(NetMessage.GardenScene, w => GardenNetCodec.WriteScene(w, Garden, floor, true), GardenNetCodec.ReadScene));
    }
}
