using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Entities;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The placement and animation contracts the kiln and casting render passes read: where the
/// props they draw stand inside the kiln's opening, and the two curves that drive a molten
/// surface rising and a finished cast fading in. None of it touches GL — the pass only turns
/// these numbers into matrices, so pinning them here is what keeps a prop out of the brickwork
/// and the dissolve free of a hard cut.
/// </summary>
public sealed class KilnRendererTests
{
    public KilnRendererTests() => TestContent.EnsureLoaded();

    private const float Epsilon = 1e-4f;

    /// <summary>Every kiln anchor block: the plain kiln and the alloy furnace, each drawn by its
    /// own <see cref="KilnLayout"/>.</summary>
    public static TheoryData<string> KilnAnchors => new() { "mud_brick_kiln", "alloy_furnace" };

    private static KilnProfile ProfileOf(string anchor) => ContentRegistry.RequireBlock(anchor).Kiln!;

    /// <summary>
    /// The kiln opening's footprint in world axes once the volume is turned onto
    /// <paramref name="facing"/>: the four corners of the local opening box rotated the way the
    /// render pass rotates every prop it puts inside it.
    /// </summary>
    private static (float MinX, float MaxX, float MinZ, float MaxZ) OpeningFootprint(KilnLayout layout, int facing)
    {
        var minX = float.MaxValue;
        var maxX = float.MinValue;
        var minZ = float.MaxValue;
        var maxZ = float.MinValue;
        foreach (var x in new[] { layout.OpeningMinX, layout.OpeningMaxX })
        foreach (var z in new[] { 0f, layout.OpeningDepthZ })
        {
            var corner = MultiblockShape.RotatePoint(new Vector3(x, layout.OpeningFloorY, z), facing, layout.VolumeSize);
            minX = MathF.Min(minX, corner.X);
            maxX = MathF.Max(maxX, corner.X);
            minZ = MathF.Min(minZ, corner.Z);
            maxZ = MathF.Max(maxZ, corner.Z);
        }

        return (minX, maxX, minZ, maxZ);
    }

