namespace VoxelEngine.Magic.Beams;

/// <summary>What a <see cref="SpellFlare"/> is drawn as (<c>spell-flare-fragment.glsl</c> reads it as <c>uKind</c>).</summary>
public enum SpellFlareKind
{
    /// <summary>The glow at a staff's tip: a small mark that turns from a dot through a plus to a ring.</summary>
    Tip = 0,

    /// <summary>Where a held channel lands: a hot heart inside a flickering ring of rays.</summary>
    Contact = 1,
}
