using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// One piece of a broken block: its moving box (<see cref="RigidBox"/>), the run of its burst's indices that draws it, and its
/// short life, at the end of which it shrinks away onto what it lies on. A piece whose middle is inside a solid block (one
/// was set down on it, or a stump stayed where it was cut from) is gone at once. Main thread only.
/// </summary>
internal sealed class CrumblePiece
{
    // Drawn a hair smaller than it is, each piece by another hair, so its sides never fight the faces round the hole it
    // falls in or those of a piece it lies in
    private const float LeastDrawScale = 0.975f;
    private const float MostDrawScale = 0.99f;

    private readonly RigidBox _box;
    private readonly float _life;
    private readonly float _drawScale;
    private float _age;

    /// <param name="cut">The piece as it was cut.</param>
    /// <param name="velocity">Its launch, in blocks per second.</param>
    /// <param name="spin">Its turn about each world axis, in radians per second.</param>
    /// <param name="life">Seconds until it is gone.</param>
    internal CrumblePiece(in CutPiece cut, Vector3 velocity, Vector3 spin, float life)
    {
        _box = new RigidBox(cut.Center, cut.Half) { Velocity = velocity, Spin = spin };
        _life = life;
        _drawScale = MathUtils.Lerp(LeastDrawScale, MostDrawScale, MathUtils.Clamp01(cut.Half.X * 3f % 1f));
        FirstIndex = cut.FirstIndex;
        IndexCount = cut.IndexCount;
        Body = cut.Body;
    }

    internal int FirstIndex { get; }
    internal int IndexCount { get; }
    internal PieceBody Body { get; }
    internal RigidBox Box => _box;

    /// <summary>1 for most of its life, easing to 0 as it shrinks away.</summary>
    internal float Scale => 1f - MathUtils.SmoothStep((_age - (_life - CrumbleConfig.ShrinkSeconds)) / CrumbleConfig.ShrinkSeconds);

    internal Matrix4x4 ModelMatrix
    {
        get
        {
            var scale = Scale;
            // On the ground it shrinks down onto what it lies on
            var sink = _box.Touching ? (1f - scale) * _box.Reach.Y : 0f;
            return Matrix4x4.CreateScale(scale * _drawScale) * Matrix4x4.CreateFromQuaternion(_box.Rotation)
                   * Matrix4x4.CreateTranslation(_box.Center - new Vector3(0f, sink, 0f));
        }
    }

    /// <summary>Ages the piece by <paramref name="elapsed"/> and moves it on by <paramref name="deltaTime"/>, the same or
    /// less; false once it is gone. <paramref name="solids"/> is scratch.</summary>
    internal bool Update(float elapsed, float deltaTime, ChunkManager chunks, List<SolidBox> solids)
    {
        _age += elapsed;
        if (_age >= _life) return false;

        var center = _box.Center;
        if (_box.AtRest)
        {
            // Whatever it lay on may be gone
            var below = new Vector3(center.X, center.Y - _box.Reach.Y - 0.05f, center.Z).BlockCell();
            if (BlockType.IsSolid(chunks.GetBlockGlobal(below.X, below.Y, below.Z))) return true;
            _box.Wake();
        }

        var way = Vector3.Abs(_box.Velocity) * deltaTime + new Vector3(BodyMotion.Gravity * deltaTime * deltaTime);
        var room = new Vector3(_box.Half.Length()) + way;
        SolidBox.Gather(chunks, center - room, center + room, solids);
        foreach (var solid in solids)
            if (solid.Contains(center)) return false;

        var (x, y, z) = center.BlockCell();
        var submerged = center.Y < chunks.GetFluidSurfaceGlobal(x, y, z);
        var steps = Math.Max(1, (int)MathF.Ceiling(deltaTime / CrumbleConfig.StepSeconds));
        for (var i = 0; i < steps; i++)
            _box.Step(deltaTime / steps, solids, submerged);
        return true;
    }
}
