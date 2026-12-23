using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Definitions;
using VoxelEngine.WorldGen.Trees.Features;
using VoxelEngine.WorldGen.Trees.Logics;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// Turns a parsed <see cref="TreeSpeciesDefinition"/> into an immutable <see cref="TreeSpecies"/>,
/// validating every field. Pure: block names go through the caller's resolver and the logic and
/// feature names through their code registries, and nothing here reads or writes
/// <see cref="ContentRegistry"/>, so tests can feed hand-built definitions. Every failure is an
/// <see cref="InvalidOperationException"/> that starts with <c>Tree species '&lt;path&gt;'</c>.
/// </summary>
internal static class TreeSpeciesCompiler
{
    /// <summary>Largest tip diameter in pixels: a tip never exceeds one block.</summary>
    private const int MaxTipPx = WoodState.PixelsPerBlock;

    /// <summary>Largest trunk diameter in pixels (sixteen blocks), room for wide trunks.</summary>
    internal const int MaxTrunkPx = 256;

    /// <summary>Largest leaf cluster radius in blocks.</summary>
    private const int MaxLeafRadius = 8;

    /// <summary>Longest hanging vine in blocks.</summary>
    private const int MaxVineLength = 16;

    /// <summary>
    /// Compiles one species. <paramref name="resolveBlock"/> returns a block id for a block
    /// reference, or null when the name is not a block; the caller owns the prefix rules.
    /// </summary>
    internal static TreeSpecies Compile(
        string name, TreeSpeciesDefinition dto, string path, Func<string, ushort?> resolveBlock)
    {
        // Block references.
        if (string.IsNullOrWhiteSpace(dto.Wood))
            throw Fail(path, "is missing 'wood'.");
        ushort woodId = resolveBlock(dto.Wood) ?? throw Fail(path, $"wood '{dto.Wood}' is not a block.");
        if (BlockType.IsFluid(woodId))
            throw Fail(path, $"wood '{dto.Wood}' is a fluid.");

        ushort leavesId = 0;
        if (dto.Leaves != null)
        {
            leavesId = resolveBlock(dto.Leaves) ?? throw Fail(path, $"leaves '{dto.Leaves}' is not a block.");
            if (leavesId == 0)
                throw Fail(path, $"leaves '{dto.Leaves}' is not a block.");
            if (leavesId == woodId)
                throw Fail(path, $"leaves '{dto.Leaves}' is the same block as its wood.");
            if (BlockType.IsFluid(leavesId))
                throw Fail(path, $"leaves '{dto.Leaves}' is a fluid.");
        }

        // Growth.
        var growth = dto.Growth ?? throw Fail(path, "is missing 'growth'.");
        if (string.IsNullOrWhiteSpace(growth.Logic))
            throw Fail(path, $"is missing 'growth.logic' (known: {GrowthLogicRegistry.NamesForError}).");
        var logic = GrowthLogicRegistry.TryGet(growth.Logic) ?? throw Fail(path,
            $"growth.logic '{growth.Logic}' is not a registered growth logic (known: {GrowthLogicRegistry.NamesForError}).");
        int signalEnergy = Require(path, "growth.signalEnergy", growth.SignalEnergy);
        if (signalEnergy < 1)
            throw Fail(path, $"growth.signalEnergy must be at least 1, got {signalEnergy}.");
        int upProbability = Require(path, "growth.upProbability", growth.UpProbability);
        if (upProbability < 0)
            throw Fail(path, $"growth.upProbability must be at least 0, got {upProbability}.");
        int lowestBranch = Require(path, "growth.lowestBranchHeight", growth.LowestBranchHeight);
        if (lowestBranch < 0)
            throw Fail(path, $"growth.lowestBranchHeight must be at least 0, got {lowestBranch}.");
        var (maturityMin, maturityMax) = Range(path, "growth.maturitySteps", growth.MaturitySteps, 1);
        int maxY = growth.MaxY ?? int.MaxValue;
        int minHeight = growth.MinHeight ?? 0;
        if (minHeight < 0)
            throw Fail(path, $"growth.minHeight must be at least 0, got {minHeight}.");
        var tiers = Tiers(path, growth.Tiers, logic);
        int feedPulses = growth.FeedPulses ?? SimulationConfig.AshGrowthPulses;
        if (feedPulses < 1)
            throw Fail(path, $"growth.feedPulses must be at least 1, got {feedPulses}.");

        // Thickness.
        var thickness = dto.Thickness ?? throw Fail(path, "is missing 'thickness'.");
        int tipPx = Require(path, "thickness.tipPx", thickness.TipPx);
        if (tipPx < 1 || tipPx > MaxTipPx)
            throw Fail(path, $"thickness.tipPx must be 1..{MaxTipPx}, got {tipPx}.");
        int maxPx = Require(path, "thickness.maxPx", thickness.MaxPx);
        if (maxPx < tipPx || maxPx > MaxTrunkPx)
            throw Fail(path, $"thickness.maxPx must be tipPx ({tipPx})..{MaxTrunkPx}, got {maxPx}.");
        float pipeExponent = Require(path, "thickness.pipeExponent", thickness.PipeExponent);
        if (!float.IsFinite(pipeExponent) || pipeExponent <= 0f)
            throw Fail(path, $"thickness.pipeExponent must be a finite number above 0, got {pipeExponent}.");
        var girth = GirthProfile(path, thickness.GirthProfile);
        var trunkShape = ParseEnum(path, "thickness.trunkShape", thickness.TrunkShape, TrunkShape.Circle);
        var rim = ParseEnum(path, "thickness.rim", thickness.Rim, TrunkRim.Block);

        // Leaf cluster: present exactly when the species has leaves.
        var leafShape = LeafClusterShape.Blob;
        int leafRadius = 0, leafHydration = 0, tipMaxPx = 0, leafMinRadius = 0, leafFullRadiusPx = 0, leafSpire = 0;
        if (leavesId == 0 && dto.LeafCluster != null)
            throw Fail(path, "has a 'leafCluster' but no 'leaves'.");
        if (leavesId != 0)
        {
            var cluster = dto.LeafCluster ?? throw Fail(path, "has 'leaves' but is missing 'leafCluster'.");
            leafShape = ParseEnum(path, "leafCluster.shape", cluster.Shape, LeafClusterShape.Blob);
            leafRadius = Require(path, "leafCluster.radius", cluster.Radius);
            if (leafRadius < 1 || leafRadius > MaxLeafRadius)
                throw Fail(path, $"leafCluster.radius must be 1..{MaxLeafRadius}, got {leafRadius}.");
            leafHydration = Require(path, "leafCluster.hydration", cluster.Hydration);
            if (leafHydration < 1 || leafHydration > LeafState.MaxHydration)
                throw Fail(path, $"leafCluster.hydration must be 1..{LeafState.MaxHydration}, got {leafHydration}.");
            leafSpire = cluster.Spire ?? 0;
            if (leafSpire < 0 || leafSpire >= leafHydration)
                throw Fail(path, $"leafCluster.spire must be 0..hydration - 1 ({leafHydration - 1}), got {leafSpire}.");
            tipMaxPx = Require(path, "leafCluster.tipMaxPx", cluster.TipMaxPx);
            if (tipMaxPx < 1 || tipMaxPx > maxPx)
                throw Fail(path, $"leafCluster.tipMaxPx must be 1..thickness.maxPx ({maxPx}), got {tipMaxPx}.");
            leafMinRadius = cluster.MinRadius ?? leafRadius;
            if (leafMinRadius < 1 || leafMinRadius > leafRadius)
                throw Fail(path, $"leafCluster.minRadius must be 1..leafCluster.radius ({leafRadius}), got {leafMinRadius}.");
            // The world stores at most a full cube per wood cell, so the support signal caps at one block.
            var fullRadiusCap = Math.Min(maxPx, WoodState.PixelsPerBlock);
            leafFullRadiusPx = cluster.FullRadiusPx ?? WoodState.PixelsPerBlock;
            if (leafFullRadiusPx < 1 || leafFullRadiusPx > fullRadiusCap)
                throw Fail(path, $"leafCluster.fullRadiusPx must be 1..{fullRadiusCap} (min of thickness.maxPx and one block), got {leafFullRadiusPx}.");
        }

        // Fruit leaves: a second leaf block scattered through the crown.
        ushort fruitLeavesId = 0;
        float fruitLeafShare = 0f;
        if (dto.FruitLeaves is { } fruit)
        {
            if (leavesId == 0)
                throw Fail(path, "has 'fruitLeaves' but no 'leaves'.");
            if (string.IsNullOrWhiteSpace(fruit.Block))
                throw Fail(path, "is missing 'fruitLeaves.block'.");
            fruitLeavesId = resolveBlock(fruit.Block) ?? 0;
            if (fruitLeavesId == 0)
                throw Fail(path, $"fruitLeaves.block '{fruit.Block}' is not a block.");
            if (fruitLeavesId == woodId || fruitLeavesId == leavesId || BlockType.IsFluid(fruitLeavesId))
                throw Fail(path, $"fruitLeaves.block '{fruit.Block}' is the wood, the leaves or a fluid.");
            fruitLeafShare = Require(path, "fruitLeaves.share", fruit.Share);
            if (!float.IsFinite(fruitLeafShare) || fruitLeafShare < 0f || fruitLeafShare > 1f)
                throw Fail(path, $"fruitLeaves.share must be 0..1, got {fruitLeafShare}.");
        }

        // Vines: a hanging block under the crown.
        ushort vineId = 0;
        float vineChance = 0f;
        int vineMaxLength = 0;
        float vineTreeChance = 1f;
        int vineNearTrunk = int.MaxValue;
        var vineUnderFruit = false;
        if (dto.Vines is { } vines)
        {
            if (leavesId == 0)
                throw Fail(path, "has 'vines' but no 'leaves' to hang them from.");
            if (string.IsNullOrWhiteSpace(vines.Block))
                throw Fail(path, "is missing 'vines.block'.");
            vineId = resolveBlock(vines.Block) ?? 0;
            if (vineId == 0)
                throw Fail(path, $"vines.block '{vines.Block}' is not a block.");
            if (BlockType.ById[vineId] is not { NeedsSupport: true, SupportAbove: true })
                throw Fail(path, $"vines.block '{vines.Block}' does not hang (needsSupport with support \"above\").");
            vineChance = Require(path, "vines.chance", vines.Chance);
            if (!float.IsFinite(vineChance) || vineChance < 0f || vineChance > 1f)
                throw Fail(path, $"vines.chance must be 0..1, got {vineChance}.");
            vineMaxLength = Require(path, "vines.maxLength", vines.MaxLength);
            if (vineMaxLength < 1 || vineMaxLength > MaxVineLength)
                throw Fail(path, $"vines.maxLength must be 1..{MaxVineLength}, got {vineMaxLength}.");
            vineTreeChance = vines.TreeChance ?? 1f;
            if (!float.IsFinite(vineTreeChance) || vineTreeChance < 0f || vineTreeChance > 1f)
                throw Fail(path, $"vines.treeChance must be 0..1, got {vineTreeChance}.");
            vineNearTrunk = vines.NearTrunk ?? int.MaxValue;
            if (vineNearTrunk < 0)
                throw Fail(path, $"vines.nearTrunk must be at least 0, got {vineNearTrunk}.");
            vineUnderFruit = vines.UnderFruit ?? false;
            if (vineUnderFruit && fruitLeavesId == 0)
                throw Fail(path, "has 'vines.underFruit' but no 'fruitLeaves'.");
        }

        // Helix: a climbing spiral of its own block round the trunk.
        ushort helixId = 0;
        int helixTurn = 0;
        if (dto.Helix is { } helix)
        {
            if (string.IsNullOrWhiteSpace(helix.Block))
                throw Fail(path, "is missing 'helix.block'.");
            helixId = resolveBlock(helix.Block) ?? 0;
            if (helixId == 0)
                throw Fail(path, $"helix.block '{helix.Block}' is not a block.");
            if (helixId == woodId || helixId == leavesId || BlockType.IsFluid(helixId))
                throw Fail(path, $"helix.block '{helix.Block}' is the wood, the leaves or a fluid.");
            helixTurn = helix.TurnHeight ?? 16;
            if (helixTurn < 8)
                throw Fail(path, $"helix.turnHeight must be at least 8, got {helixTurn}.");
        }

        // Features.
        var features = new List<TreeFeatureSpec>();
        if (dto.Features != null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < dto.Features.Length; i++)
            {
                var entry = dto.Features[i] ?? throw Fail(path, $"features[{i}] is null.");
                if (string.IsNullOrWhiteSpace(entry.Type))
                    throw Fail(path, $"features[{i}] is missing 'type' (known: {TreeFeatureRegistry.NamesForError}).");
                var feature = TreeFeatureRegistry.TryGet(entry.Type) ?? throw Fail(path,
                    $"features[{i}].type '{entry.Type}' is not a registered tree feature (known: {TreeFeatureRegistry.NamesForError}).");
                if (!seen.Add(feature.Name))
                    throw Fail(path, $"features names '{feature.Name}' more than once.");
                int depth = entry.Depth ?? 0;
                if (depth < 0)
                    throw Fail(path, $"features[{i}].depth must be at least 0, got {depth}.");
                if (feature.Name == "roots" && depth < 1)
                    throw Fail(path, $"features[{i}] 'roots' needs a depth of at least 1, got {depth}.");
                if (feature.Name == "prop_roots" && depth < 1)
                    throw Fail(path, $"features[{i}] 'prop_roots' needs a depth of at least 1, got {depth}.");
                if (feature.Name == RootFlaresFeature.FeatureName && depth < 1)
                    throw Fail(path, $"features[{i}] '{RootFlaresFeature.FeatureName}' needs a depth of at least 1, got {depth}.");
                // Flares are read back by height up to their tallest, like the fins below
                if (feature.Name == RootFlaresFeature.FeatureName && lowestBranch < depth)
                    throw Fail(path, $"features[{i}] '{RootFlaresFeature.FeatureName}' needs growth.lowestBranchHeight of at "
                        + $"least its depth {depth} (low nodes off the trunk are read back as flares), got {lowestBranch}.");
                if (feature.Name == "buttress" && depth != 0)
                    throw Fail(path, $"features[{i}] 'buttress' takes no depth (0), got {depth}.");
                // Reactive growth recognizes root-level fins by height alone (TreeGraph.FromWorld),
                // which is only exact while growth never branches off the trunk at the root's level.
                if (feature.Name == "buttress" && lowestBranch < 1)
                    throw Fail(path, $"features[{i}] 'buttress' needs growth.lowestBranchHeight of at least 1 "
                        + $"(root-level nodes are read back as fins), got {lowestBranch}.");
                // Likewise prop roots' arches, read back by height up to their highest start
                if (feature.Name == "prop_roots" && lowestBranch <= WorldGenerationConfig.TreePropRootMaxStart)
                    throw Fail(path, $"features[{i}] 'prop_roots' needs growth.lowestBranchHeight above "
                        + $"{WorldGenerationConfig.TreePropRootMaxStart} (low nodes off the trunk are read back as "
                        + $"prop roots), got {lowestBranch}.");
                features.Add(new TreeFeatureSpec(feature, depth));
            }
        }

