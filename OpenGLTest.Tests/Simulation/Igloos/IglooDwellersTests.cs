using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Igloos;
using VoxelEngine.WorldGen.Igloos;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Igloos;

/// <summary>
/// The igloos' yetis (<see cref="IglooDwellers"/>): a lived-in hall gets its one yeti, behind the fire, when a player
/// who can be hunted comes near; an abandoned hall, a far player and a flying one wake nothing; a yeti already in the
/// hall is adopted instead of doubled; and a killed yeti leaves the hall empty for the cooldown, across a save.
/// </summary>
public sealed class IglooDwellersTests
{
    public IglooDwellersTests() => TestContent.EnsureLoaded();

    private const float Tick = IglooConfig.DwellerCheckSeconds + 0.1f;

    // A hall on the test floor (y = 0 is its floor bricks), its tunnel leaving north
    private static IglooSite Hall(bool livedIn) => new(0, 0, 4, 6, 0, 8, 0, 3, 0, false, livedIn, 1UL);

    private sealed class Fixture
    {
        public readonly WildlifeManager Wildlife = new(WildlifeSpecies.Names.Select(EntityRegistry.Require));
        public readonly ChunkManager Chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("igloo_bricks").Id);
        public readonly IglooDwellers Dwellers;
        public int Placed;

        public Fixture(IglooSite site)
        {
            Dwellers = new IglooDwellers(at =>
            {
                Placed++;
                return Wildlife.Spawn(Yeti.EntityName, at, spawnIn: false);
            }, () => Wildlife.Mobs, (x, z) => (x, z) == (site.CellX, site.CellZ) ? site : null);
        }

        public void Check(IMobTarget target, double now) => Dwellers.Update(Tick, Chunks, [target], now);
    }

    private static StubTarget At(IglooSite site, float away) =>
        new(StubTarget.EyeAt(IglooDwellers.FeetOf(site) + new Vector3(away, 0f, 0f)));

    [Fact]
    public void ALivedInHallGetsItsOneYetiBehindTheFireWhenAPlayerComesNear()
    {
        var site = Hall(livedIn: true);
        var fixture = new Fixture(site);
        var player = At(site, IglooConfig.DwellerWakeBlocks * 0.5f);

        fixture.Check(player, 0);
        var yeti = Assert.IsType<Yeti>(Assert.Single(fixture.Wildlife.Mobs));
        // Behind the fire as seen from the tunnel, standing on the floor
        var fromPit = new Vector2(yeti.Position.X - (site.CenterX + 0.5f), yeti.Position.Z - (site.CenterZ + 0.5f));
        Assert.True(Vector2.Dot(fromPit, new Vector2(site.Out.X, site.Out.Z)) < 0f);
        Assert.True(fromPit.Length() < site.Radius - 1);
        Assert.Equal(site.Ground + 1 + YetiConfig.Height * 0.5f, yeti.Position.Y, 3);

        // It is placed once: further checks while it lives add none
        for (var i = 1; i < 5; i++) fixture.Check(player, i);
        Assert.Single(fixture.Wildlife.Mobs);
    }

    [Fact]
    public void AHallHasItsDwellerUntilItIsSlainAndIsThenEmptyForTheCooldown()
    {
        var site = Hall(livedIn: true);
        var fixture = new Fixture(site);
        var player = At(site, IglooConfig.DwellerWakeBlocks * 0.5f);
        Assert.False(fixture.Dwellers.HasDweller(site));

        fixture.Check(player, 0);
        Assert.True(fixture.Dwellers.HasDweller(site));
        Assert.False(fixture.Dwellers.IsDwellerSlain(site, 0));

        var yeti = fixture.Wildlife.Mobs[0];
        yeti.TakeDamage(yeti.Health);
        fixture.Check(player, 1);
        Assert.False(fixture.Dwellers.HasDweller(site));
        Assert.True(fixture.Dwellers.IsDwellerSlain(site, 1));
        Assert.False(fixture.Dwellers.IsDwellerSlain(site, 1 + IglooConfig.DwellerRespawnSeconds));
    }

    [Fact]
    public void AnAbandonedHallAFarPlayerAndAFlyingOneWakeNothing()
    {
        var abandoned = new Fixture(Hall(livedIn: false));
        abandoned.Check(At(Hall(livedIn: false), 3f), 0);
        Assert.Empty(abandoned.Wildlife.Mobs);

        var site = Hall(livedIn: true);
        var fixture = new Fixture(site);
        fixture.Check(At(site, IglooConfig.DwellerWakeBlocks + 6f), 0);
        var flying = At(site, 3f);
        flying.IsFlying = true;
        fixture.Check(flying, 1);
        Assert.Empty(fixture.Wildlife.Mobs);
    }

    [Fact]
    public void AYetiAlreadyInTheHallIsAdoptedInsteadOfDoubled()
    {
        var site = Hall(livedIn: true);
        var fixture = new Fixture(site);
        var feet = IglooDwellers.FeetOf(site);
        fixture.Wildlife.Spawn(Yeti.EntityName, feet + new Vector3(1f, YetiConfig.Height * 0.5f, 1f), spawnIn: false);

        fixture.Check(At(site, 4f), 0);
        Assert.Single(fixture.Wildlife.Mobs);
        Assert.Equal(0, fixture.Placed);
    }

    [Fact]
    public void AKilledYetiLeavesTheHallEmptyForTheCooldownAcrossASave()
    {
        var site = Hall(livedIn: true);
        var fixture = new Fixture(site);
        var player = At(site, 6f);
        fixture.Check(player, 0);
        var yeti = Assert.Single(fixture.Wildlife.Mobs);

        // The kill is noted at the next update; the body leaves play
        yeti.TakeDamage(yeti.MaxHealth * 10);
        Assert.True(yeti.IsDead);
        const double killedAt = 10;
        fixture.Check(player, killedAt);
        var drops = new DropManager();
        for (var t = 0f; t < YetiConfig.DeathSeconds + 1f; t += 1f / 30f)
            fixture.Wildlife.Update(1f / 30f, fixture.Chunks, drops, []);
        Assert.Empty(fixture.Wildlife.Mobs);

        fixture.Check(player, killedAt + IglooConfig.DwellerRespawnSeconds * 0.5);
        Assert.Empty(fixture.Wildlife.Mobs);

        // The death rides the save: a restored world still keeps the hall empty, until the cooldown ends
        var saved = fixture.Dwellers.Capture();
        Assert.NotNull(saved);
        var reloaded = new Fixture(site);
        reloaded.Dwellers.Restore(saved);
        reloaded.Check(player, killedAt + IglooConfig.DwellerRespawnSeconds * 0.9);
        Assert.Empty(reloaded.Wildlife.Mobs);
        reloaded.Check(player, killedAt + IglooConfig.DwellerRespawnSeconds + 1);
        Assert.Single(reloaded.Wildlife.Mobs);

        // A hall whose yeti never died saves nothing
        Assert.Null(new Fixture(site).Dwellers.Capture());
    }
}
