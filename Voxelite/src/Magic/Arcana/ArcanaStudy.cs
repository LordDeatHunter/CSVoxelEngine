using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Saves;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// One player's study of the new magic, kept on their <see cref="UI.InventoryPanel.Inventory"/> (<c>Arcana</c>) and saved
/// in <c>player.json</c>: the things they have scanned, the aspects they have learned and the spells they have discovered
/// by casting, with their own names for them.
/// <para>
/// The rule: each new kind of thing counts once toward every aspect it carries (a greater carrier counts toward the
/// normal aspect too); an aspect is learned once <see cref="ArcanaAspect.Studies"/> different carriers are scanned, and
/// its greater version once the normal one is learned and <see cref="GreaterProfile.Studies"/> greater carriers are. A
/// fused aspect is known at a tier when both its parents are. Learned aspects are kept (a content change never
/// unlearns one).
/// </para>
/// <para>
/// Multiplayer: the server owns the real study and judges a scan with <see cref="Scan"/>; a client may call
/// <see cref="Judge"/> on its mirror to predict the outcome (the toast, the HUD) without changing anything, then take
/// the server's snapshot through <see cref="Import"/>.
/// </para>
/// <code>
/// var outcome = inventory.Arcana.Scan(ArcanaThings.Of(blockId)!);
/// foreach (var learned in outcome.Learned) Toast($"You learned {learned.Aspect.Name}");
/// </code>
/// </summary>
public sealed class ArcanaStudy
{
    private readonly HashSet<string> _scanned = new(StringComparer.Ordinal);
    private readonly HashSet<string> _learned = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _spells = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _progress = new(StringComparer.Ordinal);
    private readonly ArcanaCatalog? _catalog;
    private readonly Func<string, IReadOnlyList<AspectAmount>>? _carried;

    /// <summary>
    /// A study read against <paramref name="catalog"/> and <paramref name="carried"/> (what a thing carries), defaulting
    /// to the loaded <see cref="ArcanaRegistry"/> and <see cref="ArcanaSources.ForThing"/>.
    /// </summary>
    public ArcanaStudy(ArcanaCatalog? catalog = null, Func<string, IReadOnlyList<AspectAmount>>? carried = null)
    {
        _catalog = catalog;
        _carried = carried;
    }

    private ArcanaCatalog Catalog => _catalog ?? ArcanaRegistry.Catalog;

    private IReadOnlyList<AspectAmount> Carried(string thing) => (_carried ?? ArcanaSources.ForThing)(thing);

    /// <summary>Moves whenever anything here changes, so an open book rebuilds only then.</summary>
    public int Version { get; private set; }

    /// <summary>Raised for each aspect (at its tier) newly learned by a scan, base ones first, then fusions.</summary>
    public event Action<ArcanaOrb>? Learned;

    /// <summary>Raised when a spell is discovered (first cast), with its key.</summary>
    public event Action<string>? SpellDiscovered;

    /// <summary>The keys of the things studied.</summary>
    public IReadOnlySet<string> Scanned => _scanned;

    /// <summary>How many base aspects are learned, a greater tier counting again (what sizes the mana pool).</summary>
    public int LearnedCount => _learned.Count;

    /// <summary>The discovered spells' keys.</summary>
    public IReadOnlyCollection<string> Spells => _spells.Keys;

    /// <summary>How many different scanned things count toward <paramref name="aspect"/> at <paramref name="tier"/>.</summary>
    public int Progress(ArcanaAspect aspect, int tier) => _progress.GetValueOrDefault(ArcanaKeys.AspectKey(aspect, tier));

    /// <summary>Whether <paramref name="aspect"/> is learned at <paramref name="tier"/> (a fusion: both parents are).</summary>
    public bool Knows(ArcanaAspect aspect, int tier) => KnowsIn(_learned, aspect, tier);

    /// <summary>Whether the orb's aspect is learned at its tier.</summary>
    public bool Knows(ArcanaOrb orb) => Knows(orb.Aspect, orb.Tier);

    /// <summary>Whether every orb in <paramref name="circle"/> is learned.</summary>
    public bool KnowsAll(SpellCircle circle) => circle.Orbs.All(Knows);