    /// <summary>
    /// Contract between the renderer's placement constants and the kiln model's opening: a prop
    /// standing outside the opening would clip into the brickwork, and a flame in front of the
    /// crucible would burn through the bowl instead of behind it.
    /// </summary>
    [Theory]
    [MemberData(nameof(KilnAnchors))]
    public void CrucibleAndFuelSitInsideTheOpeningAndTheFlameStandsBehindTheBowl(string anchor)
    {
        var profile = ProfileOf(anchor);
        var layout = profile.Layout;
        // The layout is the one drawn over this anchor's own volume
        Assert.Equal(ContentRegistry.RequireBlock(anchor).MultiblockSize, layout.VolumeSize);

        // The bowl's rim has to clear the lintel whatever the facing
        Assert.True(layout.CrucibleLocal.Y + KilnRenderer.CrucibleTopY < layout.OpeningCeilingY);
        // ...and it stands on the hearth floor or on something the model raises above it
        Assert.True(layout.CrucibleLocal.Y >= layout.OpeningFloorY);

        // The flame burns behind the bowl's back wall
        Assert.True(layout.FireLocal.Z >= layout.CrucibleLocal.Z + KilnRenderer.CrucibleOuterHalf);

        // Every drawn fuel unit - its full width, not just its center - has to fit between the walls and
        // inside the opening's depth, and no two units may share a plane
        Assert.True(KilnRenderer.FuelSpacing >= KilnRenderer.FuelSize);
        var half = KilnRenderer.FuelSize * 0.5f;
        for (var count = 1; count <= profile.FuelCap; count++)
        for (var i = 0; i < count; i++)
        {
            var slot = layout.FuelSlotLocal(i, count);
            Assert.Equal(layout.OpeningFloorY, slot.Y, precision: 4);
            Assert.True(slot.X - half >= layout.OpeningMinX - Epsilon);
            Assert.True(slot.X + half <= layout.OpeningMaxX + Epsilon);
            Assert.True(slot.Z - half >= -Epsilon);
            Assert.True(slot.Z + half <= layout.OpeningDepthZ + Epsilon);
            for (var j = 0; j < i; j++)
            {
                var apart = Vector3.Abs(slot - layout.FuelSlotLocal(j, count));
                Assert.True(apart.X >= KilnRenderer.FuelSize - Epsilon || apart.Z >= KilnRenderer.FuelSize - Epsilon);
            }
        }

        // The ember bed glows on the floor, inside the opening, just under whatever rests on that floor
        Assert.True(layout.EmberMin.X >= layout.OpeningMinX - Epsilon && layout.EmberMax.X <= layout.OpeningMaxX + Epsilon);
        Assert.True(layout.EmberMin.Y >= -Epsilon && layout.EmberMax.Y <= layout.OpeningDepthZ + Epsilon);
        Assert.True(layout.EmberLocal.Y > layout.OpeningFloorY);
        Assert.True(layout.EmberLocal.Y - layout.OpeningFloorY < SpritePose.RestingClearance);

        // The flue smokes on top of the model, over its footprint
        Assert.Equal(layout.VolumeSize, layout.FlueLocal.Y, precision: 4);
        Assert.InRange(layout.FlueLocal.X, 0f, layout.VolumeSize);
        Assert.InRange(layout.FlueLocal.Z, 0f, layout.VolumeSize);

        for (var facing = 0; facing < 4; facing++)
        {
            // The opening box, rotated onto this facing: an axis-aligned footprint either way
            var (minX, maxX, minZ, maxZ) = OpeningFootprint(layout, facing);

            var bowl = layout.ToWorld(Vector3.Zero, facing, layout.CrucibleLocal);
            Assert.Equal(layout.CrucibleLocal.Y, bowl.Y, precision: 4);
            Assert.InRange(bowl.X - KilnRenderer.CrucibleOuterHalf, minX - Epsilon, maxX + Epsilon);
            Assert.InRange(bowl.X + KilnRenderer.CrucibleOuterHalf, minX - Epsilon, maxX + Epsilon);
            Assert.InRange(bowl.Z - KilnRenderer.CrucibleOuterHalf, minZ - Epsilon, maxZ + Epsilon);
            Assert.InRange(bowl.Z + KilnRenderer.CrucibleOuterHalf, minZ - Epsilon, maxZ + Epsilon);

            // The flame burns inside the opening too, so its light and embers come out of it
            var fire = layout.ToWorld(Vector3.Zero, facing, layout.FireLocal);
            Assert.InRange(fire.X, minX - Epsilon, maxX + Epsilon);
            Assert.InRange(fire.Z, minZ - Epsilon, maxZ + Epsilon);
            Assert.InRange(fire.Y, layout.OpeningFloorY, layout.OpeningCeilingY);
        }
    }

    /// <summary>
    /// A wide hearth's ember bed is laid out of several tiles instead of one stretched one: there is always a
    /// tile, a bigger bed never gets fewer, and no tile is stretched past twice the size it is meant to be.
    /// </summary>
    [Fact]
    public void BakeStacksLieOnTheHearthInsideTheOpeningAndClearOfTheBowl()
    {
        foreach (var layout in KilnLayout.All)
        foreach (var baked in new[] { false, true })
        {
            var at = layout.BakeLocal(baked);
            var half = KilnRenderer.BakeSize * 0.5f;
            Assert.Equal(layout.OpeningFloorY, at.Y, 4);
            Assert.True(at.X - half >= layout.OpeningMinX && at.X + half <= layout.OpeningMaxX, $"{layout.VolumeSize}: off the opening");
            if (layout.HasBowl)
                Assert.True(MathF.Abs(at.X - layout.CrucibleLocal.X) - half >= KilnRenderer.CrucibleOuterHalf, $"{layout.VolumeSize}: in the bowl");
            else
                Assert.True(MathF.Abs(at.X - layout.BakeLocal(!baked).X) >= 2f * half, $"{layout.VolumeSize}: the two stacks overlap");
            Assert.True(at.Z >= 0f && at.Z <= layout.OpeningDepthZ);
        }
        // The input and the results take opposite sides
        Assert.True(KilnLayout.Kiln.BakeLocal(false).X < KilnLayout.Kiln.CrucibleLocal.X);
        Assert.True(KilnLayout.Kiln.BakeLocal(true).X > KilnLayout.Kiln.CrucibleLocal.X);
    }

