using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Mires;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Content.Blocks;

/// <summary>Parses and checks a block's <c>mire</c> object into its <see cref="MireProfile"/>.</summary>
internal static class MireParser
{
    // Nothing sinks a body faster than this
    private const float MaxSpeed = 4f;

    internal static MireProfile? Parse(BlockDefinition definition, BlockRenderer renderer, bool solid, float movementSpeed,
        bool collidesByHitbox, int stackMax, string path)
    {
        if (definition.Mire is not { } mire) return null;
        if (!solid || movementSpeed <= 0f || renderer != BlockRenderer.Model || collidesByHitbox || stackMax > 0
            || definition.Falls == true || definition.FallSpeed != null)
            throw new InvalidOperationException(
                $"Block '{path}' sets mire but is not a plain solid full cube with a movementSpeed above 0 (and neither falls nor a fallSpeed).");

        float Read(float? value, string field, float max) =>
            value is { } v && float.IsFinite(v) && v >= 0f && v <= max
                ? v
                : throw new InvalidOperationException($"Block '{path}' has mire.{field} {value}; expected 0..{max}.");

        var rest = Read(mire.Rest, "rest", MaxSpeed);
        var walk = Read(mire.Walk, "walk", MaxSpeed);
        var struggle = Read(mire.Struggle, "struggle", MaxSpeed);
        if (rest > walk || walk >= struggle)
            throw new InvalidOperationException($"Block '{path}' has mire speeds out of order; expected rest <= walk < struggle.");
        if (mire.EyeFog is not { Length: 3 } fog || fog.Any(c => !float.IsFinite(c) || c < 0f || c > 255f))
            throw new InvalidOperationException($"Block '{path}' needs a mire.eyeFog of [r, g, b] in 0..255.");

        if (mire.Bubble is { } bubble && SpriteParticleRegistry.TryGet(bubble) == null)
            throw new InvalidOperationException($"Block '{path}' names unknown mire.bubble '{bubble}'.");

        var sound = BlockLoader.ResolveEditSfx(path, "mire.sfx", mire.Sfx,
            BlockLoader.ResolveOptionalSfx(path, "stepSfx", definition.StepSfx) ?? BlockLoader.ResolveSfx(path, definition.Sfx, warn: false));
        return new MireProfile(Read(mire.Depth, "depth", 4f), rest, walk, struggle, Read(mire.Jump, "jump", 1f),
            new Vector3(fog[0], fog[1], fog[2]) / 255f, sound, mire.Bubble);
    }
}
