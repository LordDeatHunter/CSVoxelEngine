using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Graphics;

namespace VoxelEngine.Content.Models;

/// <summary>The steps <see cref="ContentRegistry.BakeModels"/> runs around its bake loop: the facing and multiblock bake checks, the open-model bake, the greedy-cube test, the biome and model tint resolution, the leaf fringe tiles, the split logs' cut-face tiles, the two-cell plant sway chain, and the built-in parent self-check.</summary>
internal static class ModelBakeSteps
{
    // Texture variables the built-in parents leave to their children; the startup self-check
    // fills them all with one real texture so the parents can be baked in isolation.
    private static readonly string[] ParentTextureVariables =
        ["all", "end", "side", "top", "bottom", "north", "south", "west", "east", "up", "down"];

    /// <summary>Bakes the models the spin and weave recipes name for what the station shows of them
    /// (<see cref="Recipes.CrushRecipe.Model"/>). One without a part that shows a load would draw nothing, so it is refused.</summary>
    internal static void BakeRecipeModels()
    {
        foreach (var recipe in ContentRegistry.SpinRecipes.Concat(ContentRegistry.WeaveRecipes))
        {
            if (recipe.Model is not { } model) continue;
            try
            {
                recipe.BakedModel = ModelBaker.Bake(model);
            }
            catch (Exception e) when (e is not InvalidOperationException)
            {
                throw new InvalidOperationException(
                    $"Failed to bake the model of recipe '{recipe.Name}' ('{model.Source}'): {e.Message}", e);
            }
            if (!Array.Exists(recipe.BakedModel.Parts, p => p.ShowsLoad))
                throw new InvalidOperationException(
                    $"Recipe '{recipe.Name}' names model '{model.Source}', which has no part driven by \"load\" or \"unit\".");
        }
    }

    /// <summary>
    /// Turns each validated <c>biomeTint</c> into the block's <see cref="BiomeTintFaces"/>. The
    /// tint rides the plain cube-face emitters only, so the block must bake greedy and be opaque
    /// or cutout (never translucent), and an overlay needs an opaque base quad beneath it, so it
    /// is refused on a cutout block. The model's <see cref="BlockType.FaceTiles"/> are left alone:
    /// they stay the icon, drop and held look.
    /// </summary>
    internal static void ResolveBiomeTints()
    {
        foreach (var (id, palette, faces, path) in ContentRegistry.BiomeTintPending)
        {
            var type = BlockType.ById[id]!;
            if (!BlockType.GreedyById[id] || type.Translucent)
                throw new InvalidOperationException(
                    $"Block '{path}' declares biomeTint but its model is not a plain full cube; the tint rides the cube-face emitters only.");

            var baseTiles = (ushort[])type.FaceTiles.Clone();
            var tintedTiles = new ushort[6];
            Array.Fill(tintedTiles, BiomeTintFaces.NoTile);
            for (var f = 0; f < 6; f++)
            {
                if (faces[f] is not { } face) continue;
                if (face.Tile != null)
                {
                    baseTiles[f] = BiomeTintFaces.NoTile;
                    tintedTiles[f] = BiomeTintTileOf(face.Tile, path);
                    continue;
                }

                if (type.Cutout)
                    throw new InvalidOperationException(
                        $"Block '{path}' declares a biomeTint overlay on a cutout block; an overlay needs an opaque base quad.");
                tintedTiles[f] = BiomeTintTileOf(face.Overlay!, path);
                if (face.Base != null)
                    baseTiles[f] = BiomeTintTileOf(face.Base, path);
            }

            type.BiomeTint = new BiomeTintFaces(palette, baseTiles, tintedTiles);
        }
    }

    private static ushort BiomeTintTileOf(string tile, string path)
    {
        try
        {
            return TextureAtlas.TileOf(tile);
        }
        catch (KeyNotFoundException e)
        {
            throw new InvalidOperationException(
                $"Block '{path}' biomeTint names texture '{tile}', which is not an atlas tile.", e);
        }
    }

