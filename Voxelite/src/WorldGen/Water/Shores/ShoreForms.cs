using System;

namespace VoxelEngine.WorldGen.Water.Shores;

/// <summary>
/// The shore forms of one lake, laid out once with its verdict (<see cref="ShoreFormLayout"/>) and read per column. Every
/// output is a continuous function of the distance to the forms' spines, so a form meets the shore, the bed and its
/// neighbors without a step. Two layouts are equal when they hold the same forms, so a lake's verdict compares by value.
/// </summary>
internal sealed class ShoreForms : IEquatable<ShoreForms>
{
    // How far past a low form's outline its shallows still lift the bed: past it they lie under every lake's floor
    private const float ApronReach = 60f;

    internal static readonly ShoreForms None = new([]);

    private readonly ShoreForm[] _forms;

    internal ShoreForms(ShoreForm[] forms) => _forms = forms;

    internal ReadOnlySpan<ShoreForm> Forms => _forms;

    /// <summary>Where (<paramref name="x"/>, <paramref name="z"/>) lies against the forms.</summary>
    internal ShoreSample Sample(float x, float z)
    {
        var s = ShoreSample.None;
        foreach (var form in _forms)
        {
            var dx = x - form.CenterX;
            var dz = z - form.CenterZ;
            var margin = form is { IsLand: true, IsSteep: false } ? GrandLakeConfig.MeadowRootBlocks + form.Nodes[0].Radius
                : form.IsLand ? ApronReach : GrandLakeConfig.WallReach;
            var reach = form.Reach + margin;
            if (dx * dx + dz * dz >= reach * reach) continue;
            if (form.IsLand) AddLand(form, x, z, ref s);
            else s.Water = MathF.Min(s.Water, DistanceToWater(form, x, z));
        }
        return s;
    }

    private static float DistanceToWater(ShoreForm form, float x, float z)
    {
        var nearest = float.MaxValue;
        for (var k = 0; k < Segments(form); k++)
            nearest = MathF.Min(nearest, Distance(form, k, x, z, out _, out _, out _));
        return nearest;
    }

    private static void AddLand(ShoreForm form, float x, float z, ref ShoreSample s)
    {
        for (var k = 0; k < Segments(form); k++)
        {
            var d = Distance(form, k, x, z, out var radius, out var crest, out var wood);
            s.Land = MathF.Min(s.Land, d);
            if (d >= 0f)
            {
                s.Apron = MathF.Min(s.Apron, form.IsSteep ? 1.4f * d : 0.2f * d + 0.03f * Square(MathF.Max(0f, d - 10f)));
                continue;
            }

            float rise;
            var slope = 0f;
            if (form.IsSteep)
            {
                var width = 0.75f * radius;
                var left = 1f - MathF.Min(1f, -d / width);
                rise = crest * (1f - left * left);
                slope = 2f * crest / width * left;
            }
            else
            {
                rise = crest * (1f - MathF.Exp(d / (3f + 0.3f * radius)));
            }
            if (rise <= s.Rise) continue;
            s.Rise = rise;
            s.Slope = slope;
            s.Wood = wood;
            s.Flora = form.Flora;
        }

        if (form.IsSteep || form.Kind == ShoreFormKind.Islands) return;
        var root = form.Nodes[0];
        var away = MathF.Sqrt(Square(x - root.X) + Square(z - root.Z)) - root.Radius;
        s.Meadow = MathF.Max(s.Meadow, 1f - MathUtils.SmoothStep(0f, GrandLakeConfig.MeadowRootBlocks, away));
    }

    private static int Segments(ShoreForm form) => Math.Max(1, form.Nodes.Length - 1);

    // The distance to the outline of the spine between knots k and k + 1, and the form's half-width, crest and
    // wood there
    private static float Distance(ShoreForm form, int k, float x, float z, out float radius, out float crest,
        out float wood)
    {
        ref readonly var a = ref form.Nodes[k];
        ref readonly var b = ref form.Nodes[Math.Min(k + 1, form.Nodes.Length - 1)];
        var abX = b.X - a.X;
        var abZ = b.Z - a.Z;
        var length2 = abX * abX + abZ * abZ;
        var t = length2 > 0f ? Math.Clamp(((x - a.X) * abX + (z - a.Z) * abZ) / length2, 0f, 1f) : 0f;
        radius = MathUtils.Lerp(a.Radius, b.Radius, t);
        crest = MathUtils.Lerp(a.Crest, b.Crest, t);
        wood = MathUtils.Lerp(a.Wood, b.Wood, t);
        var d = MathF.Sqrt(Square(x - a.X - abX * t) + Square(z - a.Z - abZ * t));
        var ragged = TerrainNoise.ShoreRaggedNoise.GetNoise(x, z)
                     * MathF.Min(GrandLakeConfig.RaggedBlocks, GrandLakeConfig.RaggedShare * radius);
        return d - radius + ragged;
    }

    private static float Square(float v) => v * v;

    public bool Equals(ShoreForms? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || other._forms.Length != _forms.Length) return false;
        for (var i = 0; i < _forms.Length; i++)
            if (_forms[i].Kind != other._forms[i].Kind || !_forms[i].Nodes.AsSpan().SequenceEqual(other._forms[i].Nodes))
                return false;
        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as ShoreForms);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var form in _forms)
        foreach (var node in form.Nodes)
            hash.Add(node);
        return hash.ToHashCode();
    }
}
