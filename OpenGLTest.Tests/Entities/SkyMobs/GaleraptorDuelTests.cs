using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Entities.SkyMobs;

/// <summary>
/// The rules of the galeraptor's duel, driven headless through its manager: no attack of its ever lifts its target; a
/// swoop flies the line it fixed whatever its target does after; a swoop that touched nobody always ends in an opening
/// on the ground within a blade's reach of where its target stood, and a turned one in a longer one; a hit that landed
/// gives none; an enraged raptor's tells are shorter but still there; the volley is stopped by cover and dodged by
/// stepping aside; the gust pushes along the ground only as far as the ground goes and never twice in a row; the
/// boulder hits only inside the disc it marked; two raptors on one target take turns; and a mark survives the wire.
/// </summary>
public sealed class GaleraptorDuelTests
{
    public GaleraptorDuelTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const float FloorTop = 1f;
    private static readonly Vector3 Middle = new(8.5f, FloorTop, 8.5f);

    private static EntityType Raptor => EntityRegistry.Require(Galeraptor.EntityName);

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    private static StubTarget PlayerAt(Vector3 feet) => new(StubTarget.EyeAt(feet));

    private static Vector3 FeetOf(IMobTarget target) => target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);

    private sealed class Duel
    {
        public ChunkManager Chunks { get; init; } = MobTestWorld.WideFloor(Stone);
        public SkyMobManager Manager { get; } = new(Raptor, null);
        public DropManager Drops { get; } = new();
        public List<IMobTarget> Targets { get; } = [];

        public Galeraptor Spawn(Vector3 at) => (Galeraptor)Manager.Spawn(Galeraptor.EntityName, at, spawnIn: false)!;

        public void Step() => Manager.Update(Dt, Chunks, Drops, Targets);

        /// <summary>Steps until <paramref name="done"/> holds; false when <paramref name="seconds"/> ran out first.</summary>
        public bool StepUntil(Func<bool> done, float seconds)
        {
            for (var i = 0; i < (int)(seconds / Dt); i++)
            {
                if (done()) return true;
                Step();
            }
            return done();
        }
    }

    private static (Duel Duel, Galeraptor Raptor, StubTarget Target) Facing(Vector3 raptorOffset)
    {
        var duel = new Duel();
        var target = PlayerAt(Middle);
        duel.Targets.Add(target);
        return (duel, duel.Spawn(Middle + raptorOffset), target);
    }

    // Brings a raptor below the share of its health where it turns angry, without killing it
    private static void Enrage(Galeraptor raptor)
    {
        raptor.TakeDamage(raptor.Health - Math.Max(1, (int)(raptor.MaxHealth * GaleraptorConfig.EnrageHealthShare) - 1));
        Assert.True(raptor is { IsEnraged: true, IsDying: false });
    }

    [Theory]
    [InlineData(RaptorAttack.Swoop)]
    [InlineData(RaptorAttack.Volley)]
    [InlineData(RaptorAttack.Gust)]
    [InlineData(RaptorAttack.Boulder)]
    public void NoAttackEverLiftsItsTarget(RaptorAttack attack)
    {
        // The gust wants its target close, the rest are thrown from the ring it circles at
        var offset = attack == RaptorAttack.Gust ? new Vector3(2.5f, 3f, 0f) : new Vector3(6f, 4f, 0f);
        var (duel, raptor, target) = Facing(offset);
        Assert.True(raptor.Begin(attack, target, duel.Chunks));

        Assert.True(duel.StepUntil(() => target.HitsTaken > 0, 20f), $"the {attack} never reached a target standing still");
        duel.StepUntil(() => !raptor.IsEngaged, 20f);
        Assert.Equal(0f, target.MaxLift);
    }

    [Fact]
    public void ACommittedSwoopFliesTheLineItFixedWhateverItsTargetDoes()
    {
        var (duel, raptor, target) = Facing(new Vector3(6f, 4f, 0f));
        Assert.True(raptor.Begin(RaptorAttack.Swoop, target, duel.Chunks));

        // Through the tell it still turns with its target: the line it fixes runs to where the target is at the lock
        Assert.True(duel.StepUntil(() => raptor.Phase == RaptorPhase.SwoopTell, 1f));
        target.Eye += new Vector3(0f, 0f, 2f);
        Assert.True(duel.StepUntil(() => raptor.Phase == RaptorPhase.SwoopLock, 5f), "the swoop never locked");
        var line = raptor.Swoop;
        Assert.True(Vector3.Distance(line.Strike, RealmMob.ChestOf(target.Eye)) < 1e-3f, "the line was not fixed on the target");
        Assert.True(raptor.Mark is { Kind: RaptorMarkKind.Swoop }, "a committed swoop marks no ground");

        // From the lock on the target may run wherever it likes: the line, the mark's ground and the flight stay put
        target.Eye += new Vector3(-1f, 0f, 5f);
        var side = new Vector3(-line.Forward.Z, 0f, line.Forward.X);
        var flew = false;
        for (var i = 0; i < (int)(6f / Dt) && raptor.Phase is RaptorPhase.SwoopLock or RaptorPhase.Rake; i++)
        {
            duel.Step();
            if (raptor.Phase != RaptorPhase.Rake) continue;
            flew = true;
            Assert.Equal(line, raptor.Swoop);
            Assert.True(MathF.Abs(Vector3.Dot(raptor.Position - line.Start, side)) < 0.05f, "the rush left its line");
            var heading = new Vector3(-MathF.Sin(raptor.Facing), 0f, -MathF.Cos(raptor.Facing));
            Assert.True(Vector3.Dot(heading, line.Forward) > 0.8f, "the rush turned after its target");
        }
        Assert.True(flew, "the swoop never flew");
        Assert.Equal(0, target.HitsTaken);
    }

    [Theory]
    [InlineData(6f, 4f, 0f)]
    [InlineData(-4f, 5f, 3f)]
    [InlineData(1f, 6f, -7f)]
    [InlineData(0.1f, 5f, 0.1f)]
    public void ASwoopThatTouchesNobodyAlwaysEndsInAnOpeningWithinABladesReach(float x, float y, float z)
    {
        var (duel, raptor, target) = Facing(new Vector3(x, y, z));
        var stood = target.Eye;
        Assert.True(raptor.Begin(RaptorAttack.Swoop, target, duel.Chunks));
        Assert.True(duel.StepUntil(() => raptor.Phase == RaptorPhase.SwoopLock, 5f));

        // The sidestep: two blocks off the line, as it folds its wings
        const float sidestep = 2f;
        var line = raptor.Swoop;
        target.Eye += new Vector3(-line.Forward.Z, 0f, line.Forward.X) * sidestep;

        Assert.True(duel.StepUntil(() => raptor.IsOpen, 6f), "a missed swoop gave no opening");
        Assert.Equal(RaptorPhase.Grounded, raptor.Phase);
        Assert.Equal(0, target.HitsTaken);

        // Through the whole opening it lies on the ground, attacking nobody, where the sidestepped player's swing
        // reaches it
        var openSeconds = 0f;
        var settled = 0f;
        while (raptor.IsOpen && openSeconds < 10f)
        {
            duel.Step();
            openSeconds += Dt;
            if (!raptor.IsOpen || openSeconds < 0.5f) continue;
            settled += Dt;
            Assert.True(raptor.Feet.Y - FloorTop < 0.1f, $"it hangs {raptor.Feet.Y - FloorTop} over the ground in its opening");
            Assert.True(Vector3.Distance(raptor.Position, target.Eye) < Combat.PunchReach,
                $"it sits {Vector3.Distance(raptor.Position, target.Eye)} from the player who sidestepped");
            Assert.True(Vector3.Distance(raptor.Position, stood) < Combat.PunchReach - sidestep,
                $"it sits {Vector3.Distance(raptor.Position, stood)} from where its target stood");
        }
        Assert.True(settled > 1f, $"the opening lasted only {openSeconds} s");
        Assert.Equal(0, target.HitsTaken);

        // Then it gets back up and comes again
        Assert.Equal(RaptorPhase.TakeOff, raptor.Phase);
        Assert.True(duel.StepUntil(() => raptor.Phase == RaptorPhase.SwoopTell, 12f), "it never attacked again");
    }

    [Fact]
    public void ATurnedRakeStunsItLongerThanAMissAndOneThatLandsGivesNoOpening()
    {
        float OpenSecondsAfterSwoop(Action<StubTarget, Galeraptor> atLock, out StubTarget target)
        {
            var (duel, raptor, struck) = Facing(new Vector3(6f, 4f, 0f));
            target = struck;
            Assert.True(raptor.Begin(RaptorAttack.Swoop, struck, duel.Chunks));
            Assert.True(duel.StepUntil(() => raptor.Phase == RaptorPhase.SwoopLock, 5f));
            atLock(struck, raptor);
            var open = 0f;
            for (var i = 0; i < (int)(15f / Dt) && (raptor.IsEngaged || i == 0); i++)
            {
                duel.Step();
                if (raptor.IsOpen) open += Dt;
            }
            return open;
        }

        var missed = OpenSecondsAfterSwoop((t, r) => t.Eye += new Vector3(-r.Swoop.Forward.Z, 0f, r.Swoop.Forward.X) * 3f, out _);
        var turned = OpenSecondsAfterSwoop((t, _) => t.Blocks = HitKind.Melee, out var guard);
        var landed = OpenSecondsAfterSwoop((_, _) => { }, out var hit);

        Assert.Equal(1, guard.Blocked);
        Assert.Equal(0, guard.DamageTaken);
        Assert.True(missed > 0f);
        Assert.True(turned > missed, $"a turned rake's opening ({turned} s) is no longer than a miss's ({missed} s)");

        // One swoop rakes once, however long the target stays in its way
        Assert.Equal(1, hit.HitsTaken);
        Assert.True(hit.DamageTaken > 0);
        Assert.Equal(0f, landed);
    }

    [Fact]
    public void AnEnragedRaptorWarnsForLessTimeButStillWarns()
    {
        float WarningSeconds(bool enraged)
        {
            var (duel, raptor, target) = Facing(new Vector3(6f, 4f, 0f));
            if (enraged) Enrage(raptor);
            Assert.True(raptor.Begin(RaptorAttack.Swoop, target, duel.Chunks));
            var warned = 0f;
            for (var i = 0; i < (int)(6f / Dt) && raptor.Phase is RaptorPhase.SwoopTell or RaptorPhase.SwoopLock; i++)
            {
                duel.Step();
                warned += Dt;
            }
            Assert.Equal(RaptorPhase.Rake, raptor.Phase);
            return warned;
        }

        var calm = WarningSeconds(enraged: false);
        var angry = WarningSeconds(enraged: true);
        Assert.True(angry < calm, $"an enraged raptor warns {angry} s, a calm one {calm} s");
        // A reaction and a step aside still fit: the folded hold alone outlasts a human reaction
        Assert.True(angry > 0.6f, $"an enraged swoop warns only {angry} s");
        Assert.True(GaleraptorConfig.SwoopLockEnragedSeconds > 0.25f);
    }

    [Fact]
    public void TheVolleyIsStoppedByCoverAndMissesATargetThatStepsAside()
    {
        // In the open, standing still: the volley hits
        var (open, thrower, still) = Facing(new Vector3(7f, 3f, 0f));
        Assert.True(thrower.Begin(RaptorAttack.Volley, still, open.Chunks));
        Assert.True(open.StepUntil(() => open.Manager.Feathers.Count > 0, 4f), "the volley threw nothing");
        Assert.Equal(thrower.VolleyFeathers, open.Manager.Feathers.Count);
        Assert.True(open.StepUntil(() => still.HitsTaken > 0, 4f), "no feather reached a target standing in the open");

        // An enraged raptor throws more of them
        var (wild, angry, _) = Facing(new Vector3(7f, 3f, 0f));
        Enrage(angry);
        Assert.True(angry.VolleyFeathers > thrower.VolleyFeathers);

        // Stepping aside once they are in the air: every feather flies past
        var (dodge, second, dodger) = Facing(new Vector3(7f, 3f, 0f));
        Assert.True(second.Begin(RaptorAttack.Volley, dodger, dodge.Chunks));
        Assert.True(dodge.StepUntil(() => dodge.Manager.Feathers.Count > 0, 4f));
        dodger.Eye += new Vector3(0f, 0f, 4f);
        dodge.StepUntil(() => dodge.Manager.Feathers.Count == 0, 6f);
        Assert.Empty(dodge.Manager.Feathers);
        Assert.Equal(0, dodger.HitsTaken);

        // Behind a wall: every feather breaks on it
        var (walled, third, hidden) = Facing(new Vector3(7f, 3f, 0f));
        var chunk = walled.Chunks.Chunks[Vector3.Zero];
        for (var wz = 5; wz <= 11; wz++)
        for (var wy = 1; wy <= 8; wy++)
            chunk.SetBlockRaw(10, wy, wz, Stone, 0);
        Assert.True(third.Begin(RaptorAttack.Volley, hidden, walled.Chunks));
        walled.StepUntil(() => !third.IsEngaged && walled.Manager.Feathers.Count == 0, 8f);
        Assert.Equal(0, hidden.HitsTaken);
        _ = wild;
    }

    [Fact]
    public void TheGustPushesAlongTheGroundOnlyAndNeverTwiceInARow()
    {
        var (duel, first, target) = Facing(new Vector3(2.5f, 3f, 0f));
        var second = duel.Spawn(Middle + new Vector3(-2.5f, 3f, 0f));
        Assert.True(first.Begin(RaptorAttack.Gust, target, duel.Chunks));
        Assert.True(first.Mark is { Kind: RaptorMarkKind.Gust }, "the gust marks no cone");
        Assert.True(first.Mark!.Value.Covers(FeetOf(target)), "the cone it marked misses the target it was blown at");

        Assert.True(duel.StepUntil(() => target.HitsTaken > 0, 4f), "the gust never blew");
        Assert.Equal(0, target.DamageTaken);
        Assert.True(target.LastKnockback.Length() > 0f);
        Assert.True(Vector3.Dot(target.LastKnockback, FeetOf(target) - first.Position) > 0f, "the gust pulled its target in");

        // A second raptor's gust right behind the first pushes nobody; once the first has worn off it does
        second.HasTurn = true;
        duel.StepUntil(() => !second.IsEngaged && !first.IsEngaged, 6f);
        var before = target.HitsTaken;
        var stacked = second.Begin(RaptorAttack.Gust, target, duel.Chunks)
                      && duel.StepUntil(() => !second.IsEngaged, 4f) && target.HitsTaken > before;
        Assert.False(stacked && GaleraptorConfig.GustStackSeconds > 4f);

        // A target that left the cone during the tell is not pushed
        var (aside, blower, stepper) = Facing(new Vector3(2.5f, 3f, 0f));
        Assert.True(blower.Begin(RaptorAttack.Gust, stepper, aside.Chunks));
        var cone = blower.Mark!.Value;
        stepper.Eye += new Vector3(-cone.Forward.Z, 0f, cone.Forward.X) * 6f;
        aside.StepUntil(() => !blower.IsEngaged, 4f);
        Assert.Equal(0, stepper.HitsTaken);
    }

    [Fact]
    public void TwoGustsAtOnceOnOneTargetPushItOnce()
    {
        var chunks = MobTestWorld.WideFloor(Stone);
        var target = PlayerAt(Middle);
        var hits = 0;
        var attacks = new RaptorAttacks((_, _, _, _, _) => true, (_, _, _, _, _, _) =>
        {
            hits++;
            return true;
        });
        var one = new Galeraptor(Raptor, Middle + new Vector3(2f, 2f, 0f), spawnIn: false);
        var two = new Galeraptor(Raptor, Middle + new Vector3(-2f, 2f, 0f), spawnIn: false);
        Assert.True(one.Begin(RaptorAttack.Gust, target, chunks));
        Assert.True(two.Begin(RaptorAttack.Gust, target, chunks));
        for (var i = 0; i < (int)(4f / Dt) && (one.Phase == RaptorPhase.Gust || two.Phase == RaptorPhase.Gust); i++)
        {
            attacks.BeginFrame([one, two], Dt);
            foreach (var raptor in new[] { one, two })
            {
                raptor.Update(Dt, chunks, target);
                attacks.Land(raptor, [target], chunks);
            }
        }
        Assert.False(one.Phase == RaptorPhase.Gust || two.Phase == RaptorPhase.Gust, "a gust never ended");
        Assert.Equal(1, hits);
    }

    [Fact]
    public void AGustNeverPushesAPlayerOffAnIsland()
    {
        // A lone island: one chunk of floor with nothing round it
        var chunks = MobTestWorld.Floor(Stone);
        var wanted = GaleraptorConfig.GustPushBlocks;
        for (var x = 0.3f; x < Chunk.Size; x += 0.7f)
        for (var z = 0.3f; z < Chunk.Size; z += 1.9f)
        for (var turn = 0; turn < 16; turn++)
        {
            var (sin, cos) = MathF.SinCos(turn * MathF.Tau / 16f);
            var direction = new Vector3(cos, 0f, sin);
            var feet = new Vector3(x, FloorTop, z);
            var pushed = GustPush.SafeBlocks(chunks, feet, direction, wanted);
            Assert.InRange(pushed, 0f, wanted);
            var end = feet + direction * pushed;
            Assert.True(end.X is > 0f and < Chunk.Size && end.Z is > 0f and < Chunk.Size,
                $"a gust at {feet} along {direction} ends at {end}, off the island");
        }

        // Every other blow's knockback is cut the same way: at the brink a rake shoves nobody outward
        var brink = StubTarget.EyeAt(new Vector3(Chunk.Size - 0.4f, FloorTop, 8.5f));
        Assert.Equal(0f, GustPush.CapSpeed(chunks, brink, brink - Vector3.UnitX, GaleraptorConfig.RakeKnockbackSpeed));
        Assert.Equal(GaleraptorConfig.RakeKnockbackSpeed,
            GustPush.CapSpeed(chunks, StubTarget.EyeAt(Middle), Middle - Vector3.UnitX, GaleraptorConfig.RakeKnockbackSpeed), 3);

        // Inland the push is whole; at the brink there is none
        Assert.Equal(wanted, GustPush.SafeBlocks(chunks, Middle, Vector3.UnitX, wanted));
        Assert.Equal(0f, GustPush.SafeBlocks(chunks, new Vector3(Chunk.Size - 0.4f, FloorTop, 8.5f), Vector3.UnitX, wanted));

        // The real body, blown at the edge from every distance: it slides to a stop still standing on the island
        var keys = new ScriptedKeyboard();
        for (var fromEdge = 0.5f; fromEdge <= wanted + 3f; fromEdge += 0.5f)
        {
            var camera = new Camera(null, null);
            var feet = new Vector3(Chunk.Size - fromEdge, FloorTop, 8.5f);
            camera.TestTeleport(StubTarget.EyeAt(feet), yaw: 0f, pitch: 0f);
            for (var i = 0; i < 10; i++) camera.Update(Dt, keys, chunks);
            camera.TakeHit(GaleraptorConfig.GustDamage, HitKind.Area, Vector3.UnitX,
                GustPush.SafeSpeed(chunks, feet, Vector3.UnitX, wanted), 0f);
            for (var i = 0; i < (int)(3f / Dt); i++) camera.Update(Dt, keys, chunks);
            Assert.True(camera.Position.X < Chunk.Size, $"blown off from {fromEdge} blocks inland");
            Assert.True(MathF.Abs(camera.Position.Y - StubTarget.EyeAt(feet).Y) < 0.05f, $"fell from {fromEdge} blocks inland");
            if (fromEdge >= wanted + GaleraptorConfig.GustEdgeMarginBlocks + 0.5f)
                Assert.True(camera.Position.X - feet.X > wanted * 0.8f, "an inland push fell short");
        }
    }

    [Fact]
    public void TheBoulderHitsOnlyInsideTheDiscItMarked()
    {
        // Standing still under it: hit once, by the rock, after the disc was shown
        var (duel, raptor, target) = Facing(new Vector3(5f, 4f, 0f));
        Assert.True(raptor.Begin(RaptorAttack.Boulder, target, duel.Chunks));
        Assert.True(duel.StepUntil(() => raptor.HoldsBoulder, 8f), "it never picked a rock up");
        Assert.Single(duel.Manager.Boulders);
        Assert.Null(raptor.Mark);
        Assert.True(duel.StepUntil(() => raptor.Phase == RaptorPhase.BoulderAim, 10f), "it never got over its target");
        var disc = raptor.Mark!.Value;
        Assert.Equal(RaptorMarkKind.Boulder, disc.Kind);
        Assert.True(disc.Covers(FeetOf(target)));
        Assert.Equal(0, target.HitsTaken);
        Assert.True(duel.StepUntil(() => !raptor.IsEngaged, 10f));
        Assert.Equal(1, target.HitsTaken);
        Assert.True(target.DamageTaken > 0);
        Assert.Empty(duel.Manager.Boulders);

        // Walking out of the disc once it shows: the rock breaks on the ground and hurts nobody
        var (second, dropper, walker) = Facing(new Vector3(5f, 4f, 0f));
        Assert.True(dropper.Begin(RaptorAttack.Boulder, walker, second.Chunks));
        Assert.True(second.StepUntil(() => dropper.Phase == RaptorPhase.BoulderAim, 18f));
        var marked = dropper.Mark!.Value;
        walker.Eye += new Vector3(GaleraptorConfig.BoulderRadius + 1.5f, 0f, 0f);
        Assert.False(marked.Covers(FeetOf(walker)));
        Assert.True(second.StepUntil(() => !dropper.IsEngaged, 10f));
        Assert.Equal(0, walker.HitsTaken);
        Assert.Empty(second.Manager.Boulders);

        // A carrier killed with the rock in its talons loses it
        var (third, doomed, spared) = Facing(new Vector3(5f, 4f, 0f));
        Assert.True(doomed.Begin(RaptorAttack.Boulder, spared, third.Chunks));
        Assert.True(third.StepUntil(() => doomed.HoldsBoulder, 8f));
        doomed.TakeDamage(doomed.Health);
        third.StepUntil(() => third.Manager.Boulders.Count == 0, 2f);
        Assert.Empty(third.Manager.Boulders);
        Assert.Equal(0, spared.HitsTaken);
    }

    [Fact]
    public void TwoRaptorsOnOneTargetTakeTurns()
    {
        var (duel, first, target) = Facing(new Vector3(6f, 4f, 0f));
        var second = duel.Spawn(Middle + new Vector3(-6f, 4f, 0f));
        var turns = new Dictionary<Galeraptor, int> { [first] = 0, [second] = 0 };
        Galeraptor? attacking = null;
        for (var i = 0; i < (int)(60f / Dt); i++)
        {
            duel.Step();
            Assert.False(first.IsEngaged && second.IsEngaged, "both raptors attacked one target at once");
            var now = first.IsEngaged ? first : second.IsEngaged ? second : null;
            if (now != null && now != attacking) turns[now]++;
            attacking = now;
        }
        Assert.True(turns[first] > 0 && turns[second] > 0, $"one raptor never got a turn ({turns[first]}/{turns[second]})");

        // A second target frees the second raptor: each has somebody of its own
        var (crowd, one, near) = Facing(new Vector3(6f, 4f, 0f));
        var far = PlayerAt(Middle + new Vector3(-9f, 0f, 0f));
        crowd.Targets.Add(far);
        var two = crowd.Spawn(FeetOf(far) + new Vector3(-3f, 4f, 0f));
        Assert.True(crowd.StepUntil(() => one.IsEngaged && two.IsEngaged, 20f), "a raptor with a target of its own waited");
        Assert.NotSame(one.Victim, two.Victim);
        _ = near;
    }

    [Fact]
    public void AFightKeepsBringingItDownWithinReach()
    {
        // A player who sidesteps every swoop: the raptor is on the ground again and again, never long away
        var (duel, raptor, target) = Facing(new Vector3(6f, 4f, 0f));
        var sinceOpen = 0f;
        var longest = 0f;
        var openings = 0;
        var wasOpen = false;
        var dodged = false;
        for (var i = 0; i < (int)(90f / Dt); i++)
        {
            duel.Step();
            if (raptor.Phase == RaptorPhase.SwoopLock && !dodged)
            {
                target.Eye += new Vector3(-raptor.Swoop.Forward.Z, 0f, raptor.Swoop.Forward.X) * 2f;
                // Never off the floor it stands on
                target.Eye = new Vector3(Math.Clamp(target.Eye.X, -10f, 26f), target.Eye.Y, Math.Clamp(target.Eye.Z, -10f, 26f));
                dodged = true;
            }
            if (raptor.Phase == RaptorPhase.Hover) dodged = false;
            if (raptor.IsOpen && !wasOpen) openings++;
            wasOpen = raptor.IsOpen;
            sinceOpen = raptor.IsOpen ? 0f : sinceOpen + Dt;
            longest = MathF.Max(longest, sinceOpen);
        }
        Assert.True(openings >= 6, $"only {openings} openings in a minute and a half");
        Assert.True(longest < 20f, $"it stayed out of reach for {longest} s");
    }

    [Fact]
    public void AMarkSurvivesTheWireAndAMirrorShowsTheServersPhaseAndMark()
    {
        foreach (var mark in new[]
                 {
                     RaptorMark.Swoop(new Vector3(3f, 310f, -4f), Vector3.Normalize(new Vector3(1f, 0f, -2f)), 9.5f, 1.25f).After(0.5f),
                     RaptorMark.Gust(new Vector3(-30f, 322f, 8f), -Vector3.UnitZ, 0.8f),
                     RaptorMark.Boulder(new Vector3(100f, 305f, 100f), 1.9f).After(0.25f),
                 })
        {
            var back = NetRaptorMark.Unpack(NetRaptorMark.Pack(77, mark));
            Assert.Equal(mark.Kind, back.Kind);
            Assert.Equal(mark.Origin, back.Origin);
            Assert.True(Vector3.Distance(mark.Forward, back.Forward) < 1e-4f);
            Assert.Equal(mark.Length, back.Length, 3);
            Assert.Equal(mark.Total, back.Total, 2);
            Assert.Equal(mark.Left, back.Left, 2);
        }

        // A mirror follows the phase it is told and plays that phase's clip; it never decides one itself
        var chunks = MobTestWorld.WideFloor(Stone);
        var mirror = new Galeraptor(Raptor, Middle + new Vector3(0f, 4f, 0f), spawnIn: false);
        foreach (RaptorPhase phase in Enum.GetValues<RaptorPhase>())
        {
            mirror.MirrorPhase((ushort)phase);
            Assert.Equal(phase, mirror.Phase);
            Assert.Equal(phase is RaptorPhase.Grounded or RaptorPhase.Stunned, mirror.IsOpen);
        }
        mirror.MirrorPhase(ushort.MaxValue);
        Assert.Equal(RaptorPhase.Hover, mirror.Phase);
        mirror.MirrorPhase((ushort)RaptorPhase.SwoopTell);
        Assert.True(mirror.Animation.IsPlaying(Galeraptor.DiveClip));
        var disc = RaptorMark.Boulder(Middle, 2f);
        mirror.MirrorMark(disc);
        mirror.AnimateMirror(0.5f);
        Assert.True(mirror.Mark!.Value.Left < disc.Left, "a mirrored mark does not fill between snapshots");
        mirror.MirrorMark(null);
        Assert.Null(mirror.Mark);
        _ = chunks;
    }
}
