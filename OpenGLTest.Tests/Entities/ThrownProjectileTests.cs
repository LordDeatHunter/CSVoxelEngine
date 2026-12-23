using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Items;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Entities;

public sealed class ThrownProjectileTests
{
    public ThrownProjectileTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ChargeScalesDamageFromHalfToFull()
    {
        var full = ThrownProjectile.DamageFor(4f, 1f);
        Assert.Equal((int)MathF.Round(4f, MidpointRounding.AwayFromZero), full);
        Assert.Equal((int)MathF.Round(2f, MidpointRounding.AwayFromZero), ThrownProjectile.DamageFor(4f, 0f));
        Assert.True(ThrownProjectile.DamageFor(4f, 1f) > ThrownProjectile.DamageFor(4f, 0f));
        Assert.Equal(ThrownProjectile.DamageFor(4f, 0.5f),
            (int)MathF.Round(4f * ThrownProjectile.ChargeFactor(0.5f), MidpointRounding.AwayFromZero));
    }

    [Fact]
    public void HarmlessThrowStaysHarmlessAtAnyCharge()
    {
        Assert.Equal(0, ThrownProjectile.DamageFor(0f, 0f));
        Assert.Equal(0, ThrownProjectile.DamageFor(0f, 1f));
    }

    [Fact]
    public void LaunchSpeedScalesWithCharge()
    {
        var slow = ThrownProjectile.LaunchVelocity(Vector3.UnitX, 0f).Length();
        var fast = ThrownProjectile.LaunchVelocity(Vector3.UnitX, 1f).Length();
        Assert.True(fast > slow);
        Assert.Equal(fast * PlayerConfig.ThrowMinCharge, slow, precision: 3);
    }

    [Fact]
    public void ThrowableFlagFollowsThrowDamagePresence()
    {
        var spec = new ItemFactory.ItemSpec(7, "x", "t", ItemUseAction.None,
            0, 0, 0, 1f, 0, 0f, 1, 1, 1, ItemAnimationMode.None, 8f,
            Vector3.Zero, Vector3.Zero, 1f, false, 0.5f, 300f, AttackPattern.Punch, 0.5f, 1f, null, "x");
        Assert.False(ItemFactory.Create("plain", spec).IsThrowable);
        var harmless = spec with { ThrowDamage = 0f };
        Assert.True(ItemFactory.Create("mud", harmless).IsThrowable);
    }

    [Fact]
    public void RequestedThrowablesAreThrowableWithOrderedDamage()
    {
        var snow = ContentRegistry.RequireItem("snow");
        var mud = ContentRegistry.RequireItem("mudball");
        var flint = ContentRegistry.RequireItem("flint");
        var obsidian = ContentRegistry.RequireItem("obsidian");
        Assert.True(snow.IsThrowable && mud.IsThrowable && flint.IsThrowable && obsidian.IsThrowable);
        Assert.Equal(snow.ThrowDamage, mud.ThrowDamage);
        Assert.True(flint.ThrowDamage > snow.ThrowDamage);
        Assert.True(obsidian.ThrowDamage > flint.ThrowDamage);
    }

    [Fact]
    public void ProjectileHitsSlimeInPathAndMissesBeyondWall()
    {
        var (chunks, _) = MeshTestWorld.WalledArea();
        var slimeType = EntityRegistry.Require("slime");
        var slime = new Slime(slimeType, new Vector3(3f, 0.5f, 0.5f));
        var projectile = new ThrownProjectile(1, new Vector3(0f, 0.5f, 0.5f), new Vector3(20f, 2f, 0f), 2f, 1f);
        var alive = true;
        Mob? hit = null;
        for (var i = 0; i < 120 && alive && hit == null; i++)
            alive = projectile.Update(1f / 60f, chunks, [slime], out hit);
        Assert.NotNull(hit);
        Assert.Same(slime, hit);

        var wallChunks = MeshTestWorld.WalledArea().Manager;
        wallChunks.Chunks[Vector3.Zero].SetBlockRaw(2, 0, 0,
            ContentRegistry.RequireBlock("stone").Id, 0);
        var blocked = new ThrownProjectile(1, new Vector3(0f, 0.5f, 0.5f), new Vector3(20f, 2f, 0f), 2f, 1f);
        var far = new Slime(slimeType, new Vector3(5f, 0.5f, 0.5f));
        Mob? wallHit = null;
        var wallAlive = true;
        for (var i = 0; i < 120 && wallAlive && wallHit == null; i++)
            wallAlive = blocked.Update(1f / 60f, wallChunks, [far], out wallHit);
        Assert.Null(wallHit);
        Assert.False(wallAlive);
    }

    public static TheoryData<float, float, float> Headings => new()
    {
        { 0f, 0f, -1f }, { 1f, 0f, 0f }, { 0.3f, -0.8f, 0.5f }, { 0f, 1f, 0f }, { 0f, -1f, 0f }, { -4f, 2f, 7f },
    };

