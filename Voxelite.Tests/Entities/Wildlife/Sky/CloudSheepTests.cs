using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife.Sky;

/// <summary>The cloud sheep, driven headless.</summary>
public sealed class CloudSheepTests
{
    public CloudSheepTests() => TestContent.EnsureLoaded();

    private static WildlifeManager NewManager(params Mob[] others) =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null, others);

    private static CloudSheep At(WildlifeManager manager, float x, float z) =>
        (CloudSheep)manager.Spawn(CloudSheep.EntityName, SkyIsle.Standing(x, z, CloudSheepConfig.Height), spawnIn: false)!;

    private static readonly IMobTarget[] FarOff = [new StubTarget(new Vector3(40f, SkyIsle.FeetY, 40f)) { IsFlying = true }];

    [Fact]
    public void ItsFleeceComesOffOnceAndGrowsBack()
    {
        var isle = new SkyIsle().Lay(-10, -10, 10, 10);
        var manager = NewManager();
        var drops = new DropManager();
        var sheep = At(manager, 0f, 0f);

        Assert.True(sheep.TryShear());
        Assert.False(sheep.TryShear());
        Assert.False(sheep.IsWoolly);
        Assert.Equal(0f, CloudSheep.WoolScale(sheep.Wool));
        Assert.False(sheep.IsFleeing);

        for (var t = 0f; t < CloudSheepConfig.RegrowSeconds * 0.5f; t += 0.05f) manager.Update(0.05f, isle.Chunks, drops, FarOff);
        Assert.InRange(sheep.Wool, 0.4f, 0.6f);
        Assert.InRange(CloudSheep.WoolScale(sheep.Wool), CloudSheepConfig.WoolSproutScale, 1f);
        Assert.False(sheep.TryShear());

        // What is left to wait comes back with a save
        var saved = MobSaveCodec.Capture(sheep, null);
        var restored = At(manager, 2f, 2f);
        restored.RestoreHabit(saved.Habit!.Value);
        Assert.Equal(sheep.Wool, restored.Wool, 2);

        for (var t = 0f; t < CloudSheepConfig.RegrowSeconds * 0.6f; t += 0.05f) manager.Update(0.05f, isle.Chunks, drops, FarOff);
        Assert.True(sheep.IsWoolly);
        Assert.Null(MobSaveCodec.Capture(sheep, null).Habit);
        Assert.True(sheep.TryShear());
    }
}