    /// <summary>What scanning <paramref name="thing"/> would do, changing nothing (a client's prediction).</summary>
    public ScanOutcome Judge(string thing)
    {
        if (_scanned.Contains(thing)) return new ScanOutcome(thing, ScanVerdict.AlreadyScanned, []);
        var carried = Carried(thing);
        if (carried.Count == 0) return new ScanOutcome(thing, ScanVerdict.CarriesNothing, []);
        var progress = new Dictionary<string, int>(_progress, StringComparer.Ordinal);
        Credit(progress, carried);
        return new ScanOutcome(thing, ScanVerdict.New, NewlyLearned(progress, new HashSet<string>(_learned, StringComparer.Ordinal)));
    }

    /// <summary>
    /// Studies <paramref name="thing"/> (the authoritative side): records it when new and carrying something, learns
    /// what it completes and raises <see cref="Learned"/> for each. Returns what it did, as <see cref="Judge"/> foretold.
    /// </summary>
    public ScanOutcome Scan(string thing)
    {
        var outcome = Judge(thing);
        if (outcome.Verdict != ScanVerdict.New) return outcome;
        _scanned.Add(thing);
        Credit(_progress, Carried(thing));
        foreach (var orb in outcome.Learned)
            if (!orb.Aspect.IsFused) _learned.Add(orb.Key);
        Version++;
        foreach (var orb in outcome.Learned) Learned?.Invoke(orb);
        return outcome;
    }

    /// <summary>Whether the spell with canonical key <paramref name="key"/> has been discovered.</summary>
    public bool KnowsSpell(string key) => _spells.ContainsKey(key);

    /// <summary>The player's own name for a discovered spell, or null for the generated one (<see cref="SpellText.Name"/>).</summary>
    public string? NameOf(string key) => _spells.GetValueOrDefault(key);

    /// <summary>
    /// Records the spell <paramref name="reading"/> as discovered (the first cast; the book then writes its page) and
    /// raises <see cref="SpellDiscovered"/>; false when it already was.
    /// </summary>
    public bool Discover(SpellReading reading)
    {
        if (!_spells.TryAdd(reading.Key, null)) return false;
        Version++;
        SpellDiscovered?.Invoke(reading.Key);
        return true;
    }

