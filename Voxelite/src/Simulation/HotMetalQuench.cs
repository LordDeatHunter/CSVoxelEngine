using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Quests;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation;

/// <summary>
/// Cools dropped hot metal (<see cref="HotMetals"/>) that touches water into its cold item, a pile whole and where it lies,
/// with the hiss everyone near hears, and credits whoever threw it. On the authoritative side only: a client sees its
/// mirrored drop turn cold and shows the steam by itself (<see cref="Particles.HotMetalQuenchEffects"/>). Main thread only.
/// </summary>
/// <param name="questsOf">The quest log of the player who owns an inventory; null when they are gone.</param>
internal sealed class HotMetalQuench(ChunkManager chunks, DropManager drops, Func<Inventory, QuestLog?> questsOf)
{
    // A floating drop bobs on the surface, so the water is looked for a little under it
    private const float Draft = 0.05f;

    internal void Update(WorldSounds sounds)
    {
        foreach (var drop in drops.Drops)
        {
            if (!HotMetals.IsHot(drop.BlockId) || !TouchesWater(drop)) continue;
            var cold = HotMetals.ColdOf(drop.BlockId);
            drop.CoolInto(cold);
            sounds.PlayAt(SfxLibrary.QuenchGroup, drop.Position);
            if (drop.ThrownFrom is { } thrower) questsOf(thrower)?.OnQuenched(cold, drop.Count);
        }
    }

    private bool TouchesWater(ItemDrop drop)
    {
        var bottom = drop.Position - new Vector3(0f, ItemDrop.HalfExtent + Draft, 0f);
        return IsWetAt(bottom) || IsWetAt(drop.Position);
    }

    private bool IsWetAt(Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        return chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsWater(id)
               && point.Y < chunks.GetFluidSurfaceGlobal(x, y, z);
    }
}
