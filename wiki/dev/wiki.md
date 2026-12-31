# This wiki

The site is VitePress, in the `wiki/` folder, deployed to GitHub Pages by `.github/workflows/wiki.yml` on every push to master that touches the wiki or the game assets.

## How the pages are made

`wiki/scripts/build-data.mjs` runs before every build. It reads `OpenGLTest/assets` and writes:

- `public/data/*.json`: resolved block models, items, entities, recipes (with made-from and used-in indexes), loot, trees and effects.
- `public/assets/`: the block and item textures and the entity `.bbmodel` files with their skins.
- One page per block, item and mob under `game/blocks`, `game/items` and `game/mobs`, plus the generated overview pages in `game/reference/`: recipes, trees, the arcana reference and quests.

All of that is gitignored and rebuilt in CI. The multiblock pages in `game/structures/` are generated too, but committed: change their text in `structureUse` in `build-data.mjs`, never by hand. The other pages under `game/` and everything under `dev/` are written by hand, so update them when the game changes.

## Tree growth data

The tree pages replay data from `OpenGLTest.WikiExport`, a small headless console project that runs the real growth engine (`TreeGrower` and `TreeRasterizer`) for every species with DevStudio's setup: the default seed, a root at (0, 1, 0), flat ground, features from the maturity step on. For each step it writes only the cells to set and remove, because wood thickens, shells appear and leaves come and go as a tree grows. A cell is wood, a leaf, or another block the tree grows (a hanging vine), drawn as a plain cube of that block. Every pulse up to maturity is a step. CI installs .NET 10 and runs it before the site build; locally run `npm run trees` in `wiki/` (needs the .NET 10 SDK). `public/data/trees` is gitignored.

## 3D viewers

`<ModelViewer kind="block|item|entity" id="..."/>` lazily loads three.js when it scrolls into view.

- **Blocks** are built from the resolved model elements with nearest-neighbor textures.
- **Items** are the sprite extruded into a thin slab of voxels.
- **Mobs** load the real `.bbmodel` (cubes, meshes, nested groups, rest rotations; `bbmodel-geometry.ts` is the twin of the engine's `BbmodelGeometry`) and play its clips with the engine's sign convention: rotation (x, y, z) in degrees becomes Euler (-x, -y, z) applied X first, and position (x, y, z) in pixels becomes (-x, y, z) / 16 blocks. A model saved by Blockbench 5 (format 5.0) stores those signs already flipped, keeps its group data in a root `groups` array and embeds its skin; the viewer reads both layouts. A mob is first seen from a three-quarter view of its face (-Z; the dung beetle is built the other way round), and the index portraits from the same side. Groups the game hides in code are hidden here too: saddles and chests sit behind switches beside the animation controls, and the props only a boss fight shows (roots, boulders, obelisks and the like) are never drawn.

Blocks whose shape depends on placement (panes, fluids, tree wood and others) show a representative shape.

`<TreeViewer id="oak"/>` draws a tree from the exporter data: wood as boxes sized by each cell's thickness with tubes toward connected neighbors (the game's `TreeWoodShape` rule, in `tree-shape.ts`), leaves as cubes, over a patch of grass. A slider replays the growth, and `?step=N` in the URL opens any step.

`<StructureViewer id="alloy_furnace"/>` is the body of each `game/structures/<id>` page: the multiblock anchor's model at full size (`ModelViewer` with `block.size`), a layer-by-layer grid of its source blocks (`scripts/structures.mjs`, the twin of `Multiblock.IsInterior`) and a materials table. Pages are generated for every `renderer: "multiblock"` block, so a new multiblock needs only its JSON.

## Loot and chests

Loot tables are flattened per item when the data is built, a nested table (`{ "table": name }`) folded in at the chance it is picked. A loot chest found in the world (a ruin's, a tower's, the volcano's) shows its contents on its page, one list per tier when its worldgen picks a table by where it stands, and every item it can hold lists it under "Dropped by". An item that plants a tree, or feeds one, says so under "Use".

## Recipes and icons

Recipes are drawn by `<RecipeCard kind="craft" id="..."/>`: framed inventory-style slots with count badges (milliliters for molten metal), an arrow through the station (the quern, bake chamber, kiln, casting basin, alloy furnace, anvil, fleshing beam, leather table, sawmill, ore washer or water block, the stamp mill for a crush mix, the workbench for a craft recipe that names it as its `station`, or a crafting grid; a smeltery's `carburize` object becomes a recipe of its own), a glowing output slot and any byproducts (slag, sawdust, flecks) beside it. A craft recipe's `tool` shows in its header ("with any saw"). `RecipeSlot` links to the block or item page and shows its name on hover; a tag input ("any axe") cycles through its members. Item icons are their sprites. Block icons are rendered once each from the real block model by one shared offscreen three.js renderer (`icons.ts`) and cached, which also fits multiblock structures, and the same renderer draws the mob portraits (rest pose, from the front) for `<MobGrid>`, the Mobs index. The Blocks and Items index pages use `<ItemGrid>`, a searchable grid of the same icons.

## Screenshots

The in-game screenshots on the Biomes, Terrain, Layers and Waystones pages are captured from the real game, which needs a GPU and a window, so they are made locally and the converted images are committed (`public/screenshots/*.webp`, about 100 KB each). `tools/generate-wiki-shots.mjs` holds one spec for every shot (camera pose, title, caption, group) and writes the scenarios (`OpenGLTest/visual-examples/wiki-*.json`) and `data/screenshots.json`. The lighting clock follows the wall clock, so each scenario is short and names its own `VOXEL_TIME`.

To refresh them, from `OpenGLTest/` run each scenario in a Release build (`VOXEL_TIME=<its header time> VOXEL_SCRIPT=visual-examples/wiki-<name>.json`, which writes `visual/wiki-<name>/`), then run `npm run shots` in `wiki/` to convert them. `<ShotGallery>` shows shots by group or slug and opens them in a lightbox; a test checks that every manifest entry has its image and every gallery names real shots. Poses found by probing `TerrainGenerator.BiomeAt` go stale when worldgen changes, so re-check a shot that no longer shows its biome.

## Working on it

```powershell
cd wiki
npm install
npm run dev      # regenerates the data, then serves with hot reload
npm run trees    # export tree growth data and the lava sheet as the game shows it (needs the .NET 10 SDK)
npm test         # generator, animation and tree-shape tests
npm run build    # the full production build
```

To keep a file out of the published site, add its path (relative to `OpenGLTest/assets`) to `wiki/exclude.txt`.
