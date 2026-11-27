using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// A blade's on-hit effects through the one strike path (<see cref="MobStrikes.StrikeMob"/>): every effect a blade
/// names lands with its hit (the brood dagger's venom and slowness together), a single-object <c>onHit</c> still reads as
/// one, and an unarmed blow puts none on.
/// </summary>
public sealed class OnHitEffectsTests
{
    public OnHitEffectsTests() => TestContent.EnsureLoaded();

    // Server mode draws no sparks or damage numbers, so neither the world nor the debris is ever read
    private static MobStrikes Strikes() => new(null!, null!, new WorldSounds(null, serverMode: true), serverMode: true);

    private static Hellbrute NewBrute() =>
        new(EntityRegistry.Require(Hellbrute.EntityName), new Vector3(8.5f, 2f, 8.5f), spawnIn: false);

    [Fact]
    public void EveryEffectABladeNamesLandsWithItsHit()
    {
        var dagger = ContentRegistry.RequireItem("brood_dagger");
        Assert.True(dagger.OnHit.Count > 1, "the brood dagger should put more than one effect on");
        var mob = NewBrute();
        Assert.True(Strikes().StrikeMob(mob, 1, mob.Position - Vector3.UnitX, weapon: dagger));
        foreach (var onHit in dagger.OnHit)
            Assert.True(mob.Effects.IsActive(StatusEffectRegistry.Require(onHit.Effect)), onHit.Effect);
    }

    [Fact]
    public void ASingleObjectOnHitReadsAsOneAndAnUnarmedBlowPutsNoneOn()
    {
        Assert.Single(ContentRegistry.RequireItem("cinder_sword").OnHit);
        var mob = NewBrute();
        Assert.True(Strikes().StrikeMob(mob, 1, mob.Position - Vector3.UnitX));
        Assert.False(mob.Effects.IsActive(StatusEffectRegistry.Require("venom")));
    }
}
