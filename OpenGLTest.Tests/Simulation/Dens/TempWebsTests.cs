using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Dens;

/// <summary>
/// The webshot bow's temporary webs (<see cref="TempWebs"/>): a shot strings its count of webs in the open cells round
/// the hit, which hold a body like a cobweb and go once their life runs out; the crosshair walks through one and a block
/// can be placed into its cell; a mob caught in one is slowed but a spider is not; a client learns of a web from its cell
/// alone, life included; and a drawn web springs open, then draws shut at its end.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TempWebsTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private static readonly WebShot Shot = new(3, 3, 4f, 1.6f);

    public TempWebsTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top + 2, 8);
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private TempWebs Webs => _world.World.TempWebs;

    private List<Vector3> WebCells() => Webs.Visible.Select(v => v.Cell).ToList();

    [Fact]
    public void AShotStringsItsWebsInOpenCellsWhichHoldABodyAndGoOnTime()
    {
        var hit = new Vector3(8.5f, _world.Top + 1.5f, 8.5f);
        Assert.Equal(Shot.Max, Webs.String(hit, Shot));
        var cells = WebCells();
        Assert.Equal(Shot.Max, cells.Count);
        foreach (var cell in cells)
        {
            Assert.Equal(TempWebs.WebId, _world.IdAt((int)cell.X, (int)cell.Y, (int)cell.Z));
            Assert.True(Vector3.Distance(cell + new Vector3(0.5f), hit) <= Shot.Radius + 0.5f + 1e-3f);
            Assert.True(cell.Y > _world.Top, "a web took the plateau's own rock");
        }
        var eye = cells[0] + new Vector3(0.5f, Camera.EyeHeight - 0.2f, 0.5f);
        Assert.True(PlayerBodyProbe.FallCap(eye, _world.Manager) > 0f);

        Webs.Update(Shot.Seconds * 0.5f, null);
        Assert.All(cells, c => Assert.Equal(TempWebs.WebId, _world.IdAt((int)c.X, (int)c.Y, (int)c.Z)));
        Webs.Update(Shot.Seconds * 0.6f, null);
        Assert.All(cells, c => Assert.Equal(BlockType.Air, _world.IdAt((int)c.X, (int)c.Y, (int)c.Z)));
        Assert.Empty(Webs.Visible);
    }

    [Fact]
    public void TheCrosshairWalksThroughAWebAndABlockTakesItsCellOver()
    {
        var top = _world.Top;
        // Off the column the player stands in, so the new block does not land in its body
        var web = (X: 11, Y: top + 1, Z: 8);
        Assert.Equal(1, Webs.String(new Vector3(web.X + 0.5f, web.Y + 0.5f, web.Z + 0.5f), new WebShot(1, 1, 4f, 0.5f)));
        Assert.Equal(TempWebs.WebId, _world.IdAt(web.X, web.Y, web.Z));

        // Looking straight down through the web the ray lands on the rock under it
        var context = _world.Player.Context;
        _world.Player.Aim(new Vector3(web.X + 0.5f, web.Y + 3.5f, web.Z + 0.5f), -Vector3.UnitY);
        Assert.True(_world.World.RaycastFor(context, includeFluids: false, out var hitCell, out var normal));
        Assert.Equal(new Vector3(web.X, top, web.Z), hitCell);

        Assert.True(_world.Place(_world.Stone, hitCell, normal));
        Assert.Equal(_world.Stone, _world.IdAt(web.X, web.Y, web.Z));
        Webs.Update(0.1f, null);
        Assert.Empty(Webs.Visible);
    }

    [Fact]
    public void AMobCaughtInAWebIsSlowedButASpiderIsNot()
    {
        var web = new Vector3(8, _world.Top + 1, 8);
        Assert.Equal(1, Webs.String(web + new Vector3(0.5f), new WebShot(1, 1, 4f, 0.5f)));
        var slime = new Slime(EntityRegistry.Require("slime"), web + new Vector3(0.5f, 0.4f, 0.5f));
        var spider = new Spider(EntityRegistry.Require(Spider.EntityName), web + new Vector3(0.5f, 0.4f, 0.5f), 0,
            SpiderKind.Regular, spawnIn: false);
        Webs.Update(0.05f, new List<Mob> { slime, spider });
        var slowness = StatusEffectRegistry.Require("slowness");
        Assert.True(slime.Effects.IsActive(slowness));
        Assert.False(spider.Effects.IsActive(slowness));
    }

    [Fact]
    public void AClientLearnsOfAWebFromItsCellLifeIncluded()
    {
        var mirror = new TempWebs(_world.Manager, null, authoritative: false);
        mirror.NoteCell(3, 70, 4, TempWebs.WebId, state: 16);
        var view = Assert.Single(mirror.Visible);
        Assert.Equal(4f, view.Life, 3);
        // A client never strings one itself
        Assert.Equal(0, mirror.String(new Vector3(3.5f, 70.5f, 4.5f), Shot));
        mirror.NoteCell(3, 70, 4, BlockType.Air, 0);
        Assert.Empty(mirror.Visible);
    }

    [Fact]
    public void ADrawnWebSpringsOpenAndDrawsShutAtItsEnd()
    {
        Assert.Equal(0f, TempWebs.Spread(0f, 4f), 3);
        Assert.True(TempWebs.Spread(TempWebs.SpreadSeconds * 0.5f, 4f) > 0.5f);
        Assert.Equal(1f, TempWebs.Spread(2f, 4f), 3);
        Assert.True(TempWebs.Spread(4f - TempWebs.CloseSeconds * 0.5f, 4f) < 1f);
        Assert.Equal(0f, TempWebs.Spread(4f, 4f), 3);
        // Off its cell's grid, but never out of it
        var pose = TempWebs.Pose(new TempWebs.View(new Vector3(5, 70, 9), 2f, 4f));
        Assert.True(Vector3.Distance(pose.Translation, new Vector3(5.5f, 70.5f, 9.5f)) < 0.35f);
    }
}
