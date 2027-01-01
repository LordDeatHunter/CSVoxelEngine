using System.Collections.Generic;
using VoxelEngine.Magic.Arcana.Casting.Shapes;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The spell bodies there are to draw right now, GL-free: the authoritative side posts its live bodies every update
/// (<see cref="Post"/>), a client takes the server's last list (<see cref="Mirror"/>) and moves each along its
/// velocity until the next one comes (<see cref="Advance"/>). A body that is no longer listed is gone.
/// </summary>
public sealed class SpellBodyBoard
{
    private readonly List<SpellBodyView> _views = [];

    // Whether the list changed since TakeDirty was last asked: a server sends it then
    private bool _dirty;

    /// <summary>The bodies to draw.</summary>
    public IReadOnlyList<SpellBodyView> Views => _views;

    internal void Post(IReadOnlyList<SpellBody> bodies)
    {
        if (bodies.Count == 0 && _views.Count == 0) return;
        _views.Clear();
        foreach (var body in bodies) _views.Add(body.View);
        _dirty = true;
    }

    /// <summary>Replaces the list with a server's.</summary>
    public void Mirror(IReadOnlyList<SpellBodyView> views)
    {
        _views.Clear();
        _views.AddRange(views);
    }

    /// <summary>Moves every mirrored body along its velocity for <paramref name="deltaTime"/> seconds.</summary>
    public void Advance(float deltaTime)
    {
        for (var i = 0; i < _views.Count; i++)
            if (!SpellShapes.Anchored(_views[i].Shape))
                _views[i] = _views[i] with { Position = _views[i].Position + _views[i].Velocity * deltaTime };
    }

    /// <summary>Whether there is a changed list to send; asking clears it.</summary>
    public bool TakeDirty()
    {
        var dirty = _dirty;
        _dirty = false;
        return dirty;
    }
}
