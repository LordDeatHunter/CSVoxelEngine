using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

public sealed class EatingPoseTests
{
    public EatingPoseTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData("bread", false, 0f)]
    [InlineData("apple", true, -30f)]
    public void FoodReachesTheFaceAndCrumbsFollowContactOnly(string name, bool left, float pitch)
    {
        var food = ContentRegistry.RequireItem(name);
        var player = new PlayerModel { HoldingItem = !left, HoldingOffhand = left };
        var debris = new BlockDebrisSystem();
        var sounds = new WorldSounds(null, serverMode: true);
        const float yaw = -90f;
        var eye = Vector3.Zero;
        player.SetLook(yaw, pitch);
        player.Update(1f, 0f);
        Vector3 Food() => HeldItemPose.SpriteMatrix(player, food, eye, yaw, pitch, 0f, left).Translation;
        void Emit() => player.Eating.EmitBites(player, left ? (ushort)0 : food.Id, left ? food.Id : (ushort)0,
            eye, yaw, pitch, 0f, debris, sounds, local: false);

        var rest = Food();
        player.StartUseCharge(food.UsePose, left);
        Emit();
        Assert.Empty(debris.Debris);
        Assert.Empty(sounds.Pending);
        player.UpdateUseCharge(0.35f);
        var bite = Food();
        Assert.True(bite.Length() < rest.Length());
        Emit();
        Assert.NotEmpty(debris.Debris);
        Assert.All(debris.Debris, crumb => Assert.True(Vector3.Distance(crumb.Position, bite) < Vector3.Distance(crumb.Position, rest)));
        var first = debris.Debris.Count;
        Emit();
        Assert.Equal(first, debris.Debris.Count);
        var sound = Assert.Single(sounds.Pending);
        Assert.Equal(food.UseSfx, sound.Group);
        Assert.True(Vector3.Distance(sound.Position, bite) < Vector3.Distance(sound.Position, rest));
        player.UpdateUseCharge(0.8f);
        Emit();
        Assert.True(debris.Debris.Count > first);
        Assert.Equal(debris.Debris.Count / first, sounds.Pending.Count);
        player.CancelUseCharge();
        Assert.True(player.Eating.Weight > 0f);
        player.Update(1f, 0f);
        Assert.Equal(0f, player.Eating.Weight);
        Assert.False(player.ArmsSwapped);
    }

    [Fact]
    public void BandagingDoesNotTakeABite()
    {
        var player = new PlayerModel();
        player.StartUseCharge(ContentRegistry.RequireItem("bandage").UsePose);
        player.UpdateUseCharge(0.5f);
        Assert.Equal(0f, player.Eating.Weight);
    }
}