    [Fact]
    public void EmberBedIsTiledRatherThanStretched()
    {
        var previous = 0;
        for (var size = 0.05f; size <= 4f; size += 0.05f)
        {
            var (columns, rows) = KilnRenderer.EmberGrid(new Vector2(size, size));
            Assert.Equal(columns, rows);
            Assert.True(columns >= 1);
            Assert.True(columns >= previous);
            Assert.True(size / columns <= 2f * KilnRenderer.EmberTileSize);
            previous = columns;
        }
    }

    /// <summary>
    /// The pose a lump of fuel (or any item sprite resting on a station) is drawn in: an
    /// upright sprite turned face-up, so its picture is read from above rather than seen
    /// edge-on like a card standing on the hearth, and its top pointing into the hearth away
    /// from whoever is looking in through the opening. The lift that goes with it has to grow
    /// with the sprite's own extrusion, or a wider sprite sinks through the floor it rests on.
    /// </summary>
    [Fact]
    public void LyingFaceUpTurnsTheSpriteFrontUpAndItsTopIntoTheHearth()
    {
        for (var facing = 0; facing < 4; facing++)
        {
            var yaw = KilnRenderer.OpeningYaw(facing);
            var front = MultiblockShape.FrontNormal(facing);

            // The upright convention the fuel used to rely on: local +Z leaves by the opening
            var standing = Vector3.Transform(Vector3.UnitZ, Matrix4x4.CreateRotationY(yaw));
            Assert.Equal(front.X, standing.X, precision: 4);
            Assert.Equal(front.Y, standing.Y, precision: 4);
            Assert.Equal(front.Z, standing.Z, precision: 4);

            var pose = SpritePose.LyingFaceUp(yaw);
            var face = Vector3.Transform(Vector3.UnitZ, pose);
            var top = Vector3.Transform(Vector3.UnitY, pose);

            Assert.Equal(1f, face.Y, precision: 4);      // the picture looks up, whatever the facing
            Assert.Equal(0f, top.Y, precision: 4);       // and the sprite no longer stands
            Assert.Equal(-1f, Vector3.Dot(top, front), precision: 4); // its top points into the hearth
        }

        // A face-up sprite's back face clears the surface it rests on, and a thicker (wider)
        // sprite is lifted further - a fixed lift would bury one of them
        Assert.True(SpritePose.RestingLift(KilnRenderer.FuelSize)
                  > SpritePose.HalfThickness(KilnRenderer.FuelSize, SpritePose.ItemSpriteFrame));
        Assert.True(SpritePose.RestingLift(2f * KilnRenderer.FuelSize)
                  > SpritePose.RestingLift(KilnRenderer.FuelSize));

        // A lump lying on the hearth floor still sits below the flame burning over it
        foreach (var layout in KilnLayout.All)
            Assert.True(SpritePose.RestingLift(KilnRenderer.FuelSize)
                      < layout.FireLocal.Y - layout.OpeningFloorY);
    }

