using System;
using System.Numerics;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// The shape of the worm's body as a blow finds it (GL-free): each chain segment is a capsule along the way it is drawn
/// facing, the head's as long as its open lips and the tail's as long as its tip, so what is drawn is what is hit in any
/// pose.
/// </summary>
internal static class SandwormBody
{
    /// <summary>The radius of segment <paramref name="index"/>.</summary>
    public static float Radius(int index) => SandwormConfig.HitRadiusBlocks * SandwormChain.ScaleOf(index);

    /// <summary>The two ends of segment <paramref name="index"/>'s core, front first: the capsule is every point within
    /// its <see cref="Radius"/> of the line between them.</summary>
    public static (Vector3 Front, Vector3 Back) Core(SandwormChain chain, int index)
    {
        var scale = SandwormChain.ScaleOf(index);
        var kind = SandwormChain.KindOf(index);
        var ahead = kind == SandwormSegmentKind.Head ? SandwormConfig.HeadReachBlocks : SandwormConfig.BodyReachBlocks;
        var behind = kind == SandwormSegmentKind.Tail ? SandwormConfig.TailReachBlocks : SandwormConfig.BodyReachBlocks;
        var along = SandwormPose.Direction(chain, index) * scale;
        return (chain[index] + along * MathF.Max(0f, ahead - SandwormConfig.HitRadiusBlocks),
            chain[index] - along * MathF.Max(0f, behind - SandwormConfig.HitRadiusBlocks));
    }

    /// <summary>The highest point of segment <paramref name="index"/>.</summary>
    public static float Top(SandwormChain chain, int index)
    {
        var (front, back) = Core(chain, index);
        return MathF.Max(front.Y, back.Y) + Radius(index);
    }

    /// <summary>The point of segment <paramref name="index"/>'s core nearest to <paramref name="point"/>.</summary>
    public static Vector3 NearestCore(SandwormChain chain, int index, Vector3 point)
    {
        var (front, back) = Core(chain, index);
        var line = back - front;
        var length = line.LengthSquared();
        if (length < 1e-6f) return front;
        return front + line * MathUtils.Clamp01(Vector3.Dot(point - front, line) / length);
    }

    /// <summary>How far <paramref name="point"/> is outside segment <paramref name="index"/>; 0 inside it.</summary>
    public static float Distance(SandwormChain chain, int index, Vector3 point) =>
        MathF.Max(0f, Vector3.Distance(point, NearestCore(chain, index, point)) - Radius(index));

    /// <summary>Where a blow from <paramref name="from"/> is aimed on segment <paramref name="index"/>: its near side, never
    /// under the sand at <paramref name="ground"/>, so a line of sight to it clears the sand.</summary>
    public static Vector3 AimAt(SandwormChain chain, int index, Vector3 from, float ground)
    {
        var core = NearestCore(chain, index, from);
        var near = core + ChainFollow.Direction(from - core, Vector3.UnitY)
            * MathF.Min(Radius(index) * 0.7f, Vector3.Distance(from, core) * 0.5f);
        return near with { Y = MathF.Max(near.Y, ground + SandwormConfig.AimOverSandBlocks) };
    }

    /// <summary>Whether the ray enters segment <paramref name="index"/>, grown by <paramref name="margin"/>, within
    /// <paramref name="range"/>, at <paramref name="t"/>.</summary>
    public static bool RayMeets(SandwormChain chain, int index, Vector3 origin, Vector3 direction, float range, float margin,
        out float t)
    {
        t = range;
        var (front, back) = Core(chain, index);
        var radius = Radius(index) + margin;
        // Beads along the core, close enough together that the gaps between them do not show
        var length = Vector3.Distance(front, back);
        var beads = Math.Max(1, (int)MathF.Ceiling(length / (radius * 0.4f)));
        var met = false;
        for (var i = 0; i <= beads; i++)
        {
            if (!RayMeetsBall(Vector3.Lerp(front, back, i / (float)beads), radius, origin, direction, t, out var at)) continue;
            t = at;
            met = true;
        }
        return met;
    }

    private static bool RayMeetsBall(Vector3 center, float radius, Vector3 origin, Vector3 direction, float range, out float t)
    {
        t = 0f;
        var to = center - origin;
        var outside = to.LengthSquared() - radius * radius;
        if (outside <= 0f) return true;
        var along = Vector3.Dot(to, direction);
        if (along <= 0f) return false;
        var root = along * along - outside;
        if (root < 0f) return false;
        t = along - MathF.Sqrt(root);
        return t <= range;
    }
}
