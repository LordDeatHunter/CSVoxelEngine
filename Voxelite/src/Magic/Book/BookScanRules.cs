using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// What a held book is pointed at and whether a scan of it stands, GL-free and shared by the holder's own input (a
/// client's prediction too) and the authoritative judgement. A thing is aimed at along the holder's own ray: the
/// nearest mob it enters within <see cref="BookConfig.MobReach"/> with no block in front of it (reach and sight in
/// one), else the block, plant or fluid source it lands on within <see cref="World.InteractionReach"/>.
/// </summary>
public static class BookScanRules
{
    /// <summary>
    /// The thing an eye at <paramref name="eye"/> looking along <paramref name="forward"/> rests on, or null for
    /// nothing in reach. <paramref name="mobMargin"/> grows each mob's box (the server's is more forgiving).
    /// </summary>
    public static ScanTarget? Aimed(Vector3 eye, Vector3 forward, ChunkManager chunks, IReadOnlyList<Mob> mobs,
        float mobMargin = BookConfig.MobMargin)
    {
        if (EntityLookLabel.Pick(mobs, eye, forward, BookConfig.MobReach, chunks, mobMargin) is { } mob)
            return ScanTarget.Mob(mob);
        if (!BlockRaycaster.Raycast(eye, forward, World.InteractionReach, 0f, stopAtRange: false, chunks, out var hit,
                out _, out _, out _, includeFluids: !PlayerBodyProbe.EyeInFluid(eye, chunks, out _)))
            return null;
        var (x, y, z) = hit.BlockCell();
        // Any cell of a multi-cell block is the whole object
        return ScanTarget.Block(WholeBlock.IdAt(chunks, x, y, z, out _), x, y, z);
    }

    /// <summary>
    /// Whether <paramref name="player"/> may scan <paramref name="target"/> now: the book in the main hand, and the
    /// thing really there for them: their own ray on that mob kind or on that cell holding that block, the moment
    /// present where they stand, the item in their inventory (anything for a creative player).
    /// </summary>
    public static BookScanVerdict Judge(PlayerContext player, in ScanTarget target, in MomentScene scene,
        IReadOnlyList<Mob> mobs, float mobMargin = BookConfig.MobMargin)
    {
        if (!HeldBook.IsHeld(player.Inventory)) return BookScanVerdict.NoBook;
        switch (target.Kind)
        {
            case ScanTargetKind.Item:
                return player.IsCreative || player.Inventory.CountFor(target.Id) > 0
                    ? BookScanVerdict.Scanned
                    : BookScanVerdict.NotCarried;
            case ScanTargetKind.Moment:
                return Moments.IsPresent(target.Name, scene, player.Eye, player.Forward)
                    ? BookScanVerdict.Scanned
                    : BookScanVerdict.NoMoment;
            default:
                return Aimed(player.Eye, player.Forward, scene.Chunks, mobs, mobMargin) is { } aimed
                       && aimed.Kind == target.Kind && aimed.Thing == target.Thing
                       && (aimed.Kind == ScanTargetKind.Mob || (aimed.X, aimed.Y, aimed.Z) == (target.X, target.Y, target.Z))
                    ? BookScanVerdict.Scanned
                    : BookScanVerdict.NotAimedAt;
        }
    }
}
