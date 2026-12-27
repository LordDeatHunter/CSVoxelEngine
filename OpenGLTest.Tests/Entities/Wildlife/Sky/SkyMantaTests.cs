using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.SkyFauna;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife.Sky;

/// <summary>
/// The sky manta, driven headless: it goes round its circle and stays on it, a group keeps its order, it never minds a
/// player until one hurts it and then leaves them, it banks into the way it turns, and it only appears where its whole
/// ring is open.
/// </summary>
public sealed class SkyMantaTests
{
    public SkyMantaTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 30f;

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static readonly MantaCircle Circle = new(new Vector3(0f, 200f, 0f), SkyMantaConfig.CircleRadiusMinBlocks);

    private static SkyManta On(WildlifeManager manager, MantaCircle circle, float angle)
    {
        var manta = (SkyManta)manager.Spawn(SkyManta.EntityName, circle.At(angle), spawnIn: false)!;
        manta.Join(circle);
        return manta;
    }

    private static float Out(SkyManta manta, MantaCircle circle) =>
        new Vector2(manta.Position.X - circle.Center.X, manta.Position.Z - circle.Center.Z).Length();

    [Fact]
    public void ItGoesRoundItsCircleAndStaysOnIt()
    {
        var manager = NewManager();
        var chunks = new ChunkManager(null!);
        var drops = new DropManager();
        var manta = On(manager, Circle, 0f);
        IMobTarget[] onlooker = [new StubTarget(new Vector3(4f, 200f, 0f))];

        var turned = 0f;
        var before = Circle.AngleOf(manta.Position);
        for (var t = 0f; t < 90f; t += Dt)
        {
            manager.Update(Dt, chunks, drops, onlooker);
            var now = Circle.AngleOf(manta.Position);
            turned += MathF.IEEERemainder(now - before, MathF.Tau);
            before = now;
            Assert.InRange(Out(manta, Circle), Circle.Radius * 0.7f, Circle.Radius * 1.3f);
            Assert.True(MathF.Abs(manta.Position.Y - Circle.Center.Y) < SkyMantaConfig.CircleWaveBlocks + 2f);
        }
        Assert.True(turned > MathF.Tau, $"it went round only {turned} radians");
        Assert.Equal(0, onlooker.Cast<StubTarget>().Single().DamageTaken);
    }

    [Fact]
    public void MatesOnTheirOwnCirclesKeepTheirOrder()
    {
        var manager = NewManager();
        var chunks = new ChunkManager(null!);
        var drops = new DropManager();
        IMobTarget[] onlooker = [new StubTarget(new Vector3(4f, 200f, 0f))];
        var first = On(manager, Circle, 0f);
        var second = On(manager, Circle.ForMate(1), -SkyMantaConfig.MateLagRadians);

        for (var t = 0f; t < 60f; t += Dt)
        {
            manager.Update(Dt, chunks, drops, onlooker);
            var gap = MathF.IEEERemainder(Circle.AngleOf(first.Position) - Circle.AngleOf(second.Position), MathF.Tau);
            Assert.True(gap > 0f, $"the second overtook the first after {t} s");
            Assert.True(Vector3.Distance(first.Position, second.Position) > SkyMantaConfig.HalfExtent * 2f, "they flew into each other");
        }
    }

    [Fact]
    public void HurtItDriftsAwayFromWhoeverIsNearest()
    {
        var manager = NewManager();
        var chunks = new ChunkManager(null!);
        var drops = new DropManager();
        var manta = On(manager, Circle, 0f);
        var hunter = new StubTarget(manta.Position + new Vector3(0f, 0f, 6f));

        manager.Update(Dt, chunks, drops, [hunter]);
        Assert.False(manta.IsLeaving);

        manta.TakeDamage(1);
        var before = Vector3.Distance(manta.Position, hunter.Eye);
        for (var t = 0f; t < SkyMantaConfig.AwaySeconds * 0.8f; t += Dt) manager.Update(Dt, chunks, drops, [hunter]);
        Assert.True(manta.IsLeaving);
        Assert.True(Vector3.Distance(manta.Position, hunter.Eye) > before + 20f, "it did not get away");
        Assert.Equal(0, hunter.DamageTaken);

        // Later it circles again, wherever that brought it
        for (var t = 0f; t < SkyMantaConfig.AwaySeconds; t += Dt) manager.Update(Dt, chunks, drops, [hunter]);
        Assert.False(manta.IsLeaving);
        Assert.NotNull(manta.Circle);
    }

