using System.Numerics;
using VoxelEngine.Audio;
using Xunit;

namespace VoxelEngine.Tests.Audio;

/// <summary>Where a world's sounds go (<see cref="WorldSounds"/>).</summary>
public sealed class WorldSoundsTests
{
    public WorldSoundsTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AServerQueuesPositionalSoundsWithTheirExceptedPlayer()
    {
        var sounds = new WorldSounds(null, serverMode: true);
        var at = new Vector3(3f, 64f, -7f);
        sounds.PlayAt(SfxLibrary.SlimeJumpGroup, at);
        sounds.PlayAt(SfxLibrary.StoneGroup, at, exceptPlayerId: 4);
        sounds.Play(SfxLibrary.SwooshGroup);

        Assert.Equal([new SoundEvent(SfxLibrary.SlimeJumpGroup, at), new SoundEvent(SfxLibrary.StoneGroup, at, 4)],
            sounds.Pending);

        sounds.ClearPending();
        Assert.Empty(sounds.Pending);
    }

    [Fact]
    public void AServerHoldsAtMostOneBroadcastOfSounds()
    {
        var sounds = new WorldSounds(null, serverMode: true);
        for (var i = 0; i < NetworkConfig.NetSoundEventsPerBroadcast * 2; i++)
            sounds.PlayAt(SfxLibrary.SlimeJumpGroup, Vector3.Zero);
        Assert.Equal(NetworkConfig.NetSoundEventsPerBroadcast, sounds.Pending.Count);
    }
}