        return new TreeSpecies
        {
            Name = name,
            WoodId = woodId,
            LeavesId = leavesId,
            Logic = logic,
            Tiers = tiers,
            SignalEnergy = signalEnergy,
            UpProbability = upProbability,
            LowestBranchHeight = lowestBranch,
            MaturityStepsMin = maturityMin,
            MaturityStepsMax = maturityMax,
            SolidLimbs = thickness.SolidLimbs ?? false,
            MaxY = maxY,
            MinHeight = minHeight,
            FeedPulses = feedPulses,
            OvergrowTag = string.IsNullOrWhiteSpace(growth.Overgrows) ? null : growth.Overgrows,
            OvergrowsFoliage = growth.OvergrowsFoliage ?? false,
            OvergrowsWater = growth.OvergrowsWater ?? false,
            HelixId = helixId,
            HelixTurnHeight = helixTurn,
            TipPx = tipPx,
            PipeExponent = pipeExponent,
            MaxPx = maxPx,
            GirthProfile = girth,
            TrunkShape = trunkShape,
            Rim = rim,
            LeafShape = leafShape,
            LeafRadius = leafRadius,
            LeafHydration = leafHydration,
            LeafSpire = leafSpire,
            TipMaxPx = tipMaxPx,
            LeafMinRadius = leafMinRadius,
            LeafFullRadiusPx = leafFullRadiusPx,
            VineId = vineId,
            VineChance = vineChance,
            VineMaxLength = vineMaxLength,
            VineTreeChance = vineTreeChance,
            VineNearTrunk = vineNearTrunk,
            VineUnderFruit = vineUnderFruit,
            FruitLeavesId = fruitLeavesId,
            FruitLeafShare = fruitLeafShare,
            Features = features.ToArray(),
            Worldgen = dto.Worldgen == null ? null : Worldgen(path, dto.Worldgen, resolveBlock,
                growth.OvergrowsWater ?? false, features),
        };
    }

    private static TreeWorldgenRules Worldgen(string path, TreeSpeciesDefinition.WorldgenDefinition w,
        Func<string, ushort?> resolveBlock, bool overgrowsWater, List<TreeFeatureSpec> features)
    {
        var profiles = new List<WorldGenProfile>();
        if (w.Profiles == null)
        {
            profiles.Add(WorldGenProfile.Legacy);
            profiles.Add(WorldGenProfile.Dynamic);
        }
        else
        {
            if (w.Profiles.Length == 0)
                throw Fail(path, "worldgen.profiles must name at least one profile.");
            foreach (var raw in w.Profiles)
            {
                if (raw == null || int.TryParse(raw, out _)
                    || !Enum.TryParse(raw, ignoreCase: true, out WorldGenProfile profile)
                    || !Enum.IsDefined(profile))
                    throw Fail(path, $"worldgen.profiles '{raw}' is not Legacy or Dynamic.");
                if (profiles.Contains(profile))
                    throw Fail(path, $"worldgen.profiles names '{raw}' more than once.");
                profiles.Add(profile);
            }
        }
        if (w.Biomes == null || w.Biomes.Length == 0)
            throw Fail(path, $"worldgen.biomes must name at least one biome (known: {BiomeNames}).");
        var biomes = new List<Biome>(w.Biomes.Length);
        foreach (var raw in w.Biomes)
        {
            if (raw == null || int.TryParse(raw, out _) || !Enum.TryParse(raw, ignoreCase: true, out Biome biome)
                || !Enum.IsDefined(biome))
                throw Fail(path, $"worldgen.biomes '{raw}' is not a biome (known: {BiomeNames}).");
            if (biomes.Contains(biome))
                throw Fail(path, $"worldgen.biomes names '{raw}' more than once.");
            biomes.Add(biome);
        }

        float density = Require(path, "worldgen.density", w.Density);
        if (!float.IsFinite(density) || density < 0f || density > 1f)
            throw Fail(path, $"worldgen.density must be 0..1, got {density}.");
        var dynamicDensity = w.DynamicDensity ?? density;
        if (!float.IsFinite(dynamicDensity) || dynamicDensity < 0f || dynamicDensity > 1f)
            throw Fail(path, $"worldgen.dynamicDensity must be 0..1, got {dynamicDensity}.");
        var dynamicWeight = w.DynamicWeight;
        if (dynamicWeight is { } weight && (!float.IsFinite(weight) || weight <= 0f))
            throw Fail(path, $"worldgen.dynamicWeight must be finite and above 0, got {dynamicWeight}.");
        int spacing = Require(path, "worldgen.spacing", w.Spacing);
        if (spacing < 0)
            throw Fail(path, $"worldgen.spacing must be at least 0, got {spacing}.");
        var landmarkSpacing = w.LandmarkSpacing ?? 0;
        if (landmarkSpacing < 0)
            throw Fail(path, $"worldgen.landmarkSpacing must be at least 0, got {landmarkSpacing}.");
        int maxSlope = Require(path, "worldgen.maxSlope", w.MaxSlope);
        if (maxSlope < 0)
            throw Fail(path, $"worldgen.maxSlope must be at least 0, got {maxSlope}.");
        int minSoil = w.MinSoil ?? 0;
        int wadeDepth = w.WadeDepth ?? 0;
        if (wadeDepth < 0)
            throw Fail(path, $"worldgen.wadeDepth must be at least 0, got {wadeDepth}.");
        // A wading tree's base stands one above the water, so its roots must reach through all of it to the floor
        if (wadeDepth > 0 && !overgrowsWater)
            throw Fail(path, "worldgen.wadeDepth needs growth.overgrowsWater.");
        if (wadeDepth > 0 && !features.Exists(f => f.Feature.Name == "roots" && f.Depth > wadeDepth))
            throw Fail(path, $"worldgen.wadeDepth {wadeDepth} needs a 'roots' feature deeper than it.");
        if (minSoil < 0)
            throw Fail(path, $"worldgen.minSoil must be at least 0, got {minSoil}.");
        int minGround = Require(path, "worldgen.minGround", w.MinGround);
        int maxGround = Require(path, "worldgen.maxGround", w.MaxGround);
        if (minGround > maxGround)
            throw Fail(path, $"worldgen.minGround ({minGround}) is above worldgen.maxGround ({maxGround}).");
        float openness = w.Openness ?? 1f;
        if (!float.IsFinite(openness) || openness < 0f || openness > 1f)
            throw Fail(path, $"worldgen.openness must be 0..1, got {openness}.");
        float desertLife = w.DesertLife ?? 0f;
        if (!float.IsFinite(desertLife) || desertLife < 0f || desertLife > 1f)
            throw Fail(path, $"worldgen.desertLife must be 0..1, got {desertLife}.");
        ushort fallenLogId = 0;
        if (w.FallenLog != null)
        {
            var resolved = resolveBlock(w.FallenLog);
            if (resolved is null or 0)
                throw Fail(path, $"worldgen.fallenLog '{w.FallenLog}' is not a block.");
            fallenLogId = resolved.Value;
        }

        var groundIds = new ushort[w.Ground?.Length ?? 0];
        for (var i = 0; i < groundIds.Length; i++)
        {
            var resolved = resolveBlock(w.Ground![i]);
            if (resolved is null or 0)
                throw Fail(path, $"worldgen.ground '{w.Ground[i]}' is not a block.");
            groundIds[i] = resolved.Value;
        }

        return new TreeWorldgenRules
        {
            Profiles = profiles.ToArray(),
            Biomes = biomes.ToArray(),
            Oasis = w.Oasis ?? false,
            Density = density,
            DynamicDensity = dynamicDensity,
            DynamicWeight = dynamicWeight,
            Spacing = spacing,
            LandmarkSpacing = landmarkSpacing,
            MaxSlope = maxSlope,
            MinSoil = minSoil,
            MinGround = minGround,
            MaxGround = maxGround,
            Openness = openness,
            DesertLife = desertLife,
            SpawnClear = w.SpawnClear ?? true,
            FallenLogId = fallenLogId,
            GroundIds = groundIds,
            WadeDepth = wadeDepth,
        };
    }

    // growth.tiers: required by the tiered logic, refused by every other
    private static TreeTiers? Tiers(string path, TreeSpeciesDefinition.TiersDefinition? t, IGrowthLogic logic)
    {
        var tiered = logic is TieredGrowthLogic;
        if (t == null)
            return tiered ? throw Fail(path, $"growth.logic '{logic.Name}' needs 'growth.tiers'.") : null;
        if (!tiered)
            throw Fail(path, $"has 'growth.tiers' but growth.logic '{logic.Name}' does not read it (only 'tiered' does).");
        var (gapMin, gapMax) = Range(path, "growth.tiers.gap", t.Gap, 1);
        var (armsMin, armsMax) = Range(path, "growth.tiers.arms", t.Arms, 1);
        if (armsMax > TreeDirections.Up)
            throw Fail(path, $"growth.tiers.arms max must be at most {TreeDirections.Up}, got {armsMax}.");
        int maxArm = Require(path, "growth.tiers.maxArm", t.MaxArm);
        if (maxArm < 1)
            throw Fail(path, $"growth.tiers.maxArm must be at least 1, got {maxArm}.");
        float spread = Require(path, "growth.tiers.spread", t.Spread);
        if (!float.IsFinite(spread) || spread <= 0f || spread > 1f)
            throw Fail(path, $"growth.tiers.spread must be above 0 and at most 1, got {spread}.");
        float twig = t.TwigChance ?? 0f;
        if (!float.IsFinite(twig) || twig < 0f || twig > 1f)
            throw Fail(path, $"growth.tiers.twigChance must be 0..1, got {twig}.");
        float variation = t.HeightVariation ?? 0f;
        if (!float.IsFinite(variation) || variation < 0f || variation > 1f)
            throw Fail(path, $"growth.tiers.heightVariation must be 0..1, got {variation}.");
        var (spikeMin, spikeMax) = t.Spike == null ? (0, 0) : Range(path, "growth.tiers.spike", t.Spike, 0);
        int droop = t.Droop ?? 0;
        if (droop < 0)
            throw Fail(path, $"growth.tiers.droop must be at least 0, got {droop}.");
        return new TreeTiers
        {
            GapMin = gapMin,
            GapMax = gapMax,
            ArmsMin = armsMin,
            ArmsMax = armsMax,
            MaxArm = maxArm,
            Spread = spread,
            TwigChance = twig,
            HeightVariation = variation,
            SpikeMin = spikeMin,
            SpikeMax = spikeMax,
            DroopLength = droop,
        };
    }

    private static (float Height01, float Multiplier)[] GirthProfile(string path, float[][]? raw)
    {
        if (raw == null) return [(0f, 1f)];
        if (raw.Length == 0)
            throw Fail(path, "thickness.girthProfile must have at least one [height01, multiplier] entry.");
        var result = new (float, float)[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            var entry = raw[i];
            if (entry == null || entry.Length != 2)
                throw Fail(path, $"thickness.girthProfile[{i}] must be exactly [height01, multiplier].");
            float h = entry[0], m = entry[1];
            if (!float.IsFinite(h) || h < 0f || h > 1f)
                throw Fail(path, $"thickness.girthProfile[{i}] height must be 0..1, got {h}.");
            if (i == 0 && h != 0f)
                throw Fail(path, $"thickness.girthProfile must start at height 0, got {h}.");
            if (i > 0 && h <= result[i - 1].Item1)
                throw Fail(path, $"thickness.girthProfile heights must strictly increase, got {h} after {result[i - 1].Item1}.");
            if (!float.IsFinite(m) || m <= 0f)
                throw Fail(path, $"thickness.girthProfile[{i}] multiplier must be above 0, got {m}.");
            result[i] = (h, m);
        }
        return result;
    }

    private static (int Min, int Max) Range(string path, string field, int[]? raw, int lowest)
    {
        if (raw == null)
            throw Fail(path, $"is missing '{field}' ([min, max]).");
        if (raw.Length != 2)
            throw Fail(path, $"{field} must be exactly two numbers [min, max], got {raw.Length}.");
        int min = raw[0], max = raw[1];
        if (min < lowest)
            throw Fail(path, $"{field} min must be at least {lowest}, got {min}.");
        if (min > max)
            throw Fail(path, $"{field} min ({min}) is above max ({max}).");
        return (min, max);
    }

    private static T Require<T>(string path, string field, T? value) where T : struct =>
        value ?? throw Fail(path, $"is missing '{field}'.");

    private static TEnum ParseEnum<TEnum>(string path, string field, string? raw, TEnum fallback)
        where TEnum : struct, Enum
    {
        if (raw == null) return fallback;
        // Enum.TryParse also accepts numbers; only the names are valid in content.
        if (!int.TryParse(raw, out _) && Enum.TryParse(raw, ignoreCase: true, out TEnum value) && Enum.IsDefined(value))
            return value;
        throw Fail(path, $"{field} '{raw}' is not valid (known: {string.Join(", ", LowerNames<TEnum>())}).");
    }

    private static IEnumerable<string> LowerNames<TEnum>() where TEnum : struct, Enum
    {
        foreach (var n in Enum.GetNames<TEnum>()) yield return n.ToLowerInvariant();
    }

    private static string BiomeNames => string.Join(", ", LowerNames<Biome>());

    private static InvalidOperationException Fail(string path, string message) =>
        new($"Tree species '{path}' {message}");
}
