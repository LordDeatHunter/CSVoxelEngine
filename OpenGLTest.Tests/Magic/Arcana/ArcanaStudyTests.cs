using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Tests.Content.Arcana;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana;

/// <summary>
/// A player's study (<see cref="ArcanaStudy"/>): a thing counts once, an aspect is learned at its threshold, greater only
/// after normal, fusions follow their parents, a prediction matches the authoritative scan, every aspect can be learned
/// from things that exist, and the whole study survives a save.
/// </summary>
public sealed class ArcanaStudyTests
{
    public ArcanaStudyTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    // A study whose things are made up: thing "n:<key>" carries that one aspect key, numbered n to keep them apart
    private static ArcanaStudy MadeUp() => new(Catalog, thing =>
    {
        var parts = thing.Split(':');
        if (parts.Length != 2 || !ArcanaKeys.TryParse(parts[1], Catalog.TryGet, out var aspect, out var tier)) return [];
        return tier == 2 ? [new AspectAmount(aspect, 1, 1), new AspectAmount(aspect, 2, 1)] : [new AspectAmount(aspect, 1, 1)];
    });

    private static void ScanMany(ArcanaStudy study, string key, int count)
    {
        for (var i = 0; i < count; i++) study.Scan($"{key}{i}:{key}");
    }

    [Fact]
    public void AThingCountsOnceAndAnAspectIsLearnedAtItsThreshold()
    {
        var study = MadeUp();
        var aspect = Catalog.Base[0];
        Assert.Equal(ScanVerdict.New, study.Scan("a:" + aspect.Id).Verdict);
        Assert.Equal(ScanVerdict.AlreadyScanned, study.Scan("a:" + aspect.Id).Verdict);
        Assert.Equal(1, study.Progress(aspect, 1));
        Assert.Equal(ScanVerdict.CarriesNothing, study.Scan("nothing").Verdict);
        Assert.DoesNotContain("nothing", study.Scanned);

        var learned = new List<ArcanaOrb>();
        study.Learned += learned.Add;
        ScanMany(study, aspect.Id, aspect.Studies - 2);
        Assert.False(study.Knows(aspect, 1));
        var last = study.Scan("last:" + aspect.Id);
        Assert.True(study.Knows(aspect, 1));
        Assert.Contains(new ArcanaOrb(aspect), last.Learned);
        Assert.Equal(new ArcanaOrb(aspect), Assert.Single(learned));
    }

    [Fact]
    public void GreaterNeedsTheNormalAspectFirst()
    {
        var study = MadeUp();
        var aspect = Catalog.Base[^1];
        // Enough greater carriers for the greater version but too few for the normal one
        var greaterOnly = System.Math.Min(aspect.Greater.Studies, aspect.Studies - 1);
        ScanMany(study, aspect.Id + "+", greaterOnly);
        Assert.False(study.Knows(aspect, 1));
        Assert.False(study.Knows(aspect, 2));
        ScanMany(study, aspect.Id, aspect.Studies);
        Assert.True(study.Knows(aspect, 1));
        Assert.Equal(study.Progress(aspect, 2) >= aspect.Greater.Studies, study.Knows(aspect, 2));
        ScanMany(study, "more" + aspect.Id + "+", aspect.Greater.Studies);
        Assert.True(study.Knows(aspect, 2));
    }

    [Fact]
    public void AFusionIsKnownWhenBothParentsAre()
    {
        var study = MadeUp();
        var fused = Catalog.Fused[0];
        var (first, second) = fused.Parents!.Value;
        ScanMany(study, first.Id, first.Studies);
        Assert.False(study.Knows(fused, 1));
        var learned = new List<ArcanaOrb>();
        study.Learned += learned.Add;
        ScanMany(study, second.Id, second.Studies);
        Assert.True(study.Knows(fused, 1));
        Assert.Contains(new ArcanaOrb(fused), learned);
        Assert.True(learned.IndexOf(new ArcanaOrb(second)) < learned.IndexOf(new ArcanaOrb(fused)));
    }

