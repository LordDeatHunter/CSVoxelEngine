using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>The bow's shot (<see cref="BowShot"/>, <see cref="ThrowAction.ShootFor"/>).</summary>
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

    [Fact]
    public void EveryBowSpendsTheHarderArrowFirstAndThePlainOneWhenItRunsOut()
    {
        var plain = ContentRegistry.RequireItem("flint_arrow").Id;
        var quill = ContentRegistry.RequireItem("quill_arrow").Id;
        foreach (var bow in ItemRegistry.All.Select(i => i.Bow).OfType<BowProfile>().Where(b => !b.Fork))
        {
            var inventory = VoxelEngine.UI.InventoryPanel.Inventory.Empty();
            Assert.True(inventory.Add(plain, 1));
            Assert.Equal(plain, BowShot.AmmoIn(bow, inventory));
            Assert.True(inventory.Add(quill, 1));
            Assert.Equal(quill, BowShot.AmmoIn(bow, inventory));
            Assert.True(BowShot.Damage(bow, 1f, quill) > BowShot.Damage(bow, 1f, plain));
        }
    }

    private static BowProfile Volley => ContentRegistry.RequireItem("antler_bow").Bow!;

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
}
