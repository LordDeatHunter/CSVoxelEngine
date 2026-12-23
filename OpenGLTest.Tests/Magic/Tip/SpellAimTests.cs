using System;
using System.Numerics;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Tip;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Magic.Tip;

/// <summary>
/// The aim rule (<see cref="SpellAim"/>): the target is what the crosshair points at from the eye, and the spell
/// leaves the staff's tip toward it; a tip that pokes into a wall, or a corner between the tip and a target the
/// crosshair clears, sends the spell from the eye instead, so it neither passes the wall nor stops on the corner.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpellAimTests : IDisposable
{
    private const float Range = 20f;
    private readonly SupportTestWorld _world;
    private readonly Vector3 _eye;
    private readonly int _row;

    public SpellAimTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _eye = _world.Player.Context.Eye;
        _row = (int)MathF.Floor(_eye.Y);
        for (var x = 0; x <= 31; x += 31)
            _world.Load(x, _row, 8);
        // What the crosshair points at: a wall block straight ahead along +X
        _world.Set(16, _row, 8, _world.Stone);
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

    private SpellAim Aim(Vector3? tip) =>
        SpellAim.Resolve(_eye, Vector3.UnitX, tip, Range, _world.Manager, null);

    // The cell a spell flown along the aim lands on
    private Vector3 LandingCell(SpellAim aim)
    {
        var bolt = new SpellProjectile(aim.Origin, aim.Direction, SpellConfig.ProjectileSpeed, Range);
        Assert.Equal(SpellFlight.HitCell, bolt.Resolve(_world.Manager, null));
        return bolt.ImpactCell;
    }

    [Fact]
    public void TheTargetIsWhatTheCrosshairPointsAtAndTheSpellLeavesTheTipTowardIt()
    {
        var tip = _eye + new Vector3(0.5f, -0.1f, 0.4f);
        var aim = Aim(tip);

        Assert.True(aim.FromTip);
        Assert.Equal(tip, aim.Origin);
        // On the eye's ray, at the wall
        Assert.True(Vector3.Cross(aim.Target - _eye, Vector3.UnitX).Length() < 1e-3f);
        Assert.InRange(aim.Target.X, 15f, 16f);
        Assert.True(Vector3.Distance(aim.Direction, Vector3.Normalize(aim.Target - tip)) < 1e-4f);
        Assert.Equal(new Vector3(16, _row, 8), LandingCell(aim));
    }

    [Fact]
    public void WithNothingInRangeTheTargetIsThePointAtTheSpellsRange()
    {
        var up = SpellAim.Resolve(_eye, Vector3.UnitY, _eye + new Vector3(0.4f, 0.2f, 0.3f), Range, _world.Manager, null);

        Assert.True(up.FromTip);
        Assert.True(Vector3.Distance(up.Target, _eye + Vector3.UnitY * Range) < 0.5f);
    }

    [Fact]
    public void ATipThatPokesIntoAWallSendsTheSpellFromTheEye()
    {
        // The staff's side of the caster is walled off; the crosshair's line is clear
        _world.Set(9, _row, 9, _world.Stone);
        var aim = Aim(_eye + new Vector3(0.7f, -0.1f, 0.9f));

        Assert.False(aim.FromTip);
        Assert.Equal(Vector3.UnitX, aim.Direction);
        Assert.True(Vector3.Cross(aim.Origin - _eye, Vector3.UnitX).Length() < 1e-4f, "it leaves the eye's own ray");
        Assert.Equal(new Vector3(16, _row, 8), LandingCell(aim));
    }

    [Fact]
    public void ACornerTheCrosshairClearsNeverStopsTheSpell()
    {
        // A block beside the line of sight: the crosshair passes it, the straight way from the tip does not
        _world.Set(12, _row, 9, _world.Stone);
        var tip = _eye + new Vector3(0.5f, -0.1f, 0.8f);
        var straight = new SpellProjectile(tip, Aim(null).Target - tip, SpellConfig.ProjectileSpeed, Range);
        Assert.Equal(SpellFlight.HitCell, straight.Resolve(_world.Manager, null));
        Assert.True(straight.Position.X < 13f, "the straight way from the tip is not shut by the corner");

        var aim = Aim(tip);

        Assert.False(aim.FromTip);
        Assert.Equal(new Vector3(16, _row, 8), LandingCell(aim));
    }

    [Fact]
    public void WithoutATipTheSpellLeavesJustAheadOfTheEye()
    {
        var aim = Aim(null);

        Assert.False(aim.FromTip);
        Assert.Equal(_eye + Vector3.UnitX * SpellConfig.ProjectileLaunchOffsetBlocks, aim.Origin);
    }
}
