using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Ledge;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The server's movement rules for a ledge hold (<see cref="MovementRules"/> with a ledge claim, <see
/// cref="LedgeRules.HoldsBody"/>).</summary>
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
}
