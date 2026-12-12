using System;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Logics;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>
/// Rules of <see cref="TreeSpeciesCompiler.Compile"/>: what a species definition must say, what
/// defaults apply, and that every rejection names the file it came from. Real block ids feed the
/// resolver so the fluid rule sees a real fluid.
/// </summary>
public sealed class TreeSpeciesCompilerTests
{
    private const string FakePath = "data/trees/x.json";

    private readonly ushort _woodId;
    private readonly ushort _leafId;
    private readonly ushort _waterId;

    public TreeSpeciesCompilerTests()
    {
        TestContent.EnsureLoaded();
        _woodId = ContentRegistry.RequireBlock("oak_log").Id;
        _leafId = ContentRegistry.RequireBlock("oak_leaves").Id;
        _waterId = ContentRegistry.RequireBlock("water").Id;
    }

    private ushort? Resolve(string n) => n switch
    {
        "block/wood" => _woodId,
        "block/leaf" => _leafId,
        "block/water" => _waterId,
        _ => null,
    };

    private static TreeSpeciesDefinition Valid() => new()
    {
        Wood = "block/wood",
        Leaves = "block/leaf",
        Growth = new()
        {
            Logic = GrowthLogicRegistry.ByName.Keys.First(),
            SignalEnergy = 10,
            UpProbability = 2,
            LowestBranchHeight = 3,
            MaturitySteps = [20, 40],
        },
        Thickness = new() { TipPx = 1, PipeExponent = 2f, MaxPx = 16 },
        LeafCluster = new() { Radius = 2, Hydration = 3, TipMaxPx = 3 },
        Features = [new() { Type = "roots", Depth = 3 }],
    };

    private static TreeSpeciesDefinition.WorldgenDefinition ValidWorldgen() => new()
    {
        Biomes = [nameof(Biome.Forest)],
        Density = 0.5f,
        Spacing = 1,
        MaxSlope = 1,
        MinGround = 0,
        MaxGround = 10,
    };

