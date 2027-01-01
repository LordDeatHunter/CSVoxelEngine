using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Entities;

/// <summary>
/// The block-contact rule (<see cref="BlockType.ContactOf"/>), GL-free: which harmful blocks a body box touches. A body
/// standing on top of a cell is not touching it (the cactus is its floor), and a body merely beside a cactus counts even
/// though the collision keeps its box flush against the face, so that test reaches <see cref="TouchMargin"/> past the box;
/// a block that pricks only what moves inside it (thorns) must really overlap the box. A <see cref="ContactTicker"/> per
/// body turns the touch into damage: singleplayer bills the local pool, a server each connected player, and both their mobs.
/// </summary>
public static class ContactDamage
{
    /// <summary>Seconds between two pricks of a block whose file names no other interval.</summary>
    public const float TickSeconds = 0.5f;

    /// <summary>How far past the body box a cell still counts as touched, so standing flush
    /// against a cactus face (the collision keeps the box out of the cell) still pricks.</summary>
    public const float TouchMargin = 0.08f;

    /// <summary>
    /// What a body box (<paramref name="radius"/> around its center, <paramref name="height"/> tall) with its feet at
    /// <paramref name="feet"/> touches: the worst block of each kind. <paramref name="mob"/> leaves out the blocks that
    /// spare mobs. Nothing for an unloaded read (an unknown cell is air) or without a world.
    /// </summary>
    public static ContactTouch Touching(ChunkManager? chunks, Vector3 feet, float radius, float height, bool mob = false)
    {
        if (chunks == null) return default;
        ContactProfile? resting = null, moving = null;
        var margin = new Vector3(radius + TouchMargin, 0f, radius + TouchMargin);
        VoxelCoords.CellRange(feet - margin, feet + margin + new Vector3(0f, height, 0f),
            out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            if (BlockType.ContactOf(chunks.GetBlockGlobal(x, y, z)) is not { } contact) continue;
            if (mob && !contact.HurtsMobs) continue;
            // Standing on top of the cell: its top face is the floor under the feet
            if (feet.Y >= y + 1f - 1e-3f) continue;
            if (!contact.WhileMoving)
                resting = Worse(resting, contact);
            else if (feet.X + radius > x && feet.X - radius < x + 1f && feet.Z + radius > z && feet.Z - radius < z + 1f)
                moving = Worse(moving, contact);
        }
        return new ContactTouch(resting, moving);
    }

    // The one that hurts more, and of two alike the one that also carries an effect
    private static ContactProfile Worse(ContactProfile? current, ContactProfile other)
    {
        if (current == null || other.Damage > current.Damage) return other;
        return other.Damage == current.Damage && current.Effect == null ? other : current;
    }
}
