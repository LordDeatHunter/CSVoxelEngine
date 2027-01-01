using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The squirrel's rules: which column is a trunk to climb, a fright sends it up the nearest one and quiet
/// brings it back down, a trunk that goes drops it, with no tree it bolts, and a fright now and then shakes an acorn
/// out of it.</summary>
public sealed class SquirrelTests
{
    private const float Dt = 1f / 60f;
    private const int TrunkX = 10;
    private const int TrunkZ = 8;
    private const int TrunkTop = 8;

    public SquirrelTests() => TestContent.EnsureLoaded();

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);

    private static ChunkManager Bare() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);

    // A stone floor with one full oak trunk standing on it, from y = 1 to TrunkTop
    private static ChunkManager Grove()
    {
        var chunks = Bare();
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        for (var y = 1; y <= TrunkTop; y++) chunks.Chunks[Vector3.Zero].SetBlockRaw(TrunkX, y, TrunkZ, log, WoodState.Detached);
        return chunks;
    }

    private static Squirrel OnTheGround(float x, float z) =>
        (Squirrel)WildlifeSpecies.Create(EntityRegistry.Require(Squirrel.EntityName),
            new Vector3(x, 1f + WildlifeConfig.SquirrelHeight * 0.5f, z), spawnIn: false)!;

    [Fact]
    public void ATrunkIsAColumnOfTreeWoodTallEnoughToClimb()
    {
        var from = new Vector3(7.5f, 1.2f, 8.5f);
        Assert.Null(TrunkClimb.FindTrunk(Bare(), from));
        Assert.Equal((TrunkX, 1, TrunkZ), TrunkClimb.FindTrunk(Grove(), from));

        // A stump is no trunk
        var stumps = Bare();
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        for (var y = 1; y < WildlifeConfig.TrunkMinHeightBlocks; y++)
            stumps.Chunks[Vector3.Zero].SetBlockRaw(TrunkX, y, TrunkZ, log, WoodState.Detached);
        Assert.Null(TrunkClimb.FindTrunk(stumps, from));

        // A body clings on the side it came from, flat against the bark
        var side = TrunkClimb.SideOf(TrunkX, TrunkZ, from);
        Assert.Equal(-Vector3.UnitX, side);
        var bark = TrunkClimb.BarkHalfWidth(Grove(), TrunkX, 2, TrunkZ);
        var cling = TrunkClimb.ClingPoint(TrunkX, TrunkZ, side, bark, 0.1f, 3f);
        Assert.True(cling.X < TrunkX, "it clings inside the trunk");
        Assert.InRange(TrunkX - cling.X, 0.1f, 0.2f);
    }

    [Fact]
    public void AFrightSendsASquirrelUpTheNearestTrunkAndQuietBringsItDown()
    {
        var chunks = Grove();
        var squirrel = OnTheGround(7.5f, 8.5f);
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(5.5f, 1f, 8.5f))) { IsFlying = true };
        IMobTarget? Threat() => squirrel.Heeds([player]) && !squirrel.Ignores(player) ? player : null;
        bool Run(float seconds, Func<bool> done)
        {
            for (var t = 0f; t < seconds && !done(); t += Dt) squirrel.Update(Dt, chunks, Threat());
            return done();
        }

        // A flying player is no fright
        Assert.False(Run(1f, () => squirrel.IsSpooked));

        // On foot they are: it makes for the trunk and goes up it, well off the ground
        player.IsFlying = false;
        Assert.True(Run(6f, () => squirrel.IsOnTrunk), $"it never reached the trunk: at {squirrel.Position}");
        Assert.True(Run(4f, () => squirrel.Position.Y > 3f), $"it did not climb: at {squirrel.Position}");
        Assert.True(squirrel.Position.Y < TrunkTop + 1f, "it climbed past the top of the trunk");
        Assert.InRange(MathF.Abs(squirrel.Position.X - (TrunkX + 0.5f)), 0.5f, 0.5f + WildlifeConfig.SquirrelHalfExtent + 0.1f);
        var mirror = OnTheGround(7.5f, 8.5f);
        mirror.MirrorNetPosture(squirrel.NetPosture);
        Assert.True(mirror.IsOnTrunk);

        // While they stand there it stays up
        Run(WildlifeConfig.SquirrelClingMaxSeconds + 2f, () => false);
        Assert.True(squirrel.IsOnTrunk, "it came down with the player still under the tree");

        // They leave: it comes back down to the ground
        player.Eye = StubTarget.EyeAt(new Vector3(-12.5f, 1f, -12.5f));
        var patience = WildlifeConfig.SquirrelSpookSeconds + WildlifeConfig.SquirrelClingMaxSeconds
                       + WildlifeConfig.SquirrelClimbBlocks / WildlifeConfig.SquirrelClimbSpeed + 5f;
        Assert.True(Run(patience, () => !squirrel.IsOnTrunk), "it never came down");
        Run(1f, () => false);
        Assert.InRange(squirrel.Position.Y, 1f, 1.6f);
        mirror.MirrorNetPosture(squirrel.NetPosture);
        Assert.False(mirror.IsOnTrunk);
    }

    [Fact]
    public void ATrunkThatGoesDropsTheSquirrelAndWithNoTreeItBolts()
    {
        var chunks = Grove();
        var squirrel = OnTheGround(8.5f, 8.5f);
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(6.5f, 1f, 8.5f)));
        for (var t = 0f; t < 8f && squirrel.Position.Y < 3f; t += Dt) squirrel.Update(Dt, chunks, player);
        Assert.True(squirrel.IsOnTrunk);

        for (var y = 1; y <= TrunkTop; y++) chunks.Chunks[Vector3.Zero].SetBlockRaw(TrunkX, y, TrunkZ, 0, 0);
        for (var t = 0f; t < 2f; t += Dt) squirrel.Update(Dt, chunks, player);
        Assert.False(squirrel.IsOnTrunk);
        Assert.InRange(squirrel.Position.Y, 1f, 1.6f);

        // On a treeless plain a fright only makes it run from them
        var bare = Bare();
        var runner = OnTheGround(8.5f, 8.5f);
        var gap = Vector3.Distance(runner.Position, player.Eye);
        for (var t = 0f; t < 1.5f; t += Dt) runner.Update(Dt, bare, player);
        Assert.False(runner.IsOnTrunk);
        Assert.True(Vector3.Distance(runner.Position, player.Eye) > gap + 1f, "it did not bolt");
    }

    [Fact]
    public void AFrightNowAndThenShakesAnAcornOutOfASquirrel()
    {
        Assert.True(Squirrel.ShakesAcorn(0f));
        Assert.False(Squirrel.ShakesAcorn(WildlifeConfig.SquirrelAcornChance));

        // Many squirrels frightened at once: some drop an acorn, not all, and nothing but acorns; a second fright
        // right after shakes nothing more loose
        var chunks = Bare();
        var manager = NewManager();
        var drops = new DropManager();
        const int count = 60;
        var squirrels = new List<Animal>();
        for (var i = 0; i < count; i++)
            squirrels.Add(manager.Spawn(Squirrel.EntityName,
                new Vector3(8.5f, 1f + WildlifeConfig.SquirrelHeight * 0.5f, 8.5f), spawnIn: false)!);
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(9.5f, 1f, 8.5f)));
        for (var t = 0f; t < 0.2f; t += Dt) manager.Update(Dt, chunks, drops, [player]);

        // An acorn is a plain one or, now and then, a suspicious one
        ushort[] acorns = [ContentRegistry.RequireItem(Squirrel.AcornItem).Id, ContentRegistry.RequireItem(Squirrel.SuspiciousAcornItem).Id];
        int Acorns() => acorns.Sum(drops.Drops.CountOf);
        var shaken = Acorns();
        Assert.InRange(shaken, 1, count - 1);
        Assert.All(drops.Drops, drop => Assert.Contains(drop.BlockId, acorns));

        player.Eye = StubTarget.EyeAt(new Vector3(-14.5f, 1f, -14.5f));
        for (var t = 0f; t < WildlifeConfig.SquirrelSpookSeconds + 1f; t += Dt) manager.Update(Dt, chunks, drops, [player]);
        var first = squirrels.First(squirrel => manager.Mobs.Contains(squirrel));
        player.Eye = StubTarget.EyeAt(first.Position + new Vector3(1f, 0f, 0f));
        for (var t = 0f; t < 0.2f; t += Dt) manager.Update(Dt, chunks, drops, [player]);
        Assert.Equal(shaken, Acorns());
    }
}
