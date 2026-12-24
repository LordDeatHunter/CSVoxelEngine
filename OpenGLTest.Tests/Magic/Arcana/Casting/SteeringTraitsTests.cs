using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Traits;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>
/// The traits that steer a spell change every form they ride on, on a server's flat world, each case cast once without
/// the trait and once with it: seek bends a form onto a mob beside its aim, phase reaches a mob behind a wall, bounce
/// glances a travelling form off a wall onto a mob it could not reach straight (and makes a gust turn an enemy stone
/// back as its caster's), and every form that flies or runs lands where it ends, so a pull leaves its swirl there.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SteeringTraitsTests : IDisposable
{
    private readonly CastingServer _s = new();
    private readonly IDisposable _client;
    private readonly ServerPlayer _mage;

    public SteeringTraitsTests()
    {
        (var client, _mage) = _s.Mage("Mage");
        _client = client;
        _mage.Creative = true;
    }

    public void Dispose()
    {
        _client.Dispose();
        _s.Dispose();
    }

    private Vector3 Eye => _mage.Position;

    // Whether one cast of `circle` (held forms for half a second) reaches a slime set at (ahead, aside) along +X/+Z of
    // the mage, aimed at `aim` (from the slime), within `seconds`: hurt, killed, slowed or wetted by it (a held jet's
    // few ticks may not add up to a whole point of damage)
    private bool Reaches(string circle, float ahead, float aside, Func<Mob, Vector3> aim, float seconds = 2.5f)
    {
        var reading = CastingServer.Bind(_mage, circle);
        // What the last case left still flying ends first; the mobs the night spawned meanwhile are cleared
        _s.TickFor(1.5);
        var slime = Lone(ahead, aside);
        var health = slime.Health;
        var target = aim(slime);
        for (var i = 0; i < (reading.Held ? 10 : 1); i++)
        {
            Assert.Equal(CastVerdict.Cast, _s.Cast(_mage, target));
            _s.Tick(SpellConfig.ChannelTickSeconds);
        }
        _mage.Context.Channel.Stop();
        var reached = false;
        for (var t = 0.0; t < seconds && !reached; t += 0.02)
        {
            _s.Tick();
            reached = slime.IsDead || slime.IsDying || slime.Health < health || slime.Effects.MoveFactor < 1f
                      || _s.World.Circles.Forms!.Wet.IsWet(slime, _s.World.Circles.Forms.Now);
        }
        return reached;
    }

    // The one slime on the floor at (ahead, aside) of the mage, every other mob cleared first
    private Mob Lone(float ahead, float aside)
    {
        _s.ClearMobs();
        _s.Tick();
        _s.Spawn(_mage, ahead, aside, size: 2);
        var spot = new Vector3(Eye.X + ahead, _s.FloorY + 1f, Eye.Z + aside);
        return _s.World.Mobs.Where(m => !m.IsDead).OrderBy(m => Vector3.DistanceSquared(m.Position, spot)).First();
    }

    // A solid block of stone over the given cells (relative to the cell the mage's eye is in), floor up
    private void Wall(int x0, int x1, int z0, int z1, int height = 4)
    {
        var ex = (int)MathF.Floor(Eye.X);
        var ez = (int)MathF.Floor(Eye.Z);
        for (var x = x0; x <= x1; x++)
        for (var z = z0; z <= z1; z++)
        for (var y = 1; y <= height; y++)
            _s.SetCell(ex + x, _s.FloorY + y, ez + z, CastingServer.Stone);
    }

    // Straight along +X at the slime's middle height
    private Vector3 AlongX(Mob slime, float ahead) => new(Eye.X + ahead, slime.SightOrigin.Y, Eye.Z);

    [Theory]
    [InlineData("blood", 8f, 2f)]
    [InlineData("metal", 8f, 2f)]
    [InlineData("frost", 7f, 2.5f)]
    [InlineData("growth", 6f, 5f)]
    [InlineData("air", 5f, 4.2f)]
    [InlineData("storm", 8f, 3f)]
    [InlineData("water", 6f, 1.6f)]
    public void SeekBendsTheFormOntoAMobBesideItsAim(string heart, float ahead, float aside)
    {
        Assert.False(Reaches($"{heart}:_,_,_,_", ahead, aside, s => AlongX(s, ahead)), $"a plain {heart} spell already reaches the mob");
        Assert.True(Reaches($"{heart}:soul,_,_,_", ahead, aside, s => AlongX(s, ahead)), $"a seeking {heart} spell missed the mob");
    }

    [Theory]
    [InlineData("blood", 6f, 4f)]
    [InlineData("metal", 6f, 4f)]
    [InlineData("frost", 6f, 4f)]
    [InlineData("growth", 6f, 4f)]
    [InlineData("air", 6f, 4f)]
    [InlineData("storm", 6f, 4f)]
    [InlineData("water", 6f, 4f)]
    [InlineData("time", 10f, 0.5f)]
    [InlineData("gravity", 9f, 4f)]
    public void PhaseReachesAMobBehindAWall(string heart, float behind, float seconds)
    {
        // A field (a bubble, a slam) set at the wall reaches past it by its radius: its mob stands further back, and a
        // lasting dome is judged before the slime, chasing the mage, walks into the part of it beyond the wall
        // Too high for a slime to hop onto
        Wall(3, 3, -9, 9, height: 8);
        Assert.False(Reaches($"{heart}:_,_,_,_", behind, 0f, s => s.SightOrigin, seconds), $"a plain {heart} spell reached through the wall");
        Assert.True(Reaches($"{heart}:echo,_,_,_", behind, 0f, s => s.SightOrigin, seconds), $"a phasing {heart} spell stopped at the wall");
    }

    [Theory]
    [InlineData("blood")]
    [InlineData("metal")]
    [InlineData("frost")]
    [InlineData("growth")]
    [InlineData("storm")]
    public void BounceGlancesOffAWallOntoAMobOutOfItsStraightWay(string heart)
    {
        // A wall along +X two cells to the side: aimed at it slantwise, the way back off it crosses the mage's own line
        Wall(-2, 12, 2, 2);
        var side = MathF.Floor(Eye.Z) + 2f - Eye.Z;
        Vector3 OnTheWall(Mob slime) => new(Eye.X + side, (Eye.Y + slime.SightOrigin.Y) * 0.5f, Eye.Z + side);
        Assert.False(Reaches($"{heart}:_,_,_,_", 2f * side, 0f, OnTheWall), $"a plain {heart} spell already reaches the mob");
        Assert.True(Reaches($"{heart}:mirror,_,_,_", 2f * side, 0f, OnTheWall), $"a bouncing {heart} spell did not glance onto the mob");
    }

    [Fact]
    public void ABouncingGustTurnsAnEnemyStoneBackAsItsCastersOwn()
    {
        bool Returns(string circle)
        {
            CastingServer.Bind(_mage, circle);
            _s.TickFor(1.5);
            _s.ClearMobs();
            _s.Tick();
            _s.Spawn(_mage, 9f, 0f, entity: "goblin");
            var thrower = _s.World.Goblins.First(g => !g.IsDead);
            // The world's goblins, whose test seam throws a stone without driving the throw clip
            var goblins = (GoblinManager)typeof(World).GetField("_goblins", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(_s.World)!;
            var stone = goblins.TestThrowStone(thrower, Eye + Vector3.UnitX * 5f, -Vector3.UnitX * 8f);
            _s.Tick();
            Assert.Equal(CastVerdict.Cast, _s.Cast(_mage, Eye + Vector3.UnitX * 8f));
            _s.Tick();
            return _s.World.Circles.Forms!.Missiles.IsReturned(stone);
        }

        Assert.False(Returns("air:_,_,_,_"), "a plain gust returned the stone");
        Assert.True(Returns("air:mirror,_,_,_"), "a bouncing gust did not return the stone");
    }

    // The most pull swirls alive at once over a few seconds after one cast of `circle` at `at`
    private int SwirlsAfter(string circle, Vector3 at)
    {
        CastingServer.Bind(_mage, circle);
        var swirls = 0;
        Assert.Equal(CastVerdict.Cast, _s.Cast(_mage, at));
        for (var t = 0.0; t < 4.0; t += 0.02)
        {
            _s.Tick();
            swirls = Math.Max(swirls, _s.Bodies.Count(b => b is PullSwirlBody));
        }
        return swirls;
    }

    [Theory]
    [InlineData("metal")]
    [InlineData("frost")]
    [InlineData("growth")]
    [InlineData("air")]
    public void EveryFlyingOrRunningFormLandsWhereItEnds(string heart)
    {
        // A pull leaves its swirl only where a spell lands; a volley lands once, not once a shard
        _s.ClearMobs();
        _s.Tick();
        Assert.Equal(1, SwirlsAfter($"{heart}:void,_,_,_", _s.Ahead(_mage, 6f)));
    }

    [Fact]
    public void ASplitSpellsSplintersLandToo()
    {
        // A lance that splits off a mob: its own landing leaves one swirl, each splinter's another
        var slime = Lone(4f, 0f);
        Assert.True(SwirlsAfter("blood:void,_,earth+,_", slime.SightOrigin) > 1, "the splinters never landed");
    }
}
