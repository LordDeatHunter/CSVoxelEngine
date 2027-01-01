using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// Whom an animal has it in for (a boar, a bear): a wrong says only where it came from (<see cref="Animal.Resent"/>), so
/// whoever stands nearest to that spot when the animal next looks round (<see cref="Settle"/>) did it, and it goes for them
/// however near somebody else stands (<see cref="Animal.Quarry"/>). Main thread only.
/// </summary>
public sealed class Grudge
{
    private Vector3? _from;

    /// <summary>The one it is held against, or null for nobody yet.</summary>
    public IMobTarget? Against { get; private set; }

    /// <summary>A wrong came from <paramref name="from"/>.</summary>
    public void Note(Vector3 from) => _from = from;

    /// <summary>Holds it against <paramref name="target"/>, whom the animal saw itself.</summary>
    public void Hold(IMobTarget target)
    {
        _from = null;
        Against = target;
    }

    /// <summary>Finds who of <paramref name="targets"/> did the wrong noted last, once.</summary>
    public void Settle(IReadOnlyList<IMobTarget> targets)
    {
        if (_from is not { } from) return;
        _from = null;
        Against = Animal.NearestTo(targets, from);
    }

    /// <summary>Forgets it.</summary>
    public void Drop()
    {
        _from = null;
        Against = null;
    }
}
