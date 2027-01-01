using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>
/// Draws the spell bodies that are more than a sprite, where frames are drawn: every <see cref="ISpellShape"/> class
/// by its shape (<see cref="CastDiscovery{T}"/>), and for every body how long this side has seen it, which is what a
/// spike rises and a vine grows in by on a client as in singleplayer. A shape this build has no class for draws
/// nothing.
/// </summary>
internal sealed class SpellShapes
{
    private static readonly Dictionary<SpellBodyShape, ISpellShape> ByShape = Build();

    private Dictionary<int, float> _seenAt = [];
    private Dictionary<int, float> _stillSeen = [];

    /// <summary>The shapes that have a class.</summary>
    public static IEnumerable<SpellBodyShape> Known => ByShape.Keys;

    /// <summary>Whether a body of <paramref name="shape"/> stays put between snapshots (<see cref="ISpellShape.Anchored"/>).</summary>
    public static bool Anchored(SpellBodyShape shape) => ByShape.TryGetValue(shape, out var drawer) && drawer.Anchored;

    /// <summary>Whether a body of <paramref name="shape"/> sheds sparks while it flies (<see cref="ISpellShape.Trails"/>);
    /// a plain sprite does.</summary>
    public static bool Trails(SpellBodyShape shape) => !ByShape.TryGetValue(shape, out var drawer) || drawer.Trails;

    /// <summary>Adds this frame's quads of every shaped body in <paramref name="views"/> at <paramref name="now"/>, as
    /// seen from <paramref name="eye"/>.</summary>
    public void AppendTo(IReadOnlyList<SpellBodyView> views, float now, Vector3 eye, List<SpellSprite> sprites)
    {
        _stillSeen.Clear();
        foreach (var view in views)
        {
            if (view.Shape == SpellBodyShape.Sprite) continue;
            var seenAt = _seenAt.GetValueOrDefault(view.Id, now);
            _stillSeen[view.Id] = seenAt;
            if (ByShape.TryGetValue(view.Shape, out var shape))
                shape.Draw(new ShapeBody(view, now - seenAt, now, eye), sprites);
        }
        (_seenAt, _stillSeen) = (_stillSeen, _seenAt);
    }

    private static Dictionary<SpellBodyShape, ISpellShape> Build()
    {
        var shapes = new Dictionary<SpellBodyShape, ISpellShape>();
        foreach (var shape in CastDiscovery<ISpellShape>.Instances)
            if (!shapes.TryAdd(shape.Shape, shape))
                throw new InvalidOperationException(
                    $"Two spell shapes claim '{shape.Shape}': {shapes[shape.Shape].GetType().Name} and {shape.GetType().Name}.");
        return shapes;
    }
}
