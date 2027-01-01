using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The critters' rules.</summary>
public sealed class CritterTests
{
    public CritterTests() => TestContent.EnsureLoaded();

    private static readonly WildlifeKind[] Critters =
        System.Enum.GetValues<WildlifeKind>().Where(WildlifeSpecies.IsCritter).ToArray();

    private static Animal SpawnAt(WildlifeManager manager, WildlifeKind kind, Vector3 center) =>
        manager.Spawn(WildlifeSpecies.NameOf(kind), center, spawnIn: false)!;

    [Fact]
    public void CrittersFillABudgetOfTheirOwnBesideTheAnimals()
    {
        var caps = new MobCaps();
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), caps);
        var emptyHaste = caps.WildlifeSpawnHaste;
        Animal? last = null;
        for (var i = 0; i < caps.CritterCap; i++)
            last = SpawnAt(manager, WildlifeKind.Moth, new Vector3(8.5f, 2f + i, 8.5f));

        // A full swarm stops its own spawner and takes no animal's place, nor slows the herds' refill
        Assert.False(caps.AllowsCritterSpawn);
        Assert.True(caps.AllowsWildlifeSpawn);
        Assert.Equal(emptyHaste, caps.WildlifeSpawnHaste);

        // An animal is no critter: it leaves the swarm's budget as it was, and one critter gone makes room again
        SpawnAt(manager, WildlifeKind.Deer, new Vector3(4.5f, 2f, 4.5f));
        Assert.False(caps.AllowsCritterSpawn);
        last!.TakeDamage(1);
        last.BeginDying();
        Assert.True(caps.AllowsCritterSpawn);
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

    [Fact]
    public void AHurtSkullCrabComesOutAndPinchesWithPoisonWhereALeftAloneOneOnlyHides()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), new MobCaps());
        var drops = new DropManager();
        var crab = (ShellCritter)SpawnAt(manager, WildlifeKind.SkullCrab,
            new Vector3(8.5f, 1f + ShellCritter.HeightOf(WildlifeKind.SkullCrab) * 0.5f, 8.5f));
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(10.5f, 1f, 8.5f))) { Effects = new StatusEffectSet() };
        void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.05f) manager.Update(0.05f, chunks, drops, [player]);
        }

        Run(2f);
        Assert.True(crab.IsWithdrawn);
        Assert.Equal(0, player.DamageTaken);

        crab.TakeDamage(1);
        crab.Resent(player.Eye);
        Assert.True(crab.Health < crab.MaxHealth);
        Run(3f);
        Assert.False(crab.IsWithdrawn);
        Assert.True(player.DamageTaken > 0);
        Assert.NotEqual(0u, player.Effects.Mask);
    }
}
