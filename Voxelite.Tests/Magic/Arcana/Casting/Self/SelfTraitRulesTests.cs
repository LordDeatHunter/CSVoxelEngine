using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting.Self;

/// <summary>What the ring's traits add to a spell cast on yourself, each by the trait table's self text, on a server's
/// flat world.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SelfTraitRulesTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private Vector3 FeetOf(ServerPlayer mage) => mage.Position - Vector3.UnitY * Camera.EyeHeight;

    [Fact]
    public void EveryHeartWithEveryTraitCastsOnYourselfAndLeavesNothingBehind()
    {
        var (session, mage) = _s.SurvivalMage("Mage");
        using var _1 = session;
        var circles = new List<string>();
        // Every heart, base and fused, alone, doubled, and with each orb in its ring (lesser and greater by turns): every trait
        // rides on every heart this way, and every reaction (a cancel, a fusion) is in it too
        foreach (var heart in Catalog.All)
        {
            circles.Add($"{heart.Id}:_,_,_,_");
            circles.Add($"{heart.Id}:{heart.Id},{heart.Id},_,_");
            foreach (var ring in Catalog.All)
                circles.Add($"{heart.Id}:{ArcanaKeys.AspectKey(ring, 1 + circles.Count % 2)},_,_,_");
        }
        var traitsSeen = new HashSet<string>();
        var feet = FeetOf(mage);
        var cast = 0;
        foreach (var text in circles)
        {
            if (!SpellCircle.TryParse(text, out var circle) || !CircleCompiler.TryCompile(circle, out var reading, out _))
                continue;
            Assert.Equal(CircleVerdict.Ok, HeldCircles.TryBind(mage.Inventory, 0, circle, creative: true));
            foreach (var t in SelfReading.Of(reading).Traits) traitsSeen.Add(t.Trait.Id);
            mage.Status.Heal(1000);
            mage.Status.Mana.Restore(10000f);
            Assert.Equal(CastVerdict.Cast, _s.CastSelf(mage));
            Assert.False(mage.Status.IsDead, $"{text} on yourself killed its caster");
            Assert.False(mage.Context.Channel.IsHeld, $"{text} on yourself left a channel held");
            if (++cast % 8 == 0) _s.Tick();
        }
        Assert.Equal(SpellTraits.Ids.OrderBy(id => id), traitsSeen.Where(id => SpellTraits.Ids.Contains(id)).OrderBy(id => id));

        // Long after, every body is gone, every effect has run out and no cell around was written
        // Longer than the longest effect at the strongest a circle makes it, in coarse steps of world time
        for (var t = 0.0; t < 120.0 && (_s.Bodies.Count > 0 || mage.Effects.Mask != 0u); t += 0.1) _s.Tick(0.1);
        Assert.True(_s.Bodies.Count == 0 && mage.Effects.Mask == 0u, "left behind: "
            + string.Join(", ", _s.Bodies.Select(b => b.GetType().Name))
            + " / " + string.Join(", ", StatusEffectRegistry.All.Where(e => mage.Effects.IsActive(e))
                .Select(e => e.Name + " " + mage.Effects.RemainingSeconds(e))));
        var chunks = _s.World.GetChunkManager();
        for (var dx = -6; dx <= 6; dx++)
        for (var dy = 1; dy <= 4; dy++)
        for (var dz = -6; dz <= 6; dz++)
            Assert.Equal(BlockType.Air, chunks.GetBlockGlobal((int)MathF.Floor(feet.X) + dx, _s.FloorY + dy,
                (int)MathF.Floor(feet.Z) + dz));
    }
}