    [Fact]
    public void ProfileWorldgenDefaultsRemainCompatibleAndInvalidSharesAreRejected()
    {
        var dto = Valid();
        dto.Worldgen = ValidWorldgen();
        var baseline = Compile(dto).Worldgen!;
        Assert.True(baseline.Allows(WorldGenProfile.Legacy));
        Assert.True(baseline.Allows(WorldGenProfile.Dynamic));
        Assert.Equal(baseline.DensityFor(WorldGenProfile.Legacy), baseline.DensityFor(WorldGenProfile.Dynamic));
        Assert.Null(baseline.DynamicWeight);

        dto.Worldgen.Profiles = ["dynamic"];
        dto.Worldgen.DynamicDensity = 0.75f;
        dto.Worldgen.DynamicWeight = 2f;
        var dynamicRules = Compile(dto).Worldgen!;
        Assert.False(dynamicRules.Allows(WorldGenProfile.Legacy));
        Assert.True(dynamicRules.Allows(WorldGenProfile.Dynamic));
        Assert.NotEqual(dynamicRules.DensityFor(WorldGenProfile.Legacy), dynamicRules.DensityFor(WorldGenProfile.Dynamic));
        Assert.Equal(2f, dynamicRules.DynamicWeight!.Value);

        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Profiles = []; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Profiles = ["Legacy", "legacy"]; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Profiles = ["unknown"]; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.DynamicDensity = float.NaN; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.DynamicWeight = 0; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.DynamicWeight = float.PositiveInfinity; });
    }

    private TreeSpecies Compile(TreeSpeciesDefinition dto) =>
        TreeSpeciesCompiler.Compile("x", dto, FakePath, Resolve);

    private void Rejects(Action<TreeSpeciesDefinition> mutate)
    {
        var dto = Valid();
        mutate(dto);
        var e = Assert.Throws<InvalidOperationException>(() => Compile(dto));
        Assert.Contains(FakePath, e.Message);
    }

    [Fact]
    public void CompilesAValidDefinition()
    {
        var dto = Valid();
        var species = Compile(dto);
        Assert.Equal("x", species.Name);
        Assert.Equal(Resolve(dto.Wood!), species.WoodId);
        Assert.Equal(Resolve(dto.Leaves!), species.LeavesId);
        Assert.True(species.HasLeaves);
        Assert.Equal(dto.Growth!.Logic, species.Logic.Name);
        Assert.Same(GrowthLogicRegistry.Require(dto.Growth.Logic!), species.Logic);
        Assert.Equal(dto.Growth.MaturitySteps![0], species.MaturityStepsMin);
        Assert.Equal(dto.Growth.MaturitySteps[1], species.MaturityStepsMax);
        Assert.Equal(dto.Features!.Single().Type, species.Features.Single().Feature.Name);
        Assert.Equal(dto.Features.Single().Depth, species.Features.Single().Depth);

        // Omitted optional fields take their defaults.
        Assert.Null(species.Worldgen);
        Assert.Equal([(0f, 1f)], species.GirthProfile);
        Assert.Equal(TrunkShape.Circle, species.TrunkShape);
        Assert.Equal(TrunkRim.Block, species.Rim);
        Assert.Equal(LeafClusterShape.Blob, species.LeafShape);

        // Enum strings parse case-insensitively; worldgen biomes come through in order.
        dto.Thickness!.TrunkShape = "SQUARE";
        dto.Thickness.Rim = "Pixel";
        dto.Thickness.GirthProfile = [[0f, 1.5f], [0.5f, 1f]];
        dto.LeafCluster!.Shape = "cOnE";
        dto.Worldgen = ValidWorldgen();
        dto.Worldgen.Biomes = ["TAIGA", "frozen"];
        species = Compile(dto);
        Assert.Equal(TrunkShape.Square, species.TrunkShape);
        Assert.Equal(TrunkRim.Pixel, species.Rim);
        Assert.Equal(LeafClusterShape.Cone, species.LeafShape);
        Assert.Equal([(0f, 1.5f), (0.5f, 1f)], species.GirthProfile);
        Assert.NotNull(species.Worldgen);
        Assert.Equal([Biome.Taiga, Biome.Frozen], species.Worldgen!.Biomes);
        Assert.True(species.Worldgen.GrowsIn(Biome.Taiga));
        Assert.False(species.Worldgen.GrowsIn(Biome.Forest));

        dto.LeafCluster.Shape = "Pad";
        Assert.Equal(LeafClusterShape.Pad, Compile(dto).LeafShape);
    }

    [Fact]
    public void ALeaflessSpeciesCompilesWithoutACluster()
    {
        var dto = Valid();
        dto.Leaves = null;
        dto.LeafCluster = null;
        var species = Compile(dto);
        Assert.False(species.HasLeaves);
    }

    [Fact]
    public void RejectsBadBlockReferences()
    {
        Rejects(d => d.Wood = null);
        Rejects(d => d.Wood = "block/unknown");
        Rejects(d => d.Wood = "block/water");
        Rejects(d => d.Leaves = "block/unknown");
        Rejects(d => d.Leaves = "block/water");
        Rejects(d => d.Leaves = d.Wood);
    }

    [Fact]
    public void RejectsBadGrowth()
    {
        Rejects(d => d.Growth = null);
        Rejects(d => d.Growth!.Logic = null);
        Rejects(d => d.Growth!.Logic = "no_such_logic");
        Rejects(d => d.Growth!.SignalEnergy = 0);
        Rejects(d => d.Growth!.UpProbability = -1);
        Rejects(d => d.Growth!.LowestBranchHeight = -1);
        Rejects(d => d.Growth!.MaturitySteps = null);
        Rejects(d => d.Growth!.MaturitySteps = [5, 4]);
        Rejects(d => d.Growth!.MaturitySteps = [0, 4]);
        Rejects(d => d.Growth!.MaturitySteps = [1, 2, 3]);
    }

    [Fact]
    public void RejectsBadThickness()
    {
        Rejects(d => d.Thickness = null);
        Rejects(d => d.Thickness!.TipPx = 0);
        Rejects(d => d.Thickness!.TipPx = WoodState.PixelsPerBlock + 1);
        Rejects(d => d.Thickness!.MaxPx = d.Thickness.TipPx - 1);
        Rejects(d => d.Thickness!.PipeExponent = 0f);
        Rejects(d => d.Thickness!.PipeExponent = float.NaN);
        Rejects(d => d.Thickness!.GirthProfile = [[0.1f, 1f]]);
        Rejects(d => d.Thickness!.GirthProfile = [[0f, 1f], [0.5f, 1f], [0.5f, 1f]]);
        Rejects(d => d.Thickness!.GirthProfile = [[0f, 1f], [0.6f, 1f], [0.4f, 1f]]);
        Rejects(d => d.Thickness!.GirthProfile = [[0f, 1f], [1.5f, 1f]]);
        Rejects(d => d.Thickness!.GirthProfile = [[0f, 0f]]);
        Rejects(d => d.Thickness!.GirthProfile = [[0f]]);
        Rejects(d => d.Thickness!.TrunkShape = "hexagon");
        Rejects(d => d.Thickness!.Rim = "1");
    }

    [Fact]
    public void LeafClusterAndLeavesMustAgree()
    {
        Rejects(d => d.Leaves = null);
        Rejects(d => d.LeafCluster = null);
        Rejects(d => d.LeafCluster!.Hydration = 0);
        Rejects(d => d.LeafCluster!.Hydration = LeafState.MaxHydration + 1);
        Rejects(d => d.LeafCluster!.Radius = 0);
        // A spire leaf must keep at least 1 hydration
        Rejects(d => d.LeafCluster!.Spire = d.LeafCluster.Hydration);
        Rejects(d => d.LeafCluster!.Spire = -1);
        Rejects(d => d.LeafCluster!.TipMaxPx = d.Thickness!.MaxPx + 1);
        Rejects(d => d.LeafCluster!.Shape = "cube");

        // The bounds themselves are legal.
        var dto = Valid();
        dto.LeafCluster!.Hydration = LeafState.MaxHydration;
        dto.LeafCluster.TipMaxPx = dto.Thickness!.MaxPx;
        Assert.Equal(LeafState.MaxHydration, Compile(dto).LeafHydration);
    }

    [Fact]
    public void RejectsOutOfRangeCrownScaling()
    {
        Rejects(d => d.LeafCluster!.MinRadius = 0);
        Rejects(d => d.LeafCluster!.MinRadius = d.LeafCluster.Radius + 1);
        Rejects(d => d.LeafCluster!.FullRadiusPx = 0);
        Rejects(d => d.LeafCluster!.FullRadiusPx = WoodState.PixelsPerBlock + 1);
        // Above a thin species' own trunk cap: its root could never reach the full radius.
        Rejects(d =>
        {
            d.Thickness!.MaxPx = WoodState.PixelsPerBlock / 2;
            d.LeafCluster!.FullRadiusPx = d.Thickness.MaxPx + 1;
        });

        // The bounds themselves are legal, for a trunk capped at one block and for a thinner one.
        foreach (var maxPx in new[] { WoodState.PixelsPerBlock, WoodState.PixelsPerBlock / 2 })
        {
            var dto = Valid();
            dto.Thickness!.MaxPx = maxPx;
            dto.LeafCluster!.MinRadius = dto.LeafCluster.Radius;
            dto.LeafCluster.FullRadiusPx = Math.Min(maxPx, WoodState.PixelsPerBlock);
            var species = Compile(dto);
            Assert.Equal(dto.LeafCluster.FullRadiusPx, species.LeafFullRadiusPx);
            Assert.Equal(species.LeafRadius, species.LeafMinRadius);

            dto.LeafCluster.MinRadius = 1;
            Assert.Equal(1, Compile(dto).LeafMinRadius);
        }
    }

    [Fact]
    public void ACrownWithoutScalingKnobsNeverScales()
    {
        var dto = Valid();
        dto.LeafCluster!.MinRadius = null;
        dto.LeafCluster.FullRadiusPx = null;
        var species = Compile(dto);
        Assert.Equal(species.LeafRadius, species.LeafMinRadius);
    }

    [Fact]
    public void RejectsBadFeatures()
    {
        Rejects(d => d.Features = [new() { Type = "no_such_feature" }]);
        Rejects(d => d.Features = [new() { Type = null }]);
        Rejects(d => d.Features = [new() { Type = "roots", Depth = 0 }]);
        Rejects(d => d.Features = [new() { Type = "roots" }]);
        Rejects(d => d.Features = [new() { Type = "buttress", Depth = 2 }]);
        // Root-level fins are recognized by height, so a buttress species may not branch at the root.
        Rejects(d => { d.Growth!.LowestBranchHeight = 0; d.Features = [new() { Type = "buttress" }]; });
        Rejects(d => d.Features = [new() { Type = "roots", Depth = 2 }, new() { Type = "roots", Depth = 3 }]);

        // The same buttress compiles once the species branches no lower than one block up.
        var buttressed = Valid();
        buttressed.Growth!.LowestBranchHeight = 1;
        buttressed.Features = [new() { Type = "buttress" }];
        Assert.Contains(Compile(buttressed).Features, f => f.Feature.Name == "buttress");

        // Omitted features compile to none.
        var dto = Valid();
        dto.Features = null;
        Assert.Empty(Compile(dto).Features);
    }

    private static TreeSpeciesDefinition.TiersDefinition ValidTiers() => new()
    {
        Gap = [2, 3],
        Arms = [2, 4],
        MaxArm = 4,
        Spread = 0.3f,
    };

    [Fact]
    public void TiersGoExactlyWithTheTieredLogic()
    {
        // The tiered logic needs its tiers, and no other logic takes them
        Rejects(d => d.Growth!.Logic = "tiered");
        Rejects(d => d.Growth!.Tiers = ValidTiers());

        var dto = Valid();
        dto.Growth!.Logic = "tiered";
        dto.Growth.Tiers = ValidTiers();
        var species = Compile(dto);
        Assert.NotNull(species.Tiers);
        Assert.Null(Compile(Valid()).Tiers);

        void RejectsTiers(Action<TreeSpeciesDefinition.TiersDefinition> mutate) => Rejects(d =>
        {
            d.Growth!.Logic = "tiered";
            d.Growth.Tiers = ValidTiers();
            mutate(d.Growth.Tiers);
        });
        RejectsTiers(t => t.Gap = [0, 2]);
        RejectsTiers(t => t.Gap = [3, 2]);
        RejectsTiers(t => t.Arms = [1, 5]);
        RejectsTiers(t => t.Arms = null);
        RejectsTiers(t => t.MaxArm = 0);
        RejectsTiers(t => t.Spread = 0f);
        RejectsTiers(t => t.Spread = 1.5f);
        RejectsTiers(t => t.TwigChance = -0.1f);
        RejectsTiers(t => t.HeightVariation = 2f);
        RejectsTiers(t => t.Spike = [3, 1]);
        RejectsTiers(t => t.Spike = [-1, 1]);
        RejectsTiers(t => t.Droop = -1);
    }

    [Fact]
    public void RootFlaresNeedADepthTheTrunkBranchesAbove()
    {
        Rejects(d => d.Features = [new() { Type = "root_flares" }]);
        // Flares are read back by height, so the trunk may not branch at or under their top
        Rejects(d => { d.Growth!.LowestBranchHeight = 1; d.Features = [new() { Type = "root_flares", Depth = 2 }]; });

        var dto = Valid();
        dto.Growth!.LowestBranchHeight = 2;
        dto.Features = [new() { Type = "root_flares", Depth = 2 }];
        Assert.Equal(2, TreeGraph.FeatureLevels(Compile(dto)));
    }

    [Fact]
    public void RejectsBadWorldgen()
    {
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Biomes = []; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Biomes = ["marshland"]; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Biomes = ["0"]; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Biomes = ["forest", "FOREST"]; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Density = 1.5f; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Density = -0.1f; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Spacing = -1; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.MaxSlope = -1; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.MinSoil = -1; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.MinGround = d.Worldgen.MaxGround + 1; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.MaxGround = null; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Openness = 1.5f; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Openness = -0.1f; });
        Rejects(d => { d.Worldgen = ValidWorldgen(); d.Worldgen.Openness = float.NaN; });
    }

    [Fact]
    public void EveryRejectionNamesTheFile()
    {
        // A different path must show up in the message, not a hardcoded one.
        const string other = "elsewhere/trees/y.json";
        var dto = Valid();
        dto.Wood = "block/unknown";
        var e = Assert.Throws<InvalidOperationException>(
            () => TreeSpeciesCompiler.Compile("y", dto, other, Resolve));
        Assert.Contains(other, e.Message);
        Assert.DoesNotContain(FakePath, e.Message);
    }

    [Fact]
    public void OmittedOpennessAndSpawnClearMeanFullThinningAndAClearedSpawn()
    {
        var omitted = Valid();
        omitted.Worldgen = ValidWorldgen();
        var explicitDefaults = Valid();
        explicitDefaults.Worldgen = ValidWorldgen();
        explicitDefaults.Worldgen.Openness = 1f;
        explicitDefaults.Worldgen.SpawnClear = true;
        var opposite = Valid();
        opposite.Worldgen = ValidWorldgen();
        opposite.Worldgen.Openness = 0f;
        opposite.Worldgen.SpawnClear = false;

        var a = Compile(omitted).Worldgen!;
        var b = Compile(explicitDefaults).Worldgen!;
        var c = Compile(opposite).Worldgen!;
        Assert.Equal(b.Openness, a.Openness);
        Assert.Equal(b.SpawnClear, a.SpawnClear);
        // The explicit values are really read, so the equality above is not two ignored fields
        Assert.NotEqual(a.Openness, c.Openness);
        Assert.NotEqual(a.SpawnClear, c.SpawnClear);
    }
}
