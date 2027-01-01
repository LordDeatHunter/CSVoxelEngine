using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Rendering.Overlays.Climate;

/// <summary>
/// The frost on the screen's border as geometry, GL-free, laid out once per aspect ratio (<see cref="Build"/>) and grown
/// in the vertex shader (<c>frost-crystals-vertex.glsl</c>; <see cref="Growth"/> is its twin). Ice needles in clusters:
/// each cluster shares a root just past the border and fans its blades inward toward the screen center (one or two big
/// ones, a few middle ones, many small needles), longest in the corners. A blade is a long pointed quartz-like crystal
/// with straight flanks and a faceted tip: a ridge along its length splits it into a left and a right facet, two straight
/// cuts make two tip facets, and each facet has one flat color from its fixed facing to a light from the top left (pale
/// on the lit side, deeper blue to violet in shadow). Thin lines draw the ridge and the lit edge bright and the far edge
/// dark, with a few straight fracture lines inside and now and then a bright glint facet. Between the clusters, frost
/// ferns hug the border: straight stems with side branches at 60 degrees and smaller ones off those. Every element grows
/// out of its root at its own moment and speed as the intensity rises, so new ones keep appearing, and recedes the same
/// way. Nothing reaches into the middle 60 % of the screen's width and height.
/// <para>Space: x in 0..aspect, y in 0..1 (screen heights), origin bottom-left.</para>
/// </summary>
public static class FrostLayout
{
    /// <summary>Floats per vertex, five vec4s: root (2) and axis (2); length, width, width exponent and growth start;
    /// local point a (2) and b (2); growth duration, along a..b, side and line half width in pixels (0 for a facet);
    /// color (3) and alpha.</summary>
    public const int FloatsPerVertex = 20;

    /// <summary>The share of the screen's width and height around the center no frost reaches.</summary>
    public const float ClearCenter = 0.6f;

    /// <summary>The longest a corner cluster's biggest blade reaches, as a share of the way from the corner to the
    /// center.</summary>
    public const float CornerReach = 0.33f;

    // The light falls from the top left: a facet facing it is pale
    private static readonly Vector2 Light = Vector2.Normalize(new Vector2(-1f, 1f));

    // A small icy palette: white, pale cyan, mid blue, a violet shadow, a deep edge line
    private static readonly Vector3 IcyWhite = new(0.93f, 0.98f, 1.00f);
    private static readonly Vector3 PaleCyan = new(0.68f, 0.90f, 0.98f);
    private static readonly Vector3 MidBlue = new(0.33f, 0.56f, 0.84f);
    private static readonly Vector3 ShadowViolet = new(0.36f, 0.36f, 0.66f);
    private static readonly Vector3 DeepEdge = new(0.14f, 0.20f, 0.42f);

    /// <summary>One growing element: a blade or a fern, rooted at <see cref="Root"/>, pointing along <see cref="Axis"/>,
    /// <see cref="Length"/> long and <see cref="Width"/> wide at full growth, growing from intensity
    /// <see cref="Start"/> over <see cref="Duration"/>.</summary>
    public readonly record struct Element(Vector2 Root, Vector2 Axis, float Length, float Width, float Start, float Duration,
        bool Fern);

    /// <summary>A built layout: the vertex stream (<see cref="FloatsPerVertex"/> floats each, triangles) and the
    /// elements it was built from.</summary>
    public sealed record Mesh(float[] Vertices, IReadOnlyList<Element> Elements)
    {
        public int VertexCount => Vertices.Length / FloatsPerVertex;
    }

    /// <summary>How far grown (0..1) an element is at <paramref name="intensity"/>; the vertex shader's twin.</summary>
    public static float Growth(float intensity, float start, float duration) =>
        Math.Clamp((intensity - start) / duration, 0f, 1f);

    /// <summary>The width share of a growing blade: it grows long first and thickens after, and thins first as it
    /// melts. A fern keeps its proportions.</summary>
    public static float WidthShare(float growth, bool fern) => fern ? growth : MathF.Pow(growth, 1.5f);

