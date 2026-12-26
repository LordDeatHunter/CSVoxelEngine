using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation;

namespace VoxelEngine.Particles.Sandworms;

/// <summary>Sand thrown up off the ground (cosmetic): chips from random spots of a disc, low over the sand there. Main
/// thread only.</summary>
internal sealed class SandSpray(BlockDebrisSystem debris, ChunkManager chunks)
{
    /// <summary>The surface point under (<paramref name="x"/>, <paramref name="z"/>).</summary>
    public Vector3 Ground(float x, float z) => new(x, SandwormGround.At(chunks, x, z).SurfaceY, z);

    /// <summary>Throws <paramref name="count"/> chips from within <paramref name="radius"/> of <paramref name="at"/>'s
    /// column.</summary>
    public void Throw(Vector3 at, int count, float speed, float radius)
    {
        var random = Random.Shared;
        for (var i = 0; i < count; i++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var reach = MathF.Sqrt(random.NextSingle()) * radius;
            var from = Ground(at.X + MathF.Cos(angle) * reach, at.Z + MathF.Sin(angle) * reach);
            debris.Puff(from + new Vector3(0f, 0.1f, 0f),
                new Vector3(MathF.Floor(from.X), from.Y - 1f, MathF.Floor(from.Z)), SandwormGround.SandId, 1,
                speed * (0.6f + 0.8f * random.NextSingle()), SandwormConfig.SandChipSize, random);
        }
    }

    /// <summary>Churns the sand at <paramref name="at"/> for a frame at the given 0..1 intensity: what adds up to whole
    /// chips in <paramref name="debt"/> is thrown.</summary>
    public void Churn(ref float debt, Vector3 at, float intensity, float deltaTime) =>
        Throw(at, Whole(ref debt, SandwormEffectRules.ChipsPerSecond(intensity), deltaTime),
            SandwormEffectRules.ChipSpeed(intensity), SandwormEffectRules.Radius(intensity));

    /// <summary>The whole chips a rate of <paramref name="perSecond"/> has come to with what was owed in
    /// <paramref name="debt"/>.</summary>
    public static int Whole(ref float debt, float perSecond, float deltaTime)
    {
        debt += perSecond * deltaTime;
        var count = (int)debt;
        debt -= count;
        return count;
    }
}