    /// <summary>
    /// Gives a discovered spell the player's name, trimmed; a blank name clears it back to the generated one. Refuses
    /// a spell not yet discovered and a name too long or holding a control character, changing nothing.
    /// </summary>
    public RenameVerdict Rename(string key, string? name)
    {
        if (!_spells.ContainsKey(key)) return RenameVerdict.NotDiscovered;
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length > ArcanaConfig.MaxSpellNameLength || trimmed.Any(char.IsControl)) return RenameVerdict.Invalid;
        var next = trimmed.Length == 0 ? null : trimmed;
        if (_spells[key] != next)
        {
            _spells[key] = next;
            Version++;
        }
        return next == null ? RenameVerdict.Cleared : RenameVerdict.Renamed;
    }

    /// <summary>The study as <c>player.json</c> stores it, every list sorted.</summary>
    public ArcanaSaveData Export() => new()
    {
        Scanned = _scanned.Order(StringComparer.Ordinal).ToList(),
        Learned = _learned.Order(StringComparer.Ordinal).ToList(),
        Spells = _spells.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new ArcanaSaveData.SpellData { Key = p.Key, Name = p.Value }).ToList(),
    };

    /// <summary>
    /// Replaces the study with a saved one (a save or a server snapshot), raising no event. A thing that no longer
    /// carries anything, an aspect key this run does not know and a spell key that is not a canonical circle of loaded
    /// aspects are dropped with one warning; a spell name is cleaned as <see cref="Rename"/> would. Aspects the scanned
    /// things now complete (a lowered threshold) are learned silently.
    /// </summary>
    public void Import(ArcanaSaveData? data)
    {
        _scanned.Clear();
        _learned.Clear();
        _spells.Clear();
        _progress.Clear();
        var dropped = new List<string>();
        foreach (var saved in data?.Scanned ?? [])
        {
            if (saved == null) continue;
            var thing = SaveNames.Current(saved);
            var carried = Carried(thing);
            if (carried.Count == 0 || !_scanned.Add(thing))
            {
                dropped.Add(thing);
                continue;
            }
            Credit(_progress, carried);
        }
        foreach (var key in data?.Learned ?? [])
        {
            if (key != null && ArcanaKeys.TryParse(key, Catalog.TryGet, out var aspect, out _) && !aspect.IsFused)
                _learned.Add(key);
            else dropped.Add($"aspect {key}");
        }
        foreach (var orb in NewlyLearned(_progress, new HashSet<string>(_learned, StringComparer.Ordinal)))
            if (!orb.Aspect.IsFused) _learned.Add(orb.Key);
        foreach (var spell in data?.Spells ?? [])
        {
            if (spell?.Key is not { } key || !SpellCircle.TryParse(key, out var circle, Catalog.TryGet)
                || CircleKey.Of(circle) != key || circle.Heart == null)
            {
                dropped.Add($"spell {spell?.Key}");
                continue;
            }
            var name = spell.Name?.Trim();
            _spells[key] = string.IsNullOrEmpty(name) || name.Length > ArcanaConfig.MaxSpellNameLength
                                                      || name.Any(char.IsControl) ? null : name;
        }
        if (dropped.Count > 0) Log.Warn($"Arcana: dropped from the save: {string.Join(", ", dropped)}");
        Version++;
    }

    // Counts one new thing toward every aspect it carries: once at tier 1 for any tier, once at tier 2 for a greater one
    private static void Credit(Dictionary<string, int> progress, IReadOnlyList<AspectAmount> carried)
    {
        foreach (var aspect in carried.Select(a => a.Aspect).Distinct())
        {
            var normal = ArcanaKeys.AspectKey(aspect, 1);
            progress[normal] = progress.GetValueOrDefault(normal) + 1;
            if (!carried.Any(a => a.Aspect == aspect && a.Tier == 2)) continue;
            var greater = ArcanaKeys.AspectKey(aspect, 2);
            progress[greater] = progress.GetValueOrDefault(greater) + 1;
        }
    }

    // What the progress completes beyond the learned set (which it fills in as it goes): base aspects in catalog
    // order, normal before greater, then the fusions that become known
    private List<ArcanaOrb> NewlyLearned(Dictionary<string, int> progress, HashSet<string> learned)
    {
        var catalog = Catalog;
        var fusedBefore = catalog.Fused.SelectMany(f => new[] { 1, 2 }.Where(t => KnowsIn(learned, f, t))
            .Select(t => new ArcanaOrb(f, t))).ToHashSet();
        var result = new List<ArcanaOrb>();
        foreach (var aspect in catalog.Base)
        {
            if (TryLearn(progress, learned, aspect, 1, aspect.Studies)) result.Add(new ArcanaOrb(aspect));
            if (learned.Contains(ArcanaKeys.AspectKey(aspect, 1)) && TryLearn(progress, learned, aspect, 2, aspect.Greater.Studies))
                result.Add(new ArcanaOrb(aspect, 2));
        }
        foreach (var fused in catalog.Fused)
            for (var tier = 1; tier <= 2; tier++)
                if (KnowsIn(learned, fused, tier) && !fusedBefore.Contains(new ArcanaOrb(fused, tier)))
                    result.Add(new ArcanaOrb(fused, tier));
        return result;
    }

    private static bool TryLearn(Dictionary<string, int> progress, HashSet<string> learned, ArcanaAspect aspect, int tier,
        int needed)
    {
        var key = ArcanaKeys.AspectKey(aspect, tier);
        if (learned.Contains(key) || progress.GetValueOrDefault(key) < needed) return false;
        learned.Add(key);
        return true;
    }

    private static bool KnowsIn(HashSet<string> learned, ArcanaAspect aspect, int tier) =>
        aspect.Parents is var (first, second)
            ? KnowsIn(learned, first, tier) && KnowsIn(learned, second, tier)
            : learned.Contains(ArcanaKeys.AspectKey(aspect, tier));
}