    /// <summary>Lays the frost out for a screen <paramref name="aspect"/> wide (width over height); the same aspect and
    /// <paramref name="seed"/> always give the same layout.</summary>
    public static Mesh Build(float aspect, int seed = 7)
    {
        var random = new Random(seed);
        var vertices = new List<float>(64 * 1024);
        var elements = new List<Element>();
        var center = new Vector2(aspect * 0.5f, 0.5f);

        // A big cluster in every corner, the frost's heaviest; then clusters along the border, denser toward the corners,
        // with a fern between each pair
        foreach (var corner in new[] { Vector2.Zero, new Vector2(aspect, 0f), new Vector2(aspect, 1f), new Vector2(0f, 1f) })
        {
            AddCluster(random, vertices, elements, corner, center, aspect, 1f);
            AddCluster(random, vertices, elements, corner, center, aspect, 0.8f);
        }
        var perimeter = 2f * (aspect + 1f);
        var t = random.NextSingle() * 0.03f;
        while (t < perimeter)
        {
            var root = BorderPoint(t, aspect, out _);
            var corner = Cornerness(root, aspect);
            if (!InHotbarGap(root, aspect))
                AddCluster(random, vertices, elements, root, center, aspect, corner);
            var next = t + (0.07f + 0.10f * random.NextSingle()) * (1.1f - 0.6f * corner);
            var fernAt = BorderPoint((t + next) * 0.5f, aspect, out var fernInward);
            AddFern(random, vertices, elements, fernAt, fernInward, aspect);
            t = next;
        }
        return new Mesh(vertices.ToArray(), elements);
    }

    // The point at distance t along the border, counterclockwise from the bottom-left corner, and the inward normal there
    private static Vector2 BorderPoint(float t, float aspect, out Vector2 inward)
    {
        if (t < aspect) { inward = Vector2.UnitY; return new Vector2(t, 0f); }
        t -= aspect;
        if (t < 1f) { inward = -Vector2.UnitX; return new Vector2(aspect, t); }
        t -= 1f;
        if (t < aspect) { inward = -Vector2.UnitY; return new Vector2(aspect - t, 1f); }
        t -= aspect;
        inward = Vector2.UnitX;
        return new Vector2(0f, 1f - Math.Min(t, 1f));
    }

    // 1 at a corner, 0 from a quarter of the height away from every corner
    private static float Cornerness(Vector2 p, float aspect)
    {
        var dx = Math.Min(p.X, aspect - p.X);
        var dy = Math.Min(p.Y, 1f - p.Y);
        return Math.Clamp(1f - (dx + dy) / 0.35f, 0f, 1f);
    }

    // The middle of the bottom edge, under the hotbar and hearts, keeps only ferns
    private static bool InHotbarGap(Vector2 p, float aspect) =>
        p.Y < 0.01f && Math.Abs(p.X - aspect * 0.5f) < 0.36f;

    private static void AddCluster(Random random, List<float> vertices, List<Element> elements, Vector2 root,
        Vector2 center, float aspect, float corner)
    {
        // The cluster's root sits just past the border, so its blades come in from off screen
        var toCenter = Vector2.Normalize(center - root);
        var anchor = root - toCenter * 0.008f;
        var cornerToCenter = new Vector2(aspect * 0.5f, 0.5f).Length();
        var maxLength = MathUtils.Lerp(0.1f, CornerReach * cornerToCenter, corner * corner)
                        * (0.75f + 0.25f * random.NextSingle());
        var count = 3 + random.Next(3) + (int)(corner * 4f);
        // Big blades first and at the back, the small needles drawn over them
        var sizes = new float[count];
        for (var i = 0; i < count; i++)
            sizes[i] = i == 0 ? 0.85f + 0.15f * random.NextSingle()
                : i < 3 ? 0.4f + 0.25f * random.NextSingle()
                : 0.12f + 0.22f * random.NextSingle();
        // The cluster starts at its own moment, a corner's earlier; its blades follow, the big one last to finish
        var clusterStart = (0.02f + 0.5f * random.NextSingle()) * (1f - 0.85f * corner);
        for (var i = 0; i < count; i++)
        {
            var spread = (random.NextSingle() * 2f - 1f) * (i == 0 ? 0.25f : 0.75f);
            var axis = Rotate(toCenter, spread);
            var length = maxLength * sizes[i];
            length = FitOutsideCenter(anchor, axis, length, aspect);
            if (length < 0.01f) continue;
            var width = length * (sizes[i] < 0.35f ? 0.07f + 0.04f * random.NextSingle() : 0.13f + 0.07f * random.NextSingle());
            // The small needles come first and fast, the big blades later and slowest; every one is full by a full gauge
            var start = Math.Min(0.85f, clusterStart * sizes[i] + 0.25f * random.NextSingle() * sizes[i] * sizes[i]);
            var duration = Math.Min(1f - start, 0.06f + 0.6f * sizes[i] * sizes[i] + 0.08f * random.NextSingle());
            var element = new Element(anchor, axis, length, width, start, duration, Fern: false);
            elements.Add(element);
            AddBlade(random, vertices, element);
        }
    }

    // Shortens a blade until its tip and its shoulders stay out of the clear center
    private static float FitOutsideCenter(Vector2 root, Vector2 axis, float length, float aspect)
    {
        var halfW = aspect * ClearCenter * 0.5f;
        const float halfH = ClearCenter * 0.5f;
        var center = new Vector2(aspect * 0.5f, 0.5f);
        while (length > 0.005f)
        {
            var tip = root + axis * length - center;
            if (Math.Abs(tip.X) > halfW || Math.Abs(tip.Y) > halfH)
                return length;
            length *= 0.92f;
        }
        return 0f;
    }