    [Theory]
    [MemberData(nameof(Headings))]
    public void AnAlignedProjectilePointsItsTipAlongItsVelocityWithoutDistortingTheSprite(float x, float y, float z)
    {
        var velocity = new Vector3(x, y, z) * 13f;
        var rotation = ThrownProjectile.AlignedRotation(velocity);

        var tip = Vector3.TransformNormal(Vector3.Normalize(new Vector3(1f, 1f, 0f)), rotation);
        Assert.True(Vector3.Dot(tip, Vector3.Normalize(velocity)) > 0.9999f);
        Assert.Equal(1f, rotation.GetDeterminant(), 3);
        // A pure rotation keeps lengths, so the sprite is neither squashed nor mirrored
        Assert.Equal(1f, Vector3.TransformNormal(Vector3.UnitZ, rotation).Length(), 3);
        Assert.Equal(1f, Vector3.TransformNormal(Vector3.UnitX, rotation).Length(), 3);
    }

    [Theory]
    [MemberData(nameof(Headings))]
    public void AHeldModelAuthoredTipUpFliesTipFirstLikeASprite(float x, float y, float z)
    {
        // The model stands in for the sprite in the sprite's space, so the one aligned rotation serves both
        var velocity = new Vector3(x, y, z) * 13f;
        var drawn = HeldModel.ToSpriteSpace * ThrownProjectile.AlignedRotation(velocity);

        var tip = Vector3.TransformNormal(Vector3.UnitY, drawn);
        Assert.True(Vector3.Dot(tip, Vector3.Normalize(velocity)) > 0.9999f);
        Assert.Equal(1f, drawn.GetDeterminant(), 3);
    }

    [Theory]
    [MemberData(nameof(Headings))]
    public void AWoundUpPointFirstItemLiesAlongTheAimInThePalm(float x, float y, float z)
    {
        var aim = Vector3.Normalize(new Vector3(x, y, z));
        var hand = Matrix4x4.CreateRotationY(0.7f) * Matrix4x4.CreateTranslation(3f, 20f, -5f);
        var held = HeldItemPose.Pose(hand, Item.ComposeDisplay(new Vector3(10f, -90f, 45f), Vector3.Zero, 1.3f), 0.5f,
            HeldItemPose.HeldItemGrip);

        // At rest the aim changes nothing; fully cocked the tip (the sprite's diagonal) is on the aim, as it will fly
        Assert.Equal(held, HeldItemPose.Aimed(held, hand, 0f, aim, 0.65f, HeldItemPose.HeldItemGrip));
        var cocked = HeldItemPose.Aimed(held, hand, 1f, aim, 0.65f, HeldItemPose.HeldItemGrip);
        var tip = Vector3.Normalize(Vector3.TransformNormal(new Vector3(1f, 1f, 0f), cocked));
        Assert.True(Vector3.Dot(tip, aim) > 0.999f);
        // Its size in the hand is kept, and the spot the hand grips never leaves the palm on the way there
        Assert.Equal(0.65f, Vector3.TransformNormal(Vector3.UnitZ, cocked).Length(), 3);
        var palm = Vector3.Transform(HeldItemPose.HeldItemGrip, hand);
        Assert.True(Matrix4x4.Invert(held, out var toItem));
        var gripped = Vector3.Transform(palm, toItem);
        foreach (var weight in new[] { 0.3f, 0.7f, 1f })
        {
            var turning = HeldItemPose.Aimed(held, hand, weight, aim, 0.65f, HeldItemPose.HeldItemGrip);
            Assert.True(Vector3.Distance(Vector3.Transform(gripped, turning), palm) < 1e-3f);
        }
    }

    [Fact]
    public void OnlyTheFirstPersonViewBringsAWoundUpItemTowardTheLineOfSight()
    {
        var aim = Vector3.Normalize(new Vector3(1f, 0.2f, 0.4f));
        // A cocked hand beside and behind the eye
        var palm = new Vector3(-0.3f, 0.1f, 0.5f);
        static float OffAxis(Vector3 point, Vector3 axis) => (point - axis * Vector3.Dot(point, axis)).Length();

        // The shoulder camera and a remote player (no first-person back shift) see the item where the hand has it
        Assert.Equal(Vector3.Zero, HeldItemPose.FirstPersonAimShift(palm, aim, 0f));

        var shifted = palm + HeldItemPose.FirstPersonAimShift(palm, aim, PlayerModel.FirstPersonBodyBack);
        Assert.True(Vector3.Dot(shifted, aim) > Vector3.Dot(palm, aim));
        Assert.True(OffAxis(shifted, aim) < OffAxis(palm, aim));
        // It stays on the hand's side of the view rather than crossing it
        Assert.True(Vector3.Dot(shifted - aim * Vector3.Dot(shifted, aim), palm - aim * Vector3.Dot(palm, aim)) > 0f);

        // Half way through the glide to the shoulder camera, half the move
        var half = HeldItemPose.FirstPersonAimShift(palm, aim, PlayerModel.FirstPersonBodyBack * 0.5f);
        Assert.Equal((shifted - palm).Length() * 0.5f, half.Length(), 4);
    }

