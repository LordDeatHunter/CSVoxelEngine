using System.IO;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Player.Scenes;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>A scene's shots reach the client that shows them as they were sent, and shots no camera could show are refused.</summary>
public sealed class SceneNetCodecTests
{
    private static readonly SceneShot Shot = new(new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f), new Vector3(7f, 8f, 9f), 55f, 3.5f);

    private static SceneShot[] Sent(params SceneShot[] shots)
    {
        using var writer = new PacketWriter(NetMessage.Scene);
        SceneNetCodec.Write(writer, shots);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.Scene, reader.Message);
        return SceneNetCodec.Read(reader);
    }

    [Fact]
    public void Shots_and_the_end_of_a_scene_come_back_as_they_were_sent()
    {
        SceneShot[] shots = [Shot, Shot with { Seconds = 1f, LookTo = new Vector3(-20f, 90f, 0.5f) }];
        Assert.Equal(shots, Sent(shots));
        Assert.Empty(Sent());
    }

    [Fact]
    public void Shots_no_camera_could_show_are_refused()
    {
        foreach (var bad in new[]
                 {
                     Shot with { Seconds = 0f }, Shot with { Seconds = float.NaN }, Shot with { Seconds = 1e6f },
                     Shot with { Fov = 0f }, Shot with { Fov = 180f }, Shot with { From = new Vector3(float.NaN) },
                     Shot with { LookTo = new Vector3(float.PositiveInfinity) },
                 })
            Assert.Throws<InvalidDataException>(() => Sent(bad));
        var many = new SceneShot[SceneNetCodec.MaxShots + 1];
        System.Array.Fill(many, Shot);
        Assert.Throws<InvalidDataException>(() => Sent(many));
    }
}
