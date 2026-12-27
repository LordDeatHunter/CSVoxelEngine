using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Player;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.PyramidMobs;

/// <summary>Standing off from the pharaoh is no shelter, wherever in the hall it is tried and whoever else fights him, and
/// what reaches him from outside his fight is no free damage; yet a bow still kills him.</summary>
public sealed class PharaohStandoffTests
{
    private const int Arrow = 14;
    private const float DrawSeconds = 1.1f;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void One_who_runs_circles_and_shoots_is_struck_and_he_is_not_beaten_unpunished(int seed)
    {
        var hall = new PharaohHall(seed);
        var kiter = new FightBot(hall, hall.Join(2f, 0f), dodges: false);
        hall.Run(60f, () =>
        {
            kiter.Kite(Arrow, DrawSeconds);
            return false;
        });
        Assert.True(kiter.Body.HitsTaken > 2, $"only {kiter.Body.HitsTaken} blows reached them");
        // Nor is their bow useless
        Assert.True(kiter.Dealt > 0);
    }

    [Fact]
    public void The_longer_one_keeps_away_the_less_he_waits_and_fighting_him_close_earns_it_back()
    {
        var hall = new PharaohHall();
        var body = hall.Join(1.5f, -9f);
        hall.Run(1f);
        var track = Assert.Single(hall.Pharaoh.Combat!.Fighters);
        var first = track.Patience;
        hall.Run(40f, () =>
        {
            // Never within reach of him
            var (along, _) = hall.Arena.Locate(hall.Pharaoh.Position);
            body.Eye = hall.EyeAt(along > 10f ? 1.5f : 19.5f, -9f);
            return false;
        });
        var worn = track.Patience;
        Assert.True(worn < first);
        hall.Run(20f, () =>
        {
            body.Eye = hall.Pharaoh.Feet + new Vector3(1.5f, body.Eye.Y - hall.Pharaoh.Feet.Y, 0f);
            return track.Patience > worn;
        });
        Assert.True(track.Patience > worn);
    }

    /// <summary>Places somebody might take for safe: how far in, how far across, how high, and whether walled in.</summary>
    public static TheoryData<float, float, int, bool> Perches => new()
    {
        { 5.5f, 0.5f, 3, false }, // a pillar of placed blocks
        { 5.5f, 9.5f, 1, false }, // a sarcophagus
        { 19.5f, 0.5f, 1, false }, // the dais
        { 4.5f, 3.5f, 0, true }, // boxed in on the floor
        { 9.5f, -4.5f, 2, true }, // and on a pillar
        { 0.5f, 9.5f, 0, false }, // a corner
        { 0.5f, 0.5f, 0, false }, // against the slab
    };

