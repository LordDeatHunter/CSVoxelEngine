using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>What is worn round the waist lies over every shirt and every pair of pants, on either body.</summary>
public sealed class WaistFitTests
{
    // The rays that look for cloth in front of a belt, in blocks apart
    private const float Step = 0.45f / 16f;
    // How far a face is turned to the viewer to count as seen: the underside of a slanting belt is not
    private const float Facing = 0.3f;
    private static readonly string[] ArmsAndHead = ["Head", "UpperArmL", "UpperArmR", "ForearmL", "ForearmR"];

    private static readonly PlayerRig Body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));

    public WaistFitTests() => TestContent.EnsureLoaded();

    public static TheoryData<string> Pieces()
    {
        TestContent.EnsureLoaded();
        return new(LookStyles.In(LookSlot.Waist).Where(style => style.Model != null).Select(style => style.Id));
    }

    // Each body with the least and the most that differs about it
    private static readonly PlayerLook[] Figures =
        [PlayerLook.Default, PlayerLook.Default.With(BodyType.Female), PlayerLook.Default.With(BodyType.Female).WithBust(PlayerLook.MaxBust)];

    private static CoplanarFaces.Face[] AtRest(string name, IEnumerable<KeyValuePair<string, PlayerRig.RigPart>> parts, TorsoShape shape) =>
        [.. parts.SelectMany(part => CoplanarFaces.Of($"{name} {part.Key}",
            part.Key == "Torso" && !shape.IsPlain ? shape.Lay(part.Value) : part.Value, Matrix4x4.CreateTranslation(part.Value.Pivot)))];

    [Theory]
    [MemberData(nameof(Pieces))]
    public void ItLiesOverEveryShirtAndPantsWithoutAFlickerOrAHole(string piece)
    {
        foreach (var figure in Figures)
        {
            var shape = TorsoShape.Of(figure);
            var body = AtRest("body", Body.Parts, shape);
            var shirts = Dressed(figure, LookSlot.Shirt, shape);
            var pants = Dressed(figure, LookSlot.Pants, shape);
            foreach (var (shirt, shirtFaces, shirtBody) in shirts)
                foreach (var (legs, legFaces, legBody) in pants)
                {
                    var look = figure.With(LookSlot.Waist, piece).With(LookSlot.Shirt, shirt).With(LookSlot.Pants, legs);
                    var worn = AtRest(piece, WaistFit.Of(look).Worn(LookStyles.Of(look, LookSlot.Waist).Model!), shape);
                    var outfit = $"{piece} over {shirt} and {legs} on {figure.Body}";
                    foreach (var others in new[] { body, shirtFaces, legFaces })
                        if (CoplanarFaces.FindBetween(worn, Near(others, worn), touching: true) is var (first, second))
                            Assert.Fail($"{outfit}: {first.Part} at {first.Middle * 16f} lies in the plane of {second.Part}");
                    NothingLiesBefore(worn, [.. shirtBody, .. legBody], outfit);
                }
            if (CoplanarFaces.Find(AtRest(piece, LookStyles.Of(figure.With(LookSlot.Waist, piece), LookSlot.Waist).Model!.Parts, shape), touching: true)
                is var (one, other))
                Assert.Fail($"{piece} at {one.Middle * 16f} lies in its own plane at {other.Middle * 16f}");
        }
    }

    // Every style of a slot on a body: its id, its faces and those of them that are on the trunk and the legs
    private static (string Id, CoplanarFaces.Face[] All, CoplanarFaces.Face[] Trunk)[] Dressed(PlayerLook figure, LookSlot slot, TorsoShape shape) =>
    [
        .. LookStyles.In(slot).Select(style =>
        {
            var model = LookStyles.Of(figure.With(slot, style.Id), slot).Model;
            if (model == null) return (style.Id, [], []);
            var trunk = model.Parts.Where(part => !ArmsAndHead.Contains(part.Key));
            return (style.Id, AtRest(style.Id, model.Parts, shape), AtRest(style.Id, trunk, shape));
        }),
    ];

    private static CoplanarFaces.Face[] Near(CoplanarFaces.Face[] faces, CoplanarFaces.Face[] worn)
    {
        var (low, high) = (worn.Min(face => face.Middle.Y - face.Reach), worn.Max(face => face.Middle.Y + face.Reach));
        return Array.FindAll(faces, face => face.Middle.Y + face.Reach >= low && face.Middle.Y - face.Reach <= high);
    }

    // Looking at the piece straight on from all four sides, its cloth is seen and none of what it is worn over
    private static void NothingLiesBefore(CoplanarFaces.Face[] worn, CoplanarFaces.Face[] clothes, string outfit)
    {
        foreach (var toViewer in new[] { -Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitX })
        {
            var across = Vector3.Cross(Vector3.UnitY, toViewer);
            // What is inside the body holds the piece's front to its back. Its ends hang before the legs, so from the side only the
            // band is judged
            var skin = Vector3.Dot(Body.Parts["Torso"].Cubes[0].Max, Vector3.Abs(toViewer));
            var judged = Array.FindAll(worn, face => Vector3.Dot(face.Normal, toViewer) > Facing && Vector3.Dot(face.Middle, toViewer) > skin
                && (toViewer.X == 0f || face.Part.EndsWith(" Torso")));
            var (seen, hidden) = (Nearest(judged, across, toViewer), Nearest(clothes, across, toViewer));
            foreach (var (at, depth) in seen)
                Assert.True(!hidden.TryGetValue(at, out var cloth) || cloth < depth,
                    $"{outfit}: cloth before it seen from {toViewer}, {at.X * Step * 16f} across at height {at.Y * Step * 16f}");
        }
    }

    // How near to the viewer the faces come, on a grid of rays
    private static Dictionary<(int X, int Y), float> Nearest(CoplanarFaces.Face[] faces, Vector3 across, Vector3 toViewer)
    {
        var nearest = new Dictionary<(int X, int Y), float>();
        foreach (var face in faces)
        {
            var (a, b, c) = (Flat(face.A), Flat(face.B), Flat(face.C));
            var area = Turn(a, b, c);
            if (MathF.Abs(area) < 1e-9f) continue;
            var (low, high) = (Vector2.Min(a, Vector2.Min(b, c)) / Step, Vector2.Max(a, Vector2.Max(b, c)) / Step);
            for (var x = (int)MathF.Ceiling(low.X); x <= high.X; x++)
                for (var y = (int)MathF.Ceiling(low.Y); y <= high.Y; y++)
                {
                    var at = new Vector2(x, y) * Step;
                    var (u, v, w) = (Turn(b, c, at) / area, Turn(c, a, at) / area, Turn(a, b, at) / area);
                    if (u < 0f || v < 0f || w < 0f) continue;
                    var depth = Vector3.Dot(u * face.A + v * face.B + w * face.C, toViewer);
                    if (!nearest.TryGetValue((x, y), out var before) || depth > before) nearest[(x, y)] = depth;
                }
        }
        return nearest;

        Vector2 Flat(Vector3 point) => new(Vector3.Dot(point, across), point.Y);
        static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
    }

    [Fact]
    public void OverNoModelsAtAllItIsWornAsItWasModeled()
    {
        var look = PlayerLook.Default.With(LookSlot.Shirt, "none").With(LookSlot.Pants, "underwear");
        foreach (var piece in LookStyles.In(LookSlot.Waist).Where(style => style.Model != null))
            Assert.Equal(piece.Model!.Parts, WaistFit.Of(look).Worn(piece.Model));
    }

    [Theory]
    [InlineData(GearSlot.Chest)]
    [InlineData(GearSlot.Legs)]
    public void ArmorOnTheChestOrTheLegsHidesAllOfIt(GearSlot slot)
    {
        var item = ItemRegistry.All.OfType<GearItem>().First(g => g.Info is { Visible: true } info && info.Slot == slot).Id;
        var worn = new ushort[GearConfig.ArmorSlotCount];
        worn[(int)slot] = item;
        var armor = ArmorLook.FromWire(worn);

        foreach (var part in new[] { "Torso", SkirtDrape.Part })
        {
            Assert.True(PlayerFigure.Shows(LookSlot.Waist, part, ArmorLook.None));
            Assert.False(PlayerFigure.Shows(LookSlot.Waist, part, armor));
        }
    }
}
