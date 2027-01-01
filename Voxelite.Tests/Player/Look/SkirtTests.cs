using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>How a skirt's cloth hangs over the legs in every way a player moves.</summary>
public sealed class SkirtTests
{
    private const float Dt = 1f / 60f;
    private const int Frames = 100;
    private static readonly Vector3 Eye = new(0f, Camera.EyeHeight, 0f);
    private static readonly string[] Legs = ["ThighL", "ThighR", "ShinL", "ShinR"];

    private static readonly Dictionary<string, Action<PlayerModel, int>> Moves = new()
    {
        ["stand"] = (m, _) => m.Update(Dt, 0f),
        ["walk"] = (m, _) => m.Update(Dt, 8f),
        ["run"] = (m, _) => m.Update(Dt, 12f, sprinting: true),
        ["crouch walk"] = (m, _) => m.Update(Dt, 3f, sneaking: true),
        ["jump"] = (m, i) => m.Update(Dt, 0f, grounded: i % 50 == 0, verticalVelocity: 11f - i % 50 * 0.5f),
        ["running jump"] = (m, i) => m.Update(Dt, 12f, sprinting: true, grounded: i % 50 < 10, verticalVelocity: 11f - i % 50 * 0.5f),
        ["swim"] = (m, _) => m.Update(Dt, 5f, swimming: true, swimForward: 5f),
        ["climb a rope"] = (m, _) => m.Update(Dt, 0f, verticalVelocity: 3f, climbing: true),
        ["fly"] = (m, _) => m.Update(Dt, 20f, flying: true, flightSpeed: 20f),
        ["glide"] = (m, _) => { m.Glide.Set(true, 0.5f, 1f); m.Update(Dt, 10f); },
        ["climb a ledge"] = (m, i) => { m.Ledge.Set(i / (float)Frames, -90f, -90f); m.Update(Dt, 0f); },
        ["ride"] = (m, _) => { m.SetRide(RiderPose.Astride, -90f, Vector3.Zero); m.Update(Dt, 0f); },
        ["ride a flyer"] = (m, _) => { m.SetRide(RiderPose.Leaning, -90f, Vector3.Zero); m.Update(Dt, 0f); },
        ["slide aside"] = (m, i) => { if (i % 60 == 0) m.StartDodge(DodgeDirection.Left); m.Update(Dt, 0f); },
        ["slide back"] = (m, i) => { if (i % 60 == 0) m.StartDodge(DodgeDirection.Back); m.Update(Dt, 0f); },
        ["slice"] = (m, i) => { if (i % 50 == 0) m.StartSlice(i % 100 == 0 ? 1 : -1); m.Update(Dt, 4f); },
    };

    public static TheoryData<string> MoveNames => new(Moves.Keys);

