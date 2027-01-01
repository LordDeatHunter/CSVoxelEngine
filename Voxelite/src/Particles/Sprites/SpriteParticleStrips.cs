using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Particles.Sprites;

/// <summary>The strips of every <see cref="SpriteParticleKind"/> as <see cref="SpellSpriteRenderer"/> draws them: a
/// sprite's byte is the kind's id. A strip that plays once is a second long, so its age is the share of the life gone
/// (<see cref="SpriteParticle.Progress"/>). GL-free.</summary>
internal sealed class SpriteParticleStrips : ISpriteStrips
{
    private readonly SpriteStripLayers _layers = new();
    private readonly SpellStrip[] _strips;

    /// <summary>Reads the strips of <paramref name="kinds"/>, whose ids are their places in the list.</summary>
    public SpriteParticleStrips(IReadOnlyList<SpriteParticleKind> kinds)
    {
        _strips = new SpellStrip[kinds.Count];
        for (var i = 0; i < _strips.Length; i++)
        {
            var kind = kinds[i];
            _strips[i] = new SpellStrip(_layers.Add(kind.TexturePath, kind.FrameTexels, kind.Frames, kind.TexturePath), kind.Frames,
                kind.Loops ? kind.LoopSecondsPerFrame : 1f / kind.Frames, kind.Loops, kind.Additive,
                Glows: false, kind.Blocks);
        }
    }

    public IReadOnlyList<byte[]> Layers => _layers.All;

    public SpellStrip StripOf(in SpellSprite sprite) => sprite.Sprite < _strips.Length ? _strips[sprite.Sprite] : default;
}
