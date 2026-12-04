using System;
using System.Numerics;
using VoxelEngine.Items;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// Where a held fishing rod's line runs, GL-free: the renderer draws what this says and the tests hold it to its rules.
/// The line leaves the rod's tip (<see cref="RodProfile.Tip"/> through the rod's drawn matrix) and ends at the hook:
/// <see cref="FishingConfig.LineDangleBlocks"/> straight below the tip while nothing is cast, or at the cast lure. A slack
/// line sags under its own weight by <see cref="FishingConfig.LineSagPerBlock"/> of its length (at most
/// <see cref="FishingConfig.LineMaxSagBlocks"/>); a fish on the hook pulls it taut and straight. The line is drawn as
/// <see cref="Segments"/> straight rods (<see cref="BowString.Segment"/>) along that curve.
/// </summary>
public static class FishingLine
{
    /// <summary>How many straight rods the drawn line is made of.</summary>
    public const int Segments = 10;

    /// <summary>The rod's tip in world space, for a rod drawn with <paramref name="sprite"/>
    /// (<see cref="HeldItemPose.SpriteMatrix"/>).</summary>
    public static Vector3 Tip(RodProfile rod, in Matrix4x4 sprite) => Vector3.Transform(rod.Tip, sprite);

    /// <summary>Where the hook hangs from a rod tipped at <paramref name="tip"/> while no lure is out.</summary>
    public static Vector3 Dangle(Vector3 tip) => tip - new Vector3(0f, FishingConfig.LineDangleBlocks, 0f);

    /// <summary>Where a lure whose middle is at <paramref name="lure"/> draws its bobber's origin (the model's water line):
    /// at the surface it floats on, <see cref="FishingConfig.LureFloatDepthBlocks"/> above its middle.</summary>
    public static Vector3 Bobber(Vector3 lure) => lure + new Vector3(0f, FishingConfig.LureFloatDepthBlocks, 0f);

    /// <summary>Where the hook hangs under a lure whose middle is at <paramref name="lure"/>, the leader's length down.</summary>
    public static Vector3 Leader(Vector3 lure) => lure - new Vector3(0f, FishingConfig.LureLeaderBlocks, 0f);

    /// <summary>The line's thickness in world blocks: the rod's own (in sprite units) at the sprite's drawn size, thinned
    /// in first person by the share <paramref name="firstPerson"/> as a bow string is.</summary>
    public static float Thickness(RodProfile rod, in Matrix4x4 sprite, float firstPerson = 0f) =>
        rod.LineThickness * Vector3.TransformNormal(Vector3.UnitX, sprite).Length()
        * MathUtils.Lerp(1f, FirstPersonLineShare, MathUtils.Clamp01(firstPerson));

    // The line runs right past the eye in first person, where its own thickness would read as a cord
    private const float FirstPersonLineShare = 0.6f;

    /// <summary>How far the middle of a line from <paramref name="tip"/> to <paramref name="end"/> hangs below the straight
    /// chord: none when <paramref name="taut"/>, else a share of its length, capped.</summary>
    public static float Sag(Vector3 tip, Vector3 end, bool taut) =>
        taut ? 0f : MathF.Min(FishingConfig.LineMaxSagBlocks, Vector3.Distance(tip, end) * FishingConfig.LineSagPerBlock);

    // The hook: a shank straight down from the line's end and a bend curling back up beside it, in blocks
    private const float HookShankBlocks = 0.09f;
    private const float HookBendBlocks = 0.05f;
    private const float HookThickness = 0.018f;
    // The bait hangs on the hook as its sprite at this size, facing the one looking at it
    private const float BaitBlocks = 0.2f;

    /// <summary>The hook's two rods (the shank, then the bend) hanging from the line's end at <paramref name="end"/>,
    /// the bend turned to the side of <paramref name="facing"/>, a unit horizontal direction.</summary>
    public static (Matrix4x4 Shank, Matrix4x4 Bend) Hook(Vector3 end, Vector3 facing)
    {
        var bottom = end - new Vector3(0f, HookShankBlocks, 0f);
        var side = Vector3.Cross(Vector3.UnitY, facing);
        var barb = bottom + side * HookBendBlocks + new Vector3(0f, HookBendBlocks, 0f);
        return (BowString.Segment(end, bottom, HookThickness), BowString.Segment(bottom, barb, HookThickness));
    }

    /// <summary>The model matrix of the bait's sprite (the unit square centered on the origin) on the hook hanging from
    /// <paramref name="end"/>, its face toward the eye that looks along <paramref name="facing"/>.</summary>
    public static Matrix4x4 Bait(Vector3 end, Vector3 facing)
    {
        // The sprite's face (+Z) turned back against the look, so it shows its painted side
        var turn = MathF.Atan2(-facing.X, -facing.Z);
        var center = end - new Vector3(0f, HookShankBlocks * 0.7f, 0f);
        return Matrix4x4.CreateScale(BaitBlocks) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(center);
    }

    /// <summary>
    /// Fills <paramref name="points"/> (<see cref="Segments"/> + 1 long) with the line from <paramref name="tip"/> to
    /// <paramref name="end"/>: a quadratic curve whose middle hangs <paramref name="sag"/> below the chord, so its ends are
    /// exactly the tip and the hook.
    /// </summary>
    public static void Points(Vector3 tip, Vector3 end, float sag, Span<Vector3> points)
    {
        if (points.Length != Segments + 1)
            throw new ArgumentException($"expected {Segments + 1} points", nameof(points));
        // The control point twice as low as the curve's middle, so the middle itself hangs sag below the chord
        var control = (tip + end) * 0.5f - new Vector3(0f, 2f * sag, 0f);
        for (var i = 0; i <= Segments; i++)
        {
            var t = i / (float)Segments;
            var u = 1f - t;
            points[i] = u * u * tip + 2f * u * t * control + t * t * end;
        }
    }
}
