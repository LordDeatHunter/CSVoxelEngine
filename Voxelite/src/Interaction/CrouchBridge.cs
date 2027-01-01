using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// The crouch bridging target: a crouched player looking down at the edge of the block it stands on aims, for a
/// placement, at the empty cell beyond that edge, so a bridge is built outward one block at a time. The target is that
/// block (the support) and its outward side face (<see cref="TryTarget"/>), which the ordinary placement path fills
/// (<see cref="BlockPlacer"/>) with every edit-path hook. The rule is a pure function of the eye, the aim and the
/// cells, so the client's outline and placement and the server's replay of the placement
/// (<see cref="Networking.ServerSide.IntentReplay"/>) judge it alike. Breaking keeps the real target. GL-free, main
/// thread.
/// </summary>
public static class CrouchBridge
{
    // How far under the feet the standing layer is read, so a body resting exactly on a block top counts as on it
    private const float FeetProbe = 0.01f;

    // An aim this close to straight down has no horizontal heading to bridge along
    private const float MinHeading = 1e-3f;

    /// <summary>
    /// Whether a crouched player with its eye at <paramref name="eye"/> (the aim eye: its feet are read under it,
    /// which a crouch's lowered eye does not change), aiming along <paramref name="aim"/> within
    /// <paramref name="reach"/>, aims at the edge of the block it stands on. That block (<paramref name="supportCell"/>)
    /// is a non-replaceable block in the layer under the feet, under the body's footprint, on whose half toward the
    /// aim's horizontal heading the body stands; the cell beyond that side (<paramref name="supportCell"/> +
    /// <paramref name="edgeFace"/>) is loaded and free for a placement (<see cref="Placement.CanOccupy"/>); and the ray
    /// either hits the support's top or that side, or goes down through the free cell before anything else, which is
    /// what a body leaning out over the edge sees when it looks straight down. <paramref name="edgeFace"/> is the
    /// heading as a cardinal unit vector.
    /// </summary>
    public static bool TryTarget(Vector3 eye, Vector3 aim, float reach, ChunkManager chunkManager,
        out Vector3 supportCell, out Vector3 edgeFace)
    {
        supportCell = Vector3.Zero;
        edgeFace = Heading(aim);
        if (edgeFace == Vector3.Zero) return false;

        var hit = BlockRaycaster.Raycast(eye, aim, reach, 0f, stopAtRange: false, chunkManager,
            out var hitCell, out var hitNormal, out _, out var hitT, includeFluids: false);

        // The block underfoot is the one under the eye, or the one behind it when the body already leans out past it
        var layer = MathF.Floor(eye.Y - Camera.EyeHeight - FeetProbe);
        var under = new Vector3(MathF.Floor(eye.X), layer, MathF.Floor(eye.Z));
        foreach (var candidate in (ReadOnlySpan<Vector3>)[under, under - edgeFace])
        {
            if (!IsEdgeUnderfoot(eye, candidate, edgeFace, chunkManager)) continue;
            var aimsAtSupport = hit && hitCell == candidate && (hitNormal == Vector3.UnitY || hitNormal == edgeFace);
            if (!aimsAtSupport && !PassesThroughFirst(eye, aim, reach, candidate + edgeFace, hit, hitT)) continue;
            supportCell = candidate;
            return true;
        }

        return false;
    }

    // The support's edge toward the heading, under the footprint and on that half of it, with a free cell beyond
    private static bool IsEdgeUnderfoot(Vector3 eye, Vector3 support, Vector3 heading, ChunkManager chunkManager)
    {
        var r = PlayerPhysics.PlayerRadius;
        if (eye.X - r >= support.X + 1f || eye.X + r <= support.X
            || eye.Z - r >= support.Z + 1f || eye.Z + r <= support.Z)
            return false;
        if (Vector3.Dot(eye - (support + new Vector3(0.5f)), heading) <= 0f) return false;

        // A replaceable support (layered snow) would take the placement itself, not the cell beyond
        if (!chunkManager.TryGetCell((int)support.X, (int)support.Y, (int)support.Z, out var supportId, out var supportState)
            || supportId == 0 || BlockType.IsFluid(supportId) || BlockType.IsReplaceableByPlacement(supportId, supportState))
            return false;

        var front = support + heading;
        return chunkManager.TryGetCell((int)front.X, (int)front.Y, (int)front.Z, out var frontId, out var frontState)
               && Placement.CanOccupy(frontId, frontState);
    }

    // Whether the ray enters the free cell within reach, before whatever it hits (if anything)
    private static bool PassesThroughFirst(Vector3 eye, Vector3 aim, float reach, Vector3 front, bool hit, float hitT) =>
        BlockRaycaster.RayIntersectsBox(eye, aim, front, front + Vector3.One, reach, out var frontT, out _)
        && (!hit || frontT <= hitT);

    // The aim's horizontal heading as the cardinal axis it leans along most; zero when it points straight up or down
    private static Vector3 Heading(Vector3 aim)
    {
        var ax = MathF.Abs(aim.X);
        var az = MathF.Abs(aim.Z);
        if (MathF.Max(ax, az) < MinHeading) return Vector3.Zero;
        return ax >= az ? new Vector3(MathF.Sign(aim.X), 0f, 0f) : new Vector3(0f, 0f, MathF.Sign(aim.Z));
    }
}
