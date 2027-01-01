using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Tests.Content.Arcana;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana;

/// <summary>A player's study (<see cref="ArcanaStudy"/>).</summary>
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
}
