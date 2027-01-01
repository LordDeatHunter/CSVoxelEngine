using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// The grappling hooks' sounds: the reel's loop at every hand whose rope is getting shorter, and a rope creaking now and
/// then while a body hangs on it taut. Read off this side's own hook and the ones the others show
/// (<see cref="GrappleLook"/>), so nothing is sent for it. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class GrappleSounds(World world, Random random)
{
    // A rope this close to its length carries whoever is on it
    private const float TautSlackBlocks = 0.25f;

    private sealed class Rope
    {
        public float Length;
        public float CreakIn;
    }

    private const int LocalId = -1;
    private readonly Dictionary<int, Rope> _ropes = [];

    /// <summary>A hook biting at <paramref name="anchor"/>: its claws, and under them the thunk of the block they bit.</summary>
    internal static void Bite(WorldSounds sounds, Vector3 anchor, ChunkManager chunks)
    {
        sounds.PlayAt(SfxLibrary.GrappleBiteGroup, anchor);
        sounds.PlayAt(GrappleRules.BiteSfx(anchor, chunks), anchor, volume: AudioConfig.GrappleBlockThunkVolume);
    }

    /// <summary>One frame of every rope this side shows.</summary>
    internal void Tick(float deltaTime)
    {
        Tick(LocalId, GrappleLook.Of(world.Camera.Grapple), world.Camera.Position, world.Camera.IsGrounded, deltaTime);
        foreach (var remote in world.Others.Players)
            Tick(remote.Id, remote.Grapple, remote.Eye, remote.IsGrounded, deltaTime);
        // A player who left with the hook out takes the rope along
        if (_ropes.Count > world.Others.Players.Count + 1) _ropes.Clear();
    }

    private void Tick(int id, GrappleLook look, Vector3 eye, bool grounded, float deltaTime)
    {
        if (look.State != GrappleState.Attached)
        {
            _ropes.Remove(id);
            return;
        }
        if (!_ropes.TryGetValue(id, out var rope))
            _ropes[id] = rope = new Rope { Length = look.RopeLength, CreakIn = NextCreak() };

        var hand = GrappleRules.Hand(eye);
        // Another player's rope shortens in the steps of the server's snapshots, which the loop's own grace bridges
        if (look.RopeLength < rope.Length)
            world.Sounds.Hold(SfxLibrary.GrappleReelGroup, hand, range: AudioConfig.ReelRangeBlocks);
        rope.Length = look.RopeLength;

        if (grounded || Vector3.Distance(hand, look.Point) < look.RopeLength - TautSlackBlocks) return;
        rope.CreakIn -= deltaTime;
        if (rope.CreakIn > 0f) return;
        rope.CreakIn = NextCreak();
        world.Sounds.PlayAt(SfxLibrary.RopeCreakGroup, look.Point);
    }

    private float NextCreak() =>
        float.Lerp(AudioConfig.RopeCreakMinSeconds, AudioConfig.RopeCreakMaxSeconds, random.NextSingle());
}
