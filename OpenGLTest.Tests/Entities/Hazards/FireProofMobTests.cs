using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.Hazards;

/// <summary>
/// What stands fire stands all of it (<see cref="Mob.IsFireProof"/>, the entity file's <c>fireProof</c>): lava, the burning
/// effect whoever applies it and a spell of fire do nothing to such a mob, a burning blade still cuts it, and every
/// other mob takes them all.
/// </summary>
public sealed class FireProofMobTests
{
    public FireProofMobTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const string Burning = "burning";

    // Server mode draws no sparks or damage numbers, so neither the world nor the debris is ever read
    private static MobStrikes Strikes() => new(null!, null!, new WorldSounds(null, serverMode: true), serverMode: true);

    private static IEnumerable<string> Kinds(bool fireProof) =>
        EntityRegistry.ByName.Values.Where(t => t.FireProof == fireProof && t.MaxHealth > 0).Select(t => t.Name);

    private static ChunkManager LavaBath()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var lava = ContentRegistry.RequireBlock("lava").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunks.Chunks[Vector3.Zero].SetBlockRaw(x, 1, z, lava, 0);
        return chunks;
    }

    [Fact]
    public void WhatStandsFireStandsLavaTheBurningEffectAndASpellOfFire()
    {
        var chunks = LavaBath();
        Assert.NotEmpty(Kinds(fireProof: true));
        foreach (var kind in Kinds(fireProof: true))
        {
            var mob = new StillMob(new Vector3(8.5f, 1.6f, 8.5f), kind);
            Assert.False(mob.Harm.Lava || mob.Harm.Fire, $"{kind} would still keep clear of fire");
            Assert.False(StatusEffects.Apply(mob, Burning), $"{kind} caught fire");
            Assert.True(mob.ShrugsOff(Burning), $"a fire spell hurts {kind}");
            for (var t = 0f; t < MobConfig.MobLavaTickSeconds * 4f; t += Dt) mob.UpdateHazards(Dt, chunks);
            Assert.True(mob.Health == mob.MaxHealth, $"lava burned {kind}");
        }
    }

    [Fact]
    public void AMobWithNothingAgainstFireTakesIt()
    {
        var chunks = LavaBath();
        var mob = new StillMob(new Vector3(8.5f, 1.6f, 8.5f), "goblin");
        Assert.True(mob.Harm.Lava && mob.Harm.Fire);
        Assert.False(mob.ShrugsOff(Burning));
        for (var t = 0f; t < MobConfig.MobLavaTickSeconds * 2f; t += Dt) mob.UpdateHazards(Dt, chunks);
        Assert.True(mob.Health < mob.MaxHealth);
        Assert.True(StatusEffects.Apply(mob, Burning));
    }

    [Fact]
    public void AFireproofChampionStandsWhatAFireproofKindDoesAndOtherEffectsStillLand()
    {
        var champion = new StillMob(new Vector3(8.5f, 1.6f, 8.5f), "goblin");
        champion.MakeChampion(ChampionTrait.Fireproof);
        Assert.False(champion.Harm.Lava || champion.Harm.Fire);
        Assert.True(champion.ShrugsOff(Burning));

        foreach (var mob in new[] { champion, new StillMob(champion.Position, "hellbrute") })
        {
            Assert.False(mob.ShrugsOff("frostburn"));
            Assert.False(mob.ShrugsOff(null));
            Assert.True(StatusEffects.Apply(mob, "frostburn"));
        }
    }

    [Fact]
    public void ABurningBladeCutsWhatStandsFireButNeverSetsItAlight()
    {
        var burning = StatusEffectRegistry.Require(Burning);
        var blades = ItemRegistry.All.Where(i => i.EntityDamage > 0 && i.OnHit.Any(p => p.Effect == Burning && p.Chance >= 1f)).ToList();
        Assert.NotEmpty(blades);
        foreach (var blade in blades)
        {
            int LostBy(string kind, out bool alight)
            {
                var mob = new StillMob(new Vector3(8.5f, 1.6f, 8.5f), kind);
                Assert.True(Strikes().StrikeMob(mob, 5, mob.Position - Vector3.UnitX, weapon: blade, blow: MobBlow.Melee));
                alight = mob.Effects.IsActive(burning);
                return mob.MaxHealth - mob.Health;
            }
            var brute = LostBy("hellbrute", out var bruteAlight);
            var goblin = LostBy("goblin", out var goblinAlight);
            Assert.Equal(goblin, brute);
            Assert.True(goblinAlight, $"{blade.Name} never set a goblin alight");
            Assert.False(bruteAlight, $"{blade.Name} set a hellbrute alight");
        }
    }
}
