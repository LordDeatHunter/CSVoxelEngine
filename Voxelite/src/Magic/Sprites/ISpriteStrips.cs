using System.Collections.Generic;

namespace VoxelEngine.Magic.Sprites;

/// <summary>A family of animated strips <see cref="SpellSpriteRenderer"/> draws sprites from: the spells'
/// (<see cref="SpellStripSet"/>) or the sprite particles' (<see cref="Particles.Sprites.SpriteParticleStrips"/>).</summary>
public interface ISpriteStrips
{
    /// <summary>Every frame of every strip, RGBA, <see cref="SpriteStripLayers.FrameSize"/> square, in array-layer order.</summary>
    IReadOnlyList<byte[]> Layers { get; }

    /// <summary>The strip <paramref name="sprite"/> is drawn from; default (no frames) for none.</summary>
    SpellStrip StripOf(in SpellSprite sprite);
}
