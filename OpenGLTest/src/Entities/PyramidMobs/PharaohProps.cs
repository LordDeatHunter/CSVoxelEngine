using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// The things of the pharaoh's fight that stand and move about the hall, as parts of his own rig: obelisks, scarabs, the sun
/// disc under the ceiling and the head of the spectral crook (groups <c>Obelisk_1</c>, <c>Obelisk_2</c> and so on, all of one
/// kind alike, each modeled about its pivot), the light of an obelisk's signs (<c>Signs1_1</c>: the lowest row of the first
/// obelisk's), and the khopesh itself while it flies. Every frame the live marks take them in
/// turn and pose them, and the rest are scaled away; so what is seen is a function of the marks alone, the same on the
/// authoritative side and on a client's mirror, and nothing is left standing once the marks are gone. GL-free.
/// </summary>
internal sealed class PharaohProps
{
    public const string Obelisk = "Obelisk";
    public const string Scarab = "Scarab";
    public const string Sun = "Sun";
    public const string Hook = "Hook";
    private const string Signs = "Signs";
    private const string Khopesh = "Khopesh";

    /// <summary>How many rows of signs an obelisk carries.</summary>
    public const int SignRows = 4;

    /// <summary>How long a struck mark still shows: the crook's head drawing back, the scarabs scattering.</summary>
    public const float BurstSeconds = 0.6f;

    private const float RiseSeconds = 0.22f;
    // The share of its warning after which an obelisk's tip breaks the floor, and how much of it shows then
    private const float TipFrom = 0.45f;
    private const float TipShare = 0.14f;
    // The share of a beam's or the sun's warning after which every row of signs is lit, and how long they take to go dark
    private const float ChargedAt = 0.8f;
    private const float DimSeconds = 0.5f;
    // A beam rises out of the obelisk it was laid at; the wire rounds both places
    private const float AtItsFootBlocks = 0.3f;
    private const float CastSeconds = 0.14f;
    private const float HookHeight = 1.1f;
    private const float SunSetSeconds = 0.35f;

    private readonly int[] _obelisks;
    private readonly int[][] _signs;
    private readonly int[] _scarabs;
    private readonly int[] _suns;
    private readonly int[] _hooks;
    private readonly int _khopesh;

    public PharaohProps(RigSkeleton skeleton)
    {
        Skeleton = skeleton;
        _obelisks = Parts(skeleton, Obelisk);
        _signs = new int[SignRows][];
        for (var row = 0; row < SignRows; row++) _signs[row] = Parts(skeleton, $"{Signs}{row + 1}");
        _scarabs = Parts(skeleton, Scarab);
        _suns = Parts(skeleton, Sun);
        _hooks = Parts(skeleton, Hook);
        _khopesh = skeleton.IndexOf(Khopesh);
    }

    /// <summary>The groups a model must have: enough of each for the most his fight ever shows at once.</summary>
    public static IEnumerable<string> RequiredParts
    {
        get
        {
            for (var i = 1; i <= PharaohMovesConfig.RageObelisks; i++)
            {
                yield return $"{Obelisk}_{i}";
                for (var row = 1; row <= SignRows; row++) yield return $"{Signs}{row}_{i}";
            }
            for (var i = 1; i <= ScarabsPerSwarm * 2; i++) yield return $"{Scarab}_{i}";
            yield return $"{Sun}_1";
            yield return $"{Hook}_1";
            yield return Khopesh;
        }
    }

    /// <summary>How many scarabs a swarm shows.</summary>
    public const int ScarabsPerSwarm = 9;

    /// <summary>The rig whose parts it knows.</summary>
    public RigSkeleton Skeleton { get; }

    private static int[] Parts(RigSkeleton skeleton, string kind)
    {
        var parts = new List<int>();
        while (skeleton.IndexOf($"{kind}_{parts.Count + 1}") is >= 0 and var index) parts.Add(index);
        return [.. parts];
    }

