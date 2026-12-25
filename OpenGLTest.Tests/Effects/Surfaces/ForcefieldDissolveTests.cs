using VoxelEngine.Effects.Surfaces;
using Xunit;

namespace VoxelEngine.Tests.Effects.Surfaces;

/// <summary>
/// The struck forcefield (<see cref="ForcefieldDissolve"/>): its light runs out from the hit, its film goes from there
/// outward, and a block is only taken away once no film of it is left to see.
/// </summary>
public sealed class ForcefieldDissolveTests
{
    private const float Reach = 24f;
    private const float Step = 0.1f;
    private const float End = TowerSceneConfig.ShowSeconds - TowerSceneConfig.HitSeconds;

    [Fact]
    public void ABlockIsOnlyTakenAwayOnceNoFilmOfItIsLeft()
    {
        for (var since = 0f; since <= End; since += Step)
        for (var distance = 0f; distance <= Reach; distance += 0.5f)
        {
            if (!ForcefieldDissolve.IsCellGone(distance, Reach, since)) continue;
            for (var noise = 0f; noise <= 1f; noise += 0.25f)
                Assert.True(ForcefieldDissolve.GoneAt(distance, Reach, noise) <= ForcefieldDissolve.Progress(since),
                    $"film left {distance} from the hit after {since} s");
        }
    }

    [Fact]
    public void ItGoesFromTheHitOutwardAndAllOfItIsGoneBeforeTheShowEnds()
    {
        Assert.False(ForcefieldDissolve.IsCellGone(0f, Reach, 0f));
        for (var since = 0f; since <= End; since += Step)
        {
            var standing = false;
            for (var distance = 0f; distance <= Reach; distance += 0.5f)
            {
                var gone = ForcefieldDissolve.IsCellGone(distance, Reach, since);
                Assert.False(gone && standing, "a block went before one nearer to the hit");
                standing |= !gone;
            }
        }
        Assert.True(ForcefieldDissolve.IsCellGone(Reach, Reach, End));
    }

    [Fact]
    public void ItsLightReachesTheFarFilmLaterThanTheNear()
    {
        float FirstLit(float distance)
        {
            var since = 0f;
            while (ForcefieldDissolve.Charge(distance, since) <= 0f)
            {
                Assert.Equal(0f, ForcefieldDissolve.Ring(distance, since, Reach));
                since += 0.01f;
                Assert.True(since < End, "the light never got there");
            }
            return since;
        }

        Assert.True(FirstLit(3f) < FirstLit(10f));
        Assert.True(FirstLit(10f) < FirstLit(Reach));
        // All of the dome has been lit before the last of it goes
        Assert.True(ForcefieldDissolve.Progress(FirstLit(Reach)) < 1f);
    }
}
