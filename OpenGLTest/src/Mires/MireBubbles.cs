using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Mires;

/// <summary>
/// The slow bubbles on a mire that has them (<see cref="MireProfile.Bubble"/>: tar): a few random columns near the eye are
/// looked at each second, and where one's top is open mire a bubble swells there and pops, softly heard. Cosmetic, each
/// client for itself and never on a server.
/// </summary>
internal sealed class MireBubbles(ChunkManager chunks, WorldSounds sounds, SpriteParticleSystem sprites)
{
    private float _owed;

    public void Update(float deltaTime, Vector3 eye)
    {
        _owed = MathF.Min(_owed + deltaTime * MireConfig.BubbleLooksPerSecond, MireConfig.BubbleLooksPerSecond * 0.25f);
        for (; _owed >= 1f; _owed--)
        {
            var x = eye.X + (Random.Shared.NextSingle() * 2f - 1f) * MireConfig.BubbleRange;
            var z = eye.Z + (Random.Shared.NextSingle() * 2f - 1f) * MireConfig.BubbleRange;
            TryAt(x, MathUtils.FloorToInt(eye.Y), z);
        }
    }

    // The first solid cell down from the eye, when it is a mire that bubbles
    private void TryAt(float x, int eyeY, float z)
    {
        int cellX = MathUtils.FloorToInt(x), cellZ = MathUtils.FloorToInt(z);
        for (var y = eyeY; y > eyeY - MireConfig.BubbleDepth; y--)
        {
            var id = chunks.GetBlockGlobal(cellX, y, cellZ);
            if (id == BlockType.Air) continue;
            if (BlockType.MireOf(id) is not { Bubble: { } bubble } mire) return;
            var at = new Vector3(x, y + 1.06f, z);
            sprites.Throw(bubble, at, Vector3.Zero, size: MathUtils.Lerp(0.7f, 1.3f, Random.Shared.NextSingle()));
            sounds.PlayAt(mire.Sound, at, volume: MireConfig.BubbleVolume, pitch: MireConfig.BubblePitch);
            return;
        }
    }
}