    [Fact]
    public void ItsFoodBringsItWithinReachOfWhoeverStandsOnAnIslandAndPutAwayItCirclesAgain()
    {
        var isle = new SkyIsle().Lay(-6, -6, 6, 6);
        var manager = NewManager();
        var drops = new DropManager();
        var circle = new MantaCircle(new Vector3(0f, 34f, -6f), SkyMantaConfig.CircleRadiusMinBlocks);
        var manta = On(manager, circle, 0f);
        var eye = new Vector3(0.5f, SkyIsle.FeetY + VoxelEngine.Player.Camera.EyeHeight, 0.5f);
        var holder = new StubTarget(eye) { HeldItem = ContentRegistry.RequireItem("jellyfish_gel").Id };

        for (var t = 0f; t < 45f; t += Dt) manager.Update(Dt, isle.Chunks, drops, [holder]);
        for (var t = 0f; t < 5f; t += Dt)
        {
            manager.Update(Dt, isle.Chunks, drops, [holder]);
            var way = manta.Position - eye;
            Assert.True(way.Length() < TamingConfig.MountReachBlocks, $"it hangs {way.Length()} blocks off at {manta.Position}");
            Assert.True(new Vector2(way.X, way.Z).Length() > SkyMantaConfig.HalfExtent + 0.5f, "it hangs in whoever feeds it");
        }

        // Tamed, it stays right there, where it can be saddled
        holder.HeldItem = 0;
        manta.Tame("");
        for (var t = 0f; t < 10f; t += Dt) manager.Update(Dt, isle.Chunks, drops, [holder]);
        Assert.True(Vector3.Distance(manta.Position, eye) < TamingConfig.MountReachBlocks, $"it strayed to {manta.Position}");

        // A wild one goes back to circling
        var wild = On(manager, circle, 2f);
        holder.HeldItem = ContentRegistry.RequireItem("jellyfish_gel").Id;
        for (var t = 0f; t < 5f; t += Dt) manager.Update(Dt, isle.Chunks, drops, [holder]);
        Assert.Null(wild.Circle);
        holder.HeldItem = 0;
        for (var t = 0f; t < TamingConfig.FoodGraceSeconds + 0.5f; t += Dt) manager.Update(Dt, isle.Chunks, drops, [holder]);
        Assert.NotNull(wild.Circle);
    }

    [Fact]
    public void ItBanksIntoItsTurnAndNeverPastItsLimit()
    {
        // Facing grows to the left, and a left turn dips the left wing
        Assert.True(SkyManta.BankOf(0.2f) < 0f);
        Assert.Equal(-SkyManta.BankOf(0.2f), SkyManta.BankOf(-0.2f), 4);
        Assert.Equal(SkyMantaConfig.MaxBankRadians, SkyManta.BankOf(-50f), 4);

        // The drawn body follows, on nothing but its facing: what a client's mirror has
        var manta = On(NewManager(), Circle, 0f);
        for (var i = 0; i < 90; i++)
        {
            manta.Join(Circle with { Center = manta.Position - new Vector3(MathF.Cos(i * 0.01f), 0f, MathF.Sin(i * 0.01f)) });
            manta.AnimateCosmetics(Dt, null);
        }
        Assert.True(manta.TurnBank > 0.1f, $"it went round to its right and banked {manta.TurnBank}");
    }

    [Fact]
    public void ItsRingIsOpenOnlyWithNothingInTheWayAndEverythingLoaded()
    {
        var isle = new SkyIsle();
        var circle = new MantaCircle(new Vector3(0.5f, 24.5f, 0.5f), 20f);
        Assert.True(SkyMantaSpawns.IsOpenRing(isle.Chunks, circle));

        // The rim of an island under the ring
        isle.Lay(18, -3, 24, 3);
        Assert.False(SkyMantaSpawns.IsOpenRing(isle.Chunks, circle with { Center = circle.Center - Vector3.UnitY * 3f }));
        Assert.False(SkyMantaSpawns.IsOpenRing(new ChunkManager(null!), circle));
    }
}
