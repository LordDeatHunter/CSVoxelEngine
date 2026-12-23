using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The frost lands' lesser hunters: the frost stalker hunts in packs in the open where the jungle's hunts alone and
/// hidden, warns with its crouch and leaves frostburn with its bite; the frost wisp floats after a player instead of
/// guarding a spot, its bolt hurts and chills, and its nearness alone drains warmth without touching health. Both
/// live on the frozen wasteland far more than in the taiga.
/// </summary>
public sealed class FrostMobTests
{
    public FrostMobTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static ChunkManager Snowfield() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("igloo_bricks").Id);

    private static T Placed<T>(WildlifeManager manager, string entity, float x, float z, float lift = 0f) where T : Animal =>
        Assert.IsType<T>(manager.Spawn(entity, new Vector3(x, 1f + lift + WildlifeSpecies.HeightOf(entity) * 0.5f, z),
            spawnIn: false));

    private static StubTarget PlayerAt(float x, float z, StatusEffectSet? effects = null) =>
        new(StubTarget.EyeAt(new Vector3(x, 1f, z))) { Effects = effects };

    private static void Run(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float seconds)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
            manager.Update(Dt, chunks, drops, targets);
    }

    private static float Weight(WildlifeKind kind, Biome biome) => WildlifeSpawnRules.All
        .Where(r => r.Kind == kind && r.LivesIn(biome, nearWater: false))
        .Sum(r => r.Weight);

    [Theory]
    [InlineData(WildlifeKind.FrostStalker)]
    [InlineData(WildlifeKind.FrostWisp)]
    public void TheyLiveOnTheFrozenWastelandFarMoreThanInTheTaigaAndNowhereElse(WildlifeKind kind)
    {
        Assert.True(Weight(kind, Biome.Frozen) > Weight(kind, Biome.Taiga) * 2f);
        Assert.True(Weight(kind, Biome.Taiga) > 0f);
        foreach (var biome in Enum.GetValues<Biome>())
            if (biome is not (Biome.Frozen or Biome.Taiga)) Assert.Equal(0f, Weight(kind, biome));
    }

    [Fact]
    public void TheFrostStalkerHuntsInAPackInTheOpenWhereTheJungleStalkerHuntsAloneAndHidden()
    {
        Assert.True(WildlifeSpecies.GroupOf(WildlifeKind.FrostStalker).Min > WildlifeSpecies.GroupOf(WildlifeKind.JungleStalker).Max,
            "a frost stalker never hunts alone");

        var manager = NewManager();
        var pale = Placed<JungleStalker>(manager, JungleStalker.FrostEntityName, 8f, 8f);
        var dark = Placed<JungleStalker>(manager, JungleStalker.EntityName, -8f, -8f);
        Assert.Equal(WildlifeKind.FrostStalker, pale.Kind);
        Assert.True(pale.IsRevealed);
        Assert.False(dark.IsRevealed);
        // Only the frost stalker's bite leaves an effect, and it comes back for the next one sooner
        Assert.True(JungleStalker.TuningOf(pale.Kind).PounceCooldownSeconds < JungleStalker.TuningOf(dark.Kind).PounceCooldownSeconds);
        Assert.NotNull(pale.StrikeEffect);
        Assert.Null(dark.StrikeEffect);
    }

    [Fact]
    public void AFrostStalkersPounceIsWarnedByACrouchAndItsBiteLeavesFrostburn()
    {
        var chunks = Snowfield();
        var manager = NewManager();
        var stalker = Placed<JungleStalker>(manager, JungleStalker.FrostEntityName, 8f, 8f);
        var tuning = JungleStalker.TuningOf(WildlifeKind.FrostStalker);
        var effects = new StatusEffectSet();
        var player = PlayerAt(8f + (tuning.PounceMinBlocks + tuning.PounceRangeBlocks) * 0.5f, 8f, effects);

        var crouched = false;
        for (var t = 0f; t < 12f && player.DamageTaken == 0; t += Dt)
        {
            Run(manager, chunks, [player], Dt);
            if (stalker.IsCrouching)
            {
                crouched = true;
                Assert.Equal(0, player.DamageTaken);
            }
        }

        Assert.True(crouched, "the crouch should come before the blow");
        Assert.True(player.DamageTaken > 0, "a player who stands still should be bitten");
        Assert.True(effects.IsActive(StatusEffectRegistry.Require(FrostMobConfig.StalkerBiteEffect)), "the bite should leave frostburn");
    }

    [Fact]
    public void AFrostWispFloatsAfterAPlayerInsteadOfGuardingASpot()
    {
        var chunks = Snowfield();
        var manager = NewManager();
        var wisp = Placed<FrostWisp>(manager, FrostWisp.EntityName, 2f, 2f, lift: 1.5f);
        var start = wisp.Position;
        var player = PlayerAt(2f + FrostMobConfig.WispNoticeRangeBlocks * 0.8f, 2f);
        Assert.True(wisp.Heeds([player]));

        Run(manager, chunks, [player], 8f);
        var gap = Vector2.Distance(new Vector2(wisp.Position.X, wisp.Position.Z), new Vector2(player.Eye.X, player.Eye.Z));
        Assert.True(gap < FrostMobConfig.WispDrainRadiusBlocks, $"it should close in to where its cold reaches, gap {gap:0.0}");
        Assert.True(Vector3.Distance(start, wisp.Position) > FrostMobConfig.WispNoticeRangeBlocks * 0.4f);

        // Nobody it could hurt in range: it does not hunt
        var far = PlayerAt(wisp.Position.X + FrostMobConfig.WispNoticeRangeBlocks * 1.5f, wisp.Position.Z);
        Assert.False(wisp.Heeds([far]));
        var flier = PlayerAt(wisp.Position.X + 2f, wisp.Position.Z);
        flier.IsFlying = true;
        Assert.False(wisp.Heeds([flier]));
    }

    [Fact]
    public void AFrostWispsBoltHurtsAndChillsTheOneItHits()
    {
        var chunks = Snowfield();
        var manager = NewManager();
        var wisp = Placed<FrostWisp>(manager, FrostWisp.EntityName, 2f, 2f, lift: 1.5f);
        // Out of its drain, inside its bolt range: the cold on the gauge then is the bolt's
        var distance = (FrostMobConfig.WispDrainRadiusBlocks + FrostMobConfig.WispBoltRangeBlocks) * 0.5f + 1f;
        var player = PlayerAt(2f + distance, 2f);

        var flew = false;
        for (var t = 0f; t < 10f && player.DamageTaken == 0; t += Dt)
        {
            // The player backs off as it comes, keeping out of its drain
            player.Eye = player.Eye with { X = wisp.Position.X + distance };
            Run(manager, chunks, [player], Dt);
            flew |= manager.FrostBolts.Count > 0;
            if (player.DamageTaken == 0) Assert.Equal(0f, player.Chilled);
        }

        Assert.True(flew, "a wisp with a player in range should cast");
        Assert.True(player.DamageTaken > 0, "the bolt should reach a player in its range");
        Assert.True(player.Chilled > 0f, "the bolt should chill the one it hits");
    }

    [Fact]
    public void StandingNearAFrostWispDrainsWarmthButNeverHealthAndStopsOutOfItsReach()
    {
        var wisp = new Vector3(4f, 3f, 4f);
        Assert.True(FrostWisp.DrainReaches(wisp, StubTarget.EyeAt(new Vector3(4f + FrostMobConfig.WispDrainRadiusBlocks * 0.5f, 1f, 4f))));
        Assert.False(FrostWisp.DrainReaches(wisp, StubTarget.EyeAt(new Vector3(4f + FrostMobConfig.WispDrainRadiusBlocks + 2f, 1f, 4f))));

        // The drain alone, billed by the frost attacks: a wisp, a player beside it, one out of reach, one immune
        var manager = NewManager();
        var body = Placed<FrostWisp>(manager, FrostWisp.EntityName, 4f, 4f, lift: 1.5f);
        var near = PlayerAt(5f, 4f);
        var far = PlayerAt(4f + FrostMobConfig.WispDrainRadiusBlocks + 3f, 4f);
        var immune = PlayerAt(4f, 5f);
        immune.IsFlying = true;
        var frost = new FrostAttacks((_, _, _, _, _, _, _) => true);
        var chunks = Snowfield();
        for (var t = 0f; t < 2f; t += Dt)
            frost.Update(Dt, chunks, [near, far, immune], [body], null, null);

        Assert.Equal(FrostMobConfig.WispDrainPerSecond * 2f, near.Chilled, 2);
        Assert.Equal(0f, far.Chilled);
        Assert.Equal(0f, immune.Chilled);
        Assert.Equal(0, near.DamageTaken);

        // Two wisps drain faster than one
        var second = Placed<FrostWisp>(manager, FrostWisp.EntityName, 6f, 4f, lift: 1.5f);
        var between = PlayerAt(5f, 4f);
        for (var t = 0f; t < 2f; t += Dt)
            frost.Update(Dt, chunks, [between], [body, second], null, null);
        Assert.True(between.Chilled > near.Chilled * 1.5f);
    }
}