    [Fact]
    public void APredictionChangesNothingAndMatchesTheScan()
    {
        var study = MadeUp();
        var aspect = Catalog.Base[2];
        ScanMany(study, aspect.Id, aspect.Studies - 1);
        var version = study.Version;
        var predicted = study.Judge("final:" + aspect.Id);
        Assert.Equal(version, study.Version);
        Assert.False(study.Knows(aspect, 1));
        var actual = study.Scan("final:" + aspect.Id);
        Assert.Equal(predicted.Verdict, actual.Verdict);
        Assert.Equal(predicted.Learned, actual.Learned);
    }

    [Fact]
    public void EveryAspectCanBeLearnedFromThingsThatExist()
    {
        var study = new ArcanaStudy();
        foreach (var key in ArcanaCoverageReport.Keys()) study.Scan(key);
        foreach (var aspect in Catalog.All)
        {
            Assert.True(study.Knows(aspect, 1), aspect.Id);
            Assert.True(study.Knows(aspect, 2), aspect.Id + "+");
        }
    }

    [Fact]
    public void TheStudySurvivesASaveAndBrokenEntriesAreDropped()
    {
        var study = new ArcanaStudy();
        var keys = ArcanaCoverageReport.Keys().Take(40).ToList();
        foreach (var key in keys) study.Scan(key);
        Assert.True(CircleCompiler.TryCompile(SpellCircle.Of(Catalog.Base[0]).With(1, new ArcanaOrb(Catalog.Base[3])),
            out var reading, out _));
        Assert.True(study.Discover(reading));
        Assert.False(study.Discover(reading));
        Assert.Equal(RenameVerdict.Renamed, study.Rename(reading.Key, "  My Spell  "));

        var saved = study.Export();
        saved.Scanned!.Add("block/no_such_block");
        saved.Learned!.Add("quartz");
        saved.Spells!.Add(new VoxelEngine.Saves.ArcanaSaveData.SpellData { Key = "fire:quartz,_,_,_" });
        var restored = new ArcanaStudy();
        restored.Import(saved);

        Assert.Equal(study.Scanned.Order(), restored.Scanned.Order());
        foreach (var aspect in Catalog.All)
            for (var tier = 1; tier <= 2; tier++)
            {
                Assert.Equal(study.Knows(aspect, tier), restored.Knows(aspect, tier));
                Assert.Equal(study.Progress(aspect, tier), restored.Progress(aspect, tier));
            }
        Assert.Equal("My Spell", restored.NameOf(reading.Key));
        Assert.Equal(study.Spells, restored.Spells);
    }

    [Fact]
    public void ARenameIsRefusedForAnUnknownSpellOrABadNameAndABlankOneClears()
    {
        var study = new ArcanaStudy();
        Assert.True(CircleCompiler.TryCompile(SpellCircle.Of(Catalog.Base[1]), out var reading, out _));
        Assert.Equal(RenameVerdict.NotDiscovered, study.Rename(reading.Key, "Name"));
        study.Discover(reading);
        Assert.Equal(RenameVerdict.Invalid, study.Rename(reading.Key, new string('x', ArcanaConfig.MaxSpellNameLength + 1)));
        Assert.Equal(RenameVerdict.Invalid, study.Rename(reading.Key, "bad\nname"));
        Assert.Null(study.NameOf(reading.Key));
        Assert.Equal(RenameVerdict.Renamed, study.Rename(reading.Key, "Spark"));
        Assert.Equal(RenameVerdict.Cleared, study.Rename(reading.Key, "   "));
        Assert.Null(study.NameOf(reading.Key));
    }

    [Fact]
    public void ALearnedAspectIsKeptEvenWhenItsThingsNoLongerCountEnough()
    {
        var aspect = Catalog.Base[0];
        var saved = new VoxelEngine.Saves.ArcanaSaveData { Learned = [aspect.Id], Scanned = [] };
        var study = new ArcanaStudy();
        study.Import(saved);
        Assert.True(study.Knows(aspect, 1));
        Assert.Equal(0, study.Progress(aspect, 1));
    }
}