    /// <summary>
    /// Resolves each <c>modelTint</c> (a sub-cell model block tinted by the climate on every
    /// quad) into <see cref="BlockType.ModelBiomeTint"/>. Only a non-full-cube <c>model</c>
    /// renderer qualifies: a full cube belongs to <see cref="BiomeTint"/>'s per-face path, and a
    /// procedural renderer has no model quads. The check needs the greedy flag settled by the
    /// bake loop, so it runs beside <see cref="ResolveBiomeTints"/>.
    /// </summary>
    internal static void ResolveModelTints()
    {
        foreach (var (id, paletteName, path) in ContentRegistry.ModelTintPending)
        {
            var type = BlockType.ById[id]!;
            if (type.Renderer != BlockRenderer.Model || type.Translucent
                || BlockType.GreedyById[id] || type.BakedModel is not { IsFullCube: false })
                throw new InvalidOperationException(
                    $"Block '{path}' declares modelTint but its model is not a plain non-full-cube model; a full cube uses biomeTint's per-face tiles instead.");

            type.ModelBiomeTint = BiomeTintFaces.ParsePalette(paletteName, path);
        }
    }

    /// <summary>Resolves each tapped wood's <c>wood.tapHole.tile</c> (<see cref="TapHoleProfile.Tile"/>).</summary>
    internal static void ResolveTapHoleTiles()
    {
        foreach (var type in BlockType.ById)
        {
            if (type?.TapHole is not { } hole) continue;
            try
            {
                hole.Tile = TextureAtlas.TileOf(hole.TileName);
            }
            catch (KeyNotFoundException e)
            {
                throw new InvalidOperationException(
                    $"Block '{type.Name}' wood.tapHole names texture '{hole.TileName}', which is not an atlas tile.", e);
            }
        }
    }

    /// <summary>
    /// Resolves each splittable log's <c>splitFace</c> tile (<see cref="BlockType.SplitFaceTile"/>), the cut face its
    /// halves show on a stump. A block that splits must name one and a block that does not must not.
    /// </summary>
    internal static void ResolveSplitFaces()
    {
        foreach (var (id, definition) in ContentRegistry.BlockDefinitions)
        {
            var type = BlockType.ById[id]!;
            if (definition.SplitFace is not { } tile)
            {
                if (type.SplitLoot != null)
                    throw new InvalidOperationException($"Block '{type.Name}' splits on a stump but names no splitFace tile.");
                continue;
            }

            if (type.SplitLoot == null)
                throw new InvalidOperationException($"Block '{type.Name}' names a splitFace but never splits on a stump.");
            try
            {
                type.SplitFaceTile = TextureAtlas.TileOf(tile);
            }
            catch (KeyNotFoundException e)
            {
                throw new InvalidOperationException(
                    $"Block '{type.Name}' splitFace names texture '{tile}', which is not an atlas tile.", e);
            }
        }
    }

    /// <summary>
    /// Resolves each block's <c>fringe</c> tile (<see cref="BlockType.FringeTile"/>). The fringe is
    /// emitted beside a plain cube face by both mesh paths, so the block must bake greedy and be
    /// cutout (an opaque fringe would hide the canopy, a translucent one would land in the wrong
    /// pool). Needs the greedy flag settled by the bake loop.
    /// </summary>
    internal static void ResolveFringes()
    {
        var fringeLayers = new bool[TextureAtlas.TileNames.Count];
        foreach (var (id, definition) in ContentRegistry.BlockDefinitions)
        {
            if (definition.Fringe is not { } tile) continue;
            var type = BlockType.ById[id]!;
            if (!BlockType.GreedyById[id] || !type.Cutout || type.Translucent)
                throw new InvalidOperationException(
                    $"Block '{type.Name}' declares a fringe but is not a cutout block that bakes as a plain cube.");

            try
            {
                type.FringeTile = TextureAtlas.TileOf(tile);
            }
            catch (KeyNotFoundException e)
            {
                throw new InvalidOperationException(
                    $"Block '{type.Name}' fringe names texture '{tile}', which is not an atlas tile.", e);
            }

            type.HasFringe = true;
            fringeLayers[type.FringeTile] = true;
        }
        BlockType.FringeLayers = fringeLayers;
    }

