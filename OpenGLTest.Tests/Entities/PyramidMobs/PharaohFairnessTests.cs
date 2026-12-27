using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.PyramidMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.PyramidMobs;

/// <summary>The pharaoh's fight can be read: every blow out of the floor is announced, whoever minds the marks fares far
/// better than one who does not, nothing holds a player in a chain, he can be punished but not held, and nothing of it is
/// left when it is over.</summary>
public sealed class PharaohFairnessTests
{
    // A fight of one who stands at him and minds nothing, past half his health from the start when enraged
    private static PharaohHall Fight(int seed, bool enraged, Func<PharaohHall, FightBot, bool> each, float seconds = 90f)
    {
        var hall = new PharaohHall(seed);
        var bot = new FightBot(hall, hall.Join(8f, 0f), dodges: false);
        hall.Tick();
        if (enraged) hall.Pharaoh.TakeDamage(hall.Pharaoh.MaxHealth / 2 + 1);
        hall.Run(seconds, () =>
        {
            bot.Fight(0);
            return each(hall, bot);
        });
        return hall;
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void Every_mark_warns_before_it_strikes(int seed, bool enraged)
    {
        var seen = new HashSet<int>();
        Fight(seed, enraged, (hall, _) =>
        {
            foreach (var mark in hall.Pharaoh.Marks)
            {
                if (!seen.Add(mark.Id)) continue;
                Assert.False(mark.IsRunning);
                Assert.True(mark.Left - mark.Run >= PharaohMovesConfig.LeastLead - PharaohHall.Step - 1e-3f,
                    $"{mark.Kind} gave only {mark.Left - mark.Run:0.00} s");
            }
            return false;
        }, 150f);
        Assert.NotEmpty(seen);
    }

    [Fact]
    public void Between_one_who_stands_at_him_and_one_who_keeps_away_he_uses_all_he_has()
    {
        var kinds = new HashSet<PharaohMarkKind>();
        foreach (var kites in new[] { true, false })
        {
            var hall = new PharaohHall();
            var bot = new FightBot(hall, hall.Join(8f, 0f), dodges: false);
            hall.Tick();
            hall.Pharaoh.TakeDamage(hall.Pharaoh.MaxHealth / 2 + 1);
            hall.Run(120f, () =>
            {
                if (kites) bot.Kite(0, 1f);
                else bot.Fight(0);
                kinds.UnionWith(hall.Pharaoh.Marks.Select(mark => mark.Kind));
                return false;
            });
        }
        Assert.Empty(Enum.GetValues<PharaohMarkKind>().Except(kinds));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void There_is_always_ground_near_enough_to_be_safe_on(int seed, bool enraged)
    {
        const float walk = 6f;
        Fight(seed, enraged, (hall, bot) =>
        {
            var here = bot.Body.Eye;
            // What strikes next, with all that goes off with it: from its first sight there must be time to walk clear
            foreach (var mark in hall.Pharaoh.Marks)
            {
                var lead = mark.Total - mark.Run;
                if (mark.IsRunning || mark.Total - mark.Left > PharaohHall.Step * 1.5f || mark.Kind == PharaohMarkKind.Obelisk) continue;
                Assert.True(CanReachSafety(hall, here, lead, walk),
                    $"no way out of {mark.Kind} at {here} among {string.Join(", ", hall.Pharaoh.Marks.Select(m => m.Kind))}");
            }
            return false;
        });
    }

    private static bool CanReachSafety(PharaohHall hall, Vector3 here, float lead, float walk)
    {
        for (var radius = 0f; radius <= walk * lead; radius += 0.4f)
        for (var turn = 0; turn < 24; turn++)
        {
            var at = here + PharaohMark.DirectionOf(turn * MathF.Tau / 24f) * radius;
            if (hall.Arena.Contains(at) && !FightBot.IsStruck(hall, at, lead + 0.05f)) return true;
        }
        return false;
    }

    [Fact]
    public void Minding_the_marks_saves_most_of_the_blows()
    {
        var minded = 0;
        var not = 0;
        for (var seed = 1; seed <= 4; seed++)
        {
            foreach (var dodges in new[] { true, false })
            {
                var hall = new PharaohHall(seed);
                var bot = new FightBot(hall, hall.Join(8f, 0f), dodges);
                hall.Run(60f, () =>
                {
                    bot.Fight(1);
                    return false;
                });
                if (dodges) minded += bot.Suffered;
                else not += bot.Suffered;
            }
        }
        Assert.True(minded * 2 < not, $"{minded} suffered with care, {not} without");
    }

    [Fact]
    public void Whoever_the_crook_drags_in_gets_time_to_stand_up()
    {
        var dragged = 0;
        for (var seed = 1; seed <= 12 && dragged < 3; seed++)
        {
            var hall = new PharaohHall(seed);
            var body = hall.Join(1.5f, 0f);
            var (hits, mercy, orbs) = (0, 0f, 0);
            hall.Run(40f, () =>
            {
                mercy -= PharaohHall.Step;
                // An orb already on its way is another matter: it can be seen coming
                var flew = orbs;
                orbs = hall.Mobs.Curses.Count;
                if (body.HitsTaken == hits) return false;
                Assert.True(mercy <= 0f || flew > orbs, "struck again before they could get clear");
                hits = body.HitsTaken;
                // The crook's is the blow that throws them toward him
                var toward = hall.Pharaoh.Position - body.Eye;
                if (body.LastKnockback.Length() < 6f || Vector3.Dot(body.LastKnockback, toward) <= 0f) return false;
                dragged++;
                mercy = PharaohMovesConfig.PullMercySeconds - PharaohHall.Step * 2f;
                return false;
            });
        }
        Assert.True(dragged > 0, "nobody was ever caught");
    }

    [Fact]
    public void Heavy_blows_break_him_off_but_never_hold_him()
    {
        var hall = new PharaohHall();
        var bot = new FightBot(hall, hall.Join(8f, 0f), dodges: false);
        var (staggers, moves, count) = (0, 0, hall.Pharaoh.AttackCount);
        hall.Run(40f, () =>
        {
            bot.Fight(0);
            hall.Pharaoh.TakeDamage(PyramidMobConfig.PharaohStaggerHit);
            hall.Pharaoh.RestoreState(hall.Pharaoh.MaxHealth, hall.Pharaoh.Facing, hall.Pharaoh.Velocity);
            if (hall.Pharaoh.AttackCount == count) return false;
            count = hall.Pharaoh.AttackCount;
            if (hall.Pharaoh.CurrentMove == PharaohMove.Stagger) staggers++;
            else moves++;
            return false;
        });
        Assert.True(staggers > 0);
        Assert.True(moves > staggers);
        Assert.True(bot.Body.HitsTaken > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void When_it_is_over_no_mark_orb_or_block_of_it_is_left(bool heDies)
    {
        var hall = new PharaohHall();
        var before = Cells(hall);
        var body = hall.Join(3f, 5f);
        // Until as much of it as there can be is about
        Assert.True(hall.Run(120f, () => hall.Pharaoh.Marks.Count > 3 && hall.Pharaoh.Marks.Any(mark => mark.IsRunning)));
        if (heDies) hall.Pharaoh.TakeDamage(int.MaxValue);
        else body.IsDead = true;
        hall.Tick();
        hall.Tick();
        Assert.Empty(hall.Pharaoh.Marks);
        Assert.Empty(hall.Mobs.Curses);
        Assert.Equal(before, Cells(hall));
    }

    private static List<ushort> Cells(PharaohHall hall)
    {
        var cells = new List<ushort>();
        for (var x = -5; x < 20; x++)
        for (var y = 0; y < 12; y++)
        for (var z = -4; z < 21; z++) cells.Add(hall.Chunks.GetBlockGlobal(x, y, z));
        return cells;
    }

    [Fact]
    public void Half_dead_he_calls_the_sun_and_only_an_obelisks_shade_saves_from_it()
    {
        var hall = new PharaohHall();
        var body = hall.Join(8f, 0f);
        hall.Tick();
        hall.Pharaoh.TakeDamage(hall.Pharaoh.MaxHealth / 2 + 1);
        PharaohMark? flare = null;
        Assert.True(hall.Run(20f, () => (flare = hall.Pharaoh.Marks.Cast<PharaohMark?>()
            .FirstOrDefault(mark => mark is { Kind: PharaohMarkKind.Judgment, Left: < 0.2f })) != null));
        var marks = hall.Pharaoh.Marks;
        var obelisk = marks.First(mark => mark.Kind == PharaohMarkKind.Obelisk);
        var away = Vector3.Normalize((obelisk.Origin - flare!.Value.Origin) with { Y = 0f });
        Assert.False(PharaohGround.Covers(marks, flare.Value, obelisk.Origin + away * 1.5f));
        Assert.True(PharaohGround.Covers(marks, flare.Value, obelisk.Origin - away * 1.5f));

        body.Eye = body.Eye with { X = obelisk.Origin.X + away.X * 1.5f, Z = obelisk.Origin.Z + away.Z * 1.5f };
        var hits = body.HitsTaken;
        var id = flare.Value.Id;
        hall.Run(1f, () => hall.Pharaoh.Marks.All(mark => mark.Id != id));
        Assert.Equal(hits, body.HitsTaken);
    }

    [Fact]
    public void A_flame_ends_the_scarabs_that_run_past_it()
    {
        var hall = new PharaohHall();
        var fire = ContentRegistry.RequireBlock("brazier").Id;
        Assert.True(BlockType.ById[fire] is { WarmRadius: > 0 });
        hall.Join(3f, 5f);
        PharaohMark swarm = default;
        Assert.True(hall.Run(120f, () => (swarm = hall.Pharaoh.Marks.FirstOrDefault(mark =>
            mark is { Kind: PharaohMarkKind.Swarm, IsRunning: true, Left: > 3f })).Id != 0));
        var (along, across) = hall.Arena.Locate(swarm.Origin);
        hall.Set((int)MathF.Floor(along), 1, (int)MathF.Floor(across), fire);
        Assert.True(hall.Run(1f, () => hall.Pharaoh.Marks.All(mark => mark.Id != swarm.Id)));
    }
}
