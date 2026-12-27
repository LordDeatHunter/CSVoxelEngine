using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The things a garden boss's attacks bring up from the floor and down from the ceiling (roots, thorn patches, boulders,
/// flying seeds, the arms of the sweeping vine), as parts of its own rig: groups named <c>Root_1</c>, <c>Root_2</c> and so
/// on, all of one kind alike, each modeled standing on its pivot. Every frame the live marks take them in turn and pose
/// them where the mark lies, and the rest are scaled away; so what is seen is a function of the marks alone, the same on
/// the authoritative side and on a client's mirror, and a boulder can come down nowhere but in its disc. GL-free.
/// </summary>
internal sealed class GardenProps
{
    public const string Root = "Root";
    public const string Thorn = "Thorn";
    public const string Boulder = "Boulder";
    public const string Seed = "Seed";
    public const string Vine = "Vine";

    /// <summary>Seconds a root stands after its strike, from bursting out to having sunk back.</summary>
    public const float RootSeconds = 0.95f;

    private const float RootBurstSeconds = 0.09f;
    private const float RootHoldSeconds = 0.5f;
    // The share of its warning after which a root's tip breaks the floor, and how much of it shows then
    private const float TipFrom = 0.45f;
    private const float TipScale = 0.22f;
    private const float ThornRiseSeconds = 0.3f;
    private const float ThornSinkSeconds = 0.5f;

    private readonly int[] _roots;
    private readonly int[] _thorns;
    private readonly int[] _boulders;
    private readonly int[] _seeds;
    private readonly int[] _vines;

    public GardenProps(RigSkeleton skeleton)
    {
        Skeleton = skeleton;
        _roots = Parts(skeleton, Root);
        _thorns = Parts(skeleton, Thorn);
        _boulders = Parts(skeleton, Boulder);
        _seeds = Parts(skeleton, Seed);
        _vines = Parts(skeleton, Vine);
    }

    /// <summary>The rig whose parts it knows.</summary>
    public RigSkeleton Skeleton { get; }

    private static int[] Parts(RigSkeleton skeleton, string kind)
    {
        var parts = new List<int>();
        while (skeleton.IndexOf($"{kind}_{parts.Count + 1}") is >= 0 and var index) parts.Add(index);
        return [.. parts];
    }

    /// <summary>Whether the part named <paramref name="part"/> is the boss's own body, not a prop of its attacks.</summary>
    public static bool IsOfTheBody(string part)
    {
        foreach (var kind in (ReadOnlySpan<string>)[Root, Thorn, Boulder, Seed, Vine])
            if (part.StartsWith(kind + "_", StringComparison.Ordinal)) return false;
        return true;
    }

    /// <summary>Poses every prop: the ones <paramref name="marks"/> and the just struck <paramref name="bursts"/> (each
    /// with the seconds since) call for, seeds flying from <paramref name="mouth"/>, and none of the others.</summary>
    public void Pose(IReadOnlyList<GardenMark> marks, List<(GardenMark Mark, float Age)> bursts, Vector3 mouth,
        Span<Matrix4x4> parts)
    {
        var (roots, thorns, boulders, seeds, vines) = (0, 0, 0, 0, 0);
        foreach (var (mark, age) in bursts)
        {
            if (!IsRoot(mark.Kind) || roots >= _roots.Length) continue;
            parts[_roots[roots++]] = Standing(mark.Center, TurnOf(mark), RootGrowth(age), Lean(mark, age));
        }
        for (var i = 0; i < marks.Count; i++)
        {
            var mark = marks[i];
            switch (mark.Kind)
            {
                case var kind when IsRoot(kind) && roots < _roots.Length && mark.Lead01 > TipFrom:
                    var tip = TipScale * MathUtils.InverseLerp(TipFrom, 1f, mark.Lead01);
                    parts[_roots[roots++]] = Standing(mark.Center, TurnOf(mark), new Vector3(TipScale * 2f, tip, TipScale * 2f), 0f);
                    break;
                case GardenMarkKind.ThornPatch when thorns < _thorns.Length:
                    parts[_thorns[thorns++]] = Standing(mark.Origin, TurnOf(mark), new Vector3(ThornGrowth(mark)), 0f);
                    break;
                case GardenMarkKind.Boulder when boulders < _boulders.Length && mark.BoulderHeight is { } height:
                    parts[_boulders[boulders++]] = Matrix4x4.CreateFromYawPitchRoll(TurnOf(mark), mark.Left * 2f, mark.Left)
                                                   * Matrix4x4.CreateTranslation(mark.Origin + new Vector3(0f, height + 0.9f, 0f));
                    break;
                case GardenMarkKind.ThornSeed when seeds < _seeds.Length:
                    parts[_seeds[seeds++]] = Flying(mark, mouth);
                    break;
                case GardenMarkKind.VineSweep when vines + mark.VineLinks <= _vines.Length:
                    LayVine(mark, _vines.AsSpan(vines, mark.VineLinks), parts);
                    vines += mark.VineLinks;
                    break;
            }
        }
        Hide(_roots, roots, parts);
        Hide(_thorns, thorns, parts);
        Hide(_boulders, boulders, parts);
        Hide(_seeds, seeds, parts);
        Hide(_vines, vines, parts);
    }

