using System.Numerics;
using System.Text.Json;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Garden;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>What the Lost Garden's mobs share: the shipped models keep their contracts, a hidden one gives nothing away
/// until it wakes, a client's mirror follows its hiding and its pose from the packed field, and a save brings back how it
/// was placed.</summary>
public sealed class GardenMobStateTests
{
    private static readonly Vector3 At = new(8.5f, 6f, 8.5f);

    public GardenMobStateTests() => TestContent.EnsureLoaded();

    private static GardenMob Build(string name, GardenMobState state = default)
    {
        var mob = GardenMobManager.Build(EntityRegistry.Require(name), At, state, spawnIn: false)!;
        if (state.Dormant) mob.Hide();
        return mob;
    }

    [Fact]
    public void ASaveKeepsTheHidingTheFaceTheHarryingAndTheHomeHeight()
    {
        GardenMob[] mobs =
        [
            Build(WokenStatue.EntityName, new GardenMobState(Dormant: true)),
            Build(WokenStatue.EntityName),
            Build(SpitterBloom.EntityName, new GardenMobState(Face: GardenFace.WallNorth)),
            Build(MossBoar.EntityName, new GardenMobState(Harry: true)),
            Build(DriftSpore.EntityName, new GardenMobState(HomeHeight: 9.25f)),
        ];
        foreach (var mob in mobs)
        {
            var json = JsonSerializer.Serialize(MobSaveCodec.Capture(mob, null), PlayerSaveCodec.Options);
            var saved = JsonSerializer.Deserialize<EntitySaveData.MobData>(json, PlayerSaveCodec.Options)!;
            Assert.Equal(mob.State, MobSaveCodec.GardenStateOf(saved.Garden));
            var back = Build(mob.Type.Name, MobSaveCodec.GardenStateOf(saved.Garden));
            Assert.Equal(mob.State, back.State);
            Assert.Equal(mob.IsConcealed, back.IsConcealed);
        }
    }
}