    private static readonly PlayerRig Body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));

    public SkirtTests() => TestContent.EnsureLoaded();

    private static (string Style, Vector3[] Cloth)[] Skirts() =>
    [
        .. PlayerLook.Slots.SelectMany(LookStyles.In).Where(HasCloth)
            .Select(style => (style.Id, Triangles(style.Model!.Parts[SkirtDrape.Part]))),
    ];

    private static bool HasCloth(LookStyle style) => style.Model?.Parts.ContainsKey(SkirtDrape.Part) == true;

    private static Vector3[] Triangles(PlayerRig.RigPart part)
    {
        var (vertices, indices) = PlayerRig.Bake(part, Matrix4x4.Identity);
        return [.. indices.Select(i => vertices[i].Position)];
    }

    private static Vector3 Lay(in SkirtDrape drape, Vector3 rest)
    {
        var (hip, knee) = (Body.Parts["ThighR"].Pivot, Body.Parts["ShinR"].Pivot);
        return drape.Place(rest, hip.X, hip.Y - knee.Y, knee.Y);
    }

    [Theory]
    [MemberData(nameof(MoveNames))]
    public void NoLegGoesThroughTheCloth(string move)
    {
        var skirts = Skirts();
        Assert.NotEmpty(skirts);
        var model = new PlayerModel { Rig = Body };
        for (var frame = 0; frame < Frames; frame++)
        {
            Moves[move](model, frame);
            if (frame % 4 != 0) continue;
            var drape = model.GetSkirtDrape(0f);
            Assert.True(Matrix4x4.Invert(model.GetPartMatrix(SkirtDrape.Part, Eye, -90f, 0f), out var toCloth));
            var edges = Legs.SelectMany(leg => Edges(leg, model.GetPartMatrix(leg, Eye, -90f, 0f) * toCloth)).ToArray();
            foreach (var (style, cloth) in skirts)
            {
                var laid = Array.ConvertAll(cloth, point => Lay(drape, point));
                foreach (var (leg, from, to) in edges)
                    for (var i = 0; i < laid.Length; i += 3)
                        Assert.False(Crosses(from, to, laid[i], laid[i + 1], laid[i + 2]),
                            $"{style}, frame {frame} of {move}: {leg} is through the cloth modeled at {cloth[i] * 16f}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(MoveNames))]
    public void WhatHangsFromTheWaistStaysOutsideEverySkirt(string move)
    {
        // The band covers what is above this
        const float free = 11.5f / 16f;
        var hip = Body.Parts["ThighR"].Pivot.Y;
        var outfits =
            from skirt in LookStyles.In(LookSlot.Pants).Where(HasCloth)
            from piece in LookStyles.In(LookSlot.Waist).Where(HasCloth)
            let look = PlayerLook.Default.With(LookSlot.Pants, skirt.Id).With(LookSlot.Waist, piece.Id)
            select (skirt, piece, Cloth: Triangles(skirt.Model!.Parts[SkirtDrape.Part]),
                Ends: Triangles(WaistFit.Of(look).Worn(piece.Model!)[SkirtDrape.Part]).Chunk(3)
                    .Where(face => face.All(point => point.Y + hip < free))
                    .SelectMany(face => new[] { (face[0], face[1]), (face[1], face[2]), (face[2], face[0]) })
                    .DistinctBy(edge => (edge.Item1 + edge.Item2, Vector3.Abs(edge.Item1 - edge.Item2))).ToArray());
        var worn = outfits.ToArray();
        Assert.NotEmpty(worn);
        var model = new PlayerModel { Rig = Body };
        for (var frame = 0; frame < Frames; frame++)
        {
            Moves[move](model, frame);
            if (frame % 12 != 0) continue;
            var drape = model.GetSkirtDrape(0f);
            foreach (var (skirt, piece, cloth, ends) in worn)
            {
                var laid = Array.ConvertAll(cloth, point => Lay(drape, point));
                foreach (var (start, end) in ends)
                {
                    var (from, to) = (Lay(drape, start), Lay(drape, end));
                    var (left, right) = (MathF.Min(from.X, to.X), MathF.Max(from.X, to.X));
                    for (var i = 0; i < laid.Length; i += 3)
                    {
                        var (a, b, c) = (laid[i], laid[i + 1], laid[i + 2]);
                        if (MathF.Max(a.X, MathF.Max(b.X, c.X)) < left || MathF.Min(a.X, MathF.Min(b.X, c.X)) > right) continue;
                        Assert.False(Crosses(from, to, a, b, c),
                            $"{piece.Id} over {skirt.Id}, frame {frame} of {move}: an end modeled at {start * 16f} is in the skirt");
                    }
                }
            }
        }
    }

    [Fact]
    public void OverStraightLegsTheClothHangsAsItWasModeled()
    {
        foreach (var (style, cloth) in Skirts())
            Assert.All(cloth, point => Assert.True(Vector3.Distance(point, Lay(default, point)) < 1e-4f, $"{style} at {point * 16f}"));
    }

    [Fact]
    public void ArmorOnTheLegsHidesTheSkirtAndItsWaistbandButNoShirt()
    {
        var legs = ItemRegistry.All.OfType<GearItem>().First(g => g.Info is { Visible: true, Slot: GearSlot.Legs }).Id;
        var armor = ArmorLook.FromWire([0, 0, legs, 0, 0]);

        Assert.True(PlayerFigure.Shows(LookSlot.Pants, SkirtDrape.Part, ArmorLook.None));
        Assert.False(PlayerFigure.Shows(LookSlot.Pants, SkirtDrape.Part, armor));
        Assert.False(PlayerFigure.Shows(LookSlot.Pants, "Torso", armor));
        Assert.True(PlayerFigure.Shows(LookSlot.Shirt, "Torso", armor));
    }

    // The lines down a leg's box, its corners and the middles of its front and back
    private static IEnumerable<(string Leg, Vector3 From, Vector3 To)> Edges(string leg, Matrix4x4 place)
    {
        var box = Body.Parts[leg].Cubes[0];
        foreach (var x in new[] { box.Min.X, 0f, box.Max.X })
        foreach (var z in new[] { box.Min.Z, box.Max.Z })
            yield return (leg, Vector3.Transform(new Vector3(x, 0f, z), place), Vector3.Transform(new Vector3(x, box.Min.Y, z), place));
    }

    private static bool Crosses(Vector3 from, Vector3 to, Vector3 a, Vector3 b, Vector3 c)
    {
        var (along, ab, ac) = (to - from, b - a, c - a);
        var side = Vector3.Cross(along, ac);
        var facing = Vector3.Dot(ab, side);
        if (MathF.Abs(facing) < 1e-10f) return false;
        var offset = from - a;
        var u = Vector3.Dot(offset, side) / facing;
        if (u is < 0f or > 1f) return false;
        var turned = Vector3.Cross(offset, ab);
        var v = Vector3.Dot(along, turned) / facing;
        return v >= 0f && u + v <= 1f && Vector3.Dot(ac, turned) / facing is > 0f and < 1f;
    }
}
