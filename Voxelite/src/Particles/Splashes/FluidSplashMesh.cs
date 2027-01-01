using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Particles.Splashes;

/// <summary>
/// The shape of the fluid splashes for one frame, GL-free, as quads of thrown fluid (<see cref="Vertex.Thrown"/>) that the
/// world shader shades like the fluid they came from. A splash is a few closed skins turned about a vertical axis: a thin
/// sheet that flares out and gathers into uneven fingers, a bead off the tip of each, and a jet of
/// strands drawn out to points that pinch off into drops. Every skin is wound outward, so back faces can be culled. Each splash's vertices stand round its
/// foot (<see cref="Patch"/>).
/// </summary>
internal sealed class FluidSplashMesh
{
    /// <summary>One splash's run of indices and the point its vertices stand round.</summary>
    public readonly record struct Patch(Vector3 Origin, int FirstIndex, int IndexCount);

    private const int CrownTurns = 64;
    private const int JetTurns = 14;
    private const int BeadTurns = 8;
    private const int SideStrands = 4;
    private const int StrandDrops = 3;
    private const float BeadFoam = 0.3f;
    private const int LeastFingers = 6;
    private const int MostFingers = 9;

    // The sheet's outline from its foot up the outside, over the rim and down the inside
    private static readonly float[] CrownRise = [0f, 0.3f, 0.6f, 0.83f, 0.96f, 1f, 0.96f, 0.83f, 0.6f, 0.3f, 0f];
    private const int CrownRim = 5;

    private readonly List<Vector3> _points = [];
    private readonly List<float> _foam = [];

    public List<Vertex> Vertices { get; } = [];
    public List<uint> Indices { get; } = [];
    public List<Patch> Patches { get; } = [];

    /// <summary>Rebuilds the mesh for <paramref name="splashes"/> as they stand now, seen from <paramref name="eye"/>.</summary>
    public void Build(IReadOnlyList<FluidSplash> splashes, Vector3 eye)
    {
        Vertices.Clear();
        Indices.Clear();
        Patches.Clear();
        for (var i = 0; i < splashes.Count; i++)
        {
            var splash = splashes[i];
            var first = Indices.Count;
            var layer = BlockType.ById[splash.FluidId]?.Top ?? 0;
            Crown(splash, layer);
            if (splash.HasJet && !IsInJet(splash, eye)) Jet(splash, layer);
            Patches.Add(new Patch(splash.Position, first, Indices.Count - first));
        }
    }

    private static bool IsInJet(FluidSplash splash, Vector3 eye)
    {
        var off = eye - splash.Position;
        return new Vector2(off.X, off.Z).Length() < ParticleConfig.FluidSplashJetRadius * splash.Size + ParticleConfig.FluidSplashEyeGap
               && off.Y < ParticleConfig.FluidSplashJetHeight * splash.Size;
    }

    private void Crown(FluidSplash splash, ushort layer)
    {
        var size = splash.Size;
        var fingers = LeastFingers + (int)(splash.Seed * (MostFingers - LeastFingers + 1));
        var open = MathUtils.EaseOutCubic(splash.Progress);
        var foot = size * MathUtils.Lerp(ParticleConfig.FluidSplashCrownStart, ParticleConfig.FluidSplashCrownEnd, open);
        var tall = size * ParticleConfig.FluidSplashCrownHeight;
        // It thins as it stretches, and its rim tears into more and more foam
        var thick = size * ParticleConfig.FluidSplashCrownThickness * (1f - 0.55f * open);

        Begin();
        for (var row = 0; row < CrownRise.Length; row++)
        for (var turn = 0; turn < CrownTurns; turn++)
        {
            var angle = turn * MathF.Tau / CrownTurns;
            var finger = FingerAt(splash, fingers, angle);
            var height = tall * (0.45f * splash.Sheet + 0.55f * splash.Fingers * finger);
            var rise = CrownRise[row];
            // Fluid at the fingers was thrown harder, so it is farther out as well as higher
            var radius = foot + size * ParticleConfig.FluidSplashCrownFlare * open * MathF.Pow(rise, 1.6f) * (0.6f + 0.6f * finger)
                         + (row <= CrownRim ? 0.5f : -0.5f) * (row == CrownRim ? 0f : thick * (1.2f - 0.7f * rise));
            Add(On(angle, radius, height * rise), MathUtils.SmoothStep(0.45f, 1f, rise) * (0.55f + 0.45f * open));
        }
        End(CrownTurns, layer, splash.Age);

        for (var i = 0; i < fingers; i++) FingerBead(splash, i, fingers, foot, tall, layer);
    }

