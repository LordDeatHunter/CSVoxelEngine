using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The GL-free rules a server judges a client's world intents by: the wire form round-trips and
/// refuses malformed fields, a break completes only once the held item's hits at its pace add up
/// to the block's hardness (and never with a refused tool, a changed target or a changed item),
/// the edit rate bucket refuses a flood, and a placement may only go against a face the eye sees.
/// </summary>
public sealed class WorldIntentRuleTests
{
    public WorldIntentRuleTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Eye = new(0.5f, 65.62f, 0.5f);

    private static ushort BlockOf(string name) => ContentRegistry.RequireBlock(name).Id;

    private static WorldIntent RoundTrip(int seq, WorldIntent intent, out int readSeq)
    {
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, seq, intent);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.WorldIntent, reader.Message);
        return WorldIntentCodec.Read(reader, out readSeq);
    }

    [Fact]
    public void EveryIntentKindRoundTripsTheFieldsItCarries()
    {
        var direction = Vector3.Normalize(new Vector3(1f, -0.25f, 0.5f));
        var cell = new Vector3(3f, 64f, -2f);
        var intents = new[]
        {
            WorldIntent.BreakStart(Eye, direction, cell),
            WorldIntent.BreakComplete(Eye, direction, cell),
            WorldIntent.Place(Eye, direction, cell, -Vector3.UnitX),
            WorldIntent.Use(Eye, direction, cell),
            WorldIntent.Use(Eye, direction, null),
            WorldIntent.Throw(Eye, direction, 0.75f),
            WorldIntent.AttackWith(Eye, direction, NetAttackKind.SliceReturn),
            WorldIntent.AttackWith(Eye, direction, NetAttackKind.SwordChop),
            WorldIntent.AttackWith(Eye, direction, NetAttackKind.SwordHeavy, 0.4f),
            WorldIntent.Hammer(Eye, direction, cell),
            WorldIntent.StumpHit(Eye, direction, cell),
            WorldIntent.Reap(Eye, direction, cell),
            WorldIntent.AttackWith(Eye, direction, NetAttackKind.ScytheReap),
            WorldIntent.Waystone(Eye, direction, (-300, -420, 77)),
            WorldIntent.Forge(Eye, direction, cell, 200),
            WorldIntent.BreakAbort(Eye, direction, cell, 3.5f),
            WorldIntent.UseCharge(Eye, direction, offhand: false),
            WorldIntent.UseCharge(Eye, direction, offhand: true),
            WorldIntent.HeavyCharge(Eye, direction, lowered: false),
            WorldIntent.HeavyCharge(Eye, direction, lowered: true),
            WorldIntent.HookStrike(Eye, direction),
            WorldIntent.SceneSkip(Eye, direction),
            WorldIntent.MapTeleport(Eye, direction, -1200, 77),
            WorldIntent.OrbTable(Eye, direction, (3, 64, -2), OrbTableMove.TakeFilled(ushort.MaxValue, 12)),
        };

        var seq = 40;
        foreach (var intent in intents)
        {
            var back = RoundTrip(++seq, intent, out var readSeq);
            Assert.Equal(seq, readSeq);
            Assert.Equal(intent.Kind, back.Kind);
            Assert.Equal(intent.Eye, back.Eye);
            Assert.True(Vector3.Distance(intent.Direction, back.Direction) < 1e-5f);
            Assert.Equal(intent.HasCell, back.HasCell);
            if (intent.HasCell)
                Assert.Equal(intent.Cell, back.Cell);
            Assert.Equal(intent.Normal, back.Normal);
            Assert.Equal(intent.Charge, back.Charge);
            Assert.Equal(intent.Attack, back.Attack);
            Assert.Equal(intent.Recipe, back.Recipe);
            Assert.Equal(intent.Slot, back.Slot);
        }
    }

    [Fact]
    public void AnOrbTableMoveArrivesWholeAndAnUnknownOneIsRefused()
    {
        foreach (var move in new[]
                 {
                     OrbTableMove.Pick(null), OrbTableMove.Infuse(true), OrbTableMove.Infuse(false), OrbTableMove.PutEmpties(900, 0),
                     OrbTableMove.PutPartial(70_000), OrbTableMove.TakeEmpties(5), OrbTableMove.TakePartial(),
                     OrbTableMove.TakeFilled(901, 3),
                 })
        {
            var back = RoundTrip(1, WorldIntent.OrbTable(Eye, Vector3.UnitX, (1, 2, 3), move), out _);
            Assert.Equal(move, back.TableMove);
            // The orbs land in an inventory only the server's snapshot shows; no cell changes, and a flood is capped
            Assert.False(back.EditsCells);
            Assert.True(back.PredictsInventory);
            Assert.True(back.IsRateLimited);
        }

        var past = (OrbTableAction)(Enum.GetValues<OrbTableAction>().Max() + 1);
        foreach (var bad in new[] { new OrbTableMove(past), new OrbTableMove(OrbTableAction.TakeEmpties, Value: -1) })
            Assert.Throws<InvalidDataException>(() => RoundTrip(1, WorldIntent.OrbTable(Eye, Vector3.UnitX, (1, 2, 3), bad), out _));
    }

    [Fact]
    public void AForgePickEditsNoCellButAnswersWithTheInventoryAndDrawsFromTheEditRate()
    {
        var back = RoundTrip(6, WorldIntent.Forge(Eye, Vector3.UnitX, new Vector3(4f, 70f, -9f), 77), out _);
        Assert.Equal(NetIntentKind.Forge, back.Kind);
        // The result lands in the inventory the client predicted; no cell changes, and a flood is capped
        Assert.False(back.EditsCells);
        Assert.True(back.PredictsInventory);
        Assert.True(back.IsRateLimited);
    }

    [Fact]
    public void AForgePickCarriesTheHighestResultId()
    {
        var back = RoundTrip(3, WorldIntent.Forge(Eye, Vector3.UnitX, new Vector3(4f, 70f, -9f), ushort.MaxValue),
            out var readSeq);
        Assert.Equal(3, readSeq);
        Assert.Equal(ushort.MaxValue, back.Recipe);
        Assert.Equal(new Vector3(4f, 70f, -9f), back.Cell);
    }

    [Fact]
    public void EveryAttackKindNamesOnePatternAndTheSwordKindsRoundTripTheirSwing()
    {
        var actions = new HashSet<NetPlayerAction>();
        for (var kind = NetAttackKind.Punch; kind <= NetAttacks.Last; kind++)
        {
            // A swing needs the weapon that makes it: a sword kind needs a sword, the others never do
            Assert.Equal(NetAttacks.IsSword(kind), NetAttacks.PatternOf(kind) == AttackPattern.Sword);
            // Every kind is a distinct swing to the other clients
            Assert.True(actions.Add(NetAttacks.ActionOf(kind)), $"{kind} shares its action");
            if (!NetAttacks.IsSwing(kind))
                Assert.Throws<ArgumentOutOfRangeException>(() => NetAttacks.SwordSwingOf(kind));
        }

        // The scythe's sweep is a swing of its own: no sword makes it, and it names its swing both ways
        var reap = NetAttacks.OfSword(SwordSwing.ScytheReap);
        Assert.False(NetAttacks.IsSword(reap));
        Assert.Equal(AttackPattern.Scythe, NetAttacks.PatternOf(reap));
        Assert.Equal(SwordSwing.ScytheReap, NetAttacks.SwordSwingOf(reap));

        foreach (var swing in SwordSwings.All)
        {
            var kind = NetAttacks.OfSword(swing);
            Assert.True(NetAttacks.IsSword(kind));
            Assert.Equal(swing, NetAttacks.SwordSwingOf(kind));
        }
    }

    [Fact]
    public void ARespawnIntentCarriesNoCellAndIsNeverRateLimited()
    {
        var direction = Vector3.Normalize(new Vector3(0.25f, -1f, 0.5f));
        var respawn = WorldIntent.Respawn(Eye, direction);
        var back = RoundTrip(9, respawn, out var readSeq);
        Assert.Equal(9, readSeq);
        Assert.Equal(NetIntentKind.Respawn, back.Kind);
        Assert.Equal(Eye, back.Eye);
        Assert.True(Vector3.Distance(direction, back.Direction) < 1e-5f);
        Assert.False(back.HasCell);

        // A dead player's way back must never be held by the edit rate, edit cells or wait on an
        // inventory answer
        Assert.False(back.EditsCells);
        Assert.False(back.PredictsInventory);
        Assert.False(back.IsRateLimited);

        // The kind past the last one is unknown
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        writer.Write(1);
        writer.Write((byte)(Enum.GetValues<NetIntentKind>().Max() + 1));
        writer.Write(Eye);
        writer.Write(Vector3.UnitX);
        using var reader = new PacketReader(writer.ToArray());
        _ = reader.Message;
        Assert.Throws<InvalidDataException>(() => WorldIntentCodec.Read(reader, out _));
    }

    [Fact]
    public void AWaystoneTripNamesItsDestinationEditsNoCellAndDrawsFromTheEditRate()
    {
        var direction = Vector3.Normalize(new Vector3(0.5f, -0.25f, -1f));
        var back = RoundTrip(5, WorldIntent.Waystone(Eye, direction, (1200, -350, -64)), out _);
        Assert.Equal(NetIntentKind.Waystone, back.Kind);
        Assert.Equal((1200, -350, -64), (back.X, back.Y, back.Z));
        // A trip changes no cell and spends nothing the client predicted, but a flood of them is still capped
        Assert.False(back.EditsCells);
        Assert.False(back.PredictsInventory);
        Assert.True(back.IsRateLimited);
    }

    [Fact]
    public void ACastRoundTripsEverySlotAStaffCanHaveAndEditsNoCell()
    {
        var direction = Vector3.Normalize(new Vector3(0.5f, -0.25f, -1f));
        for (var slot = 0; slot < SpellConfig.StaffMaxSlots; slot++)
        {
            var back = RoundTrip(slot + 1, WorldIntent.Cast(Eye, direction, slot), out var readSeq);
            Assert.Equal(slot + 1, readSeq);
            Assert.Equal(NetIntentKind.Cast, back.Kind);
            Assert.Equal(slot, back.Slot);
            Assert.Equal(Eye, back.Eye);
            Assert.True(Vector3.Distance(direction, back.Direction) < 1e-5f);
            Assert.False(back.HasCell);

            // A cast writes no cell, so it waits on no correction, but it still draws an edit token
            Assert.False(back.EditsCells);
            Assert.True(back.IsRateLimited);
        }
    }

    [Fact]
    public void ACastSlotPastAnyStaffIsAMalformedFrame()
    {
        static PacketReader CastFrame(int slot)
        {
            using var writer = new PacketWriter(NetMessage.WorldIntent);
            writer.Write(1);
            writer.Write((byte)NetIntentKind.Cast);
            writer.Write(Eye);
            writer.Write(Vector3.UnitX);
            writer.Write((byte)slot);
            writer.Write(false);
            var reader = new PacketReader(writer.ToArray());
            _ = reader.Message;
            return reader;
        }

        using (var last = CastFrame(SpellConfig.StaffMaxSlots - 1))
            Assert.Equal(SpellConfig.StaffMaxSlots - 1, WorldIntentCodec.Read(last, out _).Slot);

        using (var past = CastFrame(SpellConfig.StaffMaxSlots))
            Assert.Throws<InvalidDataException>(() => WorldIntentCodec.Read(past, out _));

        using (var far = CastFrame(byte.MaxValue))
            Assert.Throws<InvalidDataException>(() => WorldIntentCodec.Read(far, out _));
    }

    [Fact]
    public void TheAimIsRenormalizedAndTheChargeClamped()
    {
        var back = RoundTrip(1, WorldIntent.Throw(Eye, new Vector3(0f, 0f, -1.3f), 7f), out _);
        Assert.Equal(1f, back.Direction.Length(), precision: 5);
        Assert.Equal(1f, back.Charge);
    }

    [Fact]
    public void MalformedIntentsAreRefusedAsBadFrames()
    {
        static byte[] Frame(Action<PacketWriter> body)
        {
            using var writer = new PacketWriter(NetMessage.WorldIntent);
            body(writer);
            return writer.ToArray();
        }

        static void AssertBad(byte[] frame)
        {
            using var reader = new PacketReader(frame);
            _ = reader.Message;
            Assert.ThrowsAny<Exception>(() => WorldIntentCodec.Read(reader, out _));
        }

        // An unknown kind
        AssertBad(Frame(w => { w.Write(1); w.Write((byte)99); w.Write(Eye); w.Write(Vector3.UnitX); }));
        // A non-finite eye
        AssertBad(Frame(w => { w.Write(1); w.Write((byte)NetIntentKind.Throw); w.Write(new Vector3(float.NaN, 0f, 0f)); w.Write(Vector3.UnitX); w.Write(0.5f); }));
        // An aim that is no direction at all
        AssertBad(Frame(w => { w.Write(1); w.Write((byte)NetIntentKind.Throw); w.Write(Eye); w.Write(Vector3.Zero); w.Write(0.5f); }));
        // A face normal component outside -1..1
        AssertBad(Frame(w =>
        {
            w.Write(1); w.Write((byte)NetIntentKind.Place); w.Write(Eye); w.Write(Vector3.UnitX);
            w.Write(1); w.Write(2); w.Write(3); w.Write((byte)2); w.Write((byte)0); w.Write((byte)0);
        }));
        // A short frame
        AssertBad(Frame(w => { w.Write(1); w.Write((byte)NetIntentKind.BreakStart); w.Write(Eye); }));

        using var reader = new PacketReader(Frame(w => { w.Write(1); w.Write((byte)99); w.Write(Eye); w.Write(Vector3.UnitX); }));
        _ = reader.Message;
        Assert.Throws<InvalidDataException>(() => WorldIntentCodec.Read(reader, out _));
    }

    [Fact]
    public void ABreakCompletesOnlyOnceItsHitsAtTheHeldPaceReachTheHardness()
    {
        var dirt = BlockOf("dirt");
        var required = BreakProgress.RequiredSeconds(Mining.HardnessOf(dirt, 0), Mining.BlockDamage(null),
            Mining.BlockHitGapSeconds(null));
        Assert.True(required > 0.0, "dirt should take more than one bare-hand hit");

        var progress = new BreakProgress();
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 100.0);
        Assert.Equal(BreakVerdict.TooFast, progress.Complete(1, 2, 3, dirt, 0, 0, false, 100.0 + required * 0.5, 0.0));

        // The verdict ended that break: a completion with no start is refused...
        Assert.Equal(BreakVerdict.NotStarted, progress.Complete(1, 2, 3, dirt, 0, 0, false, 200.0, 0.0));

        // ...and one at the full pace (or within the slack of it) breaks the block
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 300.0);
        Assert.Equal(BreakVerdict.Break, progress.Complete(1, 2, 3, dirt, 0, 0, false, 300.0 + required, 0.0));
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 400.0);
        Assert.Equal(BreakVerdict.Break, progress.Complete(1, 2, 3, dirt, 0, 0, false, 400.0 + required - 0.05, 0.1));
    }

    [Fact]
    public void ABreakCountsOnFromTheDamageTheBlockAlreadyTook()
    {
        var dirt = BlockOf("dirt");
        var hardness = Mining.HardnessOf(dirt, 0);
        var hit = Mining.BlockDamage(null);
        var gap = Mining.BlockHitGapSeconds(null);
        var fresh = BreakProgress.RequiredSeconds(hardness, hit, gap);
        var started = BreakProgress.RequiredSeconds(hardness, hit, gap, priorDamage: hit);
        Assert.True(started < fresh, "a block that already took a hit should need fewer");

        var progress = new BreakProgress();
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 0.0, priorDamage: hit);
        Assert.Equal(BreakVerdict.Break, progress.Complete(1, 2, 3, dirt, 0, 0, false, started, 0.0));
    }

    [Fact]
    public void AnAbortKeepsOnlyTheDamageTheServersClockAllowsAndNeverBreaksTheBlock()
    {
        var dirt = BlockOf("dirt");
        var hardness = Mining.HardnessOf(dirt, 0);
        var hit = Mining.BlockDamage(null);
        var gap = Mining.BlockHitGapSeconds(null);
        var progress = new BreakProgress();

        // Right after the start only the first hit has landed, whatever the client claims
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 10.0);
        Assert.True(progress.Abort(1, 2, 3, hardness * 10f, 10.0, 0.0, out var kept));
        Assert.Equal(hit, kept, 4);
        Assert.False(progress.IsActive);

        // An honest claim within the clock is kept as claimed, from the damage the block started with
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 20.0, priorDamage: 0.25f);
        Assert.True(progress.Abort(1, 2, 3, 0.25f + hit, 20.0 + gap, 0.0, out kept));
        Assert.Equal(0.25f + hit, kept, 4);

        // However long it was mined, an abort leaves the block standing; a lower claim never undoes old damage
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 30.0, priorDamage: 0.25f);
        Assert.True(progress.Abort(1, 2, 3, hardness * 10f, 1e6, 0.0, out kept));
        Assert.True(kept < hardness);
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 40.0, priorDamage: 0.25f);
        Assert.True(progress.Abort(1, 2, 3, 0f, 50.0, 0.0, out kept));
        Assert.Equal(0.25f, kept);

        // An abort of another cell, or with no break going, ends nothing
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 60.0);
        Assert.False(progress.Abort(1, 2, 4, hit, 61.0, 0.0, out _));
        Assert.True(progress.IsActive);
        progress.Reset();
        Assert.False(progress.Abort(1, 2, 3, hit, 61.0, 0.0, out _));
    }

    [Fact]
    public void AHeldBreakSwingsOncePerHitUntilItEndsOrOutlastsItsTime()
    {
        var dirt = BlockOf("dirt");
        var gap = Mining.BlockHitGapSeconds(null);
        var required = BreakProgress.RequiredSeconds(Mining.HardnessOf(dirt, 0), Mining.BlockDamage(null), gap);
        var progress = new BreakProgress();
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 0.0);

        // The start shows the first hit; each later hit shows once
        Assert.False(progress.TakeSwing(gap * 0.5));
        Assert.True(progress.TakeSwing(gap * 1.01));
        Assert.False(progress.TakeSwing(gap * 1.5));
        Assert.True(progress.TakeSwing(gap * 2.01));

        // No swing outlives the break's own time by more than the grace, nor an abort
        Assert.False(progress.TakeSwing(required + NetworkConfig.NetBreakSwingGraceSeconds + gap * 2));
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 0.0);
        progress.Abort(1, 2, 3, 0f, gap * 0.5, 0.0, out _);
        Assert.False(progress.TakeSwing(gap * 1.01));
    }

    [Fact]
    public void ARefusedToolNeverBreaksTheBlockHoweverLongItMines()
    {
        var stone = BlockOf("stone");
        Assert.False(Mining.CanMine(stone, null));

        var progress = new BreakProgress();
        progress.Start(0, 0, 0, stone, 0, null, 0, 0, now: 0.0);
        Assert.Equal(BreakVerdict.ToolRefused, progress.Complete(0, 0, 0, stone, 0, 0, false, 1e6, 0.0));
    }

    [Fact]
    public void AChangedTargetOrHeldItemRestartsTheBreak()
    {
        var dirt = BlockOf("dirt");
        var stone = BlockOf("stone");
        var progress = new BreakProgress();

        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 0.0);
        Assert.Equal(BreakVerdict.OtherTarget, progress.Complete(1, 2, 4, dirt, 0, 0, false, 1e6, 0.0));

        // The same cell no longer holding the block mined is another target too
        progress.Start(1, 2, 3, dirt, 0, null, 0, 0, now: 0.0);
        Assert.Equal(BreakVerdict.OtherTarget, progress.Complete(1, 2, 3, stone, 0, 0, false, 1e6, 0.0));

        // A different item (or another instance of a tool) in hand since the start
        var flint = ContentRegistry.RequireItem("flint");
        progress.Start(1, 2, 3, dirt, 0, flint, flint.Id, 0, now: 0.0);
        Assert.Equal(BreakVerdict.HeldChanged, progress.Complete(1, 2, 3, dirt, 0, 0, false, 1e6, 0.0));
        progress.Start(1, 2, 3, dirt, 0, null, 7, 1, now: 0.0);
        Assert.Equal(BreakVerdict.HeldChanged, progress.Complete(1, 2, 3, dirt, 7, 2, false, 1e6, 0.0));
    }

    [Fact]
    public void ACreativePlayerBreaksAtOnceWithOrWithoutAStart()
    {
        var stone = BlockOf("stone");
        var progress = new BreakProgress();
        Assert.Equal(BreakVerdict.Break, progress.Complete(0, 0, 0, stone, 0, 0, creative: true, 0.0, 0.0));
        progress.Start(0, 0, 0, stone, 0, null, 0, 0, now: 0.0);
        Assert.Equal(BreakVerdict.Break, progress.Complete(0, 0, 0, stone, 0, 0, creative: true, 0.0, 0.0));
    }

    [Fact]
    public void TheRequiredTimeFollowsHardnessDamageAndPace()
    {
        // A block of no hardness pops on the first hit; no damage never gets there
        Assert.Equal(0.0, BreakProgress.RequiredSeconds(0f, 0.5f, 0.3f));
        Assert.True(double.IsPositiveInfinity(BreakProgress.RequiredSeconds(5f, 0f, 0.3f)));

        // Harder takes no less, more damage per hit takes no more, a slower pace takes no less
        for (var hardness = 0.5f; hardness <= 24f; hardness += 0.5f)
        {
            Assert.True(BreakProgress.RequiredSeconds(hardness + 1f, 0.5f, 0.3f)
                >= BreakProgress.RequiredSeconds(hardness, 0.5f, 0.3f));
            Assert.True(BreakProgress.RequiredSeconds(hardness, 1.5f, 0.3f)
                <= BreakProgress.RequiredSeconds(hardness, 0.5f, 0.3f));
            Assert.True(BreakProgress.RequiredSeconds(hardness, 0.5f, 0.4f)
                >= BreakProgress.RequiredSeconds(hardness, 0.5f, 0.3f));
        }
    }

    [Fact]
    public void TheEditRateRefusesAFloodAndRefillsOverTime()
    {
        var limiter = new RateLimiter(perSecond: 10f, burst: 5f);
        var taken = 0;
        for (var i = 0; i < 20; i++)
            if (limiter.TryTake(0.0))
                taken++;
        // A burst passes, the rest of the flood at the same instant does not
        Assert.Equal(5, taken);
        Assert.False(limiter.TryTake(0.0));

        // A steady stream at the rate keeps passing
        for (var i = 1; i <= 50; i++)
            Assert.True(limiter.TryTake(i * 0.1));
    }

    [Fact]
    public void APlacementMayOnlyGoAgainstAFaceTheEyeSees()
    {
        // A wall cell two blocks along +X from the eye
        var cell = new Vector3(2f, 65f, 0f);
        Assert.True(NetValidation.FaceFacesEye(cell, -Vector3.UnitX, Eye));
        // The far face would place behind the wall
        Assert.False(NetValidation.FaceFacesEye(cell, Vector3.UnitX, Eye));
        // A diagonal or a scaled normal is no face at all
        Assert.False(NetValidation.FaceFacesEye(cell, new Vector3(-1f, 1f, 0f), Eye));
        Assert.False(NetValidation.FaceFacesEye(cell, new Vector3(-2f, 0f, 0f), Eye));
    }

    [Fact]
    public void AnIntentsEyeMustSitNearThePlayer()
    {
        var drift = NetworkConfig.NetMaxIntentEyeDriftBlocks;
        Assert.True(NetValidation.EyeWithin(Eye, Eye + new Vector3(drift * 0.5f, 0f, 0f), drift));
        Assert.False(NetValidation.EyeWithin(Eye, Eye + new Vector3(drift * 2f, 0f, 0f), drift));
    }
}
