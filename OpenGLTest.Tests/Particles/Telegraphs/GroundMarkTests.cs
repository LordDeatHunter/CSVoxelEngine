using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Particles.Telegraphs;
using Xunit;

namespace VoxelEngine.Tests.Particles.Telegraphs;

/// <summary>
/// A boss's ground marks show where its blow lands: the bludgeon's cone and the whirlwind's disc cover exactly the ground
/// the king's own hit tests strike, and every quad the mesh builds lies on its mark.
/// </summary>
public sealed class GroundMarkTests
{
    private static readonly Vector3 Feet = new(10f, 20f, -4f);

    // Ground points on a grid round the feet, at the feet's height
    private static IEnumerable<Vector3> Grid(float half, float step)
    {
        for (var x = -half; x <= half; x += step)
        for (var z = -half; z <= half; z += step)
            yield return Feet + new Vector3(x, 0f, z);
    }

    // A player standing on that ground point: the eye the hit tests read
    private static Vector3 EyeOver(Vector3 ground) => ground + new Vector3(0f, VoxelEngine.Player.Camera.EyeHeight, 0f);

    [Fact]
    public void TheBludgeonsConeCoversExactlyTheGroundItsBlowHits()
    {
        var forward = Vector3.Normalize(new Vector3(0.6f, 0f, -0.8f));
        var mark = KingGroundMarks.Bludgeon(Feet, forward, 0.5f);
        var center = Feet + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f);
        var halfAngle = MobConfig.SkeletonKingBludgeonHalfAngleDegrees;
        var checkedIn = 0;
        foreach (var point in Grid(MobConfig.SkeletonKingBludgeonReach + 2f, 0.37f))
        {
            var offset = point - Feet;
            var distance = offset.Length();
            if (distance < 0.2f) continue;
            var angle = MathUtils.ToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(offset / distance, forward), -1f, 1f)));
            // Points right on an edge go either way by rounding
            if (MathF.Abs(distance - MobConfig.SkeletonKingBludgeonReach) < 0.1f || MathF.Abs(angle - halfAngle) < 1.5f) continue;
            var hit = SkeletonKing.InBludgeon(center, Feet, forward, EyeOver(point));
            Assert.Equal(hit, mark.Covers(point));
            if (hit) checkedIn++;
        }
        Assert.True(checkedIn > 10);
    }

    [Fact]
    public void TheWhirlwindsDiscCoversExactlyTheGroundItsSweepHits()
    {
        var mark = KingGroundMarks.Whirl(Feet, 0f);
        foreach (var point in Grid(MobConfig.SkeletonKingWhirlRadius + 2f, 0.41f))
        {
            if (MathF.Abs((point - Feet).Length() - MobConfig.SkeletonKingWhirlRadius) < 0.1f) continue;
            Assert.Equal(SkeletonKing.InRing(Feet, EyeOver(point), MobConfig.SkeletonKingWhirlRadius), mark.Covers(point));
        }
    }

    // Whether a vertex lies on the mark: inside it, or on its edge within rounding (a nudge either way lands inside)
    private static bool OnMark(GroundMark mark, Vector3 p)
    {
        const float nudge = 2e-3f;
        if (mark.Covers(p)) return true;
        foreach (var d in (Vector3[])[Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ,
                     Vector3.Normalize(new Vector3(1f, 0f, 1f)), Vector3.Normalize(new Vector3(-1f, 0f, 1f)),
                     Vector3.Normalize(new Vector3(1f, 0f, -1f)), Vector3.Normalize(new Vector3(-1f, 0f, -1f))])
            if (mark.Covers(p + d * nudge)) return true;
        return false;
    }

    [Fact]
    public void EveryVertexTheMeshBuildsLiesOnItsMarkAndCarriesItsFill()
    {
        var forward = Vector3.Normalize(new Vector3(-1f, 0f, 0.3f));
        GroundMark[] marks =
        [
            GroundMark.Cone(Feet, forward, 1f, 5f, 0.9f, 0.25f, Vector3.One),
            GroundMark.Disc(Feet, 3f, 0.5f, Vector3.One),
            GroundMark.Ring(Feet, 6f, 7f, 0.75f, Vector3.One),
            GroundMark.Strip(Feet, forward, 9f, 1.2f, 1f, Vector3.One),
        ];
        foreach (var mark in marks)
        {
            var verts = new Vertex[GroundMarkMesh.MaxVertices];
            var count = GroundMarkMesh.Build([mark], verts);
            Assert.True(count > 0 && count % 4 == 0);
            for (var i = 0; i < count; i++)
            {
                var p = verts[i].Position;
                Assert.Equal(Feet.Y + GroundMarkMesh.LiftBlocks, p.Y, 4);
                Assert.Equal(mark.Fill01, (verts[i].PackedColor >> 24) / 255f, 2);
                Assert.True(OnMark(mark, p), $"{mark.Shape} vertex {p} off the mark");
            }
        }
    }
}