    // A bead off a finger's tip: let go as the finger is highest, it flies on outward and falls beside the crown
    private void FingerBead(FluidSplash splash, int index, int fingers, float foot, float tall, ushort layer)
    {
        var letGo = 0.2f + 0.14f * Hash(splash.Seed, index);
        var t = (splash.Progress - letGo) / (0.95f - letGo);
        if (t is <= 0f or >= 1f) return;
        var size = splash.Size;
        var angle = (index + 0.5f * splash.Seed) * MathF.Tau / fingers;
        var strength = StrengthOf(splash, index);
        var height = tall * (0.8f + 0.5f * strength) * (1f + 0.9f * t - 1.9f * t * t);
        var reach = foot + size * (ParticleConfig.FluidSplashCrownFlare * 0.9f + (0.35f + 0.4f * strength) * t);
        var radius = size * (0.045f + 0.035f * Hash(splash.Seed, index + 20)) * MathF.Min(1f, t * 6f);
        Bead(On(angle, reach, height), radius, layer, splash.Age);
    }

    // The jet: one strand up the middle and shorter ones leaning out round it, each breaking up at its own height
    private void Jet(FluidSplash splash, ushort layer)
    {
        Strand(splash, StrandAngle(splash, 0), 0.12f, 1f, 1f, layer);
        for (var i = 1; i <= SideStrands; i++)
            Strand(splash, StrandAngle(splash, i), 0.24f + 0.2f * Hash(splash.Seed, i + 60), 0.42f + 0.34f * Hash(splash.Seed, i + 70),
                0.62f, layer);
    }

    private static float StrandAngle(FluidSplash splash, int index) =>
        (index + 0.6f * Hash(splash.Seed, index + 50)) * MathF.Tau / SideStrands;

    // One strand of the jet: broad at its foot and drawn out to a point, bent outward as it rises, with swells running up it
    // that pinch it ever harder toward the tip, where drops part from it. `lean` is how far out its tip stands per block up
    private void Strand(FluidSplash splash, float toward, float lean, float tall, float wide, ushort layer)
    {
        const int rows = 22;
        var full = splash.Size * ParticleConfig.FluidSplashJetHeight * tall;
        var height = full * splash.Jet;
        if (height < 0.05f) return;
        var radius = splash.Size * ParticleConfig.FluidSplashJetRadius * wide;
        var late = MathUtils.SmoothStep(0.25f, 0.8f, splash.Progress);
        var phase = toward * 3f + splash.Seed * MathF.Tau;

        Begin();
        for (var row = 0; row <= rows; row++)
        {
            var s = row / (float)rows;
            var body = 1.35f * MathF.Pow(1f - s, 1.7f) + 0.42f * (1f - s * s * s) * (1f - 0.35f * late);
            var pinch = s * (0.25f + 0.5f * late);
            body *= 1f + pinch * MathF.Sin(s * 19f - splash.Age * 13f + phase);
            var foam = 0.7f * MathUtils.SmoothStep(0.35f, 1f, s) * (0.6f + 0.4f * late);
            var center = Along(s);
            for (var turn = 0; turn < JetTurns; turn++)
            {
                var angle = turn * MathF.Tau / JetTurns;
                // Ridges that wind up it, as in a rope of falling water
                var ridge = 1f + 0.16f * MathF.Sin(angle * 2f + s * 7f + phase) + 0.07f * MathF.Sin(angle * 5f - s * 11f);
                Add(center + On(angle, radius * body * ridge, 0f), foam);
            }
        }
        End(JetTurns, layer, splash.Age);

        for (var i = 0; i < StrandDrops; i++)
        {
            var letGo = 0.26f + 0.12f * i;
            var t = (splash.Progress - letGo) / (0.98f - letGo);
            if (t is <= 0f or >= 1f) continue;
            var reach = full * lean * (1f + (0.5f + 0.4f * i) * t);
            var rise = full * (0.98f - 0.1f * i) * (1f + 0.7f * t - 1.7f * t * t);
            Bead(On(toward + 0.5f * i * t, reach, rise), radius * (0.42f - 0.1f * i) * MathF.Min(1f, t * 5f), layer, splash.Age);
        }

        Vector3 Along(float s) =>
            On(toward, height * lean * s * MathF.Sqrt(s), height * s)
            + On(toward + MathF.PI / 2f, radius * 0.5f * s * MathF.Sin(s * 6f + splash.Age * 6f + phase), 0f);
    }

