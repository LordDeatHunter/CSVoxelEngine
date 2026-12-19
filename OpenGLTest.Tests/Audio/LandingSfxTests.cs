using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Audio;

/// <summary>
/// A body coming down from a height (<see cref="LandingSfx"/>): a hop is silent, a longer fall is louder up to the
/// clip's own level, the sound is the landed-on block's landing group, and a platform mob under the feet answers
/// with its own sound already under a hop and not with a block's.
/// </summary>
public sealed class LandingSfxTests
{
    public LandingSfxTests() => TestContent.EnsureLoaded();

    private static readonly IReadOnlyList<Mob> NoMobs = [];

    // A fall too short to be heard on a block, long enough to be felt by a platform mob
    private static float Hop => (AudioConfig.LandPlatformMinDropBlocks + AudioConfig.LandMinDropBlocks) / 2f;

    [Fact]
    public void AHopIsSilentAndALongerFallIsLouderUpToFull()
    {
        Assert.Equal(0f, LandingSfx.Volume(0f));
        Assert.Equal(0f, LandingSfx.Volume(Hop));
        Assert.Equal(0f, LandingSfx.Volume(float.NaN));

        var audible = LandingSfx.Volume(AudioConfig.LandMinDropBlocks);
        var mid = LandingSfx.Volume((AudioConfig.LandMinDropBlocks + AudioConfig.LandFullDropBlocks) / 2f);
        Assert.True(audible > 0f);
        Assert.True(mid > audible);
        Assert.Equal(1f, LandingSfx.Volume(AudioConfig.LandFullDropBlocks));
        Assert.Equal(1f, LandingSfx.Volume(AudioConfig.LandFullDropBlocks * 10f));
    }

    [Fact]
    public void ALandingSoundsAsTheBlockUnderTheFeet()
    {
        var (manager, center) = MeshTestWorld.WalledArea(Vector3.Zero);
        var planks = ContentRegistry.RequireBlock("oak_planks");
        var stone = ContentRegistry.RequireBlock("stone");
        center.SetBlockRaw(4, 0, 4, planks.Id, 0);
        center.SetBlockRaw(8, 0, 8, stone.Id, 0);
        var fall = AudioConfig.LandFullDropBlocks;

        Assert.True(LandingSfx.TryPick(manager, NoMobs, new Vector3(4.5f, 1f, 4.5f), 0.3f, fall, out var onPlanks, out var volume));
        Assert.Equal(planks.LandSfx, onPlanks);
        Assert.Equal(1f, volume);
        Assert.True(LandingSfx.TryPick(manager, NoMobs, new Vector3(8.5f, 1f, 8.5f), 0.3f, fall, out var onStone, out _));
        Assert.Equal(stone.LandSfx, onStone);
        Assert.NotEqual(onPlanks, onStone);

        // A hop onto the same block, and a fall with nothing under the feet, make no sound
        Assert.False(LandingSfx.TryPick(manager, NoMobs, new Vector3(4.5f, 1f, 4.5f), 0.3f, Hop, out _, out _));
        Assert.False(LandingSfx.TryPick(manager, NoMobs, new Vector3(12.5f, 6f, 12.5f), 0.3f, fall, out _, out _));
    }

    [Fact]
    public void AServerQueuesALandingAtTheFeetAsLoudAsTheFallAndTheLocalPlayersOwnIsNeverQueued()
    {
        var (manager, center) = MeshTestWorld.WalledArea(Vector3.Zero);
        var stone = ContentRegistry.RequireBlock("stone");
        center.SetBlockRaw(8, 0, 8, stone.Id, 0);
        var feet = new Vector3(8.5f, 1f, 8.5f);
        var sounds = new WorldSounds(null, serverMode: true);

        LandingSfx.Sound(sounds, manager, NoMobs, feet, 0.3f, AudioConfig.LandMinDropBlocks, exceptPlayerId: 5);
        LandingSfx.Sound(sounds, manager, NoMobs, feet, 0.3f, AudioConfig.LandFullDropBlocks, exceptPlayerId: 5);
        LandingSfx.Sound(sounds, manager, NoMobs, feet, 0.3f, AudioConfig.LandFullDropBlocks, own: true);

        Assert.Equal(2, sounds.Pending.Count);
        Assert.All(sounds.Pending, sound => Assert.Equal((stone.LandSfx, feet, 5), (sound.Group, sound.Position, sound.ExceptPlayerId)));
        Assert.True(sounds.Pending[0].Volume < sounds.Pending[1].Volume);
    }

    [Fact]
    public void APlatformMobUnderTheFeetAnswersWithItsOwnSoundAlreadyUnderAHop()
    {
        var (manager, center) = MeshTestWorld.WalledArea(Vector3.Zero);
        center.SetBlockRaw(8, 0, 8, ContentRegistry.RequireBlock("stone").Id, 0);
        var type = EntityRegistry.Require(SkyJellyfish.EntityName);
        Assert.NotNull(type.LandedOnSfx);
        var jelly = new SkyJellyfish(type, new Vector3(8.5f, 1f, 8.5f), spawnIn: false);
        var feet = new Vector3(jelly.Position.X, MobPlatforms.TopOf(jelly), jelly.Position.Z);

        Assert.True(LandingSfx.TryPick(manager, [jelly], feet, 0.3f, Hop, out var group, out var hop));
        Assert.Equal(type.LandedOnSfx, group);
        Assert.True(LandingSfx.TryPick(manager, [jelly], feet, 0.3f, AudioConfig.LandFullDropBlocks, out _, out var fall));
        Assert.True(hop > 0f && fall >= hop);

        // Standing on it without having fallen at all squishes nothing
        Assert.False(LandingSfx.TryPick(manager, [jelly], feet, 0.3f, 0f, out _, out _));
    }
}
