using VoxelEngine.Content.Stations;
using VoxelEngine.DevStudio;
using VoxelEngine.DevStudio.Machines;
using VoxelEngine.Magic.Arcana;
using Xunit;

namespace VoxelEngine.Tests.DevStudio;

/// <summary>What the MACHINES tab's arcana works hold (<see cref="ArcanaWorkPreview"/>): a run fills the alembic's glass and
/// the orb, a stir fuses the two gases and swirls them to rest, and a rest changes nothing but the roll of the gas.</summary>
public sealed class ArcanaWorkPreviewTests
{
    private const float Dt = AnimationClock.Step;

    public ArcanaWorkPreviewTests() => TestContent.EnsureLoaded();

    private static ArcanaWorkPreview Playing(ArcanaWorkKind kind, string mode)
    {
        var work = new ArcanaWorkPreview(kind);
        work.Restart(mode);
        return work;
    }

    private static void Play(ArcanaWorkPreview work, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt) work.Update(Dt);
    }

    [Fact]
    public void ARunningAlembicGainsGasOverItsPlayAndStartsOver()
    {
        var work = Playing(ArcanaWorkKind.Alembic, ArcanaWorkPreview.RunMode);
        var first = work.GasUnits;
        Assert.True(first > 0);
        Assert.NotEmpty(work.Layers);
        Play(work, work.Duration);
        Assert.True(work.GasUnits > first);

        work.Restart(ArcanaWorkPreview.RunMode);
        Assert.Equal(first, work.GasUnits);
        Assert.Equal(0f, work.Seconds);
    }

    [Fact]
    public void AStirFusesTheTwoGasesIntoOneAndSwirlsThemToRest()
    {
        var work = Playing(ArcanaWorkKind.Alembic, ArcanaWorkPreview.StirMode);
        Assert.Equal(2, work.Layers.Count);
        Assert.Equal(0f, work.Angle);

        Play(work, work.Duration);

        Assert.Single(work.Layers);
        var rest = work.Angle;
        Assert.NotEqual(0f, rest);
        work.Update(Dt);
        Assert.Equal(rest, work.Angle);
    }

    [Fact]
    public void ARestingAlembicKeepsItsGasWhileItRolls()
    {
        var work = Playing(ArcanaWorkKind.Alembic, ArcanaWorkPreview.IdleMode);
        var units = work.GasUnits;
        Play(work, work.Duration * 0.5f);
        Assert.Equal(units, work.GasUnits);
        Assert.True(work.Seconds > 0f);
        Assert.True(work.IsContinuous);
        Assert.Null(work.Orb);
    }

    [Fact]
    public void AnOrbTableFillsItsOrbToTheBrim()
    {
        var work = Playing(ArcanaWorkKind.OrbTable, ArcanaWorkPreview.RunMode);
        Assert.Equal(0, work.Orb!.Value.Amount);
        Assert.Null(work.Orb.Value.Aspect);

        Play(work, work.Duration);

        var (tier, aspect, amount) = work.Orb.Value;
        Assert.NotNull(aspect);
        Assert.Equal(OrbItem.Capacity(tier), amount);
        Assert.Empty(work.Layers);
    }
}
