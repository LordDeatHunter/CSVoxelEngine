using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Particles;
using VoxelEngine.Player;

namespace VoxelEngine.Audio;

/// <summary>
/// The sound of a body coming down from a height, GL-free: silent under <see cref="AudioConfig.LandMinDropBlocks"/>
/// (a hop, a step down), then louder the farther it fell, up to full at <see cref="AudioConfig.LandFullDropBlocks"/>
/// (<see cref="Volume"/>). Which sound is the thing landed on: a platform mob's <see cref="EntityType.LandedOnSfx"/>
/// (a sky jellyfish's bell squishes, already under a hop: <see cref="PlatformVolume"/>), else the
/// <see cref="BlockType.LandSfx"/> of the block under the feet. The local player's own landing plays centered; a
/// server queues a player's for the others near and a mob's for everyone near (<see cref="Sound"/>).
/// </summary>
public static class LandingSfx
{
    /// <summary>How loud a landing on a block after a fall of <paramref name="dropBlocks"/> is, 0 (silent) to 1.</summary>
    public static float Volume(float dropBlocks)
    {
        if (!(dropBlocks >= AudioConfig.LandMinDropBlocks)) return 0f;
        var t = (dropBlocks - AudioConfig.LandMinDropBlocks) / (AudioConfig.LandFullDropBlocks - AudioConfig.LandMinDropBlocks);
        return MathUtils.Lerp(AudioConfig.LandMinVolume, 1f, t);
    }

    /// <summary>How loud a landing on a platform mob is: heard from <see cref="AudioConfig.LandPlatformMinDropBlocks"/>
    /// up and never under <see cref="AudioConfig.LandPlatformMinVolume"/>, growing with the fall like any landing.</summary>
    public static float PlatformVolume(float dropBlocks) =>
        dropBlocks >= AudioConfig.LandPlatformMinDropBlocks
            ? System.MathF.Max(AudioConfig.LandPlatformMinVolume, Volume(dropBlocks))
            : 0f;

    /// <summary>
    /// A body <paramref name="halfWidth"/> wide to each side landed with its feet at <paramref name="feet"/> after a
    /// fall of <paramref name="dropBlocks"/>: sounds what it landed on (one of <paramref name="mobs"/>' platforms, else
    /// the block under it). <paramref name="own"/> is the local player's landing, played centered; any other plays at
    /// the feet, leaving out the player <paramref name="exceptPlayerId"/> whose own client already played it.
    /// </summary>
    public static void Sound(WorldSounds sounds, ChunkManager chunks, IReadOnlyList<Mob> mobs, Vector3 feet,
        float halfWidth, float dropBlocks, bool own = false, int exceptPlayerId = 0)
    {
        if (!TryPick(chunks, mobs, feet, halfWidth, dropBlocks, out var group, out var volume)) return;
        if (own) sounds.Play(group, volume);
        else sounds.PlayAt(group, feet, exceptPlayerId, volume);
    }

    /// <summary>The group and volume of that landing; false when it makes no sound (too short a fall, nothing under
    /// the feet, a silent platform).</summary>
    public static bool TryPick(ChunkManager chunks, IReadOnlyList<Mob> mobs, Vector3 feet, float halfWidth,
        float dropBlocks, out string group, out float volume)
    {
        group = "";
        if (MobPlatforms.Under(mobs, feet with { Y = feet.Y + Camera.EyeHeight }) is { } platform)
        {
            volume = PlatformVolume(dropBlocks);
            if (platform.Type.LandedOnSfx is not { } squish || volume <= 0f) return false;
            group = squish;
            return true;
        }

        volume = Volume(dropBlocks);
        if (volume <= 0f || !GroundDust.TryFindSurface(chunks, feet, halfWidth, out _, out var blockId)
                         || BlockType.LandSfxOf(blockId) is not { } land)
            return false;
        group = land;
        return true;
    }
}
