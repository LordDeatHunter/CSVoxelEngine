using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Magic.Sprites;

/// <summary>
/// A self cast's wrap seen from inside its own body: in first person some of it climbs past the chest into the view's
/// lower corners, and no piece ever passes in front of the aim or over the eye.
/// </summary>
public sealed class SelfWrapsTests
{
    private static IEnumerable<(Vector3 Position, float Alpha)> Pieces(Vector3? facing)
    {
        const int count = 16;
        for (var step = 0; step <= 40; step++)
        for (var i = 0; i < count; i++)
            yield return SelfWraps.Piece(Vector3.Zero, i, count, step / 40f, facing);
    }

    [Fact]
    public void InFirstPersonAWrapCrossesTheLowerCornersButNeverTheAim()
    {
        var facing = Vector3.UnitX;
        var eye = new Vector3(0f, Camera.EyeHeight, 0f);
        var aboveChest = 0;
        foreach (var (position, alpha) in Pieces(facing))
        {
            if (alpha <= 0.02f) continue;
            var fromEye = position - eye;
            Assert.True(fromEye.Y < 0f, $"a wrap piece at {position} shows at or over the eye");
            var flat = Vector3.Normalize(fromEye with { Y = 0f });
            Assert.True(Vector3.Dot(flat, facing) < 0.9f || position.Y < 1.01f,
                $"a wrap piece at {position} shows in front of the aim above the chest");
            if (position.Y > 1.01f) aboveChest++;
        }
        Assert.True(aboveChest > 0, "no wrap piece ever climbs past the chest into the view");
    }

    [Fact]
    public void SeenByAnyoneElseAWrapClimbsToTheHead()
    {
        var top = 0f;
        foreach (var (position, alpha) in Pieces(null))
            if (alpha > 0.02f) top = MathF.Max(top, position.Y);
        Assert.True(top > Camera.EyeHeight, "a wrap seen from outside stops short of the head");
    }
}
