using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using Xunit;

namespace VoxelEngine.Tests.Entities;

public sealed class MobLifeTests
{
    public MobLifeTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static Slime NewSlime(float x = 2.5f) =>
        new(EntityRegistry.Require("slime"), new Vector3(x, 1f + Slime.HalfExtent, 2.5f));

    [Fact]
    public void ADyingMobTakesNoFurtherDamageAndDealsNone()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var slime = NewSlime();
        slime.BeginDying();
        var health = slime.Health;

        slime.TakeDamage(5);
        slime.Update(Dt, chunks, new Vector3(5.5f, 1.62f, 2.5f));

        Assert.Equal(health, slime.Health);
        Assert.False(slime.CanDealContactDamage);
    }
}
