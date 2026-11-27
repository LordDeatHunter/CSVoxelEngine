using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The critters' rules: one hit point, never noticing anybody, never a champion, keeping their hours when they spawn
/// and fading out when the hours end, and each on the wire as its own kind.
/// </summary>
public sealed class CritterTests
{
    private const float Dt = 1f / 60f;

    public CritterTests() => TestContent.EnsureLoaded();

    private static readonly WildlifeKind[] Critters =
        [WildlifeKind.Firefly, WildlifeKind.Butterfly, WildlifeKind.Beetle, WildlifeKind.Frog];

    private static WildlifeManager NewManager() =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);

    private static Animal SpawnAt(WildlifeManager manager, WildlifeKind kind, Vector3 center) =>
        manager.Spawn(WildlifeSpecies.NameOf(kind), center, spawnIn: false)!;

    [Fact]
    public void EveryCritterHasOneHitPointAndNeverNoticesAnybody()
    {
        var manager = NewManager();
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(8.5f, 1f, 8.5f)));
        foreach (var kind in Critters)
        {
            Assert.True(WildlifeSpecies.IsCritter(kind));
            var critter = SpawnAt(manager, kind, new Vector3(8.5f, 1.5f, 8.5f));
            Assert.False(critter.Heeds([player]), $"{kind} noticed a player standing on it");
            Assert.True(critter.Ignores(player));
            critter.TakeDamage(1);
            Assert.True(critter.IsDead, $"{kind} lived through one point of damage");
        }

        Assert.False(WildlifeSpecies.IsCritter(WildlifeKind.Deer));
    }

    [Fact]
    public void ASpawnKeepsTheCrittersHours()
    {
        // A night critter is never picked by day, a day critter never by night, at any roll
        for (var i = 0; i < 400; i++)
        {
            var roll = i / 400f;
            Assert.NotEqual(WildlifeKind.Firefly,
                WildlifeSpawnRules.Pick(Biome.Forest, nearWater: true, roll, _ => true, night: 0f)?.Kind);
            Assert.NotEqual(WildlifeKind.Butterfly,
                WildlifeSpawnRules.Pick(Biome.Forest, nearWater: true, roll, _ => true, night: 1f)?.Kind);
            Assert.NotEqual(WildlifeKind.Beetle,
                WildlifeSpawnRules.Pick(Biome.Desert, nearWater: false, roll, _ => true, night: 1f)?.Kind);
        }

        // ...and each is picked in its own hours
        var nightPicks = Enumerable.Range(0, 400)
            .Select(i => WildlifeSpawnRules.Pick(Biome.Forest, true, i / 400f, _ => true, night: 1f)?.Kind);
        var dayPicks = Enumerable.Range(0, 400)
            .Select(i => WildlifeSpawnRules.Pick(Biome.Forest, true, i / 400f, _ => true, night: 0f)?.Kind);
        Assert.Contains(WildlifeKind.Firefly, nightPicks.OfType<WildlifeKind>());
        Assert.Contains(WildlifeKind.Butterfly, dayPicks.OfType<WildlifeKind>());
        // A spawn turn that picks a critter places a group of it
        foreach (var kind in Critters)
            Assert.True(WildlifeSpecies.GroupOf(kind).Max > 1, $"{kind} comes alone");
    }

    [Fact]
    public void ACritterOutOfItsHoursFadesOutAndAnAnimalAboutAllDayStays()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var player = new List<IMobTarget> { new StubTarget(StubTarget.EyeAt(new Vector3(8.5f, 1f, 4.5f))) };
        var firefly = SpawnAt(manager, WildlifeKind.Firefly, new Vector3(8.5f, 2f, 8.5f));
        var frog = SpawnAt(manager, WildlifeKind.Frog, new Vector3(10.5f, 1.2f, 8.5f));
        var drops = new DropManager();

        // At night the firefly keeps flying
        for (var t = 0f; t < 0.5f; t += Dt)
            manager.Update(Dt, chunks, drops, player, night: 1f);
        Assert.False(firefly.IsDying);

        // Come the day it fades out, dropping nothing, while the frog, about at every hour, stays
        for (var t = 0f; t < 0.5f; t += Dt)
            manager.Update(Dt, chunks, drops, player, night: 0f);
        Assert.True(firefly.IsDying || firefly.IsDead || !manager.Mobs.Contains(firefly));
        Assert.False(frog.IsDying);
        Assert.Empty(drops.Drops);
    }

    [Fact]
    public void EachCritterIsItsOwnKindOnTheWire()
    {
        var seen = new HashSet<NetEntityKind>();
        foreach (var kind in Critters)
        {
            var net = NetEntity.KindOf(kind);
            Assert.True(seen.Add(net));
            Assert.True(NetEntity.TryGetWildlife(net, out var back));
            Assert.Equal(kind, back);
        }
    }
}
