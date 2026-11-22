using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>
/// The regional danger ladder (plans/PROGRESSION.md PR-12): the tier is a pure function of where a mob spawns, never
/// falls with distance from the origin or with depth, is the highest of its parts, and only tiers 2 and up roll elites;
/// a tier scales a mob's pool and blows, an armored elite turns part of a blow aside and a swift one moves faster, and
/// the tier and trait survive the wire.
/// </summary>
[Collection("Worldgen seed")]
public sealed class RegionDangerTests
{
    public RegionDangerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    [Fact]
    public void TheTierNeverFallsWithDistanceOrDepthAndIsTheHighestOfItsParts()
    {
        var previous = 0;
        for (var d = 0f; d < MobConfig.RegionFarRadiusBlocks * 1.5f; d += 50f)
        {
            var tier = RegionDanger.DistanceTier(new Vector3(d, 20f, 0f));
            Assert.True(tier >= previous);
            previous = tier;
        }
        Assert.Equal(0, RegionDanger.DistanceTier(Vector3.Zero));
        Assert.Equal(RegionDanger.MaxTier, previous);

        previous = 0;
        for (var y = 40f; y > WorldGenerationConfig.BarrierTopY - 10f; y -= 8f)
        {
            var tier = RegionDanger.DepthTier(y);
            Assert.True(tier >= previous, $"depth {y}");
            previous = tier;
        }
        Assert.Equal(RegionDanger.MaxTier, previous);

        foreach (var at in new[] { new Vector3(100f, 20f, 50f), new Vector3(2000f, -200f, -900f), new Vector3(-3000f, 10f, 40f) })
        {
            var tier = RegionDanger.TierAt(at);
            Assert.Equal(tier, RegionDanger.TierAt(at));
            Assert.True(tier >= RegionDanger.DistanceTier(at) && tier >= RegionDanger.DepthTier(at.Y)
                        && tier >= RegionDanger.BiomeTier(at));
        }
    }

    [Fact]
    public void OnlyTheUpperTiersRollElitesAndTheTopOneMost()
    {
        for (var tier = 0; tier < 2; tier++)
            Assert.Equal(EliteTrait.None, RegionDanger.RollElite(tier, 0f, 0.5f));
        Assert.True(RegionDanger.EliteChance(3) > RegionDanger.EliteChance(2));
        Assert.True(RegionDanger.EliteChance(2) > 0f);
        Assert.NotEqual(EliteTrait.None, RegionDanger.RollElite(2, 0f, 0.99f));
        Assert.Equal(EliteTrait.None, RegionDanger.RollElite(3, 0.999f, 0.5f));
    }

    [Fact]
    public void ATierScalesThePoolAndTheBlowsAndTheTraitsDoWhatTheySay()
    {
        var goblin = new Goblin(EntityRegistry.Require("goblin"), new Vector3(8.5f, 2f, 8.5f), ammo: 0, spawnIn: false);
        var basePool = goblin.MaxHealth;
        var baseBlow = goblin.DangerDamage(10);
        var baseMove = goblin.MoveFactor;

        goblin.SetDanger(3, EliteTrait.Armored);
        Assert.True(goblin.MaxHealth > basePool);
        Assert.True(goblin.DangerDamage(10) > baseBlow);
        Assert.True(goblin.ScaleDamage(10, Vector3.Zero) < 10);
        Assert.StartsWith("Elite", goblin.LabelName);

        goblin.SetDanger(3, EliteTrait.Swift);
        Assert.True(goblin.MoveFactor > baseMove);
        Assert.Equal(10, goblin.ScaleDamage(10, Vector3.Zero));
    }

    [Fact]
    public void TheTierAndTraitSurviveThePackAndTheWire()
    {
        foreach (var elite in new[] { EliteTrait.None, EliteTrait.Armored, EliteTrait.Swift, EliteTrait.Venomous })
        for (var tier = 0; tier <= RegionDanger.MaxTier; tier++)
            Assert.Equal((tier, elite), RegionDanger.Unpack(RegionDanger.Pack(tier, elite)));

        using var writer = new PacketWriter(NetMessage.EntityList);
        var sent = new NetEntity(NetEntityKind.Goblin, 7, Vector3.One, 0f, 20, 0, 0, Vector3.Zero, 0,
            Danger: RegionDanger.Pack(2, EliteTrait.Venomous));
        NetEntityCodec.Write(writer, sent);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.EntityList, reader.Message);
        var read = NetEntityCodec.Read(reader);
        Assert.Equal(sent.Danger, read.Danger);
    }
}
