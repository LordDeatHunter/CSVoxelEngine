using System;
using System.Collections.Generic;
using VoxelEngine.Content.Spells;

namespace VoxelEngine.UI.SpellBuilder;

/// <summary>
/// One stage of the spell on the workbench: what sits in the circle's sockets. At most one element, one shape
/// and one trigger; modifiers and reagents are distinct lists in the order they were added. GL-free.
/// </summary>
public sealed class SpellBuilderStage
{
    private readonly List<SpellPart> _modifiers = new();
    private readonly List<SpellPart> _reagents = new();

    /// <summary>The stage's element, or null.</summary>
    public SpellPart? Element { get; private set; }

    /// <summary>The stage's shape (its form), or null.</summary>
    public SpellPart? Shape { get; private set; }

    /// <summary>The stage's trigger (what happens on hit), or null.</summary>
    public SpellPart? Trigger { get; private set; }

    /// <summary>The stage's modifiers, distinct, in the order they were added.</summary>
    public IReadOnlyList<SpellPart> Modifiers => _modifiers;

    /// <summary>The stage's reagents, distinct, in the order they were added.</summary>
    public IReadOnlyList<SpellPart> Reagents => _reagents;

    /// <summary>Whether the stage's trigger casts a next stage.</summary>
    public bool CastsPayload => Trigger?.OnHit == SpellOnHit.Payload;

    /// <summary>The socket kind a part of <paramref name="kind"/> goes into.</summary>
    public static SpellSocketKind SocketOf(SpellPartKind kind) => kind switch
    {
        SpellPartKind.Element => SpellSocketKind.Element,
        SpellPartKind.Shape => SpellSocketKind.Shape,
        SpellPartKind.Trigger => SpellSocketKind.Trigger,
        SpellPartKind.Reagent => SpellSocketKind.Reagent,
        _ => SpellSocketKind.Modifier,
    };

    /// <summary>Whether <paramref name="part"/> sits in one of the stage's sockets.</summary>
    public bool Contains(SpellPart part) => part.Kind switch
    {
        SpellPartKind.Element => ReferenceEquals(Element, part),
        SpellPartKind.Shape => ReferenceEquals(Shape, part),
        SpellPartKind.Trigger => ReferenceEquals(Trigger, part),
        SpellPartKind.Reagent => _reagents.Contains(part),
        _ => _modifiers.Contains(part),
    };

    /// <summary>
    /// Sockets <paramref name="part"/>: an element, shape or trigger takes the place of the one of its kind; a
    /// modifier or reagent joins its list unless it is already there.
    /// </summary>
    public void Add(SpellPart part)
    {
        switch (part.Kind)
        {
            case SpellPartKind.Element: Element = part; break;
            case SpellPartKind.Shape: Shape = part; break;
            case SpellPartKind.Trigger: Trigger = part; break;
            case SpellPartKind.Reagent:
                if (!_reagents.Contains(part)) _reagents.Add(part);
                break;
            default:
                if (!_modifiers.Contains(part)) _modifiers.Add(part);
                break;
        }
    }

    /// <summary>Takes <paramref name="part"/> out of its socket; false when it was not there.</summary>
    public bool Remove(SpellPart part)
    {
        switch (part.Kind)
        {
            case SpellPartKind.Element when ReferenceEquals(Element, part): Element = null; return true;
            case SpellPartKind.Shape when ReferenceEquals(Shape, part): Shape = null; return true;
            case SpellPartKind.Trigger when ReferenceEquals(Trigger, part): Trigger = null; return true;
            case SpellPartKind.Reagent: return _reagents.Remove(part);
            case SpellPartKind.Modifier: return _modifiers.Remove(part);
            default: return false;
        }
    }

    /// <summary>Takes out every part <paramref name="gone"/> names; whether any went.</summary>
    public bool RemoveAll(Predicate<SpellPart> gone)
    {
        var removed = false;
        if (Element != null && gone(Element)) { Element = null; removed = true; }
        if (Shape != null && gone(Shape)) { Shape = null; removed = true; }
        if (Trigger != null && gone(Trigger)) { Trigger = null; removed = true; }
        if (_modifiers.RemoveAll(gone) > 0) removed = true;
        if (_reagents.RemoveAll(gone) > 0) removed = true;
        return removed;
    }

    /// <summary>The part in socket <paramref name="index"/> of <paramref name="kind"/>, or null for an empty socket.</summary>
    public SpellPart? At(SpellSocketKind kind, int index) => kind switch
    {
        SpellSocketKind.Element => Element,
        SpellSocketKind.Shape => Shape,
        SpellSocketKind.Trigger => Trigger,
        SpellSocketKind.Modifier => index >= 0 && index < _modifiers.Count ? _modifiers[index] : null,
        _ => index >= 0 && index < _reagents.Count ? _reagents[index] : null,
    };

    /// <summary>Appends the stage's parts in recipe order: element, shape, modifiers, trigger, reagents.</summary>
    public void AppendParts(List<SpellPart> parts)
    {
        if (Element != null) parts.Add(Element);
        if (Shape != null) parts.Add(Shape);
        parts.AddRange(_modifiers);
        if (Trigger != null) parts.Add(Trigger);
        parts.AddRange(_reagents);
    }
}