    [Fact]
    public void AReleaseBeforeTheNeededChargeThrowsNothing()
    {
        var javelin = ContentRegistry.RequireItem("javelin");
        var flint = ContentRegistry.RequireItem("flint");
        Assert.True(javelin.ThrowChargeNeeded > 0f);

        Assert.False(javelin.ThrowsAt(javelin.ThrowChargeNeeded * 0.9f));
        Assert.True(javelin.ThrowsAt(javelin.ThrowChargeNeeded));
        Assert.True(javelin.ThrowsAt(1f));
        // An item that names no wind-up leaves on any release; one that cannot be thrown never does
        Assert.True(flint.ThrowsAt(0f));
        Assert.False(ContentRegistry.RequireItem("bandage").ThrowsAt(1f));
    }

    [Fact]
    public void OnlyTheJavelinFliesPointFirst()
    {
        var javelin = ContentRegistry.RequireItem("javelin");
        Assert.True(javelin.IsThrowable && javelin.ThrowAligned);
        Assert.False(ContentRegistry.RequireItem("flint").ThrowAligned);
        Assert.Equal(ThrowFlight.Point, new ThrownProjectile(javelin.Id, Vector3.Zero, Vector3.UnitX, 1f, 1f).Flight);
        Assert.Equal(ThrowFlight.Spin,
            new ThrownProjectile(ContentRegistry.RequireItem("flint").Id, Vector3.Zero, Vector3.UnitX, 1f, 1f).Flight);
    }

    [Theory]
    [MemberData(nameof(Headings))]
    public void ATumblingProjectileTurnsEndOverEndInThePlaneItFliesIn(float x, float y, float z)
    {
        var velocity = new Vector3(x, y, z) * 13f;
        Vector3 TipAt(float angle) =>
            Vector3.TransformNormal(Vector3.UnitY, HeldModel.ToSpriteSpace * ThrownProjectile.TumbleRotation(velocity, angle));

        // It starts level, pointing the way it flies over the ground when it flies over any
        var start = TipAt(0f);
        Assert.Equal(0f, start.Y, 4);
        var level = new Vector3(x, 0f, z);
        if (level.LengthSquared() > 0f) Assert.True(Vector3.Dot(start, Vector3.Normalize(level)) > 0.9999f);

        // The leading end dips first, and a quarter turn later it points straight down
        Assert.True(TipAt(0.3f).Y < 0f);
        Assert.True(Vector3.Dot(TipAt(MathF.PI / 2f), -Vector3.UnitY) > 0.9999f);

        // It never leaves the vertical plane it started in, and stays a pure rotation
        var across = Vector3.Cross(start, Vector3.UnitY);
        for (var angle = 0f; angle < MathF.Tau; angle += 0.37f)
        {
            Assert.Equal(0f, Vector3.Dot(TipAt(angle), across), 4);
            Assert.Equal(1f, ThrownProjectile.TumbleRotation(velocity, angle).GetDeterminant(), 3);
        }
    }

    [Fact]
    public void AFlightModelIsWhatAnItemLooksLikeInTheAirAndNowhereElse()
    {
        var flyers = ItemRegistry.All.Where(item => item.ThrowModel != null).ToList();
        Assert.Contains(flyers, item => item.ThrowModel!.Flight == ThrowFlight.Tumble);
        Assert.Contains(flyers, item => item.ThrowModel!.Flight == ThrowFlight.Point);
        foreach (var item in flyers)
        {
            // The drop and the copy in a hand stay the sprite, and the projectile turns as the model says
            Assert.False(item.DrawnAsModel(inHand: false));
            Assert.False(item.DrawnAsModel(inHand: true));
            Assert.Equal(item.ThrowModel!.Flight, new ThrownProjectile(item.Id, Vector3.Zero, Vector3.UnitX, 0f, 1f).Flight);
            Assert.NotEmpty(item.ThrowModel.Shape.Part.Cubes);
        }
    }

    [Fact]
    public void ASnapshotCorrectsATumblingMirrorWithoutRestartingItsTurn()
    {
        var bone = ItemRegistry.All.First(item => item.ThrowModel?.Flight == ThrowFlight.Tumble);
        var flying = new ThrownProjectile(bone.Id, new Vector3(0f, 200f, 0f), new Vector3(8f, 0f, 3f), 0f, 1f, gravityScale: 0f);
        var chunks = new ChunkManager(null!) { Headless = true };
        var launched = flying.Orientation;
        for (var i = 0; i < 7; i++) flying.Update(1f / 60f, chunks, null, out _);
        var turned = flying.Orientation;
        Assert.NotEqual(launched, turned);

        // The server's newest state lands on the mirror: where it is changes, how far it has turned does not
        flying.MirrorSetState(flying.Position, flying.Velocity);
        Assert.Equal(turned, flying.Orientation);
        flying.Update(1f / 60f, chunks, null, out _);
        Assert.NotEqual(turned, flying.Orientation);
    }
}
