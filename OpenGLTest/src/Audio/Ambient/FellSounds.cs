using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// A felled tree heard until it lies: the trunk giving way as it starts to tip, then its groan and the rush of its crown for
/// as long as it falls, faster and louder with its speed and eased out under the landing's crash
/// (<see cref="PlayCrash"/>), and a crack where a piece snaps off. All of it deeper and louder the more wood
/// fell. Every side runs the same fall (<see cref="TopplingTree"/>), so nothing is sent. Never built on a headless server.
/// Main thread only.
/// </summary>
internal sealed class FellSounds(World world)
{
    private sealed class Fell(float size)
    {
        public readonly float Size = size;
        public float BreakIn;
        public bool Seen;
        public bool Landed;
    }

    private readonly Dictionary<TopplingTree, Fell> _fells = [];
    private readonly List<TopplingTree> _gone = [];

    /// <summary>How big the sound of <paramref name="wood"/> falling cells is, 0 for a cut limb to 1 for a giant. By the
    /// logarithm: the ear tells ten cells from a hundred as well as a hundred from a thousand.</summary>
    internal static float SizeOf(int wood) => MathUtils.Clamp01(
        MathF.Log(Math.Max(wood, 1) / AudioConfig.FellSmallWoodCells) / MathF.Log(AudioConfig.FellGiantWoodCells / AudioConfig.FellSmallWoodCells));

    /// <summary>A fell of <paramref name="wood"/> cells hitting the ground at <paramref name="at"/>. Only a tree that
    /// <paramref name="stood"/> on its stump shakes the ground, a giant far more than a sapling; a cut limb just clatters.</summary>
    internal static void PlayCrash(WorldSounds sounds, Vector3 at, int wood, bool stood)
    {
        var size = SizeOf(wood);
        Play(sounds, SfxLibrary.TreeCrashGroup, at, size);
        if (stood) sounds.PlayAt(SfxLibrary.TreeBoomGroup, at, volume: size, pitch: PitchOf(size), range: RangeOf(size));
    }

    /// <summary>Plays <paramref name="group"/> as a tree of <paramref name="size"/> (<see cref="SizeOf"/>) sounds.</summary>
    private static void Play(WorldSounds sounds, string group, Vector3 at, float size) => sounds.PlayAt(group, at,
        volume: MathUtils.Lerp(AudioConfig.FellSmallVolume, 1f, size), pitch: PitchOf(size), range: RangeOf(size));

    /// <summary>One frame of every falling tree.</summary>
    internal void Tick(float deltaTime)
    {
        foreach (var fell in _fells.Values) fell.Seen = false;
        foreach (var tree in world.Toppling)
        {
            if (!_fells.TryGetValue(tree, out var fell))
            {
                // The standing tree is still drawn: the trunk gives way when the falling one shows
                if (!tree.IsMeshReady) continue;
                _fells[tree] = fell = new Fell(SizeOf(tree.WoodCells));
                if (!tree.HasLanded) Play(world.Sounds, SfxLibrary.TreeGiveGroup, tree.Parts[0].Body.Center, fell.Size);
            }
            fell.Seen = true;
            fell.BreakIn -= deltaTime;
            if (!tree.HasLanded) HoldFall(tree.Parts[0].Body, fell.Size);
            else if (!fell.Landed)
            {
                // The crash is full of breaking wood itself
                fell.Landed = true;
                fell.BreakIn = AudioConfig.TreeBreakAfterCrashSeconds;
            }
            if (fell.BreakIn > 0f || !tree.TryTakeBreak(out var at, out var wood)) continue;
            // Never evenly spaced: cracks in step are a rattle
            fell.BreakIn = MathUtils.Lerp(AudioConfig.TreeBreakMinGapSeconds, AudioConfig.TreeBreakMaxGapSeconds, Random.Shared.NextSingle());
            // A twig off a giant is still a twig
            Play(world.Sounds, SfxLibrary.TreeBreakGroup, at, MathF.Min(fell.Size, SizeOf(wood * AudioConfig.TreeBreakWoodWeight)));
        }

        _gone.Clear();
        foreach (var (tree, fell) in _fells)
            if (!fell.Seen) _gone.Add(tree);
        foreach (var tree in _gone) _fells.Remove(tree);
    }

    private void HoldFall(FellBody body, float size)
    {
        var speed = MathUtils.Clamp01(body.VelocityAt(body.Center).Length() / AudioConfig.TreeRushFullSpeed);
        var loud = MathUtils.Lerp(AudioConfig.FellSmallVolume, 1f, size);
        // Only a trunk still on its stump has a hinge to groan; a cut limb just drops
        if (body.Hinged)
            world.Sounds.Hold(SfxLibrary.TreeFallGroup, body.Center, loud, RangeOf(size),
                PitchOf(size) * MathUtils.Lerp(AudioConfig.TreeGroanSlowPitch, AudioConfig.TreeGroanFastPitch, speed));
        world.Sounds.Hold(SfxLibrary.TreeRushGroup, body.Center, loud * speed, RangeOf(size), PitchOf(size));
    }

    private static float PitchOf(float size) => MathUtils.Lerp(AudioConfig.FellSmallPitch, AudioConfig.FellGiantPitch, size);

    private static float RangeOf(float size) => MathUtils.Lerp(AudioConfig.FellSmallRangeBlocks, AudioConfig.FellGiantRangeBlocks, size);
}
