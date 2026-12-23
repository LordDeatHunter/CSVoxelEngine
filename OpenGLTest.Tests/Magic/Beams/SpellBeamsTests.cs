using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Magic.Beams;
using Xunit;

namespace VoxelEngine.Tests.Magic.Beams;

/// <summary>
/// A flashed beam's laser holds, then only ever fades until it is gone, and each flash is a laser of its own; the
/// ribbon runs from the beam's start to its end, and neither a ribbon end nor a flare right at the camera (a staff in
/// the first-person hand) is drawn larger than a share of its distance.
/// </summary>
public sealed class SpellBeamsTests
{
    private static readonly Vector3 Eye = new(0f, 10f, 0f);
    private static readonly Vector3 Color = new(1f, 0.4f, 0.1f);

    [Fact]
    public void AFlashedBeamHoldsThenOnlyFadesUntilItIsGone()
    {
        var beams = new SpellBeams();
        beams.Add(Eye, new Vector3(0f, 10f, -12f), Color, 1f);
        beams.Add(Eye, new Vector3(3f, 10f, -12f), Color, 0f);
        Assert.Equal(2, beams.Active.Count);
        Assert.Equal(1f, beams.Active[0].Strength);

        var previous = 1f;
        var faded = false;
        for (var t = 0f; t < 5f && beams.Active.Count > 0; t += 0.02f)
        {
            beams.Update(0.02f);
            if (beams.Active.Count == 0) break;
            var strength = beams.Active[0].Strength;
            Assert.True(strength <= previous, "a flashed beam grew back");
            faded |= strength < 1f;
            previous = strength;
        }
        Assert.True(faded, "the beam went without fading");
        Assert.Empty(beams.Active);
    }

    [Theory]
    [InlineData(0f, 0f, -1f)]
    [InlineData(1f, -0.3f, 0.2f)]
    [InlineData(0f, -1f, 0.01f)]
    public void TheRibbonRunsFromTheBeamsStartToItsEnd(float x, float y, float z)
    {
        var from = Eye + new Vector3(4f, -1f, 2f);
        var beam = new SpellBeam { From = from, To = from + Vector3.Normalize(new Vector3(x, y, z)) * 15f, ColorSrgb = Color };
        var verts = new Vertex[SpellBeamRibbon.VerticesPerBeam];

        Assert.Equal(SpellBeamRibbon.VerticesPerBeam, SpellBeamRibbon.Build(beam, Eye, verts, 0));

        Assert.True(Vector3.Distance(beam.From, (verts[0].Position + verts[1].Position) * 0.5f) < 1e-4f);
        Assert.True(Vector3.Distance(beam.To, (verts[2].Position + verts[3].Position) * 0.5f) < 1e-4f);
        // Texture x counts blocks from the start, so the outer layer streams away from the staff
        Assert.Equal(0f, verts[0].Uv.X);
        Assert.Equal(15f, verts[2].Uv.X, 3);
    }

    [Fact]
    public void AHeldBeamIsWiderThanAFlashAndAFadingOneThinner()
    {
        var flash = new SpellBeam();
        var held = new SpellBeam { Held = true };
        var fading = new SpellBeam { Held = true, Strength = 0.3f };

        Assert.True(SpellBeamRibbon.HalfWidth(held) > SpellBeamRibbon.HalfWidth(flash));
        Assert.True(SpellBeamRibbon.HalfWidth(fading) < SpellBeamRibbon.HalfWidth(held));
        Assert.True(SpellBeamRibbon.HalfWidth(fading) > 0f);
    }

    [Fact]
    public void AnEndAtTheCameraIsNarrowedToAShareOfItsDistance()
    {
        // The start is a hand's breadth from the camera, the end far off
        var beam = new SpellBeam { From = Eye + new Vector3(0.2f, -0.1f, -0.3f), To = Eye + new Vector3(0f, 0f, -20f), Held = true };
        var verts = new Vertex[SpellBeamRibbon.VerticesPerBeam];
        Assert.Equal(SpellBeamRibbon.VerticesPerBeam, SpellBeamRibbon.Build(beam, Eye, verts, 0));

        var near = Vector3.Distance(verts[0].Position, verts[1].Position) * 0.5f;
        var far = Vector3.Distance(verts[2].Position, verts[3].Position) * 0.5f;
        Assert.True(near <= Vector3.Distance(Eye, beam.From) * SpellConfig.NearSizeShare + 1e-4f);
        Assert.Equal(SpellBeamRibbon.HalfWidth(beam), far, 4);
    }

    [Fact]
    public void AFlareFacesTheCameraAndIsNoLargerThanAShareOfItsDistance()
    {
        var verts = new Vertex[SpellFlare.VerticesPerFlare];
        foreach (var at in new[] { Eye + new Vector3(0.2f, 0.1f, -0.3f), Eye + new Vector3(6f, 2f, -9f), Eye + new Vector3(0f, 5f, 0f) })
        {
            var flare = new SpellFlare(at, Color, 0.4f, 1f, 1f, SpellFlareKind.Tip);
            Assert.Equal(SpellFlare.VerticesPerFlare, flare.Build(Eye, verts));

            var center = (verts[0].Position + verts[2].Position) * 0.5f;
            var toCamera = Vector3.Normalize(Eye - at);
            // Square to the line of sight, between the point and the camera
            Assert.True(MathF.Abs(Vector3.Dot(verts[1].Position - verts[0].Position, toCamera)) < 1e-3f);
            Assert.True(MathF.Abs(Vector3.Dot(verts[3].Position - verts[0].Position, toCamera)) < 1e-3f);
            Assert.True(Vector3.Dot(center - at, toCamera) >= 0f);
            var radius = Vector3.Distance(verts[0].Position, verts[1].Position) * 0.5f;
            Assert.True(radius <= MathF.Min(0.4f, Vector3.Distance(Eye, at) * SpellConfig.NearSizeShare) + 1e-4f);
        }

        Assert.Equal(0, new SpellFlare(Eye + Vector3.UnitX, Color, 0.4f, 0f, 1f, SpellFlareKind.Contact).Build(Eye, verts));
    }
}