    private static Vector2 Rotate(Vector2 v, float radians)
    {
        var (s, c) = MathF.SinCos(radians);
        return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    private static Vector2 Perp(Vector2 v) => new(-v.Y, v.X);

    // The flat color of a facet whose outward normal is `normal` (screen space): its facing to the light picks one
    // palette step, no gradient
    private static Vector3 FacetColor(Vector2 normal, out float alpha)
    {
        var facing = Vector2.Dot(Vector2.Normalize(normal), Light);
        if (facing > 0.45f) { alpha = 0.14f; return IcyWhite; }
        if (facing > 0.0f) { alpha = 0.17f; return PaleCyan; }
        if (facing > -0.5f) { alpha = 0.22f; return MidBlue; }
        alpha = 0.27f;
        return ShadowViolet;
    }

    // One blade in its own (u along, v across) frame: u 0..1 root to tip, v -1..1 across at full width
    private static void AddBlade(Random random, List<float> vertices, Element blade)
    {
        // The ridge leans off center; the two tip cuts start at their own heights
        var ridge = (random.NextSingle() * 2f - 1f) * 0.25f;
        var shoulderL = 0.66f + 0.18f * random.NextSingle();
        var shoulderR = 0.66f + 0.18f * random.NextSingle();
        var narrowL = 0.85f + 0.15f * random.NextSingle();
        var narrowR = 0.85f + 0.15f * random.NextSingle();
        var rootL = new Vector2(0f, -1f);
        var rootR = new Vector2(0f, 1f);
        var shL = new Vector2(shoulderL, -narrowL);
        var shR = new Vector2(shoulderR, narrowR);
        var tip = new Vector2(1f, ridge * 0.3f);
        var ridgeRoot = new Vector2(0f, ridge);
        var ridgeTop = new Vector2(Math.Min(shoulderL, shoulderR) + 0.08f, ridge * 0.6f);

        // A facet's screen-space outward normal from its local one
        var side = Perp(blade.Axis);
        Vector2 ScreenNormal(Vector2 local) => blade.Axis * local.X + side * local.Y;

        // The long facets, then the tip facets, each one flat color
        var colorL = FacetColor(ScreenNormal(new Vector2(0f, -1f)), out var alphaL);
        var colorR = FacetColor(ScreenNormal(new Vector2(0f, 1f)), out var alphaR);
        var colorTL = FacetColor(ScreenNormal(new Vector2(0.8f, -0.6f)), out var alphaTL);
        var colorTR = FacetColor(ScreenNormal(new Vector2(0.8f, 0.6f)), out var alphaTR);
        Quad(vertices, blade, ridgeRoot, rootL, shL, ridgeTop, colorL, alphaL);
        Quad(vertices, blade, rootR, ridgeRoot, ridgeTop, shR, colorR, alphaR);
        Triangle(vertices, blade, shL, tip, ridgeTop, colorTL, alphaTL);
        Triangle(vertices, blade, ridgeTop, tip, shR, colorTR, alphaTR);

        // Now and then a small bright glint facet near the tip
        if (random.NextSingle() < 0.3f)
        {
            var g0 = Vector2.Lerp(ridgeTop, tip, 0.2f);
            var g1 = Vector2.Lerp(ridgeTop, tip, 0.55f);
            var lit = alphaTL < alphaTR ? shL : shR;
            var g2 = Vector2.Lerp(g0, lit, 0.45f);
            Triangle(vertices, blade, g0, g1, g2, IcyWhite, 0.55f);
        }

        // A few straight fracture lines from the ridge out toward an edge
        var fractures = random.Next(3);
        for (var i = 0; i < fractures; i++)
        {
            var at = 0.15f + 0.45f * random.NextSingle();
            var from = new Vector2(at, ridge * (1f - at * 0.5f));
            var toSide = random.Next(2) == 0 ? -0.8f : 0.8f;
            var to = new Vector2(at + 0.08f + 0.12f * random.NextSingle(), toSide);
            var bright = random.Next(2) == 0;
            Line(vertices, blade, from, to, 0.45f, bright ? IcyWhite : DeepEdge, bright ? 0.3f : 0.22f);
        }

        // The ridge and the lit edge bright, the far edge dark: which is lit comes from the facets' facing
        var leftLit = alphaL <= alphaR;
        Line(vertices, blade, ridgeRoot, ridgeTop, 0.6f, IcyWhite, 0.5f);
        Line(vertices, blade, ridgeTop, tip, 0.6f, IcyWhite, 0.55f);
        Edge(rootL, shL, tip, leftLit);
        Edge(rootR, shR, tip, !leftLit);

        void Edge(Vector2 a, Vector2 b, Vector2 c, bool lit)
        {
            var color = lit ? IcyWhite : DeepEdge;
            var alpha = lit ? 0.62f : 0.6f;
            var width = lit ? 0.7f : 0.5f;
            Line(vertices, blade, a, b, width, color, alpha);
            Line(vertices, blade, b, c, width, color, alpha);
        }
    }

    // A frost fern hugging the border: a straight stem inward with side branches at 60 degrees, smaller ones off those,
    // thinning out (fainter) inward
    private static void AddFern(Random random, List<float> vertices, List<Element> elements, Vector2 root, Vector2 inward,
        float aspect)
    {
        var axis = Rotate(inward, (random.NextSingle() * 2f - 1f) * 0.35f);
        var length = 0.035f + 0.05f * random.NextSingle() * (0.6f + 0.8f * Cornerness(root, aspect));
        var start = 0.3f * random.NextSingle();
        var fern = new Element(root - axis * 0.004f, axis, length, length, start, 0.2f + 0.2f * random.NextSingle(),
            Fern: true);
        elements.Add(fern);

        // In the fern's frame u and v share one unit (its length), so 60 degrees stay 60 degrees as it grows
        var dir60 = new Vector2(0.5f, 0.866f);
        Line(vertices, fern, Vector2.Zero, new Vector2(1f, 0f), 0.45f, IcyWhite, 0.4f);
        for (var at = 0.12f; at < 0.9f; at += 0.13f + 0.06f * random.NextSingle())
        {
            var fade = 0.42f * (1f - at * 0.6f);
            var branch = (1f - at) * (0.32f + 0.1f * random.NextSingle());
            foreach (var sign in new[] { -1f, 1f })
            {
                var from = new Vector2(at, 0f);
                var dir = new Vector2(dir60.X, dir60.Y * sign);
                var to = from + dir * branch;
                Line(vertices, fern, from, to, 0.4f, PaleCyan, fade);
                // A smaller branch off the side branch, at 60 degrees to it, toward the tip
                var twigFrom = from + dir * branch * 0.5f;
                var twigDir = new Vector2(1f, 0f);
                Line(vertices, fern, twigFrom, twigFrom + twigDir * branch * 0.35f, 0.35f, PaleCyan, fade * 0.8f);
            }
        }
    }

    private static void Quad(List<float> vertices, in Element e, Vector2 a, Vector2 b, Vector2 c, Vector2 d,
        Vector3 color, float alpha)
    {
        Triangle(vertices, e, a, b, c, color, alpha);
        Triangle(vertices, e, a, c, d, color, alpha);
    }

    private static void Triangle(List<float> vertices, in Element e, Vector2 a, Vector2 b, Vector2 c, Vector3 color,
        float alpha)
    {
        Vertex(vertices, e, a, a, 0f, 0f, 0f, color, alpha);
        Vertex(vertices, e, b, b, 0f, 0f, 0f, color, alpha);
        Vertex(vertices, e, c, c, 0f, 0f, 0f, color, alpha);
    }

    // A line from a to b (local), halfWidth pixels each side, a quad the vertex shader widens in screen space
    private static void Line(List<float> vertices, in Element e, Vector2 a, Vector2 b, float halfWidth, Vector3 color,
        float alpha)
    {
        Vertex(vertices, e, a, b, 0f, -1f, halfWidth, color, alpha);
        Vertex(vertices, e, a, b, 0f, 1f, halfWidth, color, alpha);
        Vertex(vertices, e, a, b, 1f, 1f, halfWidth, color, alpha);
        Vertex(vertices, e, a, b, 0f, -1f, halfWidth, color, alpha);
        Vertex(vertices, e, a, b, 1f, 1f, halfWidth, color, alpha);
        Vertex(vertices, e, a, b, 1f, -1f, halfWidth, color, alpha);
    }

    private static void Vertex(List<float> vertices, in Element e, Vector2 a, Vector2 b, float along, float side,
        float halfWidth, Vector3 color, float alpha)
    {
        vertices.Add(e.Root.X);
        vertices.Add(e.Root.Y);
        vertices.Add(e.Axis.X);
        vertices.Add(e.Axis.Y);
        vertices.Add(e.Length);
        vertices.Add(e.Width);
        vertices.Add(e.Fern ? 1f : 1.5f);
        vertices.Add(e.Start);
        vertices.Add(a.X);
        vertices.Add(a.Y);
        vertices.Add(b.X);
        vertices.Add(b.Y);
        vertices.Add(e.Duration);
        vertices.Add(along);
        vertices.Add(side);
        vertices.Add(halfWidth);
        vertices.Add(color.X);
        vertices.Add(color.Y);
        vertices.Add(color.Z);
        vertices.Add(alpha);
    }
}
