using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The slingshot (a fork <see cref="BowProfile"/>): it shoots whichever of its pebbles the player carries, its own ammo
/// first, spending the one it shot; each pebble adds its thrown damage, so a full pull hits harder than the same pebble
/// thrown by hand but softer than a bow's arrow; it pulls faster than a bow; and drawn, it stands upright on the aim
/// with its prong tips across the view and its grip in the fist.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SlingshotTests : IDisposable
{
    private SupportTestWorld? _world;

    public SlingshotTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static Item Slingshot => ContentRegistry.RequireItem("slingshot");
    private static BowProfile Sling => Slingshot.Bow!;
    private static BowProfile Bow => ContentRegistry.RequireItem("bow").Bow!;

    // A plateau with the player holding the slingshot, aimed east
    private PlayerContextHolder Hold()
    {
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top, 8);
        var inventory = _world.Player.Inventory;
        Assert.True(inventory.Add(Slingshot.Id));
        for (var slot = 0; slot < VoxelEngine.UI.InventoryPanel.Inventory.SlotCount && inventory.SelectedBlockId != Slingshot.Id; slot++)
            inventory.Select(slot);
        Assert.Equal(Slingshot.Id, inventory.SelectedBlockId);
        _world.Player.Aim(_world.Player.Context.Eye, Vector3.UnitX);
        return new PlayerContextHolder(_world);
    }

    private sealed record PlayerContextHolder(SupportTestWorld World)
    {
        public VoxelEngine.Player.PlayerContext Context => World.Player.Context;
        public ThrownProjectile Shoot()
        {
            Assert.True(World.World.Throws.ShootFor(Context, 1f, offhand: false));
            World.World.Throws.RefreshProjectiles();
            return World.World.Projectiles[^1];
        }
    }

    [Fact]
    public void ItShootsAnyOfItsPebblesItsOwnFirstAndSpendsTheOneItShot()
    {
        Assert.NotEmpty(Sling.AlsoShoots);
        var other = Sling.AlsoShoots[^1];
        var held = Hold();
        var inventory = held.Context.Inventory;
        Assert.False(BowShot.CanDraw(Sling, inventory, creative: false));

        Assert.True(inventory.Add(other, 2));
        Assert.True(BowShot.CanDraw(Sling, inventory, creative: false));
        Assert.Equal(other, held.Shoot().ItemId);
        Assert.Equal(1, inventory.CountFor(other));

        Assert.True(inventory.Add(Sling.AmmoId, 1));
        Assert.Equal(Sling.AmmoId, held.Shoot().ItemId);
        Assert.Equal(0, inventory.CountFor(Sling.AmmoId));
        Assert.Equal(1, inventory.CountFor(other));
    }

    [Fact]
    public void TheAmmoCounterTotalsWhatItWouldShootAndIgnoresAnotherWeaponsAmmo()
    {
        var other = Sling.AlsoShoots[^1];
        var inventory = VoxelEngine.UI.InventoryPanel.Inventory.Empty();
        Assert.Equal(0, BowShot.AmmoCount(Sling, inventory));

        inventory.Add(other, 3);
        inventory.Add(Bow.AmmoId, 5);
        Assert.Equal(3, BowShot.AmmoCount(Sling, inventory));

        // Its own ammo wins as soon as any is carried, and then only that is counted, like the shot itself
        inventory.Add(Sling.AmmoId, 2);
        Assert.Equal(2, BowShot.AmmoCount(Sling, inventory));
        Assert.Equal(inventory.CountFor(BowShot.AmmoIn(Sling, inventory)), BowShot.AmmoCount(Sling, inventory));
        Assert.Equal(5, BowShot.AmmoCount(Bow, inventory));
    }

    [Fact]
    public void APebbleAddsItsThrownDamageAndAFullPullSitsBetweenAThrowAndAnArrow()
    {
        foreach (var ammo in Sling.AlsoShoots.Prepend(Sling.AmmoId))
        {
            var pebble = ItemRegistry.TryGet(ammo)!;
            var shot = BowShot.Damage(Sling, 1f, ammo);
            var thrown = ThrownProjectile.DamageFor(pebble.ThrowDamage ?? 0f, 1f);
            Assert.True(shot > thrown, $"{ammo}: a full pull {shot} must beat the throw {thrown}");
            Assert.True(shot < BowShot.Damage(Bow, 1f, Bow.AmmoId), $"{ammo}: a full pull must stay under the bow");
        }
        var heaviest = Sling.AlsoShoots.Prepend(Sling.AmmoId).MaxBy(id => ItemRegistry.TryGet(id)!.ThrowDamage ?? 0f);
        Assert.True(BowShot.Damage(Sling, 1f, heaviest) > BowShot.Damage(Sling, 1f, Sling.AmmoId));
    }

    [Fact]
    public void ItPullsFasterThanABow() =>
        Assert.True(Slingshot.UseSeconds < ContentRegistry.RequireItem("bow").UseSeconds);

    [Fact]
    public void DrawnItStandsUprightOnTheAimWithItsTipsAcrossTheViewAndItsGripInTheFist()
    {
        var aim = Vector3.Normalize(new Vector3(1f, 0.2f, 0.3f));
        var fist = new Vector3(3f, 70f, -2f);
        var held = Matrix4x4.CreateScale(0.5f);
        var sprite = BowString.Held(held, Sling, fist, Vector3.Normalize(aim with { Y = 0f }), aim, 1f, 1f, 0f);

        var grip = Vector3.Transform(new Vector3(Sling.Grip, 0f), sprite);
        Assert.True(Vector3.Distance(grip, fist) < 1e-3f);
        var (top, _, bottom) = BowString.Points(Sling, sprite, fist, 0f);
        // The tips lie across the view, level with each other, and above the grip
        Assert.True(MathF.Abs(Vector3.Dot(Vector3.Normalize(top - bottom), aim)) < 0.05f);
        Assert.True(MathF.Abs(top.Y - bottom.Y) < 0.05f);
        Assert.True((top + bottom).Y * 0.5f > grip.Y);
        // Its frame never bends: tension leaves the tips where they are
        var tense = BowString.Held(held, Sling, fist, Vector3.Normalize(aim with { Y = 0f }), aim, 1f, 0f, 0f);
        Assert.True(Vector3.Distance(Vector3.Transform(new Vector3(Sling.StringTop, 0f), tense), top) < 1e-4f);
    }

    [Fact]
    public void APebbleSitsCenteredInThePouch()
    {
        var nock = new Vector3(1f, 70f, 2f);
        var seated = BowString.NockedArrow(nock, nock + Vector3.UnitX, Vector3.UnitX, Sling.AmmoId, seated: true);
        Assert.True(Vector3.Distance(seated.Translation, nock) < 1e-4f);
    }
}