    private static bool IsRoot(GardenMarkKind kind) =>
        kind is GardenMarkKind.RootWhip or GardenMarkKind.RootSpoke or GardenMarkKind.RootBarrage;

    private static void Hide(int[] kind, int used, Span<Matrix4x4> parts)
    {
        for (var i = used; i < kind.Length; i++) parts[kind[i]] = Matrix4x4.CreateScale(0f) * parts[kind[i]];
    }

    // Its own turn, from its id: alike props do not stand alike, and both sides turn them the same
    private static float TurnOf(in GardenMark mark) => mark.Id * 2.399963f;

    private static Matrix4x4 Standing(Vector3 at, float turn, Vector3 scale, float lean) =>
        Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationX(lean) * Matrix4x4.CreateRotationY(turn)
        * Matrix4x4.CreateTranslation(at);

    private static Vector3 RootGrowth(float age)
    {
        var up = age < RootBurstSeconds
            ? MathUtils.Lerp(TipScale, 1f, age / RootBurstSeconds)
            : 1f - MathUtils.SmoothStep(MathUtils.InverseLerp(RootHoldSeconds, RootSeconds, age));
        var wide = MathUtils.Lerp(0.6f, 1f, up);
        return new Vector3(wide, up, wide);
    }

    // It lashes over as it bursts out and sways back
    private static float Lean(in GardenMark mark, float age) =>
        0.35f * MathF.Sin(age * 14f + mark.Id) * MathF.Max(0f, 1f - age / RootHoldSeconds);

    private static float ThornGrowth(in GardenMark mark) =>
        MathF.Min(MathUtils.EaseOutBack(MathUtils.Clamp01((mark.Total - mark.Left) / ThornRiseSeconds)),
            MathUtils.SmoothStep(MathUtils.Clamp01(mark.Left / ThornSinkSeconds)));

    private static Matrix4x4 Flying(in GardenMark mark, Vector3 mouth)
    {
        var along = mark.Lead01;
        var at = Vector3.Lerp(mouth, mark.Origin, along)
                 + new Vector3(0f, GardenBossConfig.SeedArcBlocks * 4f * along * (1f - along), 0f);
        return Matrix4x4.CreateFromYawPitchRoll(TurnOf(mark), mark.Left * 9f, 0f) * Matrix4x4.CreateTranslation(at);
    }

    // One arm's links end to end from its root to its tip, each lying along the chord between its two ends. While it only
    // warns it grows out of the floor where it will start from
    private static void LayVine(in GardenMark mark, ReadOnlySpan<int> links, Span<Matrix4x4> parts)
    {
        var grown = MathUtils.EaseOutCubic(mark.Lead01) * (mark.IsRunning ? MathUtils.Clamp01(mark.Left / 0.25f) : 1f);
        var step = (mark.Outer - mark.Inner) * grown / links.Length;
        for (var link = 0; link < links.Length; link++)
        {
            var from = PointOn(mark, mark.Inner + step * link);
            var chord = PointOn(mark, mark.Inner + step * (link + 1)) - from;
            var length = chord.Length();
            // The tip links are thinner. A link is modeled one block long along -Z
            var thick = MathUtils.Lerp(1f, 0.45f, link / (float)Math.Max(1, links.Length - 1)) * MathF.Max(grown, 0.05f);
            parts[links[link]] = Matrix4x4.CreateScale(thick, thick, MathF.Max(length, 0.001f))
                                  * Matrix4x4.CreateRotationY(MathF.Atan2(-chord.X, -chord.Z))
                                  * Matrix4x4.CreateTranslation(from);
        }
    }

    private static Vector3 PointOn(in GardenMark mark, float radius)
    {
        var angle = mark.VineAngle(radius);
        return mark.Origin + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * radius;
    }
}
