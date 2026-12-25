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
    private const float Dt = 1f / 60f;
    private static readonly Vector3 At = new(8.5f, 6f, 8.5f);

    public GardenMobStateTests() => TestContent.EnsureLoaded();

    private static GardenMob Build(string name, GardenMobState state = default)
    {
        var mob = GardenMobManager.Build(EntityRegistry.Require(name), At, state, spawnIn: false)!;
        if (state.Dormant) mob.Hide();
        return mob;
    }

    [Fact]
    public void TheShippedModelsKeepTheirContracts()
    {
        WokenStatue.ValidateContent(EntityRegistry.Require(WokenStatue.EntityName));
        Thornling.ValidateContent(EntityRegistry.Require(Thornling.EntityName));
        SpitterBloom.ValidateContent(EntityRegistry.Require(SpitterBloom.EntityName));
        MossBoar.ValidateContent(EntityRegistry.Require(MossBoar.EntityName));
        DriftSpore.ValidateContent(EntityRegistry.Require(DriftSpore.EntityName));
    }

    [Theory]
    [InlineData(WokenStatue.EntityName)]
    [InlineData(Thornling.EntityName)]
    public void AHiddenOneGivesNothingAwayUntilABlowWakesItAndTheBlowBitesNoHarder(string name)
    {
        var mob = Build(name, new GardenMobState(Dormant: true));
        Assert.True(mob.IsConcealed);
        Assert.False(mob.ShowsHealthbar);
        // It is not pushed out of its place either, which would give it away
        mob.Shove(Vector3.UnitX, 5f);
        Assert.Equal(Vector3.Zero, mob.Velocity);

        mob.TakeDamage(3);
        Assert.Equal(mob.MaxHealth - 3, mob.Health);
        Assert.False(mob.IsConcealed);
        Assert.True(mob.ShowsHealthbar);
    }

    [Theory]
    [InlineData(SpitterBloom.EntityName)]
    [InlineData(MossBoar.EntityName)]
    [InlineData(DriftSpore.EntityName)]
    public void AKindWithNothingToHideAsNeverHides(string name) =>
        Assert.False(Build(name, new GardenMobState(Dormant: true)).IsConcealed);

    [Fact]
    public void AMirrorHidesAndComesOutWithTheServersMobAndRaisesTheSameCue()
    {
        var server = Build(WokenStatue.EntityName, new GardenMobState(Dormant: true));
        var mirror = Build(WokenStatue.EntityName);
        mirror.MirrorNet(server.PackNet());
        Assert.True(mirror.IsConcealed);
        mirror.AnimateMirror(Dt);
        Assert.False(mirror.Animation.IsPlaying(GardenMob.WakeClip));

        server.Wake();
        mirror.MirrorNet(server.PackNet());
        Assert.False(mirror.IsConcealed);
        mirror.AnimateMirror(Dt);
        Assert.True(mirror.Animation.IsPlaying(GardenMob.WakeClip));

        var cues = GardenCue.None;
        for (var i = 0; i < 180; i++)
        {
            mirror.AnimateMirror(Dt);
            cues |= mirror.TakeCues();
        }
        Assert.True(cues.HasFlag(GardenCue.Crack));
        Assert.True(cues.HasFlag(GardenCue.Step));
    }

    [Fact]
    public void ABloomsPackedFieldNamesItsFace()
    {
        foreach (var face in System.Enum.GetValues<GardenFace>())
        {
            var bloom = Build(SpitterBloom.EntityName, new GardenMobState(Face: face));
            Assert.Equal(face, SpitterBloom.FaceIn(bloom.PackNet()));
            Assert.False(GardenMob.IsHiddenIn(bloom.PackNet()));
        }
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
