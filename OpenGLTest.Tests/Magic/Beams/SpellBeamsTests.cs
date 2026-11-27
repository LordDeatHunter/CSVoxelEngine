using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Magic.Beams;
using Xunit;

namespace VoxelEngine.Tests.Magic.Beams;

/// <summary>
/// A beam's laser: a held channel's deliveries from one eye make one steady laser, which fades once they stop, while
/// another caster's beam is a laser of its own; the laser leaves the staff off the view axis, so the caster sees it run
/// out to the landing.
/// </summary>
public sealed class SpellBeamsTests
{
    private static readonly Vector3 Eye = new(0f, 10f, 0f);
    private static readonly Vector3 Color = new(1f, 0.4f, 0.1f);

    [Fact]
    public void AHeldChannelIsOneSteadyLaserThatFadesOnceItStops()
    {
        var beams = new SpellBeams();
        for (var tick = 0; tick < 10; tick++)
        {
            beams.Add(Eye, new Vector3(tick * 0.1f, 10f, -12f), Color, 1f);
            Assert.Single(beams.Active);
            // Between two channel ticks the laser stays whole
            for (var t = 0f; t < SpellConfig.ChannelTickSeconds; t += 0.02f)
            {
                beams.Update(0.02f);
                Assert.Equal(1f, SpellBeams.Alpha(beams.Active[0].Age));
            }
        }

        var previous = 1f;
        for (var t = 0f; t < SpellConfig.BeamLifeSeconds && beams.Active.Count > 0; t += 0.02f)
        {
            var alpha = SpellBeams.Alpha(beams.Active[0].Age);
            Assert.True(alpha <= previous);
            previous = alpha;
            beams.Update(0.02f);
        }
        Assert.Empty(beams.Active);
    }

    [Fact]
    public void AnotherCastersBeamIsALaserOfItsOwn()
    {
        var beams = new SpellBeams();
        beams.Add(Eye, new Vector3(0f, 10f, -12f), Color, 1f);
        beams.Add(Eye + new Vector3(6f, 0f, 0f), new Vector3(6f, 10f, -12f), Color, 0f);
        Assert.Equal(2, beams.Active.Count);
    }

    [Theory]
    [InlineData(0f, 0f, -1f)]
    [InlineData(1f, -0.3f, 0.2f)]
    [InlineData(0f, -1f, 0f)]
    public void TheLaserLeavesTheStaffOffTheViewAxisAndRunsToTheLanding(float x, float y, float z)
    {
        var aim = Vector3.Normalize(new Vector3(x, y, z));
        var to = Eye + aim * 15f;
        var beams = new SpellBeams();
        beams.Add(Eye, to, Color, 1f);
        var beam = beams.Active[0];
        Assert.Equal(to, beam.To);

        var offset = beam.From - Eye;
        var offAxis = offset - aim * Vector3.Dot(offset, aim);
        Assert.True(offAxis.Length() > 0.2f, "the laser starts on the view axis");
        Assert.True(Vector3.Dot(offset, aim) > 0f, "the laser starts behind the eye");

        var verts = new Vertex[SpellBeamRibbon.VerticesPerBeam];
        Assert.Equal(SpellBeamRibbon.VerticesPerBeam, SpellBeamRibbon.Build(beam, Eye, verts, 0));
        Assert.True(Vector3.Distance(beam.From, (verts[0].Position + verts[1].Position) * 0.5f) < 1e-4f);
        Assert.True(Vector3.Distance(beam.To, (verts[2].Position + verts[3].Position) * 0.5f) < 1e-4f);
    }
}
