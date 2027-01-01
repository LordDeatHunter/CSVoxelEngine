using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>The regional danger ladder (PR-12).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RegionDangerTests
{
    public RegionDangerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    [Fact]
    public void TheTierChampionAndTraitSurviveThePackAndTheWireAndAnOldEliteReadsAsAChampion()
    {
        foreach (var trait in Enum.GetValues<ChampionTrait>())
        foreach (var champion in new[] { false, true })
        for (var tier = 0; tier <= RegionDanger.MaxTier; tier++)
        {
            if (!champion && trait != ChampionTrait.None) continue;
            Assert.Equal((tier, champion, trait), RegionDanger.Unpack(RegionDanger.Pack(tier, champion, trait)));
        }

        // The byte an elite was saved as before champions: its trait in bits 2-3, no champion flag
        var oldVenomousElite = (byte)(2 | (3 << 2));
        Assert.Equal((2, true, ChampionTrait.Venomous), RegionDanger.Unpack(oldVenomousElite));

        using var writer = new PacketWriter(NetMessage.EntityList);
        var sent = new NetEntity(NetEntityKind.Goblin, 7, Vector3.One, 0f, 20, 0, 0, Vector3.Zero, 0,
            Danger: RegionDanger.Pack(2, true, ChampionTrait.Chilling));
        NetEntityCodec.Write(writer, sent);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.EntityList, reader.Message);
        var read = NetEntityCodec.Read(reader);
        Assert.Equal(sent.Danger, read.Danger);
    }
}
