using System;
using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// Everything <see cref="ArcanaLoader"/> read from <c>assets/data/arcana</c> except the sources: the aspects (base and
/// fused), the trait vocabulary and the moments, immutable. <see cref="ArcanaRegistry"/> publishes one; tests build
/// their own from a temp folder.
/// </summary>
public sealed class ArcanaCatalog
{
    private readonly Dictionary<string, ArcanaAspect> _byId;
    private readonly Dictionary<(ArcanaAspect, ArcanaAspect), ArcanaAspect> _fusions = new();

    internal ArcanaCatalog(IReadOnlyList<ArcanaAspect> aspects, IReadOnlyDictionary<string, ArcanaTrait> traits,
        IReadOnlyDictionary<string, ArcanaMoment> moments)
    {
        All = aspects;
        Traits = traits;
        Moments = moments;
        _byId = new Dictionary<string, ArcanaAspect>(StringComparer.Ordinal);
        var bases = new List<ArcanaAspect>();
        var fused = new List<ArcanaAspect>();
        foreach (var aspect in aspects)
        {
            _byId[aspect.Id] = aspect;
            if (aspect.Parents is not var (first, second))
            {
                bases.Add(aspect);
                continue;
            }
            fused.Add(aspect);
            _fusions[(first, second)] = aspect;
            _fusions[(second, first)] = aspect;
        }
        Base = bases;
        Fused = fused;
    }

    /// <summary>Every aspect by <see cref="ArcanaAspect.Index"/>: base aspects by group then id, then the fusions by id.</summary>
    public IReadOnlyList<ArcanaAspect> All { get; }

    /// <summary>The base aspects (the 17 a player studies), in <see cref="All"/> order.</summary>
    public IReadOnlyList<ArcanaAspect> Base { get; }

    /// <summary>The fused aspects, in <see cref="All"/> order.</summary>
    public IReadOnlyList<ArcanaAspect> Fused { get; }

    /// <summary>The trait vocabulary by id.</summary>
    public IReadOnlyDictionary<string, ArcanaTrait> Traits { get; }

    /// <summary>The scannable moments by id.</summary>
    public IReadOnlyDictionary<string, ArcanaMoment> Moments { get; }

    /// <summary>The aspect with that id, base or fused, or null.</summary>
    public ArcanaAspect? TryGet(string id) => _byId.GetValueOrDefault(id);

    /// <summary>What two base aspects fuse into as ring neighbors, in either order, or null when they don't fuse.</summary>
    public ArcanaAspect? FusionOf(ArcanaAspect a, ArcanaAspect b) => _fusions.GetValueOrDefault((a, b));
}
