using System.Collections.Generic;

namespace VoxelEngine.Saves;

/// <summary>
/// The JSON shape of a player's study of the new magic in <c>player.json</c> (<see cref="PlayerSaveData.Arcana"/>),
/// written and read by <see cref="Magic.Arcana.ArcanaStudy"/>. Every list is optional; an older save has none.
/// </summary>
public sealed class ArcanaSaveData
{
    /// <summary>The things studied, by key (<c>block/stone</c>, <c>mob/deer</c>, <c>moment/aurora</c>).</summary>
    public List<string>? Scanned { get; set; }

    /// <summary>The base aspects learned, by aspect key (<c>fire</c>, <c>fire+</c>); fusions follow their parents.</summary>
    public List<string>? Learned { get; set; }

    /// <summary>The spells discovered by casting them, by canonical circle key, each with the player's name or null.</summary>
    public List<SpellData>? Spells { get; set; }

    /// <summary>One discovered spell.</summary>
    public sealed class SpellData
    {
        public string? Key { get; set; }

        public string? Name { get; set; }
    }
}
