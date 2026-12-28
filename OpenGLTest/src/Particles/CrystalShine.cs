using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles;

/// <summary>
/// The sparkles off the crystals near the eye: every so often one twinkles at a tip or an edge of the spikes a face grew
/// (<see cref="Chunk.SpikeFaces"/>, only open faces), tinted by the block's <see cref="BlockType.Shine"/>. Cosmetic: each
/// client makes its own, a server none. Main thread only.
/// </summary>
internal sealed class CrystalShine(ChunkManager chunkManager, SpriteParticleSystem sprites)
{
    private const string Kind = "crystal_sparkle";

    private readonly List<(Chunk Chunk, uint Face)> _faces = [];
    private readonly List<(float Distance, Chunk Chunk, uint Face)> _found = [];
    private float _sinceGather = ParticleConfig.ShineGatherSeconds;
    private float _debt;

    internal void Update(float deltaTime, Vector3 eye, Vector3 view)
    {
        _sinceGather += deltaTime;
        if (_sinceGather >= ParticleConfig.ShineGatherSeconds)
            Gather(eye, view);

        _debt += deltaTime * MathF.Min(ParticleConfig.ShineMaxPerSecond, ParticleConfig.ShinePerFacePerSecond * _faces.Count);
        // One at a time: a long frame does not let them all off at once
        if (_debt < 1f) return;
        _debt = MathF.Min(_debt - 1f, 1f);
        for (var attempt = 0; attempt < ParticleConfig.ShineTries; attempt++)
            if (TrySparkle(eye, view))
                return;
    }

    // The nearest faces in front of the camera, so a cave full of crystals does not spend its sparkles far off or behind
    private void Gather(Vector3 eye, Vector3 view)
    {
        _sinceGather = 0f;
        _faces.Clear();
        _found.Clear();
        const float radius = ParticleConfig.ShineRadius;
        foreach (var chunk in chunkManager.EmitterChunks)
        {
            if (chunk.SpikeFaces is not { } faces) continue;
            var origin = chunk.Position * Chunk.Size;
            var nearest = Vector3.Clamp(eye, origin, origin + new Vector3(Chunk.Size));
            if (Vector3.DistanceSquared(nearest, eye) > radius * radius) continue;
            foreach (var face in faces)
            {
                var toCell = origin + Chunk.LocalOfIdx(SpikeFace.IdxOf(face)) + new Vector3(0.5f) - eye;
                var distance = toCell.Length();
                // A cell at the eye's elbow counts wherever its middle is
                if (distance <= radius && Vector3.Dot(toCell, view) >= distance * ParticleConfig.ShineViewCos - 1f)
                    _found.Add((distance, chunk, face));
            }
        }

        _found.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        for (var i = 0; i < _found.Count && i < ParticleConfig.ShineMaxFaces; i++)
            _faces.Add((_found[i].Chunk, _found[i].Face));
    }

    private bool TrySparkle(Vector3 eye, Vector3 view)
    {
        var (chunk, face) = _faces[Random.Shared.Next(_faces.Count)];
        var local = Chunk.LocalOfIdx(SpikeFace.IdxOf(face));
        // The block may have changed since the faces were gathered
        var type = BlockType.ById[chunk.GetLocalBlock((int)local.X, (int)local.Y, (int)local.Z)];
        if (type is not { Cluster: ClusterShape.Spikes }) return false;

        var cell = chunk.Position * Chunk.Size + local;
        var f = SpikeFace.FaceOf(face);
        var point = cell + FaceCluster.SparklePoint(f, (int)cell.X, (int)cell.Y, (int)cell.Z, Random.Shared,
            ParticleConfig.ShineTipShare);
        var toEye = eye - point;
        // Nothing behind the camera, and nothing seen from behind its own face
        if (Vector3.Dot(toEye, view) >= 0f || Vector3.Dot(toEye, Chunk.CubeFaces[f].normal) <= 0f) return false;

        var share = MathUtils.Lerp(ParticleConfig.ShineSizeMin, 1f, Random.Shared.NextSingle());
        sprites.Puff(Kind, point + Vector3.Normalize(toEye) * ParticleConfig.ShineLift, 1, 0f, type.Shine,
            size: share, opacity: share);
        return true;
    }
}
