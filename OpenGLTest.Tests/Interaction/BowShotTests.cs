using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The bow's shot (<see cref="BowShot"/>, <see cref="ThrowAction.ShootFor"/>): a release that drew too little shoots
/// nothing, a stronger draw shoots faster and harder and only a full one is critical, a shot spends one arrow (none for
/// a creative player), a bow with no arrows shoots nothing, and the arrow stays stuck in what it hits. A volley bow
/// (<see cref="BowProfile.Arrows"/>) shoots its arrows side by side for that same one arrow, only one of which can be
/// picked back up, and both of a full draw in one mob root it: not of a weaker one, not again at once, never a boss.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BowShotTests : IDisposable
{
    private SupportTestWorld? _world;

    public BowShotTests()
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

    private static BowProfile Bow => ContentRegistry.RequireItem("bow").Bow!;

    [Fact]
    public void AReleaseFiresOnlyPastTheLeastDrawAndOnlyAFullDrawIsCritical()
    {
        Assert.False(BowShot.Fires(0f));
        Assert.False(BowShot.Fires(BowPose.MinReleaseCharge));
        Assert.True(BowShot.Fires(BowPose.MinReleaseCharge + 0.01f));
        Assert.False(BowShot.Critical(0.99f));
        Assert.True(BowShot.Critical(1f));
    }

    [Fact]
    public void AStrongerDrawShootsFasterAndHarderUpToTheBowsOwn()
    {
        var bow = Bow;
        var previousSpeed = 0f;
        var previousDamage = 0f;
        for (var charge = 0.1f; charge <= 1f; charge += 0.1f)
        {
            var speed = BowShot.Velocity(bow, -Vector3.UnitZ, charge).Length();
            var damage = BowShot.Damage(bow, charge, bow.AmmoId);
            Assert.True(speed > previousSpeed && damage >= previousDamage, $"charge {charge}");
            (previousSpeed, previousDamage) = (speed, damage);
        }
        Assert.Equal(bow.Speed, BowShot.Velocity(bow, -Vector3.UnitZ, 1f).Length(), 3);
        Assert.Equal(bow.Damage, BowShot.Damage(bow, 1f, bow.AmmoId), 3);
    }

    // A plateau with a stone wall a few blocks east of the player, who holds a bow facing it
    private (int WallX, ushort Arrow) Range(int arrows, string bowName = "bow")
    {
        _world = new SupportTestWorld();
        var top = _world.Top;
        _world.Load(8, top, 8);
        _world.Load(16, top, 8);
        const int wallX = 13;
        for (var y = top + 1; y <= top + 4; y++)
        for (var z = 6; z <= 10; z++)
            _world.Set(wallX, y, z, _world.Stone);
        var inventory = _world.Player.Inventory;
        var bow = ContentRegistry.RequireItem(bowName).Id;
        Assert.True(inventory.Add(bow));
        for (var slot = 0; slot < VoxelEngine.UI.InventoryPanel.Inventory.SlotCount && inventory.SelectedBlockId != bow; slot++)
            inventory.Select(slot);
        Assert.Equal(bow, inventory.SelectedBlockId);
        if (arrows > 0) Assert.True(inventory.Add(Bow.AmmoId, arrows));
        _world.Player.Aim(_world.Player.Context.Eye, Vector3.UnitX);
        return (wallX, Bow.AmmoId);
    }

    private void FlyAll()
    {
        for (var i = 0; i < 200; i++)
        {
            _world!.World.Throws.UpdateThrown(0.02f);
            _world.World.Throws.RefreshProjectiles();
            if (_world.World.Projectiles.Count == 0) return;
        }
        Assert.Fail("the arrow never came to rest");
    }

    [Fact]
    public void AShotSpendsOneArrowAndStaysStuckInTheWallItHits()
    {
        var (wallX, arrow) = Range(3);
        var context = _world!.Player.Context;
        Assert.True(BowShot.CanDraw(Bow, context.Inventory, creative: false));

        Assert.True(_world.World.Throws.ShootFor(context, 1f, offhand: false));
        Assert.Equal(2, context.Inventory.CountFor(arrow));
        _world.World.Throws.RefreshProjectiles();
        Assert.True(_world.World.Projectiles.Single().Critical);

        FlyAll();
        var stuck = _world.World.Drops.Single(d => d.BlockId == arrow);
        Assert.True(stuck.IsStuck);
        Assert.InRange(stuck.Position.X, wallX - 1.5f, wallX + 0.5f);
    }

    private static BowProfile Volley => ContentRegistry.RequireItem("antler_bow").Bow!;

    // The damage a second of drawing to the full and letting go, every arrow of the draw striking
    private static float DamagePerSecond(Item item) =>
        BowShot.FullDrawDamage(item.Bow!).Most * item.Bow!.Arrows / item.UseSeconds;

    [Fact]
    public void OneArrowOfTheAntlerBowOutshootsEveryOtherBow()
    {
        var antler = ContentRegistry.RequireItem("antler_bow");
        var others = ItemRegistry.All.Where(i => i.Bow != null && i != antler).ToList();
        Assert.NotEmpty(others);
        Assert.All(others, other =>
        {
            Assert.True(BowShot.FullDrawDamage(antler.Bow!).Least > BowShot.FullDrawDamage(other.Bow!).Most, other.Name);
            Assert.True(DamagePerSecond(antler) > DamagePerSecond(other), other.Name);
        });
    }

    [Fact]
    public void TheAntlerBowKeepsUpWithItsTiersSwordAndNeverPassesIt()
    {
        // Out of reach of what it shoots, so never more than the sword of its tier; still more than the tier below's
        var bow = DamagePerSecond(ContentRegistry.RequireItem("antler_bow"));
        Assert.True(bow > WeaponPace.DamagePerSecond(ContentRegistry.RequireItem("steel_sword")), $"{bow}");
        Assert.True(bow <= WeaponPace.DamagePerSecond(ContentRegistry.RequireItem("magmasteel_sword")), $"{bow}");
    }

    // A mob broad enough for both arrows and sturdy enough for a few volleys, a few blocks out on the aim line
    private Mob Target(string entity = "yeti")
    {
        var eye = _world!.Player.Context.Eye;
        Assert.True(_world.World.SpawnEntity(entity, new Vector3(eye.X + 3f, _world.Top + 1f, eye.Z)));
        return _world.World.Mobs.Single();
    }

    // Shoots and waits until every arrow of the shot is spent
    private void Shoot(float charge)
    {
        Assert.True(_world!.World.Throws.ShootFor(_world.Player.Context, charge, offhand: false));
        FlyAll();
    }

    private static StatusEffect Pin => StatusEffectRegistry.Require(Volley.Pin!.Effect);

    [Fact]
    public void AVolleySpendsOneArrowFliesSideBySideAndLeavesOneToPickUp()
    {
        var (_, arrow) = Range(3, "antler_bow");
        var context = _world!.Player.Context;
        Assert.True(_world.World.Throws.ShootFor(context, 1f, offhand: false));
        Assert.Equal(2, context.Inventory.CountFor(arrow));

        _world.World.Throws.RefreshProjectiles();
        var flying = _world.World.Projectiles;
        Assert.Equal(Volley.Arrows, flying.Count);
        Assert.All(flying, p => Assert.Equal(flying[0].Velocity, p.Velocity));
        // Apart across the aim and centered on it
        var line = context.Eye;
        Assert.Equal(Volley.Spread, Vector3.Distance(flying[0].Position, flying[^1].Position), 3);
        var middle = flying.Aggregate(Vector3.Zero, (sum, p) => sum + p.Position) / flying.Count - line;
        Assert.True(Vector3.Cross(middle, Vector3.UnitX).Length() < 1e-3f, $"{middle}");

        FlyAll();
        Assert.Equal(1, _world.World.Drops.Where(d => d.BlockId == arrow).Sum(d => d.Count));
    }

    [Fact]
    public void BothArrowsOfAFullDrawHurtTheSameMobAndRootIt()
    {
        Range(5, "antler_bow");
        var target = Target();
        var hits = target.HitsTaken;
        Shoot(1f);
        Assert.Equal(Volley.Arrows, target.HitsTaken - hits);
        Assert.True(target.Effects.IsActive(Pin));
        Assert.InRange(target.Effects.RemainingSeconds(Pin), 0.01f, Volley.Pin!.Seconds + 0.01f);
    }

    [Fact]
    public void AWeakerDrawOrAMobThatWasJustHeldIsNotRooted()
    {
        Range(5, "antler_bow");
        var weak = Target();
        Shoot(0.8f);
        Assert.False(weak.Effects.IsActive(Pin));

        Shoot(1f);
        Assert.True(weak.Effects.IsActive(Pin));
        weak.Effects.Clear();
        Shoot(1f);
        Assert.False(weak.Effects.IsActive(Pin));
    }

    [Fact]
    public void ABossIsHurtByBothArrowsAndNeverRooted()
    {
        Range(5, "antler_bow");
        var king = Target("skeleton_king");
        Assert.True(king.IsBoss);
        var hits = king.HitsTaken;
        Shoot(1f);
        Assert.Equal(Volley.Arrows, king.HitsTaken - hits);
        Assert.False(king.Effects.IsActive(Pin));
    }

    [Fact]
    public void AVolleyNeedsASpreadAndOnlyAVolleyMayPin()
    {
        var texture = ContentRegistry.RequireItem("bow").TexturePath;
        ItemDefinition.BowDefinition Definition(int? arrows, float? spread, bool pins) => new()
        {
            Ammo = "item/flint_arrow", Speed = 30, Damage = 5, Arrows = arrows, Spread = spread,
            Pin = pins ? new ItemDefinition.BowPinDefinition { Effect = "rooted", Seconds = 1f } : null,
            String = new ItemDefinition.BowStringDefinition { Top = [28, 2], Bottom = [2, 28] },
        };

        Assert.NotNull(BowParser.Parse(Definition(2, 0.4f, pins: true), UsePose.Bow, texture, "test")!.Pin);
        Assert.Throws<InvalidOperationException>(() => BowParser.Parse(Definition(2, null, pins: false), UsePose.Bow, texture, "test"));
        Assert.Throws<InvalidOperationException>(() => BowParser.Parse(Definition(null, 0.4f, pins: false), UsePose.Bow, texture, "test"));
        Assert.Throws<InvalidOperationException>(() => BowParser.Parse(Definition(null, null, pins: true), UsePose.Bow, texture, "test"));
        Assert.Throws<InvalidOperationException>(() => BowParser.Parse(Definition(0, null, pins: false), UsePose.Bow, texture, "test"));
    }

    [Fact]
    public void APlainArrowGlancesOffAStatueUnhurtWakesItAndLiesThereToBePickedUp()
    {
        var (_, arrow) = Range(3);
        Assert.True(_world!.World.SpawnEntity(WokenStatue.EntityName, new Vector3(11.5f, _world.Top + 1, 8.5f)));
        _world.World.RefreshMobs();
        var statue = Assert.Single(_world.World.GardenMobs.Mobs);
        Assert.True(statue.IsDormant);

        Assert.True(_world.World.Throws.ShootFor(_world.Player.Context, 1f, offhand: false));
        FlyAll();
        Assert.Equal(statue.MaxHealth, statue.Health);
        Assert.False(statue.IsDormant);
        Assert.False(_world.World.Drops.Single(d => d.BlockId == arrow).IsStuck);
    }

    [Fact]
    public void OnlyAPlainArrowGlancesOffAndOnlyOffABodyProofAgainstIt()
    {
        TestContent.EnsureLoaded();
        ThrownProjectile Missile(bool shot, WebShot? webs = null) =>
            new(Bow.AmmoId, Vector3.Zero, Vector3.UnitX, 5f, 1f) { Shot = shot, Webs = webs };
        var statue = new WokenStatue(EntityRegistry.Require(WokenStatue.EntityName), Vector3.Zero, spawnIn: false);
        var boar = new MossBoar(EntityRegistry.Require(MossBoar.EntityName), Vector3.Zero, spawnIn: false);

        Assert.True(ThrowAction.GlancesOff(Missile(shot: true), statue));
        Assert.False(ThrowAction.GlancesOff(Missile(shot: false), statue));
        Assert.False(ThrowAction.GlancesOff(Missile(shot: true, new WebShot(1, 2, 1f, 1f)), statue));
        Assert.False(ThrowAction.GlancesOff(Missile(shot: true), boar));
    }

    [Fact]
    public void AnArrowIsASpriteInTheHandAndItsModelEverywhereElse()
    {
        var arrow = ItemRegistry.TryGet(Bow.AmmoId)!;
        Assert.NotNull(arrow.HeldModel);
        Assert.False(arrow.DrawnAsModel(inHand: true));
        Assert.True(arrow.DrawnAsModel(inHand: false));
        // A plain 3D item is its model in the hand too, and a sprite item never is
        Assert.True(ContentRegistry.RequireItem("javelin").DrawnAsModel(inHand: true));
        Assert.False(ContentRegistry.RequireItem("flint").DrawnAsModel(inHand: false));
    }

    [Fact]
    public void TheOpenBookIsItsModelOnlyInTheHand()
    {
        var codex = ContentRegistry.RequireItem("codex_arcana");
        Assert.True(codex.DrawnAsModel(inHand: true));
        Assert.False(codex.DrawnAsModel(inHand: false));
    }

    [Fact]
    public void ANockedArrowLiesFromTheNockAcrossTheRestTipFirst()
    {
        var nock = new Vector3(2f, 70f, 3f);
        var rest = nock + new Vector3(0.5f, 0.1f, -0.2f);
        var heading = Vector3.Normalize(rest - nock);
        var arrow = BowString.NockedArrow(nock, rest, Vector3.UnitX, Bow.AmmoId);
        var reach = ThrownProjectile.TipReach(Bow.AmmoId);
        Assert.True(Vector3.Distance(arrow.Translation, nock + heading * reach) < 1e-3f);
        // The model's tip (up its own +Y, baked into the sprite's diagonal) points along the heading
        var tip = Vector3.Normalize(Vector3.TransformNormal(Vector3.TransformNormal(Vector3.UnitY, HeldModel.ToSpriteSpace), arrow));
        Assert.True(Vector3.Dot(tip, heading) > 0.999f);
    }

    [Fact]
    public void AnArrowInTheHandIsNeverThrownWithoutABow()
    {
        Range(5);
        var context = _world!.Player.Context;
        var arrow = ItemRegistry.TryGet(Bow.AmmoId)!;
        Assert.True(arrow.ShotOnly);
        Assert.False(arrow.IsThrowable);

        // The bow is out of the hand and the arrows are in it: a full wind-up releases nothing and spends nothing
        for (var slot = 0; slot < VoxelEngine.UI.InventoryPanel.Inventory.SlotCount && context.Inventory.SelectedBlockId != Bow.AmmoId; slot++)
            context.Inventory.Select(slot);
        Assert.Equal(Bow.AmmoId, context.Inventory.SelectedBlockId);
        Assert.False(_world.World.Throws.ThrowFor(context, 1f));
        Assert.Equal(5, context.Inventory.CountFor(Bow.AmmoId));
        _world.World.Throws.RefreshProjectiles();
        Assert.Empty(_world.World.Projectiles);
    }

    [Fact]
    public void ABowWithoutArrowsOrAReleaseTooEarlyShootsNothing()
    {
        Range(0);
        var context = _world!.Player.Context;
        Assert.False(BowShot.CanDraw(Bow, context.Inventory, creative: false));
        Assert.False(_world.World.Throws.ShootFor(context, 1f, offhand: false));

        Assert.True(context.Inventory.Add(Bow.AmmoId, 1));
        Assert.False(_world.World.Throws.ShootFor(context, BowPose.MinReleaseCharge, offhand: false));
        Assert.Equal(1, context.Inventory.CountFor(Bow.AmmoId));
        _world.World.Throws.RefreshProjectiles();
        Assert.Empty(_world.World.Projectiles);
    }

    [Fact]
    public void ACreativePlayerShootsWithoutArrows()
    {
        Range(0);
        var context = _world!.Player.Context;
        context.IsCreative = true;
        Assert.True(BowShot.CanDraw(Bow, context.Inventory, creative: true));
        Assert.True(_world.World.Throws.ShootFor(context, 0.5f, offhand: false));
        _world.World.Throws.RefreshProjectiles();
        Assert.False(_world.World.Projectiles.Single().Critical);
        Assert.Equal(0.5f, _world.World.Projectiles.Single().Draw);
    }

    [Fact]
    public void ABowNeedsTheBowPoseAndAStringInsideItsSprite()
    {
        var texture = ContentRegistry.RequireItem("bow").TexturePath;
        ItemDefinition.BowDefinition Definition(float[] top) => new()
        {
            Ammo = "item/flint_arrow", Speed = 30, Damage = 5,
            String = new ItemDefinition.BowStringDefinition { Top = top, Bottom = [2, 28] },
        };

        Assert.NotNull(BowParser.Parse(Definition([28, 2]), UsePose.Bow, texture, "test"));
        Assert.Throws<InvalidOperationException>(() => BowParser.Parse(Definition([28, 2]), UsePose.Raise, texture, "test"));
        Assert.Throws<InvalidOperationException>(() => BowParser.Parse(Definition([999, 2]), UsePose.Bow, texture, "test"));
        Assert.Throws<InvalidOperationException>(() => BowParser.Parse(Definition([2, 28]), UsePose.Bow, texture, "test"));
    }
}
