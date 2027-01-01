using System.Collections.Generic;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.UI.Hud;

public class BossBarPiecesTests
{
    private readonly BossBarPieces _bar = new();
    private readonly object _boss = new();

    private IReadOnlyList<BossBarPiece> Step(float dt, params float[] parts) =>
        _bar.Step(new BossBarState("Boss", 0.5f, parts, _boss), dt, 600f, 12f);

    [Fact]
    public void ADeadPartDrainsBeforeItsBarGoesAndAHealedOneComesBack()
    {
        Step(0f, 1f, 1f);
        var draining = Step(0.02f, 0f, 1f);
        Assert.Equal(2, draining.Count);
        Assert.True(draining[0].Fill > 0f);

        Step(1f, 0f, 1f);
        var only = Assert.Single(Step(1f, 0f, 1f));
        Assert.Equal(600f, only.Width, 0.01f);

        Assert.Equal(2, Step(1f, 1f, 1f).Count);
    }

    [Fact]
    public void ABossFirstShownHasOnlyItsLivingPartsAtOnce() => Assert.Single(Step(0f, 0f, 0.5f, 0f));
}