    /// <summary>
    /// Both liquid surfaces rise strictly with what fills them and never leave their vessel, so
    /// a pool reads as filling rather than jumping, and never pokes through a bowl's floor or
    /// a mold's rim.
    /// </summary>
    [Fact]
    public void LiquidHeightsAreMonotoneAndStayInsideTheirVessels()
    {
        var capacity = ContentRegistry.RequireItem("crucible").CrucibleCapacityMl;
        Assert.True(capacity > 0);

        Assert.True(KilnRenderer.LiquidHeight(0f, capacity) > KilnRenderer.CrucibleFloorY);
        Assert.True(KilnRenderer.LiquidHeight(capacity, capacity) < KilnRenderer.CrucibleTopY);

        var previous = float.MinValue;
        for (var step = 0; step <= 8; step++)
        {
            var height = KilnRenderer.LiquidHeight(capacity * (step / 8f), capacity);
            Assert.True(height > previous);
            Assert.InRange(height, KilnRenderer.CrucibleFloorY, KilnRenderer.CrucibleTopY);
            previous = height;
        }

        // Past full it clamps rather than climbing out of the bowl, and a capacity of 0 (an item
        // that is not a crucible) is a finite empty reading rather than a division by zero
        Assert.Equal(KilnRenderer.LiquidHeight(capacity, capacity),
            KilnRenderer.LiquidHeight(capacity * 2, capacity), precision: 5);
        Assert.True(float.IsFinite(KilnRenderer.LiquidHeight(5f, 0)));

        previous = float.MinValue;
        for (var step = 0; step <= 8; step++)
        {
            var height = CastingRenderer.LiquidHeight(step / 8f);
            Assert.True(height > previous);
            Assert.InRange(height, CastingRenderer.PocketFloorY, CastingRenderer.PocketTopY);
            previous = height;
        }
    }

    /// <summary>
    /// What the cooled cast is drawn at: the metal that filled the pocket solidified in place,
    /// so it spans the pocket it dissolves out of instead of shrinking to the icon a dropped
    /// item is drawn at - while still staying clear of the pocket's walls, its floor and the
    /// slab's rim, and under the molten sheet fading out over it.
    /// </summary>
    [Fact]
    public void CastResultFillsThePocketWithoutTouchingItsWallsOrRim()
    {
        // It fills the pocket rather than floating in it, and is nothing like a ground drop
        Assert.True(CastingRenderer.ResultSize < CastingRenderer.PocketWidth);
        Assert.True(CastingRenderer.ResultSize > ItemDrop.Size * 1.5f);

        // Centered in the cell, its edges stand exactly the clearance inside each pocket wall
        Assert.Equal(CastingRenderer.ResultClearance,
            0.5f - CastingRenderer.ResultSize / 2f - CastingRenderer.PocketInset, precision: 4);
        Assert.Equal(CastingRenderer.ResultClearance,
            1f - CastingRenderer.PocketInset - (0.5f + CastingRenderer.ResultSize / 2f), precision: 4);

        // Lying face-up: its back face clears the pocket floor and its top stays under both the
        // brim-full molten sheet drawn over it and the slab's own top
        var half = SpritePose.HalfThickness(CastingRenderer.ResultSize, SpritePose.ItemSpriteFrame);
        Assert.True(CastingRenderer.ResultY - half > CastingRenderer.PocketFloorY);
        Assert.True(CastingRenderer.ResultY + half < CastingRenderer.LiquidHeight(1f));
        Assert.True(CastingRenderer.ResultY + half < CastingRenderer.PocketTopY);

        // A block result is a cube fitted to the pocket instead: resting on its floor, never
        // standing through the slab, never wider than the pocket
        Assert.True(CastingRenderer.ResultCubeY - CastingRenderer.ResultCubeSize / 2f
                  >= CastingRenderer.PocketFloorY - Epsilon);
        Assert.True(CastingRenderer.ResultCubeY + CastingRenderer.ResultCubeSize / 2f
                  <= CastingRenderer.PocketTopY + Epsilon);
        Assert.True(CastingRenderer.ResultCubeSize <= CastingRenderer.PocketWidth);
    }