    /// <summary>Poses every prop <paramref name="marks"/> and the just struck <paramref name="bursts"/> (each with the seconds
    /// since) call for, and none of the others. The whole rig is drawn moved by the body's own lean;
    /// <paramref name="straight"/> takes that off them.</summary>
    public void Pose(IReadOnlyList<PharaohMark> marks, List<(PharaohMark Mark, float Age)> bursts, in Matrix4x4 straight,
        Span<Matrix4x4> parts)
    {
        var (obelisks, scarabs, suns, hooks) = (0, 0, 0, 0);
        for (var i = 0; i < marks.Count; i++)
        {
            var mark = marks[i];
            switch (mark.Kind)
            {
                case PharaohMarkKind.Obelisk when obelisks < _obelisks.Length && ObeliskShows(mark) is > 0f and var shows:
                    var stands = Matrix4x4.CreateTranslation(mark.Origin - new Vector3(0f, (1f - shows) * PharaohMovesConfig.ObeliskHeight, 0f)) * straight;
                    var lit = LitRows(mark, marks);
                    for (var row = 0; row < SignRows; row++)
                        parts[_signs[row][obelisks]] = row < lit ? stands : Matrix4x4.CreateScale(0f) * stands;
                    parts[_obelisks[obelisks++]] = stands;
                    break;
                case PharaohMarkKind.Swarm:
                    for (var one = 0; one < ScarabsPerSwarm && scarabs < _scarabs.Length; one++)
                        parts[_scarabs[scarabs++]] = Crawling(mark, one, MathUtils.Clamp01(mark.Lead01 * 1.5f), 1f) * straight;
                    break;
                case PharaohMarkKind.Judgment when suns < _suns.Length:
                    parts[_suns[suns++]] = Shining(mark, MathUtils.EaseOutCubic(MathUtils.Clamp01(mark.Lead01 * 2.5f)), mark.Left) * straight;
                    break;
                case PharaohMarkKind.Crook when hooks < _hooks.Length:
                    // It gathers before him, drawn back as the cast nears
                    parts[_hooks[hooks++]] = Hooked(mark, 0.8f - 0.5f * mark.Lead01, MathUtils.EaseOutCubic(mark.Lead01)) * straight;
                    break;
                case PharaohMarkKind.Blade when mark.IsRunning && _khopesh >= 0:
                    parts[_khopesh] = Thrown(mark) * straight;
                    break;
            }
        }
        foreach (var (mark, age) in bursts)
        {
            var gone = MathUtils.Clamp01(age / BurstSeconds);
            switch (mark.Kind)
            {
                case PharaohMarkKind.Swarm:
                    for (var one = 0; one < ScarabsPerSwarm && scarabs < _scarabs.Length; one++)
                        parts[_scarabs[scarabs++]] = Crawling(mark with { Left = mark.Left - age }, one, 1f - gone, 1f + gone * 1.6f) * straight;
                    break;
                case PharaohMarkKind.Judgment when suns < _suns.Length && age < SunSetSeconds:
                    parts[_suns[suns++]] = Shining(mark, 1f - age / SunSetSeconds, 0f) * straight;
                    break;
                case PharaohMarkKind.Crook when hooks < _hooks.Length:
                    parts[_hooks[hooks++]] = Hooked(mark, HookAlong(mark, age), 1.15f - 0.5f * gone) * straight;
                    break;
            }
        }
        Hide(_obelisks, obelisks, parts);
        foreach (var row in _signs) Hide(row, obelisks, parts);
        Hide(_scarabs, scarabs, parts);
        Hide(_suns, suns, parts);
        Hide(_hooks, hooks, parts);
    }

    /// <summary>How much of an obelisk shows over the floor, 0..1: its tip while it warns, then the whole of it at a stroke, and
    /// down again at its end.</summary>
    public static float ObeliskShows(in PharaohMark mark)
    {
        if (!mark.IsRunning) return TipShare * MathUtils.Clamp01(MathUtils.InverseLerp(TipFrom, 1f, mark.Lead01));
        var up = MathUtils.EaseOutBack(MathUtils.Clamp01((mark.Run - mark.Left) / RiseSeconds), 0.6f);
        var down = MathUtils.SmoothStep(MathUtils.Clamp01(mark.Left / PharaohMovesConfig.ObeliskSinkSeconds));
        return MathF.Max(TipShare * down, MathF.Min(up, down));
    }

