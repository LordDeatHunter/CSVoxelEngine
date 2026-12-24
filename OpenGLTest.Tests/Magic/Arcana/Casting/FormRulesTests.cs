using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Magic.Arcana.Casting.Traits;
using VoxelEngine.Magic.Channels;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>
/// What each of the seven forms does, on a server's flat world: spikes run over the ground, up a step and never
/// through a wall; the jet bends and pushes; the gust shoves without wounding much; vines hold what they reach and
/// wither away; the chain jumps on within its reach and further to metal, and shocks a caster who wades; the lance
/// goes through a mob to the next and feeds its caster; the volley's shards stick in a wall for a moment.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FormRulesTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    private static (int X, int Z) CellAhead(Vector3 eye, int ahead) => ((int)MathF.Floor(eye.X) + ahead, (int)MathF.Floor(eye.Z));

    [Fact]
    public void SpikesRunOverTheGroundUpAStepAndStopAtAWall()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        mage.Creative = true;
        var reading = CastingServer.Bind(mage, "frost:_,_,_,_");
        var eye = mage.Position;
        // A step up three blocks out, a wall two high seven blocks out
        for (var ahead = 3; ahead <= 12; ahead++)
        for (var aside = -1; aside <= 1; aside++)
            _s.SetCell(CellAhead(eye, ahead).X, _s.FloorY + 1, CellAhead(eye, 0).Z + aside, CastingServer.Stone);
        var wall = CellAhead(eye, 7).X;
        for (var aside = -1; aside <= 1; aside++)
        for (var up = 2; up <= 3; up++)
            _s.SetCell(wall, _s.FloorY + up, CellAhead(eye, 0).Z + aside, CastingServer.Stone);
        Assert.True(reading.Reach > 8f, "the spikes' reach no longer passes the wall this test builds");

        Assert.Equal(CastVerdict.Cast, _s.Cast(mage, _s.Ahead(mage, 6f)));
        var seen = new Dictionary<int, Vector3>();
        for (var i = 0; i < 80; i++)
        {
            _s.Tick();
            foreach (var spike in _s.BodiesOf(SpellBodyShape.Spike)) seen[spike.Id] = spike.Position;
        }

        Assert.True(seen.Count >= 4, $"only {seen.Count} spikes rose");
        // Before the step they stand on the floor, past it one block higher, and none stands in or past the wall
        Assert.Contains(seen.Values, p => p.X < eye.X + 2.5f && MathF.Abs(p.Y - (_s.FloorY + 1)) < 0.01f);
        Assert.Contains(seen.Values, p => p.X > eye.X + 4f && MathF.Abs(p.Y - (_s.FloorY + 2)) < 0.01f);
        Assert.All(seen.Values, p => Assert.True(p.X < wall, $"a spike stands at x {p.X}, in or past the wall at {wall}"));
        // And they are gone again: a spike stands a moment and shatters
        _s.TickFor(4);
        Assert.Empty(_s.BodiesOf(SpellBodyShape.Spike));
    }

    [Fact]
    public void SpikesPierceEveryMobAlongTheRunOnce()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        mage.Creative = true;
        CastingServer.Bind(mage, "frost:_,_,_,_");
        var near = _s.Spawn(mage, 3f, size: 3);
        var far = _s.Spawn(mage, 6f, size: 3);
        var (nearHealth, farHealth) = (near.Health, far.Health);

        _s.Cast(mage, _s.Ahead(mage, 6f));
        _s.TickFor(1.5);

        Assert.True(near.Health < nearHealth && far.Health < farHealth, "the run did not reach both mobs");
        // One run wounds a mob once, however many spikes rise under it
        var once = nearHealth - near.Health;
        _s.Cast(mage, _s.Ahead(mage, 6f));
        _s.TickFor(1.5);
        Assert.True(nearHealth - near.Health <= once * 2 + 1, "one run wounded the mob more than once");
    }

    [Fact]
    public void TheJetBendsDownAndPushesTheMobItLandsOn()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        mage.Creative = true;
        var reading = CastingServer.Bind(mage, "water:_,_,_,_");
        Assert.Equal(ChannelForm.Jet, SpellForms.Of(reading.Form.Form).Channel(reading).Form);

        // Flown level, the stream ends lower than it left
        Span<Vector3> points = stackalloc Vector3[JetArc.MaxPoints];
        var origin = mage.Position + new Vector3(0f, 3f, 0f);
        var count = JetArc.Trace(origin, Vector3.UnitX, reading.Reach, 0.2f, _s.World.GetChunkManager(), null, points, out _, out _);
        Assert.True(count > 2);
        for (var i = 1; i < count; i++) Assert.True(points[i].Y < points[i - 1].Y, "the jet does not fall as it goes");
        Assert.True(points[count - 1].X - origin.X > reading.Reach * 0.8f, "the jet falls short of its reach");

        var slime = _s.Spawn(mage, 4f, size: 2);
        var (health, x) = (slime.Health, slime.Position.X);
        for (var i = 0; i < 60 && slime.Health == health; i++)
        {
            _s.Cast(mage, slime.Position);
            _s.Tick(SpellConfig.ChannelTickSeconds);
        }
        Assert.True(slime.Health < health, "the jet never hurt the slime");
        _s.TickFor(0.3);
        Assert.True(slime.Position.X > x, "the jet did not push the slime away");
    }

    [Fact]
    public void TheGustShovesWhatStandsInItsConeAndNothingBehindTheCaster()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        mage.Creative = true;
        CastingServer.Bind(mage, "air:_,_,_,_");
        var front = _s.Spawn(mage, 4f);
        var behind = _s.Spawn(mage, -4f);
        var (frontX, behindX) = (front.Position.X, behind.Position.X);

        _s.Cast(mage, _s.Ahead(mage, 6f));
        _s.Tick();
        Assert.True(front.Velocity.X > 1f, "the gust did not shove the mob in front");
        _s.TickFor(0.4);

        Assert.True(front.Position.X > frontX + 0.5f, $"the mob in front moved {front.Position.X - frontX}");
        Assert.True(behind.Position.X <= behindX + 0.5f, "the gust shoved a mob behind the caster");
    }

    [Fact]
    public void VinesHoldAMobTheyReachAndWitherAway()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        mage.Creative = true;
        CastingServer.Bind(mage, "growth:_,_,_,_");
        var slime = _s.Spawn(mage, 5f, size: 2);
        var rooted = StatusEffectRegistry.Require(RootTrait.Effect).Bit;

        _s.Cast(mage, _s.Ahead(mage, 6f));
        _s.TickUntil(() => (slime.Effects.Mask & rooted) != 0 || slime.IsDead, "the vines never held the slime", 20);
        Assert.NotEmpty(_s.BodiesOf(SpellBodyShape.Vine));

        _s.TickFor(12);
        Assert.Empty(_s.BodiesOf(SpellBodyShape.Vine));
        Assert.Equal(0u, slime.Effects.Mask & rooted);
    }

    [Fact]
    public void TheChainJumpsOnWithinItsReachAndFurtherToMetal()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        mage.Creative = true;
        var reading = CastingServer.Bind(mage, "storm:_,_,_,_");
        var reach = ChainForm.JumpReachOf(reading);
        var conducted = ChainJumps.ReachOf(reach, conducts: true);
        Assert.True(conducted > reach, "a conductor no longer carries a jump further");

        var first = _s.Spawn(mage, 4f, size: 3);
        var near = _s.Spawn(mage, 4f, aside: reach * 0.9f, size: 3);
        // Too far for a plain jump from either, in reach only as metal
        var metal = _s.Spawn(mage, 4f, aside: -(reach + conducted) * 0.5f, size: 3);
        var far = _s.Spawn(mage, 4f + conducted * 2.5f, aside: conducted * 2.5f, size: 3);
        var healths = new[] { first, near, metal, far }.Select(m => m.Health).ToArray();

        _s.Cast(mage, first.SightOrigin);
        _s.Tick();
        Assert.True(first.Health < healths[0], "the bolt missed its target");
        Assert.True(near.Health < healths[1], "the bolt did not jump to the mob in reach");
        Assert.Equal(healths[2], metal.Health);
        Assert.Equal(healths[3], far.Health);
        // Each jump is weaker than the one before
        Assert.True(healths[1] - near.Health <= healths[0] - first.Health);

        StuckMetal.Mark(metal, 30f);
        Assert.True(StuckMetal.Has(metal));
        _s.Cast(mage, first.SightOrigin);
        _s.Tick();
        Assert.True(metal.Health < healths[2], "the bolt did not reach the mob with metal stuck in it");
        Assert.Equal(healths[3], far.Health);
    }

    [Fact]
    public void AChainCastWadingShocksItsCasterAndOnDryGroundDoesNot()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        CastingServer.Bind(mage, "storm:_,_,_,_");
        mage.Status.Mana.Restore(1000f);
        var health = mage.Health;

        Assert.Equal(CastVerdict.Cast, _s.Cast(mage, _s.Ahead(mage, 6f)));
        _s.Tick();
        Assert.Equal(health, mage.Health);

        var eye = mage.Position;
        var water = ContentRegistry.RequireBlock("water").Id;
        for (var up = 1; up <= 2; up++)
            _s.SetCell((int)MathF.Floor(eye.X), _s.FloorY + up, (int)MathF.Floor(eye.Z), water);
        mage.Status.Mana.Restore(1000f);
        Assert.Equal(CastVerdict.Cast, _s.Cast(mage, _s.Ahead(mage, 6f)));
        Assert.True(mage.Health < health, "a chain cast standing in water did not shock its caster");
    }

    [Fact]
    public void TheLanceGoesThroughAMobToTheNextAndFeedsItsCaster()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        mage.Creative = true;
        CastingServer.Bind(mage, "blood:_,_,_,_");
        var near = _s.Spawn(mage, 3f, size: 3);
        var far = _s.Spawn(mage, 6f, size: 3);
        var (nearHealth, farHealth) = (near.Health, far.Health);
        mage.Status.TakeDamage(6);
        var hurt = mage.Health;

        _s.Cast(mage, far.SightOrigin);
        _s.TickFor(1.0);

        Assert.True(near.Health < nearHealth, "the lance missed the first mob");
        Assert.True(far.Health < farHealth, "the lance did not go through to the second mob");
        Assert.True(mage.Health > hurt, "the lance drew no life back to its caster");
        Assert.True(mage.Health <= mage.Status.Max);
    }

    [Fact]
    public void TheVolleysShardsFanOutStickInAWallAndLetGo()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        mage.Creative = true;
        var reading = CastingServer.Bind(mage, "metal:_,_,_,_");
        // More size, never fewer shards
        var shards = VolleyForm.ShardsOf(reading);
        Assert.True(shards > 1);
        Assert.True(VolleyForm.ShardsOf(SpellCharge.Charged(reading, 1f)) >= shards);

        var eye = mage.Position;
        var wall = (int)MathF.Floor(eye.X) + 5;
        for (var aside = -4; aside <= 4; aside++)
        for (var up = 1; up <= 5; up++)
            _s.SetCell(wall, _s.FloorY + up, (int)MathF.Floor(eye.Z) + aside, CastingServer.Stone);

        _s.Cast(mage, new Vector3(wall, eye.Y, eye.Z));
        _s.TickFor(0.5);
        var stuck = _s.BodiesOf(SpellBodyShape.Shard);
        Assert.Equal(shards, stuck.Count);
        // Stuck: at the wall's face, apart from each other, and still
        Assert.All(stuck, s => Assert.InRange(s.Position.X, wall - 0.6f, wall + 0.1f));
        Assert.True(stuck.Max(s => s.Position.Z) - stuck.Min(s => s.Position.Z) > 0.2f, "the shards did not fan out");
        var places = stuck.Select(s => s.Position).ToList();
        _s.TickFor(0.2);
        Assert.Equal(places, _s.BodiesOf(SpellBodyShape.Shard).Select(s => s.Position).ToList());

        _s.TickFor(5);
        Assert.Empty(_s.BodiesOf(SpellBodyShape.Shard));
        // The wall is as it was: a shard changes no cell
        Assert.Equal(CastingServer.Stone, _s.World.GetChunkManager().GetBlockGlobal(wall, _s.FloorY + 2, (int)MathF.Floor(eye.Z)));
    }
}
