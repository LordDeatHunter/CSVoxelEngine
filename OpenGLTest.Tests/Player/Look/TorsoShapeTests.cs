using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>A torso of another figure (<see cref="TorsoShape"/>): the clothes follow it, and nothing the body does sinks into it.</summary>
public sealed class TorsoShapeTests
{
    private const float Dt = 1f / 60f;
    private const float Unit = 1f / 16f;
    private static readonly Vector3 Eye = new(0.5f, 70f, 0.5f);

    // The least that is seen of an arm sinking into cloth, in blocks
    private const float Slack = 0.5f * Unit;

    public TorsoShapeTests() => TestContent.EnsureLoaded();

    private static PlayerRig Body() => PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));

    private static readonly Dictionary<string, (Action<PlayerModel> Start, Action<PlayerModel> Frame)> Motions = new()
    {
        ["idle"] = (_ => { }, m => m.Update(Dt, 0f)),
        ["carry"] = (m => m.HoldingItem = true, m => m.Update(Dt, 4f)),
        ["run"] = (_ => { }, m => m.Update(Dt, 7f, sprinting: true)),
        ["swim"] = (_ => { }, m => m.Update(Dt, 3f, swimming: true, swimForward: 1f)),
        ["mine"] = (m => m.HoldingItem = true, m => { if (m.MineT >= 1f) m.Punch(0.5f); m.Update(Dt, 0f); }),
        ["bow"] = (m => { m.HoldingBow = true; m.StartUseCharge(UsePose.Bow); m.UpdateUseCharge(1f); }, m => m.Update(Dt, 0f)),
        ["half drawn bow"] = (m => { m.HoldingBow = true; m.StartUseCharge(UsePose.Bow); m.UpdateUseCharge(0.3f); }, m => m.Update(Dt, 0f)),
        ["use"] = (m => { m.HoldingItem = true; m.StartUseCharge(); m.UpdateUseCharge(0.5f); }, m => m.Update(Dt, 0f)),
        ["eat"] = (m => { m.HoldingItem = true; m.StartUseCharge(UsePose.Eat); m.UpdateUseCharge(0.5f); }, m => m.Update(Dt, 0f)),
        ["wrap"] = (m => { m.HoldingItem = true; m.StartUseCharge(UsePose.Wrap); m.UpdateUseCharge(0.5f); }, m => m.Update(Dt, 0f)),
        ["shield guard"] = (m => m.HoldingItem = true, m => { m.SetGuard(1f, true); m.Update(Dt, 0f); }),
        ["sword guard"] = (m => m.HoldingItem = true, m => { m.SetGuard(1f, false); m.Update(Dt, 0f); }),
        ["cast"] = (m => { m.HoldingItem = true; m.Cast(); }, m => m.Update(Dt, 0f)),
        ["cast on oneself"] = (m => { m.HoldingItem = true; m.Cast(onSelf: true); }, m => m.Update(Dt, 0f)),
        ["throw"] = (m => { m.HoldingItem = true; m.StartThrowCharge(); m.UpdateThrowCharge(1f); }, m => m.Update(Dt, 0f)),
        ["slice"] = (m => { m.HoldingItem = true; m.StartSlice(1); }, m => m.Update(Dt, 0f)),
        ["slice back"] = (m => { m.HoldingItem = true; m.StartSlice(-1); }, m => m.Update(Dt, 0f)),
        ["chop"] = (m => { m.HoldingItem = true; m.StartSword(SwordSwing.Chop); }, m => m.Update(Dt, 0f)),
        ["cut"] = (m => { m.HoldingItem = true; m.StartSword(SwordSwing.Cut); }, m => m.Update(Dt, 0f)),
    };

    // The triangles of a part in model space
    private static (Vector3 A, Vector3 B, Vector3 C)[] Triangles(PlayerRig.RigPart part) =>
        [.. from cube in part.Cubes
            from face in cube.Outline()
            from i in Enumerable.Range(2, face.Positions.Length - 2)
            select (face.Positions[0] + part.Pivot, face.Positions[i - 1] + part.Pivot, face.Positions[i] + part.Pivot)];

    // Where the foremost of the triangles lies at a point seen from the front, null where none does
    private static float? FrontAt((Vector3 A, Vector3 B, Vector3 C)[] triangles, float x, float y)
    {
        float? front = null;
        foreach (var (a, b, c) in triangles)
        {
            var area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
            if (MathF.Abs(area) < 1e-9f) continue;
            var u = ((x - a.X) * (c.Y - a.Y) - (c.X - a.X) * (y - a.Y)) / area;
            var v = ((b.X - a.X) * (y - a.Y) - (x - a.X) * (b.Y - a.Y)) / area;
            if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue;
            var z = a.Z + u * (b.Z - a.Z) + v * (c.Z - a.Z);
            if (front == null || z < front) front = z;
        }
        return front;
    }

    public static TheoryData<int> Busts => [.. Enumerable.Range(0, PlayerLook.MaxBust + 1)];

    [Theory]
    [MemberData(nameof(Busts))]
    public void WhatIsWornBeforeTheChestStaysBeforeIt(int bust)
    {
        var shape = new TorsoShape(BodyType.Female, bust);
        var torso = Body().Parts["Torso"];
        var (modeled, shaped) = (Triangles(torso), Triangles(shape.Lay(torso)));
        var worn = from slot in PlayerLook.Slots
            from style in LookStyles.In(slot)
            from cut in new[] { style, style.Female }
            where cut?.Model != null && cut.Model.Parts.ContainsKey("Torso")
            select cut;
        foreach (var style in worn)
        {
            var part = style.Model!.Parts["Torso"];
            var (cloth, laid) = (Triangles(part), Triangles(shape.Lay(part)));
            var points = cloth.SelectMany(face => new[] { face.A, face.B, face.C }).Where(point => point.Z < 0f)
                .Concat(from x in Enumerable.Range(-7, 15) from y in Enumerable.Range(25, 19) select new Vector3(x, y, 0f) * Unit / 2f);
            foreach (var point in points)
            {
                if (FrontAt(modeled, point.X, point.Y) is not { } chest || FrontAt(cloth, point.X, point.Y) is not { } before) continue;
                var gap = chest - before;
                var place = shape.Place(point);
                if (gap < 0.02f * Unit || FrontAt(shaped, place.X, place.Y) is not { } chestNow
                    || FrontAt(laid, place.X, place.Y) is not { } now) continue;
                Assert.True(chestNow - now > gap / 2f, $"{style.Slot} {style.Id} at {place * 16f}: {gap * 16f} before the chest, now {(chestNow - now) * 16f}");
            }
        }
    }

    [Fact]
    public void ABiggerBustStandsOutFartherAndOnlyInFront()
    {
        var before = new TorsoShape(BodyType.Female, 0);
        for (var bust = 1; bust <= PlayerLook.MaxBust; bust++)
        {
            var shape = new TorsoShape(BodyType.Female, bust);
            foreach (var point in Triangles(shape.Lay(Body().Parts["Torso"])).Select(face => face.A))
            {
                Assert.True(shape.Place(point).Z <= before.Place(point).Z);
                if (point.Z > 0f) Assert.Equal(point.Z, shape.Place(point).Z);
                Assert.Equal(shape.Place(point).Z, shape.Place(point with { X = -point.X }).Z);
            }
            Assert.True(shape.ChestDepth > before.ChestDepth);
            before = shape;
        }
    }

    // How deep every corner of the forearms is in the chest, from its front or its side, in blocks (0 when it is clear of it), and
    // whether it is held well before the body's middle at all
    private static (float Depth, bool IsBefore)[] Sunk(PlayerModel player, TorsoShape shape, float pitch)
    {
        player.TorsoShape = shape;
        Assert.True(Matrix4x4.Invert(player.GetPartMatrix("Torso", Eye, -90f, pitch), out var toTorso));
        return [.. from part in new[] { "ForearmL", "ForearmR" }
            let rigPart = player.Rig.Parts[part]
            let place = player.GetPartMatrix(part, Eye, -90f, pitch) * toTorso * Matrix4x4.CreateTranslation(player.Rig.Parts["Torso"].Pivot)
            from triangle in Triangles(rigPart)
            let at = Vector3.Transform(triangle.A - rigPart.Pivot, place)
            let depth = MathF.Min(at.Z + PlayerRig.TorsoDepth / 2f + shape.SwellAt(at.X, at.Y), PlayerRig.TorsoWidth / 2f - MathF.Abs(at.X))
            select (at.Y is > PlayerRig.HipY and < PlayerRig.NeckY ? MathF.Max(0f, depth) : 0f, at.Z < -PlayerRig.TorsoDepth / 8f)];
    }

    public static TheoryData<string> MotionNames => [.. Motions.Keys];

    [Theory]
    [MemberData(nameof(MotionNames))]
    public void AForearmSinksNoDeeperIntoAFullerChest(string motion)
    {
        var (start, frame) = Motions[motion];
        var player = new PlayerModel { Rig = Body() };
        start(player);
        var (worst, where) = (0f, "");
        for (var i = 0; i < 60; i++)
        {
            frame(player);
            if (i % 4 != 0) continue;
            foreach (var pitch in new[] { -80f, -30f, 0f, 45f })
            {
                // An arrow aimed at one's own feet lies along the chest: there the hands' hold on its line comes first
                if (player.HoldingBow && pitch < -45f) continue;
                var flat = Sunk(player, default, pitch);
                for (var bust = 1; bust <= PlayerLook.MaxBust; bust++)
                {
                    var full = Sunk(player, new TorsoShape(BodyType.Female, bust), pitch);
                    var deeper = flat.Zip(full, (was, now) => was.IsBefore ? now.Depth - was.Depth : 0f).Max();
                    if (deeper > worst) (worst, where) = (deeper, $"frame {i}, look {pitch}, bust {bust}");
                }
            }
        }
        Assert.True(worst <= Slack, $"{motion}: {worst / Unit} units deeper at {where}");
    }
}