    [Theory]
    [MemberData(nameof(Perches))]
    public void No_place_in_the_hall_is_out_of_his_reach(float along, float across, int up, bool walled)
    {
        var hall = new PharaohHall();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var (a, c) = ((int)MathF.Floor(along), (int)MathF.Floor(across));
        for (var y = 1; y <= up; y++) hall.Set(a, y, c, stone);
        if (walled)
            foreach (var (da, dc) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                for (var y = 1; y <= up + 2; y++) hall.Set(a + da, y, c + dc, stone);
        var body = hall.Join(along, across, up);
        Assert.True(hall.Run(45f, () => body.HitsTaken > 1), $"nothing reached {along}, {across}, {up} up");
    }

    [Fact]
    public void Another_at_his_feet_does_not_cover_the_one_who_shoots_from_afar()
    {
        var hall = new PharaohHall();
        var tank = hall.Join(10f, 0f);
        var shooter = hall.Join(1.5f, 8f);
        var answered = hall.Run(60f, () =>
        {
            tank.Eye = hall.Pharaoh.Feet + new Vector3(-1.6f, tank.Eye.Y - hall.Pharaoh.Feet.Y, 0f);
            shooter.Eye = hall.EyeAt(hall.Arena.Locate(hall.Pharaoh.Position).Along > 10f ? 1.5f : 19.5f, 8f);
            return shooter.HitsTaken > 2 && tank.HitsTaken > 2;
        });
        Assert.True(answered, $"the tank took {tank.HitsTaken} blows, the shooter {shooter.HitsTaken}");
    }

    // Shoots from afar until his ward stands; the shooter stands still far down the hall
    private static (PharaohHall Hall, StubTarget Shooter) RaiseWard()
    {
        var hall = new PharaohHall();
        var shooter = hall.Join(1.5f, 0f);
        var wait = 0f;
        Assert.True(hall.Run(60f, () =>
        {
            shooter.Eye = Afar(hall);
            if ((wait -= PharaohHall.Step) > 0f) return hall.Pharaoh.Warded;
            wait = 0.4f;
            hall.Shoot(20, shooter.Eye);
            return hall.Pharaoh.Warded;
        }), "no amount of shooting raised the ward");
        return (hall, shooter);
    }

    private static Vector3 Afar(PharaohHall hall) =>
        hall.EyeAt(hall.Arena.Locate(hall.Pharaoh.Position).Along > 10f ? 1.5f : 19.5f, 0f);

    [Fact]
    public void Much_shooting_raises_a_ward_that_swallows_shots_and_sends_them_back()
    {
        var (hall, shooter) = RaiseWard();
        Assert.Equal(0, hall.Shoot(20, shooter.Eye));
        var flying = hall.Mobs.Curses.Count;
        Assert.True(hall.Run(PharaohMovesConfig.WardReturnSeconds + 0.3f, () => hall.Mobs.Curses.Count > flying),
            "what it swallowed never came back");
    }

    [Fact]
    public void The_ward_falls_when_somebody_comes_close_and_by_itself_and_never_stops_a_blade()
    {
        var (hall, shooter) = RaiseWard();
        var beside = hall.Pharaoh.Feet + new Vector3(1.8f, shooter.Eye.Y - hall.Pharaoh.Feet.Y, 0f);
        Assert.True(hall.Shoot(20, beside) > 0);
        shooter.Eye = beside;
        hall.Tick();
        Assert.False(hall.Pharaoh.Warded);
        Assert.True(hall.Shoot(20, Afar(hall)) > 0);

        (hall, shooter) = RaiseWard();
        Assert.True(hall.Run(PharaohMovesConfig.WardSeconds + 1f, () =>
        {
            shooter.Eye = Afar(hall);
            return !hall.Pharaoh.Warded;
        }));
        // Shooting on does not bring it straight back: there is a time in which a bow is the better for it
        var hurt = 0;
        Assert.False(hall.Run(PharaohMovesConfig.WardCooldownSeconds * 0.5f, () =>
        {
            shooter.Eye = Afar(hall);
            hurt += hall.Shoot(5, shooter.Eye);
            return hall.Pharaoh.Warded;
        }));
        Assert.True(hurt > 0);
    }

    [Fact]
    public void Nothing_from_outside_the_hall_or_before_he_rises_hurts_him()
    {
        var hall = new PharaohHall();
        hall.Join(8f, 0f);
        hall.Run(2f);
        Assert.Equal(0, hall.Shoot(50, hall.EyeAt(-4f, 0f)));
        Assert.Equal(0, hall.Shoot(50, hall.EyeAt(26f, 0f)));

        var asleep = new PharaohHall(wake: false);
        Assert.Equal(0, asleep.Shoot(50, asleep.EyeAt(8f, 0f)));
        Assert.True(asleep.Pharaoh.Provoked);
        // Nor does a fire laid on him while he sat go on burning
        StatusEffects.Apply(asleep.Pharaoh, "burning", 1f);
        asleep.Run(4f);
        Assert.Equal(asleep.Pharaoh.MaxHealth, asleep.Pharaoh.Health);
        asleep.Pharaoh.Wake(1);
        asleep.Join(8f, 0f);
        asleep.Run(3f);
        Assert.Equal(asleep.Pharaoh.MaxHealth, asleep.Pharaoh.Health);
    }

    [Fact]
    public void What_he_answers_with_lies_where_they_stand_not_on_the_floor_below()
    {
        var hall = new PharaohHall();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var y = 1; y <= 4; y++) hall.Set(5, y, 0, stone);
        var body = hall.Join(5.5f, 0.5f, 4f);
        var feet = body.Eye.Y - Camera.EyeHeight;
        Assert.True(hall.Run(30f, () => hall.Pharaoh.Marks.Any(mark => MathF.Abs(mark.Origin.Y - feet) < 0.1f)));
    }
}