    /// <summary>
    /// Resolves each block's <c>skirt</c> tile (<see cref="BlockType.SkirtTile"/>). Its slice joins
    /// <see cref="BlockType.FringeLayers"/>: run it after <see cref="ResolveFringes"/>.
    /// </summary>
    internal static void ResolveSkirts()
    {
        foreach (var (id, definition) in ContentRegistry.BlockDefinitions)
        {
            if (definition.Skirt is not { } tile) continue;
            var type = BlockType.ById[id]!;

            try
            {
                type.SkirtTile = TextureAtlas.TileOf(tile);
            }
            catch (KeyNotFoundException e)
            {
                throw new InvalidOperationException(
                    $"Block '{type.Name}' skirt names texture '{tile}', which is not an atlas tile.", e);
            }

            type.HasSkirt = true;
            BlockType.FringeLayers[type.SkirtTile] = true;
        }
    }

    /// <summary>
    /// Resolves the tiles each block with an <c>edgeSheet</c> spreads (<see cref="BlockType.SpreadTiles"/>) and its rank.
    /// </summary>
    internal static void ResolveSpreads()
    {
        var spreadLayers = new bool[TextureAtlas.TileNames.Count];
        foreach (var (id, definition) in ContentRegistry.BlockDefinitions)
        {
            var type = BlockType.ById[id]!;
            if ((definition.EdgeSheet != null) != (definition.SpreadRank is > 0))
                throw new InvalidOperationException($"Block '{type.Name}' needs both an edgeSheet and a spreadRank above 0, or neither.");
            if (definition.EdgeSheet is not { } sheet)
            {
                if (definition.SpreadWhitelist != null || definition.SpreadBlacklist != null)
                    throw new InvalidOperationException($"Block '{type.Name}' lists what it spreads onto but has no edgeSheet.");
                continue;
            }

            type.SpreadRank = definition.SpreadRank!.Value;
            type.SpreadTargets = SpreadTargets.Resolve(type.Name, definition);
            type.SpreadTiles = new ushort[9];
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                var tile = TextureAtlas.TileOf(EdgeSheets.TileToward(sheet, dx, dz));
                type.SpreadTiles[BlockType.SpreadIndex(dx, dz)] = tile;
                spreadLayers[tile] |= dx != 0 || dz != 0;
            }
        }
        BlockType.SpreadLayers = spreadLayers;
    }

    /// <summary>
    /// Resolves what grows out of each block's open faces (<see cref="BlockType.Cluster"/>): its <c>crystals</c> or its
    /// <c>rocks</c> tile. Both mesh paths emit the cluster beside a plain cube face into the opaque pool, so the block must
    /// bake greedy and be opaque. Needs the greedy flag settled by the bake loop.
    /// </summary>
    internal static void ResolveClusters()
    {
        foreach (var (id, definition) in ContentRegistry.BlockDefinitions)
        {
            if (definition is { Shine: not null, Crystals: null })
                throw new InvalidOperationException($"Block '{BlockType.ById[id]!.Name}' declares a shine but no crystals.");
            if ((definition.Crystals ?? definition.Rocks) is not { } tile) continue;
            var type = BlockType.ById[id]!;
            if (definition is { Crystals: not null, Rocks: not null })
                throw new InvalidOperationException($"Block '{type.Name}' declares both crystals and rocks.");
            if (!BlockType.GreedyById[id] || type.Cutout || type.Translucent)
                throw new InvalidOperationException(
                    $"Block '{type.Name}' declares crystals or rocks but is not an opaque block that bakes as a plain cube.");

            try
            {
                type.ClusterTile = TextureAtlas.TileOf(tile);
            }
            catch (KeyNotFoundException e)
            {
                throw new InvalidOperationException(
                    $"Block '{type.Name}' names texture '{tile}' for its crystals or rocks, which is not an atlas tile.", e);
            }

            type.Cluster = definition.Crystals != null ? ClusterShape.Spikes : ClusterShape.Rocks;
            if (definition.Shine is { } shine)
            {
                if (shine.Length != 3)
                    throw new InvalidOperationException($"Block '{type.Name}' declares a shine that is not [r, g, b].");
                type.Shine = new Vector3(shine[0], shine[1], shine[2]) / 255f;
            }
        }
    }

    /// <summary>
    /// Sets each greedy block's <see cref="BlockType.SolidCasterFaces"/>: a face of an opaque (never translucent),
    /// non-swaying greedy cube whose quads cover it with fully opaque tiles - its face tile, or for a biome-tinted
    /// face the base or the tinted tile, either of which covers the whole face - and picks
    /// <see cref="BlockType.SolidCasterTile"/> among those tiles. Needs the greedy flags, the face tiles and
    /// <see cref="ResolveBiomeTints"/>; with no atlas tiles registered no face qualifies, and the shadow caster
    /// mesh then simply merges nothing.
    /// </summary>
    internal static void ResolveSolidCasterFaces()
    {
        var opaque = TextureAtlas.TileOpaque;
        bool Opaque(ushort tile) => tile != BiomeTintFaces.NoTile && tile < opaque.Count && opaque[tile];
        foreach (var (id, type) in BlockType.Types)
        {
            type.SolidCasterFaces = 0;
            if (!BlockType.GreedyById[id] || type.Translucent || type.Sway || type.FaceTiles.Length != 6) continue;
            byte faces = 0;
            for (var f = 0; f < 6; f++)
            {
                var tile = type.BiomeTint is { } bt
                    ? Opaque(bt.Base[f]) ? bt.Base[f] : bt.Tinted[f]
                    : type.FaceTiles[f];
                if (!Opaque(tile)) continue;
                faces |= (byte)(1 << f);
                BlockType.SolidCasterTile = tile;
            }
            type.SolidCasterFaces = faces;
        }
    }

    /// <summary>
    /// Bends a two-cell plant (the tall fern) as one stem: a rooted swaying top whose
    /// <see cref="BlockType.SupportBlockId"/> holder is a rooted swaying plant too shares one sway
    /// span with it, from the holder's base to the top's tip. The holder's span reaches one cell up
    /// into the top and the top's reaches one cell down into the holder, so both halves read the
    /// same eased curve and their shared seam moves by the same amount. Needs every block's
    /// <see cref="BlockType.SwaysFromRoot"/> span, settled by the bake loop.
    /// </summary>
    internal static void ChainStackedSway()
    {
        foreach (var top in BlockType.Types.Values)
        {
            if (!top.SwaysFromRoot || top.SupportBlockId == 0) continue;
            if (BlockType.ById[top.SupportBlockId] is not { SwaysFromRoot: true } holder) continue;

            var baseY = holder.SwayBaseY;
            var tipY = top.SwayTopY;
            holder.SwayTopY = tipY + 1f;
            top.SwayBaseY = baseY - 1f;
        }
    }

    /// <summary>Bakes one of a block's extra models (its <paramref name="role"/>: the open model, a growth stage), naming the
    /// block and the role when the bake fails.</summary>
    internal static BakedModel BakeExtraModel(BlockType type, BlockModel model, string role)
    {
        try
        {
            return ModelBaker.Bake(model);
        }
        catch (Exception e) when (e is not InvalidOperationException)
        {
            throw new InvalidOperationException(
                $"Failed to bake the {role} model of block '{type.Name}' ('{model.Source}'): {e.Message}", e);
        }
    }

    /// <summary>
    /// Checks that a facing block's model turns cleanly: no quad may cover a whole cell face,
    /// because a turned quad shades flat (see <see cref="HorizontalFacing.RotateModel"/>) while
    /// the authored north bake would take per-corner AO, so one facing would shade unlike the rest.
    /// </summary>
    /// <summary>
    /// The two lying shapes of an upright full-cube log model: along X (index 0) and along Z (index 1). Each face keeps
    /// its own standard corner order and UVs, so the faces still shade with per-corner AO; only the tile changes (the
    /// end tile on the two faces across the axis, the bark tile on the rest) and, where the axis runs along a bark
    /// face's U direction, the UV corners are walked a quarter turn so the grain follows the axis.
    /// </summary>
    internal static BakedModel[] BakeLyingModels(BlockType type, BakedModel upright)
    {
        var byFace = new BakedQuad[6];
        foreach (var quad in upright.Quads)
            byFace[quad.Face] = quad;
        if (upright.Quads.Length != 6 || byFace.Any(quad => quad == null))
            throw new InvalidOperationException(
                $"The model of log '{type.Name}' must be one quad per cube face to lie on its side.");

        var side = byFace[0].Tile;
        var end = byFace[4].Tile;
        var lying = new BakedModel[2];
        for (var axis = 0; axis < 2; axis++)
        {
            // Along X the ends are the west and east faces (2, 3); along Z the north and south faces (0, 1)
            var endFaces = axis == 0 ? (2, 3) : (0, 1);
            var quads = new BakedQuad[6];
            for (var face = 0; face < 6; face++)
            {
                var quad = byFace[face];
                if (face == endFaces.Item1 || face == endFaces.Item2)
                {
                    quads[face] = quad with { Tile = end };
                    continue;
                }

                // A side face's grain runs along V (up the wall; along Z on the top and bottom): it turns a quarter
                // when the log's axis lies along its U instead
                var alongU = axis == 0 ? face is 0 or 1 or 4 or 5 : face is 2 or 3;
                var uvs = quad.Uvs;
                quads[face] = quad with
                {
                    Tile = side,
                    Uvs = alongU ? [uvs[1], uvs[2], uvs[3], uvs[0]] : uvs,
                };
            }

            lying[axis] = upright with { Quads = quads, FaceTiles = [.. quads.Select(q => q.Tile)] };
        }

        return lying;
    }

    internal static void ValidateFacingBake(BlockType type, BakedModel baked)
    {
        if (baked.Quads.Any(quad => quad.IsFullFace))
        {
            throw new InvalidOperationException(
                $"The model of facing block '{type.Name}' has a face covering a whole cell face; a turned model shades flat on every facing, so no face may span a full cell side.");
        }
    }

    /// <summary>
    /// Checks that a multiblock anchor's model can actually be drawn as a structure: it must stay
    /// inside its volume (0..16 times <see cref="MultiblockPattern.Size"/> model units), cull against nothing (a cullface tests the anchor's world
    /// neighbor, which is the structure's own part cell) and carry no full-cell face (the
    /// per-corner AO path indexes its neighbor deltas by <see cref="Chunk.CubeFaces"/> corner
    /// order, which rotation breaks, so a multiblock shades flat on every facing).
    /// </summary>
    internal static void ValidateMultiblockBake(BlockType type, BakedModel baked)
    {
        const float slack = 1e-4f;
        var size = type.Multiblock!.Size;
        foreach (var quad in baked.Quads)
        {
            if (quad.CullFace >= 0)
                throw new InvalidOperationException(
                    $"The model of multiblock '{type.Name}' has a face with a cullface; a multiblock's faces are culled against nothing, since the anchor's neighbors are its own part cells.");
            if (quad.IsFullFace)
                throw new InvalidOperationException(
                    $"The model of multiblock '{type.Name}' has a face covering a whole cell face; a multiblock must shade flat on every facing, so no face may sit on a cell plane spanning the full cell.");
            foreach (var position in quad.Positions)
                if (position.X < -slack || position.X > size.X + slack ||
                    position.Y < -slack || position.Y > size.Y + slack ||
                    position.Z < -slack || position.Z > size.Z + slack)
                    throw new InvalidOperationException(
                        $"The model of multiblock '{type.Name}' has a corner at {position}, outside its {size} volume (16 model units a cell).");
        }
    }

    /// <summary>
    /// Whether a baked model is exactly the six untransformed cube faces, so the greedy mesher
    /// can rebuild any of its faces from (face, extent) alone: one full, shaded quad per cube
    /// face, culled against its own side, positioned on the <see cref="Chunk.CubeFaces"/>
    /// corners and textured with the plain <see cref="ChunkFaceTables.TiledUv"/> orientation. A rotated
    /// or cropped face UV, a sub-cell element or an unshaded face keeps the per-quad path.
    /// Cutout (leaves) and translucent (glass) cubes qualify: their culling rule is the same
    /// one, and the mesher picks the destination list per block type.
    /// </summary>
    internal static bool BakesGreedy(BakedModel baked)
    {
        if (!baked.IsFullCube || baked.Quads.Length != 6) return false;

        var seen = 0;
        foreach (var quad in baked.Quads)
        {
            if (!quad.IsFullFace || !quad.Shade || quad.CullFace != quad.Face) return false;
            if ((seen & (1 << quad.Face)) != 0) return false;
            seen |= 1 << quad.Face;
            if (quad.Tile != baked.FaceTiles[quad.Face]) return false;

            var corners = Chunk.CubeFaces[quad.Face].face;
            for (var j = 0; j < 4; j++)
            {
                if (quad.Positions[j] != corners[j]) return false;
                if (quad.Uvs[j] != ChunkFaceTables.TiledUv(quad.Face, corners[j], Vector3.One)) return false;
            }
        }

        return seen == 0x3F;
    }

    // Bakes the four built-in parents against a real texture: a plain cube must come out as six
    // full faces that cull against their own side, which is what every data-driven block and
    // every BlockBench export inherits.
    internal static void SelfCheckBuiltInParents()
    {
        var texturesFolder = Path.Combine(ContentRegistry.AssetsRoot, "textures", "blocks");
        var probe = TextureFolder.FilesUnder(texturesFolder)
            .Select(Path.GetFileNameWithoutExtension)
            .FirstOrDefault();
        if (probe == null) return;

        foreach (var parent in new[] { "block/cube", "block/cube_all", "block/cube_column", "block/cube_bottom_top" })
        {
            var resolved = ContentRegistry.ModelFiles!.Resolve(parent);
            var textures = new Dictionary<string, string>(resolved.Textures, StringComparer.Ordinal);
            foreach (var variable in ParentTextureVariables)
                textures.TryAdd(variable, probe);

            var baked = ModelBaker.Bake(new BlockModel(parent, textures, resolved.Elements));
            if (!baked.IsFullCube || baked.Quads.Length != 6)
                throw new InvalidOperationException(
                    $"Built-in model '{parent}' baked to {baked.Quads.Length} quads and IsFullCube={baked.IsFullCube}; expected 6 full faces.");

            foreach (var quad in baked.Quads)
                if (!quad.IsFullFace || quad.CullFace != quad.Face)
                    throw new InvalidOperationException(
                        $"Built-in model '{parent}' baked a quad on face {quad.Face} with cullface {quad.CullFace} (full face: {quad.IsFullFace}).");

            // Every full-cube block derives from one of these, so the greedy mesher must be
            // able to take all of them or most of the world falls back to the per-quad path
            if (!BakesGreedy(baked))
                throw new InvalidOperationException(
                    $"Built-in model '{parent}' does not bake to plain cube faces the greedy mesher can merge.");
        }
    }
}
