using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Entities;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Posing;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The dodge (<see cref="PlayerDodge"/>, <see cref="DodgeRules"/>, <see cref="DodgeMotion"/>): a sprinting jump with
/// only a side key (or only back) held slides the body that way along the ground instead of jumping, no blow lands
/// until it is over, it cannot be chained into a standing invulnerability, and its slide pose leaves the body as it
/// found it.
/// </summary>
public sealed class DodgeTests
{
    public DodgeTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private static readonly Key[] None = [];
    private static readonly Vector3 Away = new(1f, 0f, 0f);

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    private static void Run(Camera camera, ChunkManager chunks, ScriptedKeyboard keys, Key[] held, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            keys.Press(held);
            camera.Update(Dt, keys, chunks);
        }
    }

    // A body standing settled in the middle of the stone floor, facing +X
    private static Camera Settled(ChunkManager chunks, ScriptedKeyboard keys)
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(8.5f, 1f + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: 0f);
        Run(camera, chunks, keys, None, 0.5f);
        Assert.True(camera.IsGrounded);
        return camera;
    }

    private static Vector3 RightOf(Camera camera) =>
        Vector3.Normalize(Vector3.Cross(camera.GetForwardVector(), Vector3.UnitY));

    [Fact]
    public void BackAloneAlwaysDodgesAndASideKeyNeedsTheSprint()
    {
        foreach (var sprinting in new[] { false, true })
        {
            // Back alone slides back, sprinting or not; the two side keys together cancel out
            Assert.Equal(DodgeDirection.Back, DodgeRules.DirectionOf(forward: false, back: true, left: false, right: false, sprinting));
            Assert.Equal(DodgeDirection.Back, DodgeRules.DirectionOf(forward: false, back: true, left: true, right: true, sprinting));
            // Forward with anything, and no direction at all, are ordinary jumps
            foreach (var left in new[] { false, true })
            foreach (var right in new[] { false, true })
            foreach (var back in new[] { false, true })
                Assert.Null(DodgeRules.DirectionOf(forward: true, back, left, right, sprinting));
            Assert.Null(DodgeRules.DirectionOf(forward: false, back: false, left: false, right: false, sprinting));
            Assert.Null(DodgeRules.DirectionOf(forward: false, back: false, left: true, right: true, sprinting));
        }

        // One side key, with or without back, dodges only with the sprint
        Assert.Equal(DodgeDirection.Left, DodgeRules.DirectionOf(forward: false, back: false, left: true, right: false, sprinting: true));
        Assert.Equal(DodgeDirection.Right, DodgeRules.DirectionOf(forward: false, back: false, left: false, right: true, sprinting: true));
        Assert.Equal(DodgeDirection.BackLeft, DodgeRules.DirectionOf(forward: false, back: true, left: true, right: false, sprinting: true));
        Assert.Equal(DodgeDirection.BackRight, DodgeRules.DirectionOf(forward: false, back: true, left: false, right: true, sprinting: true));
        foreach (var back in new[] { false, true })
        {
            Assert.Null(DodgeRules.DirectionOf(forward: false, back, left: true, right: false, sprinting: false));
            Assert.Null(DodgeRules.DirectionOf(forward: false, back, left: false, right: true, sprinting: false));
        }
    }

    [Fact]
    public void ABackJumpWithoutTheSprintStillSlidesBack()
    {
        var chunks = StoneFloor();
        var keys = new ScriptedKeyboard();
        var camera = Settled(chunks, keys);
        var start = camera.Position;
        Run(camera, chunks, keys, [Key.S, Key.Space], CombatConfig.DodgeSeconds);
        Assert.Equal(1, camera.Dodge.Count);
        Assert.Equal(DodgeDirection.Back, camera.Dodge.Direction);
        Assert.Equal(0, camera.JumpCount);
        Assert.True(Vector3.Dot(camera.Position - start, -camera.GetForwardVector()) > 2f);
    }

    [Theory]
    [InlineData(Key.D, DodgeDirection.Right)]
    [InlineData(Key.A, DodgeDirection.Left)]
    [InlineData(Key.S, DodgeDirection.Back)]
    [InlineData(Key.A, DodgeDirection.BackLeft)]
    [InlineData(Key.D, DodgeDirection.BackRight)]
    public void ASprintingJumpToASideOrBackSlidesTheBodyThatWayAlongTheGround(Key key, DodgeDirection direction)
    {
        var chunks = StoneFloor();
        var keys = new ScriptedKeyboard();
        var camera = Settled(chunks, keys);
        var start = camera.Position;
        var heading = DodgeRules.Heading(direction, camera.GetForwardVector(), RightOf(camera));

        var rise = 0f;
        Key[] held = direction is DodgeDirection.BackLeft or DodgeDirection.BackRight
            ? [Key.ShiftLeft, key, Key.S, Key.Space]
            : [Key.ShiftLeft, key, Key.Space];
        for (var t = 0f; t < CombatConfig.DodgeSeconds; t += Dt)
        {
            keys.Press(held);
            camera.Update(Dt, keys, chunks);
            rise = MathF.Max(rise, MathF.Abs(camera.Position.Y - start.Y));
        }

        Assert.Equal(1, camera.Dodge.Count);
        Assert.Equal(direction, camera.Dodge.Direction);
        Assert.Equal(0, camera.JumpCount);
        var moved = camera.Position - start;
        var along = moved.X * heading.X + moved.Z * heading.Y;
        var across = MathF.Abs(moved.X * heading.Y - moved.Z * heading.X);
        // Further than the same time of walking that way would get it, straight along the heading
        Assert.True(along > PlayerPhysics.BaseSpeed * 0.3f * CombatConfig.DodgeSeconds, $"along {along}");
        Assert.True(along > 2f, $"along {along}");
        Assert.True(across < 0.05f, $"across {across}");
        // A slide: the body stays down on the floor, nowhere near a jump, however long Space stays held
        var jumpApex = PlayerPhysics.JumpSpeed * PlayerPhysics.JumpSpeed / (2f * PlayerPhysics.Gravity);
        Assert.True(rise < jumpApex * 0.05f, $"rise {rise}");
        Assert.True(camera.IsGrounded);
    }

    [Fact]
    public void ASideKeyWithoutSprintOrWithForwardHeldIsAnOrdinaryJump()
    {
        var chunks = StoneFloor();
        var keys = new ScriptedKeyboard();
        var walker = Settled(chunks, keys);
        Run(walker, chunks, keys, [Key.D, Key.Space], Dt);
        Assert.Equal(0, walker.Dodge.Count);
        Assert.Equal(1, walker.JumpCount);

        keys = new ScriptedKeyboard();
        var runner = Settled(chunks, keys);
        Run(runner, chunks, keys, [Key.ShiftLeft, Key.W, Key.D, Key.Space], Dt);
        Assert.Equal(0, runner.Dodge.Count);
        Assert.Equal(1, runner.JumpCount);
    }

    [Fact]
    public void ADodgeIsPaidFromTheStaminaAndRefusedWhenThePoolIsShort()
    {
        var chunks = StoneFloor();
        var keys = new ScriptedKeyboard();
        var camera = Settled(chunks, keys);
        var stamina = new PlayerStamina();
        camera.Stamina = stamina;
        var before = stamina.Current;
        Run(camera, chunks, keys, [Key.ShiftLeft, Key.D, Key.Space], Dt);
        Assert.Equal(1, camera.Dodge.Count);
        Assert.True(stamina.Current < before);

        keys = new ScriptedKeyboard();
        var tired = Settled(chunks, keys);
        var empty = new PlayerStamina();
        empty.Drain(empty.Max);
        tired.Stamina = empty;
        Run(tired, chunks, keys, [Key.ShiftLeft, Key.D, Key.Space], Dt);
        Assert.Equal(0, tired.Dodge.Count);
        Assert.False(tired.Dodge.IsActive);
    }

    [Fact]
    public void NoBlowLandsOnTheLocalPlayerUntilTheDodgeIsOver()
    {
        var chunks = StoneFloor();
        var keys = new ScriptedKeyboard();
        var camera = Settled(chunks, keys);
        Key[] held = [Key.ShiftLeft, Key.A, Key.Space];
        Run(camera, chunks, keys, held, CombatConfig.DodgeSeconds * 0.5f);
        Assert.True(camera.Dodge.IsActive);
        Assert.False(camera.TakeHit(10, HitKind.Melee, Away, 6f, 0f, "a goblin"));
        Assert.False(camera.TakeHit(10, HitKind.Projectile, Away, 6f, 0f, "a goblin"));
        Assert.Null(camera.LastMobAttacker);

        Run(camera, chunks, keys, None, CombatConfig.DodgeSeconds);
        Assert.False(camera.Dodge.IsActive);
        Assert.True(camera.TakeHit(10, HitKind.Melee, Away, 6f, 0f, "a goblin"));
    }

    [Fact]
    public void DodgesCannotBeChainedIntoAStandingInvulnerability()
    {
        var dodge = new PlayerDodge();
        Assert.True(dodge.TryStart(DodgeDirection.Left, stamina: null, free: true));
        // Asked again every frame for a long while: there is always time between two dodges in which blows land
        var open = 0f;
        var started = 1;
        for (var t = 0f; t < 10f; t += Dt)
        {
            dodge.Update(Dt);
            if (dodge.TryStart(DodgeDirection.Right, stamina: null, free: true)) started++;
            if (!dodge.IsActive) open += Dt;
        }
        Assert.True(started > 2);
        Assert.Equal(started, dodge.Count);
        Assert.True(open > 1f, $"open {open}");
        Assert.Equal(1f, dodge.Progress);
    }

    [Fact]
    public void AServerPlayerDodgesTheBlowsItsClientsDodgeIntentCovers()
    {
        var player = new ServerPlayer(1, "A", Vector3.Zero);
        var health = player.Status.Health;
        Assert.True(player.Dodge.TryStart(DodgeDirection.Back, stamina: null, free: true));
        Assert.False(player.TakeHit(10, HitKind.Melee, Away, 4f, 0f));
        Assert.Equal(health, player.Status.Health);

        player.Dodge.Update(CombatConfig.DodgeSeconds);
        Assert.True(player.TakeHit(10, HitKind.Melee, Away, 4f, 0f));
        Assert.True(player.Status.Health < health);
    }

    [Theory]
    [InlineData(DodgeDirection.Left)]
    [InlineData(DodgeDirection.Right)]
    [InlineData(DodgeDirection.Back)]
    [InlineData(DodgeDirection.BackLeft)]
    [InlineData(DodgeDirection.BackRight)]
    public void TheDodgeIntentCarriesItsDirectionOverTheWire(DodgeDirection direction)
    {
        var eye = new Vector3(4f, 70f, -3f);
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, 7, WorldIntent.Dodging(eye, Vector3.UnitX, direction));
        using var reader = new PacketReader(writer.ToArray());
        _ = reader.Message;
        var back = WorldIntentCodec.Read(reader, out var seq);
        Assert.Equal(7, seq);
        Assert.Equal(NetIntentKind.Dodge, back.Kind);
        Assert.Equal(direction, back.Dodge);
        Assert.False(back.EditsCells);
    }

    [Theory]
    [InlineData(DodgeDirection.Left)]
    [InlineData(DodgeDirection.Right)]
    [InlineData(DodgeDirection.Back)]
    [InlineData(DodgeDirection.BackLeft)]
    [InlineData(DodgeDirection.BackRight)]
    public void TheSlideLeansTheBodyAwayFromItsHeadingAndLeavesItAsItWas(DodgeDirection direction)
    {
        static float Difference(Matrix4x4 a, Matrix4x4 b)
        {
            var d = a - b;
            return MathF.Abs(d.M11) + MathF.Abs(d.M12) + MathF.Abs(d.M13) + MathF.Abs(d.M21) + MathF.Abs(d.M22)
                   + MathF.Abs(d.M23) + MathF.Abs(d.M31) + MathF.Abs(d.M32) + MathF.Abs(d.M33)
                   + MathF.Abs(d.M41) + MathF.Abs(d.M42) + MathF.Abs(d.M43);
        }

        // Upright at both ends
        Assert.True(Difference(DodgeMotion.BodyLean(0f, direction), Matrix4x4.Identity) < 1e-4f);
        Assert.True(Difference(DodgeMotion.BodyLean(1f, direction), Matrix4x4.Identity) < 1e-4f);
        Assert.Equal(0f, DodgeMotion.Weight(0f));
        Assert.Equal(0f, DodgeMotion.Weight(1f));

        // In between the feet lead: the head goes over away from where the body slides (the body's own space has
        // its front toward -z and its right toward +x), and stays above the feet
        var heading = DodgeRules.Heading(direction, -Vector3.UnitZ, Vector3.UnitX);
        var deepest = 0f;
        for (var t = 0f; t <= 1f; t += 0.01f)
        {
            var up = Vector3.TransformNormal(Vector3.UnitY, DodgeMotion.BodyLean(t, direction));
            var toward = up.X * heading.X + up.Z * heading.Y;
            Assert.True(toward <= 1e-5f, $"t {t} toward {toward}");
            Assert.True(up.Y > 0.3f, $"t {t} up {up.Y}");
            deepest = MathF.Min(deepest, toward);
        }
        Assert.True(deepest < -0.3f, $"deepest {deepest}");

        // The model's own clock: a dodge played to its end draws the body exactly as one that never dodged
        var eye = new Vector3(0f, Camera.EyeHeight, 0f);
        var still = new PlayerModel();
        var dodger = new PlayerModel();
        dodger.StartDodge(direction);
        var leaned = false;
        for (var t = 0f; t < CombatConfig.DodgeSeconds + 0.1f; t += Dt)
        {
            still.Update(Dt, 0f);
            dodger.Update(Dt, 0f);
            leaned |= Difference(dodger.GetPartMatrix("Torso", eye, -90f, 0f), still.GetPartMatrix("Torso", eye, -90f, 0f)) > 0.5f;
        }
        Assert.True(leaned);
        Assert.False(dodger.IsDodging);
        foreach (var part in PlayerModel.BodyParts)
            Assert.True(Difference(dodger.GetPartMatrix(part, eye, -90f, 0f), still.GetPartMatrix(part, eye, -90f, 0f)) < 1e-3f, part);
    }
}
