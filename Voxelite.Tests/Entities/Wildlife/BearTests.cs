using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The bears: neutral to whoever keeps away, hostile to whoever comes near or hurts them, and each as common as its
/// country asks: the brown bear between the boar and the dire boar it outlasts, the polar bear mostly on the frozen
/// wasteland.
/// </summary>
public sealed class BearTests
{
    private const float Dt = 1f / 60f;

    public BearTests() => TestContent.EnsureLoaded();

    private static (WildlifeManager Manager, Bear Bear) Wild(string name)
    {
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);
        var at = new Vector3(8f, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, 8f);
        return (manager, Assert.IsType<Bear>(manager.Spawn(name, at, spawnIn: false)));
    }

    private static StubTarget PlayerAway(float blocks) => new(StubTarget.EyeAt(new Vector3(8f + blocks, 1f, 8f)));

    private static void Run(WildlifeManager manager, IReadOnlyList<IMobTarget> targets, float seconds)
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt) manager.Update(Dt, chunks, drops, targets);
    }

    [Theory]
    [InlineData(Bear.BrownName)]
    [InlineData(Bear.PolarName)]
    public void ItLeavesADistantPlayerAloneAndAttacksOneWhoComesNear(string name)
    {
        var (manager, bear) = Wild(name);
        var notice = Bear.TuningOf(bear.Kind).NoticeRangeBlocks;
        var player = PlayerAway(notice + 6f);

        Run(manager, [player], 4f);
        Assert.False(bear.IsProvoked);
        Assert.Equal(0, player.DamageTaken);

        player.Eye = StubTarget.EyeAt(new Vector3(bear.Position.X + notice - 2f, 1f, bear.Position.Z));
        Run(manager, [player], 0.5f);
        Assert.True(bear.IsProvoked, "coming near did not turn it");
        Assert.Equal(0, player.DamageTaken);
        Run(manager, [player], 7f);
        Assert.True(player.DamageTaken > 0, "it never struck");
    }

    [Fact]
    public void AShotFromAfarTurnsItOnWhoeverFiredIt()
    {
        var (manager, bear) = Wild(Bear.BrownName);
        var player = PlayerAway(Bear.TuningOf(bear.Kind).NoticeRangeBlocks + 3f);
        bear.Resent(player.Eye);
        Run(manager, [player], 8f);
        Assert.True(player.DamageTaken > 0, "it never went for them");
    }

    [Fact]
    public void AJumpOrAStepAsideClearsItsSlam()
    {
        var under = StubTarget.EyeAt(new Vector3(0f, 1f, 0f));
        var point = new Vector3(0f, 1f, 0f);
        Assert.True(Bear.InSlam(point, under));
        Assert.False(Bear.InSlam(point, under + new Vector3(0f, PlayerPhysics.JumpSpeed * PlayerPhysics.JumpSpeed / (2f * PlayerPhysics.Gravity), 0f)));
        Assert.False(Bear.InSlam(point, under + new Vector3(BearConfig.SlamRadiusBlocks + 0.5f, 0f, 0f)));
    }

    // The share of a biome's daytime spawn rolls that pick the species
    private static float ShareOf(WildlifeKind kind, Biome biome, bool highland)
    {
        const int rolls = 20000;
        return Enumerable.Range(0, rolls).Count(i =>
            WildlifeSpawnRules.Pick(biome, nearWater: false, i / (float)rolls, _ => true, highland)?.Kind == kind) / (float)rolls;
    }

    [Fact]
    public void TheBrownBearIsRarerThanABoarButCommonerAndTougherThanADireBoar()
    {
        var share = ShareOf(WildlifeKind.BrownBear, Biome.Forest, highland: false);
        Assert.True(share < ShareOf(WildlifeKind.Boar, Biome.Forest, highland: false));
        Assert.True(share > 2f * ShareOf(WildlifeKind.DireBoar, Biome.Forest, highland: false));
        Assert.True(EntityRegistry.Require(Bear.BrownName).MaxHealth > EntityRegistry.Require(Boar.DireEntityName).MaxHealth);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePolarBearIsMetInTheTaigaAndMoreOftenInTheFrostlands(bool highland)
    {
        var frozen = ShareOf(WildlifeKind.PolarBear, Biome.Frozen, highland);
        var taiga = ShareOf(WildlifeKind.PolarBear, Biome.Taiga, highland);
        Assert.True(frozen > taiga, $"frozen {frozen}, taiga {taiga}");
        if (!highland) Assert.True(taiga > 0f);
    }
}