    private void Bead(Vector3 center, float radius, ushort layer, float age)
    {
        const int rows = 5;
        if (center.Y < -radius) return;
        // It quivers between long and flat as it flies
        var stretch = 1f + 0.18f * MathF.Sin(age * 22f + center.X * 9f);
        Begin();
        for (var row = 0; row <= rows; row++)
        {
            var tilt = row * MathF.PI / rows;
            for (var turn = 0; turn < BeadTurns; turn++)
                Add(center + On(turn * MathF.Tau / BeadTurns, radius * MathF.Sin(tilt) / MathF.Sqrt(stretch),
                    -radius * stretch * MathF.Cos(tilt)), BeadFoam);
        }
        End(BeadTurns, layer, age);
    }

    // How much of a finger stands at an angle, 0 between two to 1 (less for a weak one) at a tip
    private static float FingerAt(FluidSplash splash, int fingers, float angle)
    {
        var at = angle / MathF.Tau * fingers - 0.5f * splash.Seed;
        var nearest = MathF.Round(at);
        var ridge = 0.5f + 0.5f * MathF.Cos((at - nearest) * MathF.Tau);
        return ridge * MathF.Sqrt(ridge) * (0.55f + 0.45f * StrengthOf(splash, MathUtils.Mod((int)nearest, fingers)));
    }

    private static float StrengthOf(FluidSplash splash, int finger) => Hash(splash.Seed, finger + 40);

    private static float Hash(float seed, int index)
    {
        var x = MathF.Sin(seed * 91.7f + index * 12.9898f) * 43758.547f;
        return x - MathF.Floor(x);
    }

    private static Vector3 On(float angle, float radius, float y) => new(MathF.Cos(angle) * radius, y, MathF.Sin(angle) * radius);

    private void Begin()
    {
        _points.Clear();
        _foam.Clear();
    }

    private void Add(Vector3 point, float foam)
    {
        _points.Add(point - new Vector3(0f, ParticleConfig.FluidSplashSink, 0f));
        _foam.Add(foam);
    }

    // Skins the rows of `turns` points added since Begin, each row a ring; the normals are smooth, taken over the neighbors.
    // The texture runs up the skin with the fluid
    private void End(int turns, ushort layer, float age)
    {
        const float runBlocksPerSecond = 1.5f;
        var rows = _points.Count / turns;
        var first = Vertices.Count;
        var girth = 0f;
        for (var row = 0; row < rows; row++)
        {
            var ringLength = 0f;
            for (var turn = 0; turn < turns; turn++) ringLength += Vector3.Distance(At(row, turn), At(row, (turn + 1) % turns));
            girth = MathF.Max(girth, ringLength);
        }
        // A whole number of tiles, so the texture meets itself; on a bead too small for one the seam is a texel or two
        if (girth > 0.75f) girth = MathF.Round(girth);
        var up = 0f;
        for (var row = 0; row < rows; row++)
        {
            if (row > 0) up += Vector3.Distance(_points[(row - 1) * turns], _points[row * turns]);
            // One more than the ring holds, so the texture closes on itself
            for (var turn = 0; turn <= turns; turn++)
            {
                var at = turn % turns;
                var along = At(Math.Min(row + 1, rows - 1), at) - At(Math.Max(row - 1, 0), at);
                var across = At(row, (at + 1) % turns) - At(row, (at + turns - 1) % turns);
                // A closed end is a point: its neighbors' ring says which way round it goes
                if (across.LengthSquared() < 1e-8f)
                {
                    var beside = row == 0 ? 1 : row - 1;
                    across = At(beside, (at + 1) % turns) - At(beside, (at + turns - 1) % turns);
                }
                var normal = Vector3.Cross(along, across).NormalizeSafeOr(Vector3.UnitY);
                Vertices.Add(Vertex.Thrown(At(row, at), normal, new Vector2(turn * girth / turns, up - age * runBlocksPerSecond),
                    layer, _foam[row * turns + at]));
            }
        }

        var ring = turns + 1;
        for (var row = 0; row < rows - 1; row++)
        for (var turn = 0; turn < turns; turn++)
        {
            var a = (uint)(first + row * ring + turn);
            var above = a + (uint)ring;
            Indices.AddRange([a, above, above + 1, a, above + 1, a + 1]);
        }

        Vector3 At(int row, int turn) => _points[row * turns + turn];
    }
}
