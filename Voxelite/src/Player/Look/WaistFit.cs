using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Player.Look;

/// <summary>
/// How a piece worn round the waist sits over the clothes. It is modeled on the bare torso; this measures how far the models of
/// <paramref name="Shirt"/> and <paramref name="Pants"/> stand out round it, in front, behind and at the sides, and moves what lay
/// on the skin out to there. What hangs from it lies on whatever is below it at each height. It goes over everything, a poncho
/// too, which it gathers in. The default leaves a piece as it was modeled. GL-free.
/// </summary>
internal readonly record struct WaistFit(LookStyle? Shirt, LookStyle? Pants)
{
    private const float Units = 16f;

    // The bare torso the pieces are modeled on, from its middle, in blocks
    private static readonly Outline Skin = new(4f / Units, 2f / Units, 2f / Units);

    // What hangs is held out by the clothes this far above and below it and to its sides: they bend between their points as it does
    private const float DrapeHeight = 1f / Units, DrapeSide = 0.3f / Units;

    // A skirt's cloth is straight between its folds, so when a leg lifts it, it cuts across the bend what lies on it follows: over a
    // skirt what hangs swings out by this share of the way down
    private const float SkirtFlare = 0.08f;

    // What the arms and the head wear is not in the way
    private static readonly string[] Under = ["Torso", "ThighL", "ThighR", "ShinL", "ShinR", SkirtDrape.Part];

    /// <summary>How far something reaches from the body's middle, in blocks.</summary>
    private readonly record struct Outline(float Side, float Front, float Back)
    {
        internal Outline Around(Vector3 point) =>
            new(MathF.Max(Side, MathF.Abs(point.X)), MathF.Max(Front, -point.Z), MathF.Max(Back, point.Z));

        internal Outline Around(Outline other) =>
            new(MathF.Max(Side, other.Side), MathF.Max(Front, other.Front), MathF.Max(Back, other.Back));
    }

    /// <summary>The clothes <paramref name="look"/> wears a belt over.</summary>
    internal static WaistFit Of(PlayerLook look) => new(LookStyles.Of(look, LookSlot.Shirt), LookStyles.Of(look, LookSlot.Pants));

    /// <summary>The parts of <paramref name="piece"/> as they lie over the clothes.</summary>
    internal Dictionary<string, PlayerRig.RigPart> Worn(PlayerRig piece)
    {
        var clothes = Clothes();
        if (clothes.Count == 0 || !piece.Parts.TryGetValue("Torso", out var band)) return new(piece.Parts);
        var (low, high) = (band.Pivot.Y + band.Cubes.Min(cube => cube.Min.Y), band.Top);
        var round = Reach(clothes, low, high, float.PositiveInfinity, 0f);
        var flare = Pants?.Model?.Parts.ContainsKey(SkirtDrape.Part) == true ? SkirtFlare : 0f;
        return piece.Parts.ToDictionary(part => part.Key, part => part.Key == SkirtDrape.Part
            ? Moved(part.Value, Hanging(part.Value, clothes, round, high, flare))
            : Moved(part.Value, point => Pushed(point, round)));
    }

    // Out to the clothes: a point on the skin or outside it as far as they are, one inside the body its share of that
    private static Vector3 Pushed(Vector3 point, Outline to) => new(Pushed(point.X, Skin.Side, to.Side), point.Y,
        Pushed(point.Z, point.Z < 0f ? Skin.Front : Skin.Back, point.Z < 0f ? to.Front : to.Back));

    private static float Pushed(float at, float skin, float to) => at + (to - skin) * Math.Clamp(at / skin, -1f, 1f);

    // Cloth falls from the band, so it stands off as far as anything it passed on its way down
    private static Func<Vector3, Vector3> Hanging(PlayerRig.RigPart part, List<Vector3[]> clothes, Outline round, float high,
        float flare)
    {
        var middle = part.Pivot.X + (part.Cubes.Min(cube => cube.Min.X) + part.Cubes.Max(cube => cube.Max.X)) / 2f;
        var half = part.Cubes.Max(cube => cube.Max.X) + part.Pivot.X - middle + DrapeSide;
        var reached = new Dictionary<float, Outline>();
        return point =>
        {
            if (!reached.TryGetValue(point.Y, out var to))
                reached[point.Y] = to = round.Around(Reach(clothes, point.Y - DrapeHeight, high, half, middle));
            var swing = flare * MathF.Max(0f, high - point.Y);
            return point with { Z = point.Z + (point.Z < 0f ? Skin.Front - to.Front - swing : to.Back - Skin.Back + swing) };
        };
    }

    private static PlayerRig.RigPart Moved(PlayerRig.RigPart part, Func<Vector3, Vector3> move)
    {
        var moved = new PlayerRig.RigPart { Pivot = part.Pivot, Parent = part.Parent, RestAxes = part.RestAxes };
        foreach (var cube in part.Cubes)
        {
            var faces = cube.Outline().Select(face => face with
            {
                Positions = Array.ConvertAll(face.Positions, point => move(point + part.Pivot) - part.Pivot),
            }).ToArray();
            moved.Cubes.Add(PlayerRig.RigCube.Of(faces));
        }
        return moved;
    }

    // The faces of the worn models that a belt or its ends could meet, in model space
    private List<Vector3[]> Clothes()
    {
        var faces = new List<Vector3[]>();
        foreach (var style in new[] { Shirt, Pants })
            foreach (var name in Under)
                if (style?.Model is { } model && model.Parts.TryGetValue(name, out var part))
                    faces.AddRange(part.Cubes.SelectMany(cube => cube.Outline())
                        .Select(face => Array.ConvertAll(face.Positions, point => point + part.Pivot)));
        return faces;
    }

    // How far the clothes reach between two heights, within half of middle to the sides
    private static Outline Reach(List<Vector3[]> clothes, float low, float high, float half, float middle)
    {
        var reach = Skin;
        foreach (var face in clothes)
        {
            var inside = Within(Within(face, Vector3.UnitY, low, high), Vector3.UnitX, middle - half, middle + half);
            foreach (var point in inside) reach = reach.Around(point);
        }
        return reach;
    }

    // What of a face lies between two planes
    private static Vector3[] Within(Vector3[] face, Vector3 axis, float low, float high) =>
        Beyond(Beyond(face, axis, low), -axis, -high);

    private static Vector3[] Beyond(Vector3[] face, Vector3 axis, float from)
    {
        if (float.IsInfinity(from) || Array.TrueForAll(face, point => Vector3.Dot(point, axis) >= from)) return face;
        var kept = new List<Vector3>();
        for (var i = 0; i < face.Length; i++)
        {
            var (point, next) = (face[i], face[(i + 1) % face.Length]);
            var (here, there) = (Vector3.Dot(point, axis) - from, Vector3.Dot(next, axis) - from);
            if (here >= 0f) kept.Add(point);
            if (here >= 0f != there >= 0f) kept.Add(Vector3.Lerp(point, next, here / (here - there)));
        }
        return [.. kept];
    }
}
