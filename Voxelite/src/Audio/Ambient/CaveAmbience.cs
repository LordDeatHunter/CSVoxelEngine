using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Sky;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// What a cave sounds like by itself: a faint wind through the deep passages, and now and then a drop falling from a real
/// ceiling to the floor under it somewhere near the listener. Both come in with depth where no sky light reaches; hell has
/// neither, and the dry caves (magma, desert) no drops. Each side makes its own round its own eye, so nothing is sent.
/// Main thread only.
/// </summary>
internal sealed class CaveAmbience(Random random) : IDisposable
{
    private readonly AmbientLoop _wind = new(AudioConfig.CaveWindLoopPath, AudioConfig.CaveWindCutoffHz, AudioConfig.CaveWindEaseRate);
    private float _dripIn = AudioConfig.CaveDripMaxSeconds;

    /// <summary>How much of a cave the eye is in, 0..1: by its depth below the top of its column, and only in the dark.</summary>
    internal static float Share(float depthBelowGround, float skyLight, float eyeY) =>
        MathUtils.SmoothStep(AudioConfig.CaveMinDepthBlocks, AudioConfig.CaveFullDepthBlocks, depthBelowGround)
        * (1f - MathUtils.Clamp01(skyLight / AudioConfig.CaveMaxSkyLight)) * (1f - LayerClimate.HellTarget(eyeY));

    /// <summary>One frame at <paramref name="world"/>'s eye, <paramref name="share"/> of it in a cave (<see cref="Share"/>).</summary>
    internal void Update(World world, float share, float underwater, float musicDuck, float deltaTime)
    {
        var open = share * (1f - MathUtils.Clamp01(underwater));
        _wind.Update(open, AudioConfig.CaveWindCutoffHz, AudioConfig.CaveWindVolume * musicDuck, deltaTime);
        if (open < AudioConfig.CaveDripMinShare || world.LocalPlayer.EyeCaveBiome is CaveBiome.MagmaDeep or CaveBiome.DesertEcho) return;
        _dripIn -= deltaTime;
        if (_dripIn > 0f) return;
        _dripIn = MathUtils.Lerp(AudioConfig.CaveDripMinSeconds, AudioConfig.CaveDripMaxSeconds, random.NextSingle());
        if (FindFloor(world.GetChunkManager(), world.Camera.Position) is not { } at) return;
        world.Sounds.PlayAt(SfxLibrary.CaveDripGroup, at, volume: MathUtils.Lerp(AudioConfig.CaveDripMinVolume, 1f, random.NextSingle()) * open,
            pitch: MathUtils.Lerp(0.85f, 1.15f, random.NextSingle()), range: AudioConfig.CaveDripRangeBlocks);
    }

    /// <summary>Eases the wind out where there is no world to hear.</summary>
    internal void Silence(float deltaTime) =>
        _wind.Update(0f, AudioConfig.CaveWindCutoffHz, AudioConfig.CaveWindVolume, deltaTime);

    // The floor under a ceiling a few blocks away, or null when the few places tried have none: no drop this time
    private Vector3? FindFloor(ChunkManager chunks, Vector3 eye)
    {
        for (var tries = 0; tries < AudioConfig.CaveDripTries; tries++)
        {
            var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            var away = MathUtils.Lerp(2f, AudioConfig.CaveDripReachBlocks, random.NextSingle());
            var x = MathUtils.FloorToInt(eye.X + cos * away);
            var y = MathUtils.FloorToInt(eye.Y);
            var z = MathUtils.FloorToInt(eye.Z + sin * away);
            if (IsAir(chunks, x, y, z) && Reach(chunks, x, y, z, 1) != null && Reach(chunks, x, y, z, -1) is { } floor)
                return new Vector3(x + 0.5f, floor + 1f, z + 0.5f);
        }
        return null;
    }

    // The y of the first cell that is no air above or below, within reach
    private static int? Reach(ChunkManager chunks, int x, int y, int z, int step)
    {
        for (var i = 1; i <= AudioConfig.CaveDripRoomBlocks; i++)
            if (!IsAir(chunks, x, y + i * step, z)) return y + i * step;
        return null;
    }

    private static bool IsAir(ChunkManager chunks, int x, int y, int z) => chunks.GetBlockGlobal(x, y, z) == BlockType.Air;

    public void Dispose() => _wind.Dispose();
}