    /// <summary>How many rows of <paramref name="obelisk"/>'s signs glow, counted from its foot: they light one after the other
    /// while its beam or a flare of the sun is on its way, all of them well before it comes, stay lit while the beam burns and
    /// go dark from the top at its end.</summary>
    public static int LitRows(in PharaohMark obelisk, IReadOnlyList<PharaohMark> marks)
    {
        if (!obelisk.IsRunning) return 0;
        var charge = 0f;
        for (var i = 0; i < marks.Count; i++)
        {
            var mark = marks[i];
            var its = mark.Kind == PharaohMarkKind.Judgment
                      || mark.Kind == PharaohMarkKind.Beam && Vector3.Distance(mark.Origin, obelisk.Origin) < AtItsFootBlocks;
            if (its) charge = MathF.Max(charge, mark.IsRunning ? mark.Left / DimSeconds : mark.Lead01 / ChargedAt);
        }
        return (int)(MathUtils.Clamp01(charge) * SignRows);
    }

    /// <summary>Where the cast crook's head is <paramref name="age"/> seconds after its mark struck: out to the wall at a
    /// stroke, then hauled in.</summary>
    public static Vector3 HookAt(in PharaohMark mark, float age) =>
        mark.Origin + mark.Forward * HookAlong(mark, age) + new Vector3(0f, HookHeight, 0f);

    private static float HookAlong(in PharaohMark mark, float age) => age < CastSeconds
        ? MathUtils.Lerp(0.3f, mark.Outer - 0.5f, age / CastSeconds)
        : MathUtils.Lerp(mark.Outer - 0.5f, 0.8f, MathUtils.EaseOutCubic((age - CastSeconds) / (BurstSeconds - CastSeconds)));

    private static void Hide(int[] kind, int used, Span<Matrix4x4> parts)
    {
        for (var i = used; i < kind.Length; i++) parts[kind[i]] = Matrix4x4.CreateScale(0f) * parts[kind[i]];
    }

    // One of a swarm: milling round its middle as the whole runs on, each a little out of step with the next
    private static Matrix4x4 Crawling(in PharaohMark mark, int one, float size, float spread)
    {
        var clock = mark.Left * 2.1f + one * 1.7f;
        var angle = one * 2.399963f + MathF.Sin(clock * 0.8f) * 0.7f;
        var radius = mark.Outer * 0.92f * MathF.Sqrt((one + 0.4f) / ScarabsPerSwarm) * (0.85f + 0.15f * MathF.Sin(clock * 1.9f)) * spread;
        var at = mark.Origin + new Vector3(MathF.Cos(angle) * radius, 0.03f + 0.05f * MathF.Abs(MathF.Sin(clock * 6f)), MathF.Sin(angle) * radius);
        var heading = mark.Yaw + 0.5f * MathF.Sin(clock * 2.7f);
        return Matrix4x4.CreateScale(MathF.Max(size, 0.001f) * (0.85f + 0.3f * ((one * 37 % 10) / 10f)))
               * Matrix4x4.CreateRotationY(ModelYaw(PharaohMark.DirectionOf(heading))) * Matrix4x4.CreateTranslation(at);
    }

    // The disc hangs under the ceiling, its face down, and turns
    private static Matrix4x4 Shining(in PharaohMark mark, float size, float clock) =>
        Matrix4x4.CreateScale(MathF.Max(size, 0.001f)) * Matrix4x4.CreateRotationY(clock * 0.8f) * Matrix4x4.CreateTranslation(mark.Sun);

    private static Matrix4x4 Hooked(in PharaohMark mark, float along, float size) =>
        Matrix4x4.CreateScale(MathF.Max(size, 0.001f)) * Matrix4x4.CreateRotationY(ModelYaw(mark.Forward))
        * Matrix4x4.CreateTranslation(mark.Origin + mark.Forward * along + new Vector3(0f, HookHeight, 0f));

    // The khopesh flat in the air, spinning about its middle
    private static Matrix4x4 Thrown(in PharaohMark mark) =>
        Matrix4x4.CreateTranslation(0f, 0f, 0.42f) * Matrix4x4.CreateScale(1.35f) * Matrix4x4.CreateRotationZ(MathF.PI / 2f)
        * Matrix4x4.CreateRotationY(mark.Left * 21f)
        * Matrix4x4.CreateTranslation(mark.BladeAt(mark.Run01) + new Vector3(0f, PharaohMovesConfig.BladeHeight, 0f));

    // The turn that points a part modeled facing -Z along a direction
    private static float ModelYaw(Vector3 direction) => MathF.Atan2(-direction.X, -direction.Z);
}