    /// <summary>
    /// The solid charge waiting to melt: it rests across the bowl's rim inside the opening, it is
    /// a lump the bowl could not simply swallow, and it only ever shrinks as its last unit turns
    /// to liquid - full size while a whole unit is still solid, gone exactly when the charge is.
    /// </summary>
    [Fact]
    public void PendingLumpHoversOverTheBowlInsideTheOpeningAndShrinksOnlyAsItsLastUnitMelts()
    {
        // It sits over the bowl's rim, and even at full size it clears the lintel (a hearth with no bowl melts nothing)
        foreach (var layout in KilnLayout.All.Where(l => l.HasBowl))
        {
            Assert.True(layout.PendingLocal.Y >= layout.CrucibleLocal.Y + KilnRenderer.CrucibleTopY);
            Assert.True(layout.PendingLocal.Y + KilnRenderer.PendingSize <= layout.OpeningCeilingY);
        }

        // Wider than the bowl's mouth, so it reads as resting across it rather than fallen in,
        // and no wider than the bowl itself
        Assert.True(KilnRenderer.PendingSize > KilnRenderer.CrucibleInnerMax - KilnRenderer.CrucibleInnerMin);
        Assert.True(KilnRenderer.PendingSize <= 2f * KilnRenderer.CrucibleOuterHalf);

        foreach (var layout in KilnLayout.All.Where(l => l.HasBowl))
        for (var facing = 0; facing < 4; facing++)
        {
            var (minX, maxX, minZ, maxZ) = OpeningFootprint(layout, facing);
            var lump = layout.ToWorld(Vector3.Zero, facing, layout.PendingLocal);
            var half = KilnRenderer.PendingSize * 0.5f;
            Assert.InRange(lump.X - half, minX - Epsilon, maxX + Epsilon);
            Assert.InRange(lump.X + half, minX - Epsilon, maxX + Epsilon);
            Assert.InRange(lump.Z - half, minZ - Epsilon, maxZ + Epsilon);
            Assert.InRange(lump.Z + half, minZ - Epsilon, maxZ + Epsilon);
        }

        // The stack: nothing left draws nothing; otherwise the drawn volume equals the pending
        // units, only the top lump is ever partial, and as the charge melts the volume falls
        // without a jump (the lump count only drops once the top one has shrunk to nothing)
        const int unit = 100;
        Assert.Equal(0, KilnRenderer.PendingStack(0f, unit).Count);

        var previousVolume = float.MaxValue;
        var previousCount = int.MaxValue;
        for (var ml = 4 * unit; ml > 0; ml -= 5)
        {
            var (count, lastScale) = KilnRenderer.PendingStack(ml, unit);
            Assert.InRange(lastScale, 0f, 1f);
            Assert.Equal(ml / (float)unit, count - 1 + lastScale, precision: 4);

            var volume = count - 1 + lastScale;
            Assert.True(volume < previousVolume);
            Assert.True(count <= previousCount);
            previousVolume = volume;
            previousCount = count;
        }

        // Several units waiting still show every unit but the melting one at full size
        var (many, top) = KilnRenderer.PendingStack(3.5f * unit, unit);
        Assert.True(many > 1);
        Assert.True(top < 1f);

        // A charge with no recorded unit size still draws one finite lump rather than dividing by
        // zero, and still disappears once nothing is pending
        var (fallbackCount, fallbackScale) = KilnRenderer.PendingStack(50f, 0);
        Assert.True(fallbackCount > 0);
        Assert.InRange(fallbackScale, 0.01f, 1f);
        Assert.Equal(0, KilnRenderer.PendingStack(0f, 0).Count);
    }

    /// <summary>
    /// The cooling cross-fade: the liquid and the result always sum to one opaque draw, each
    /// moves only one way, and no single step of the curve is large enough to read as a cut.
    /// </summary>
    [Fact]
    public void CoolingDissolveIsSmoothComplementaryAndMonotone()
    {
        Assert.Equal(1f, CastingRenderer.LiquidAlpha(0f), precision: 5);
        Assert.Equal(0f, CastingRenderer.LiquidAlpha(1f), precision: 5);
        Assert.Equal(0.5f, CastingRenderer.ResultAlpha(0.5f), precision: 5);

        var previousLiquid = CastingRenderer.LiquidAlpha(0f);
        var previousResult = CastingRenderer.ResultAlpha(0f);
        for (var step = 1; step <= 20; step++)
        {
            var cool = step / 20f;
            var liquid = CastingRenderer.LiquidAlpha(cool);
            var result = CastingRenderer.ResultAlpha(cool);

            Assert.Equal(1f, liquid + result, precision: 5);
            Assert.True(liquid <= previousLiquid);
            Assert.True(result >= previousResult);
            Assert.True(MathF.Abs(liquid - previousLiquid) < 0.1f);
            Assert.True(MathF.Abs(result - previousResult) < 0.1f);

            previousLiquid = liquid;
            previousResult = result;
        }
    }
}
