using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Ledge;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The server's movement rules for a ledge hold (<see cref="MovementRules"/> with a ledge claim,
/// <see cref="LedgeRules.HoldsBody"/>): an honest hang longer than the hover grace and an honest climb over the top are
/// never rejected for a player whose claim stands, while the same hang without a claim (no gloves), a claimed hover in
/// the open, a claimed hover against a wall with no edge near the head, a claimed rise past the top and a fresh jump's
/// rise off a hold are. Only a hang, never a body standing beside a step, ends a fall.
/// </summary>
public sealed class LedgeMovementRulesTests
{
    public LedgeMovementRulesTests() => TestContent.EnsureLoaded();

    private const float Dt = (float)NetworkConfig.NetPlayerStateSeconds;
    private const int WallX = 8;
    private const float Z = 8.5f;

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    // The stone floor (top at y = 1) with a wall height blocks tall at x = WallX
    private static ChunkManager Wall(int height)
    {
        var chunks = MobTestWorld.Floor(Stone);
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var z = 0; z < Chunk.Size; z++)
        for (var y = 1; y <= height; y++)
            chunk.SetBlockRaw(WallX, y, z, Stone, 0);
        return chunks;
    }

    // The grip a body facing the 3-high wall catches with its eye at the hang height, by the client's own rule
    private static LedgeGrip Grip(ChunkManager chunks)
    {
        var eye = new Vector3(WallX - PlayerPhysics.PlayerRadius - 0.05f, 4.1f, Z);
        Assert.True(LedgeRules.TryGrab(eye, Vector3.UnitX, 0f, chunks, out var grip));
        return grip;
    }

    // The index of the first rejected state of path for a player whose ledge claim is ledge, or -1
    private static int FirstRejection(ChunkManager chunks, IReadOnlyList<Vector3> path, bool ledge)
    {
        var state = new MovementState();
        var at = path[0];
        for (var i = 1; i < path.Count; i++)
        {
            if (MovementRules.Judge(at, path[i], Dt, false, chunks, state, out at, ledge: ledge) == MoveVerdict.Rejected)
                return i;
        }
        return -1;
    }

    private static List<Vector3> Held(Vector3 eye, float seconds)
    {
        var path = new List<Vector3>();
        for (var t = 0f; t <= seconds; t += Dt) path.Add(eye);
        return path;
    }

    [Fact]
    public void AnHonestHangLongerThanTheHoverGraceIsAcceptedForAClaim()
    {
        var chunks = Wall(3);
        var hang = Held(Grip(chunks).HangEye, (float)NetworkConfig.NetHoverGraceSeconds * 3f);
        Assert.Equal(-1, FirstRejection(chunks, hang, ledge: true));
    }

    [Fact]
    public void TheSameHangWithoutAClaimIsRejectedAsAHover()
    {
        var chunks = Wall(3);
        var hang = Held(Grip(chunks).HangEye, (float)NetworkConfig.NetHoverGraceSeconds * 3f);
        Assert.NotEqual(-1, FirstRejection(chunks, hang, ledge: false));
    }

    [Fact]
    public void AnHonestClimbOverTheTopIsNeverRejected()
    {
        var chunks = Wall(3);
        var grip = Grip(chunks);
        var path = Held(grip.HangEye, 0.5f);
        for (var p = 0f; p < 1f; p += LedgeConfig.ClimbSpeed / LedgeGrip.PathLength * Dt)
            path.Add(grip.EyeAt(p));
        path.AddRange(Held(grip.StandEye, 0.5f));
        Assert.Equal(-1, FirstRejection(chunks, path, ledge: true));
        Assert.True(PlayerBodyProbe.Grounded(grip.StandEye, chunks));
    }

    [Fact]
    public void AClaimInTheOpenIsAHover()
    {
        var chunks = Wall(3);
        var open = new Vector3(3.5f, 4.1f, Z);
        Assert.False(LedgeRules.HoldsBody(open, chunks));
        Assert.NotEqual(-1, FirstRejection(chunks, Held(open, 3f), ledge: true));
    }

    [Fact]
    public void AClaimAgainstAWallWithNoEdgeNearTheHeadIsAHover()
    {
        // Pressed against a 10-high wall, its top far over the head
        var chunks = Wall(10);
        var face = new Vector3(WallX - PlayerPhysics.PlayerRadius - 0.05f, 4.1f, Z);
        Assert.False(LedgeRules.HoldsBody(face, chunks));
        Assert.NotEqual(-1, FirstRejection(chunks, Held(face, 3f), ledge: true));
    }

    [Fact]
    public void OnlyAHangEndsAFallNotStandingBesideAStep()
    {
        var step = Wall(1);
        var standing = new Vector3(WallX - PlayerPhysics.PlayerRadius - 0.05f, 1f + Camera.EyeHeight, Z);
        Assert.False(LedgeRules.HangsBody(standing, step));
        var wall = Wall(3);
        Assert.True(LedgeRules.HangsBody(Grip(wall).HangEye, wall));
    }

    [Fact]
    public void AHoldIsNoGroundToJumpAFreshJumpFrom()
    {
        var chunks = Wall(3);
        var hang = Grip(chunks).HangEye;
        var path = Held(hang, 0.3f);
        // Back out of contact, then straight up at a jump's pace: past the slack, short of a ground jump's apex
        for (var i = 1; i <= 3; i++) path.Add(hang with { X = hang.X - 0.1f * i });
        var off = path[^1];
        for (var rise = 0.4f; rise < MovementRules.JumpApexBlocks - 0.2f; rise += 0.4f) path.Add(off with { Y = off.Y + rise });
        Assert.NotEqual(-1, FirstRejection(chunks, path, ledge: true));
    }

    [Fact]
    public void AClaimCannotRiseFreelyPastTheTop()
    {
        // Up the wall's face and on past its top, never going over: once the feet are over the top the claim holds
        // nothing, and the rise is the airtime budget's
        var chunks = Wall(3);
        var grip = Grip(chunks);
        var path = new List<Vector3>();
        for (var y = grip.HangEye.Y; y < grip.HangEye.Y + 6f; y += LedgeConfig.ClimbSpeed * Dt)
            path.Add(grip.HangEye with { Y = y });
        Assert.NotEqual(-1, FirstRejection(chunks, path, ledge: true));
    }
}
