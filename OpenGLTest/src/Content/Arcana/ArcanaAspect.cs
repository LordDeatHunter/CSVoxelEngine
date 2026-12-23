using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// One compiled aspect of the new magic, immutable once <see cref="ArcanaLoader"/> has linked it: a base aspect from
/// <c>assets/data/arcana/aspects/&lt;id&gt;.json</c> or a fused one from <c>fusions/&lt;id&gt;.json</c>. It says what the
/// aspect is (name, color, group, opposite), how it is learned (<see cref="Studies"/>, <see cref="Greater"/>), the form it
/// gives as a heart and the traits it gives as a ring orb. Compare aspects by reference: there is one per id.
/// </summary>
public sealed class ArcanaAspect
{
    internal ArcanaAspect(string id, string name, string adjective, string description, string colorHex,
        Vector3 colorSrgb, AspectGroup group, int studies, bool paysWithHealth, IReadOnlyList<TraitAmount> ring,
        GreaterProfile greater)
    {
        Id = id;
        Name = name;
        Adjective = adjective;
        Description = description;
        ColorHex = colorHex;
        ColorSrgb = colorSrgb;
        Group = group;
        Studies = studies;
        PaysWithHealth = paysWithHealth;
        Ring = ring;
        Greater = greater;
    }

    /// <summary>The file name without extension: the id saves, keys and orb item names use.</summary>
    public string Id { get; }

    /// <summary>Its place in <see cref="ArcanaRegistry.All"/>: base aspects by group then id, fusions after them.
    /// Every deterministic tie-break (a spell's name, a reading's trait order) uses it.</summary>
    public int Index { get; internal set; }

    /// <summary>The name shown to the player.</summary>
    public string Name { get; }

    /// <summary>The word a spell's generated name puts before the form's noun (<c>Burning</c> Boulder).</summary>
    public string Adjective { get; }

    /// <summary>One line the book shows under the name.</summary>
    public string Description { get; }

    /// <summary>The color as written in the file (<c>#RRGGBB</c>): the gas, the orb and the HUD chip.</summary>
    public string ColorHex { get; }

    /// <summary><see cref="ColorHex"/> as sRGB components in 0..1.</summary>
    public Vector3 ColorSrgb { get; }

    /// <summary>The family a staff's limits check; <see cref="AspectGroup.Fusion"/> for a fused aspect.</summary>
    public AspectGroup Group { get; }

    /// <summary>The aspect it cancels as a ring neighbor; null when it has none (water, storm, blood, gravity, mirror
    /// and every fusion).</summary>
    public ArcanaAspect? Opposite { get; internal set; }

    /// <summary>How many different things carrying it must be studied to learn it; 0 for a fused aspect, which is known
    /// once both its parents are.</summary>
    public int Studies { get; }

    /// <summary>Whether a spell holding it (in the heart or active in the ring) is paid with health instead of mana; a
    /// fusion inherits it from a parent.</summary>
    public bool PaysWithHealth { get; internal set; }

    /// <summary>The form it gives in the heart; a fused aspect's is its first parent's.</summary>
    public HeartForm Heart { get; internal set; } = null!;

    /// <summary>The traits it adds as a ring orb (and as the heart's own effect), at tier 1.</summary>
    public IReadOnlyList<TraitAmount> Ring { get; }

    /// <summary>The greater version: what it takes to learn and what it adds.</summary>
    public GreaterProfile Greater { get; }

    /// <summary>The two aspects it fuses from, in file order (the first gives the heart form); null for a base aspect.</summary>
    public (ArcanaAspect First, ArcanaAspect Second)? Parents { get; internal set; }

    /// <summary>Whether it is a fusion of two base aspects.</summary>
    public bool IsFused => Parents != null;

    /// <inheritdoc/>
    public override string ToString() => Id;
}
