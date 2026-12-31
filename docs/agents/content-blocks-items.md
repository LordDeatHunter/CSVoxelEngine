# Content: blocks, items, models, loot

The data-driven content pipeline, the block, item, loot and model schemas, multiblocks and the building blocks. Recipe for adding content: the `add-content` skill.

## Content: blocks, items, models and loot are data

Nothing about a block is hardcoded any more. `ContentRegistry` reads `assets/data` and
`assets/models` at startup, hands out ids and publishes read-only tables that the rest of
the engine indexes by id. **Adding a block means adding JSON, not editing C#.**

**Placeholder art.** Any asset an agent adds as a stand-in — a texture, sprite, model or skin — is
recorded in `USER_TODO.md` at the repo root in the same change: one checkbox per asset or group,
with its path, what generated it (a `tools/` script, if any) and what a replacement must keep
(canvas size, alpha or cutout, the UV regions its model crops, palette rules). Tick and delete the
entry once real art is in. If a `tools/` generator wrote the file, remove or repoint that generator
in the same change, or a re-run puts the placeholder back. Synthesized stand-in sounds are listed
there too, under "Sounds".

The Dynamic sea floor's habitat blocks (see "Ocean habitats" in `biomes.md`) are three opaque coral
cubes, `coral_amber`, `coral_rose` and `coral_blue`, which need an early pickaxe, and two softer opaque
floor mosses, `sea_moss` and `glow_moss`, which drop themselves. `glow_moss` is emissive and gives off
natural block light in the existing teal `[70,240,190]` color.

Ids are `ushort` and chunk storage is palette-compressed (`Chunks/ChunkBlocks`: one id, a palette of up
to 256 ids with an index byte per cell, or a `ushort` per cell; the per-block state byte stays a `byte`): id 0 is air (it has no definition file, and a block may not be named `air`), then blocks
sorted by file name, then the blocks the block families make (see "Block families"), then items sorted by file name. Blocks and items share one id space of up to
65,535 ids; the registry throws if they overflow, and `BlockTables.Allocate` sizes every per-id
table on `BlockType` to exactly the loaded id count. Code that has
to name a specific block or item asks for it by file name — `ContentRegistry.RequireBlock("stone")`,
`ContentRegistry.RequireItem("iron_bucket")` — which throws naming the missing content at startup
instead of silently mis-indexing. Hot paths must not do that per voxel: worldgen
resolves its palette once in the owning feature's static constructor
(`TerrainGenerator.SurfaceBlock/SoilBlock/RockBlock/SeaBlock`, `PebbleGenerator.PebbleBlock`), a tree species resolves its
blocks once at load (`TreeSpecies.WoodId`/`LeavesId`), and everything else reads those ids. Best of all is not naming
a block: when the question is "what does this block do", add a data flag and read it (see the
convention below). Every content error names the file it came from.

### Startup order (`StartupContent`, `RenderManager.LoadResources`)

Steps 1 to 3 run on a thread of their own from the start of `Main` (`StartupContent.Load`), while the main thread opens the
window, its GL context and the sound clips and `LoadResources` creates what reads no content (the geometry pools, the
clouds). `StartupContent.Finish` waits for them, and throws what they threw; nothing on the main thread may read a content table
before it. `StartupFiles` has the JSON, `.bbmodel`, PNG and WAV files read and decoded ahead on worker threads
(`FilesAhead`): a loader takes a file through the same call as before and loads it itself when none was queued, which is what
the server, DevStudio and the tests do.

1. `ContentRegistry.Load("assets")` - parses items, loot tables, blocks and every model they
   reference, and assigns ids. No GL, no atlas. The quests load last (`QuestLoader`, see "Quests (U-15)"
   in `player-systems.md`), once every block, item and entity they name exists.
2. `TextureAtlas.Prepare("assets/textures/blocks")` - decodes the tiles and hands out their slices.
3. `ContentRegistry.BakeModels()` - bakes each block's model into atlas-ready quads and settles
   the defaults that need to know whether the result is a full cube (`occludes`, `light.passes`), then
   `TextureAtlas.PrepareCutoutMips`.
4. On the main thread again: `TextureAtlas.Upload`, `ApplyCutoutMips`, shaders, `BlockCubeCache`, `ItemMeshCache`,
   `UIRenderer`, then the `World`.

The `World` (and with it every worker thread) is created last, so all content tables are
immutable by the time anything but the two startup threads can see them. Keep it that way.

### Block schema (`assets/data/blocks/<group>/<name>.json`)

The group folder (`garden`, `machines`, `storage`...) only keeps the files sorted: the file name alone is the id, so a file can move
between groups without touching a save, and two files may not share a name (`ContentFiles.JsonFilesUnder`). The tiles of
`textures/blocks` and the sprites of `textures/items` are grouped the same way (`TextureFolder.FilesUnder`): a model names a
tile by its file name alone, an item its sprite by the whole path. The `*_emissive` and `*_material` folders are flat.

Every field is optional except `model`. Parsing is case-insensitive and tolerates comments and
trailing commas.

| field | default | meaning |
|---|---|---|
| `model` | required | a `"block/cube_all"`-style path under `assets/models/`, **or** an inline model object with the same schema |
| `name` | file name | display name for inventory rows and preview headings (`BlockType.DisplayName`) |
| `description` | none | what the block does, shown under the kind line of its item's hover tooltip in `UiTheme.DescriptionTint` (`BlockType.Description`, carried to the `BlockItem`; `ItemTooltip`). Only functional blocks carry one (waystones, chests, stations, machines, power and pipe blocks, the multiblock building blocks, molds); a plain building or terrain block has none |
| `lore` | none | the deeper text of the block's page in the Codex Arcana, open once it was studied (`BlockType.Lore`, `GuideLore`): the full explanation of a complex block, whose `description` then stays short. Items and entities take the same field |
| `guide` | `true` | `false` keeps the block out of the Field Guide's lists and totals (`Item.InGuide`), for a technical half or a puzzle piece the creative panel still shows; items take it too |
| `hardness` | 5 | float damage the block absorbs before breaking; each hit deals the held tool's power (`Item.ToolPower`, bare hand 1), so 5 with a power-1 tool is five hits; `0` breaks on first contact (pebble). On a `tree_wood` block it is the hardness of a full-thickness cell, and a thinner cell scales down linearly with the thickness in its state byte to `wood.tipHardness` of it (`Mining.HardnessOf(id, state)`: `hardness * (tipHardness + (1 - tipHardness) * thickness / 15)`). See `Mining` |
| `requiresTool` | false | when true, a hit only damages the block if the held item belongs to one of the `tools` tags at or above the required power; the wrong kind or a lower tier deals 0 damage and no progress. When false, any tool or bare hand mines it and `tools` is ignored |
| `tools` | none | tag name to minimum tool power, e.g. `{"pickaxe": 1.0}` admits any item listed in the `pickaxe` tag (`assets/data/tags/pickaxe.json`) whose `tool.power` is at least 1.0; `0` admits any member. The tiers are read only while `requiresTool` is true; a tag no item provides warns yellow at startup (except `blade`, which names every blade, `Mining.IsBlade`). The tags are also the block's **right tools** (`BlockType.MiningTools`), gate or not: a held item that belongs to one (at any tier) mines the block with its own `blockDamage` and pace, each never worse than the hand's; **any other item, a tool of another kind, a block, food, a staff or a hoe, mines it exactly like a bare hand** (0.5 damage every 300 ms, slowed or sped by the same status effects and mining-speed stat), so a bronze axe digs sand no faster than a fist; worn gloves add their `equip.fists.blockDamage` to every such hand-like hit, a wrong tool's included (see "Bare fists" in `player-systems.md`) (`Mining.IsRightTool`, `BlockDamage(held, blockId, handBonus)`, `BlockHitGapSeconds(held, blockId, factor)`, read alike by the client's break loop and the server's `BreakProgress`; `RightToolTests`). A block without a table takes its right tools from its hit sound (`MiningToolRules`): `hit_wood` the axe; `hit_rock`, `hit_metal`, `hit_glass` (glass, ice, crystal) and `hit_anvil` the pickaxe (hammers are pickaxe members); `hit_plant` (leaves, plants, cobwebs) a blade or the axe; `hit_sand`, `hit_gravel` and `hit_snow` the pickaxe too, since the game has no shovel. `hit_grass` names none (rope, bedding and raw molds share it), so a soil block (dirt, grass, mud, clay, ash) lists `"tools": {"pickaxe": 0}` itself, with no `requiresTool`: a hand still digs it. The item tooltip names the kinds a tool mines as and hides its mining numbers when it is a right tool for nothing; the block tooltip names its best tools |
| `solid` | true | collides with bodies (`BlockType.IsSolid`) |
| `movementSpeed` | 0 | how fast the player moves through the block, 0..1: `0` (default) is a solid collider, a positive value makes it non-blocking for the player and scales their speed while the body overlaps it (`1` = full speed), so leaves at `0.75` are waded through at 75% speed; never set on fluids |
| `fallSpeed` | 0 | the fastest a player body overlapping the block falls, blocks per second (a cobweb: `PlayerPhysics` caps the descent through `PlayerBodyProbe.FallCap`); a body it holds forgets the fall it had built up, as in flight (`FallTracker.Observe`'s `caught`, local and server alike). Only with a `movementSpeed` above 0 |
| `mire` | none | the block is ground a body sinks into (`MireDefinition` through `MireParser` into `BlockType.Mire`, a `MireProfile`, hot reads `BlockType.MireOf(id)`; the rule is "Quicksand and deep mud" in `player-systems.md`): `depth` (blocks it drags a calm body), `rest`, `walk` and `struggle` (sink speeds in blocks a second, rising), `jump` (share of a jump left at the surface), `eyeFog` (`[r, g, b]` over an eye under it), `sfx` (else the `stepSfx`) and the optional `bubble` (a sprite particle that now and then swells and pops on its open surface, `MireBubbles`). Only on a plain solid full cube with a `movementSpeed` above 0, which is the pace through it; never with `falls`, `stackMax` or `fallSpeed` |
| `targetable` | true | whether the crosshair can aim at the block at all: false makes every ray walk through it like air (`BlockRaycaster`, `BlockType.TargetableAt`), so it is never outlined, mined or clicked and a placement aims past it; only on a block that does not collide and has no item (a webshot bow's `temp_web`) |
| `hatch` | none | `{"entity", "min"?, "max"?}` (1..8): what the block hatches whenever it breaks, by any path (`BlockEditor.RemoveBlock` calls `SpiderDenManager.Hatch` on the authoritative side); the entity is checked once entities load (`EntityLoader.ValidateHatches`). A spider egg sac hatches 3-6 spiderlings (see "Spider dens" in `layers-and-structures.md`) |
| `waspNest` | none | makes the block part of a paper wasp nest: how many giant wasps live in it (1..8), for the block with the opening, or 0 for any other part, whose blows its wasps feel all the same (`WaspNests`; see "Giant Wasp" in `entities.md`) |
| `bladeFactor` | 1 | how many times its own block damage a blade deals the block per hit (`Mining.BlockDamage(held, blockId)`, read by the client's break loop and the server's `BreakProgress`; a blade is `Mining.IsBlade`: a slicing or sword item; a scythe mines nothing and clears webs with its reap), so a cobweb cuts fast with a sword; 1..20 |
| `friction` | 0.99 | grip of the block's top face, 0..1: `1` is instant response, lower slides more (ground response time grows with `1 - friction`); ice sets `0.95`. Only read from the solid block under the feet |
| `pebbleWeight` | 0 | density multiplier (0..1) for the natural pebble scatter (`PebbleGenerator`) when this block is the exposed surface under the pebble cell: `1` keeps the patch's full density (stone, gravel), a lower value thins the scatter (grass `0.3`), and `0` (the default, e.g. sand and sandstone) means the surface grows no flint piles |
| `pebbles` | none | `{ "pile", "weight" }`: the stone scatter over this block as an exposed surface, Dynamic worlds only (`PebbleGenerator.PileAt`: where no flint pile lands, a pile of the named `pebbles`-renderer block of one rock, its own broader patches and denser roll scaled by `weight`, 0..1, default 1; stone, gravel and grass name `stone_pebble_pile`, sandstone and sand `sandstone_pebble_pile`). Resolved after every block loads (`BlockLinkResolver`), into `BlockType.SurfacePebblePileOf`/`SurfacePebbleWeightOf` |
| `pileSecondary` | none | `pebbles` renderer only: `{ "item", "tile" }`, the pile's second rock: the item that adds one and the block whose tile draws it. Only the flint pile (`pebble`, its stones on the `flint` tile) has one, obsidian: about one natural stone in a hundred (a third in Charred land), a player pile's count packed in the state byte (`PebbleGenerator.StateFor`). Without it a pile never draws or drops a second rock (`BlockType.HasPileSecondary`) |
| `softLanding` | false | a body landing on the block takes no fall damage (no spring back, unlike `bounce`); read over the footprint under a landing player's feet (`PlayerBodyProbe.LandingCushioned`), in singleplayer and on the server. Illegal on a fluid |
| `sink` | 0 | the top share of the cell, 0..0.5, a player body sinks into slowly (`PlayerConfig.SinkBlockSpeed`) until it stands on the solid part below (`SinkLayer`); the body counts as grounded in the layer. Only on a plain solid full-cell collider: refused on a fluid, a non-solid or pass-through (`movementSpeed`) block, a stack, tree wood, a `collidesByHitbox` block and a `bounce` block. Player body only |
| `raises` | none | the ids of the blocks that stand on this one, bottom up: placing it needs their cells free and sets them all, breaking any takes the rest (`BlockType.RaisesIds`; the utility pole) |
| `electric` | none | what the block is in an electric network: `{"kind": "connector", ...}`, see "Electric blocks" in electricity.md (`ElectricParser`, `BlockType.Electric`) |
| `railBuffer` | false | a buffer stop: a cart that runs off the end of track into it is thrown back gently instead of stopping or tipping its rider (`BlockType.RailBuffer`, `RailWorld.IsBufferAt`; see railway.md) |
| `footstepDust` | false | loose ground: a player sprinting on foot over it kicks up a tiny puff of its chips at every footfall (`FootstepDust`, `GroundDust`; sand, snow, dirt and gravel set it, grass does not). Illegal on a fluid |
| `windRipples` | false | its top tile shows the sand wind ripples (the world shader's `SandRipple` term; at most `SandRipple.MaxLayers` distinct tiles carry it): sand and red sand |
| `occludes` | full cube && !cutout | hides a neighboring full cube's face (`OccludesNeighbors`) |
| `cullSelf` | false | also cull faces against a neighbor of the same block (glass) |
| `castsAO` | `solid` | darkens neighboring faces (`CastsAmbientOcclusion`) |
| `cutout` | false | alpha-tested texture; forces `occludes` off whatever the file says |
| `translucent` | false | drawn blended in the sorted translucent pass with the fluids (glass); forces occludes off; never casts a shadow |
| `oneSided` | false | a translucent solid volume (ice): only the faces toward the eye draw, so the cube's far side never blends in behind its near one (see "Translucent solids"); only with `translucent` and never on a fluid (`BlockFieldRules.ValidateOneSided`) |
| `sway` | false | leaf-wind sway in the vertex shader. A full cube (leaves) sways uniformly; a non-full-cube `model` (a plant) is rooted: its sway eases from 0 at the model's lowest vertex to full at its highest, or the other way round for a plant hanging from the cell above (`support: "above"`: `jungle_vine`, `amber_bellflower`) (`BlockType.SwaysFromRoot`/`SwayWeightAt`, carried in the vertex alpha). A rooted top whose `supportBlock` holder is a rooted swaying plant too (the tall fern) shares one span with it, from the holder's base to the top's tip (`ModelBakeSteps.ChainStackedSway`), so both halves bend together. A rooted plant that does not hang also leans away from bodies (see "Plants move away" in `rendering.md`) |
| `fringe` | none | atlas tile of a leaf block's bushy fringe: a sparse quad in front of every face that looks out of the canopy (not toward another fringe block), standing a hashed 0.12-0.3 off the face and reaching 0.3 past each edge, so the crown's outline breaks into loose clumps (`LeafFringe`, tuned in `SurfaceShadingConfig.LeafFringe*`). Only on a cutout block that bakes as a plain greedy cube; a `biomeTint` block's fringe takes the same palette, so name a gray `_fringe_textureless` tile (cut from the leaf tile) |
| `skirt` | none | atlas tile of a turf block's skirt: long blades hanging off the top edge at an angle in front of each open side (`GrassSkirt`, see "Grass skirt" in `meshing-and-chunks.md`; tuned in `SurfaceShadingConfig.GrassSkirt*`). A cutout tile, gray (`_side_long_textureless`) beside a `biomeTint`, whose palette then colors it |
| `edgeSheet` | none | texture of 3x3 tiles (96x96), the block's top seen from above: the top in the middle and around it, cut out, the sides and corners it lays on the tops of the blocks beside it (`TopSpread`, see "Top spread" in `meshing-and-chunks.md`). The tiles are `<name>` (the middle) and `<name>_left`, `_top_right`, ...; on a `biomeTint` block the sheet is gray and the tint's faces name them. Needs a `spreadRank`. Only on an opaque block that bakes as a plain greedy cube |
| `spreadRank` | none | a number above 0 (fractions allowed), beside an `edgeSheet`: of two blocks with a sheet the higher rank lies on the other, and of two different blocks of one rank their positions pick which (planks 50, turf 40, sand 30, gravel 20, cobbles 10, raw stones 5) |
| `spreadWhitelist`, `spreadBlacklist` | none | the only blocks an `edgeSheet` block spreads onto, or the ones it never does: names and tags (`["#ore", "block/dirt"]`, `SpreadTargets`). The raw stones have `["#ore", "#raw_stone"]`. One or the other: with both, both are ignored and startup logs a warning. An unknown name or tag stops the load |
| `shine` | white | sRGB `[r, g, b]` tint of the sparkles off a `crystals` block's spikes (see "Sparkles" under face clusters in `meshing-and-chunks.md`); only legal beside `crystals` |
| `rocks` | none | atlas tile of the low, flat-topped rocks sitting in the block's open faces, the ores' counterpart of `crystals` and bound to the same rules; a block has one or the other. Every block of the `ore` tag carries one of them. Two 16-texel patches of flat top (lit, dark) over four 8-texel strips of side shades (where a new ore is a palette) |
| `biomeTint` | none | color the block by climate (see "Biome-tinted grass and leaves"): `{"palette": p, "faces": {face: entry}}`, where `palette` is `grass` (default) or `foliage`, a face key is `north`..`down`, `side` or `all`, and an entry is `{"tile": t}` or `{"overlay": t, "base": b}`. `tile` replaces the face with a tinted tile, `overlay` draws a tinted cutout tile over it (`base` optionally swapping the tile beneath). An entry's `paints` names a tile the atlas makes of it in the tint's `itemColor` (`[r, g, b]`, 0..255), for the model to wear on icons, drops and the held block without a colored texture (`PaintedTiles`). Only on a block that bakes to a plain full cube and is not translucent; `overlay` not on a cutout block. `FaceTiles` stay the default tiles for icons, drops and the held block |
| `modelTint` | none | the sub-cell sibling of `biomeTint`: a palette name (`grass` default, or `foliage`) that tints **every** quad of the block's own baked model (`shade * the field`, bit 4 set) instead of per cube face. Only on a non-full-cube `model`-renderer block that is not translucent (a cross-shaped plant), and the model must wear a gray `_textureless` tile, since the tint multiplies the texel. On turf the plant wears the turf's own palette instead (`PlantTint`: a bush on `sky_grass` is sky-colored, the top of a tall plant reads the turf under its base), so the named one only shows on other ground and on a wall plant. Its `"shade": false` quads are lit with the normal of the ground instead of their own, so it is as bright as the turf. `tall_grass`, the ferns and `bush` use it |
| `material` | none | reflective surface tuning for the ores: `metallic` (0..1, default 0 - an ordinary diffuse block), `roughness` (0..1, default 1, lower being a tighter highlight) and `normalStrength` (0..4, default 1, scaling the tile's normal map). Omitting the object costs nothing at render time. Keyed by *texture*, not by block - see the material atlas below |
| `emissive` | none | how strongly the block's textures glow on their own (a self-lit add and the bloom's glow buffer; not voxel light, which is `light`): a bare strength (above 0, at most `BlockEmissive.MaxStrength`) for every tile the block is drawn with, or `{"strength": s, "tiles": [names]}` for only those tiles (a waystone's runes, not its stone; each must be one the block wears). The per-texel mask is `assets/textures/blocks_emissive/<tile>.png` (red channel), a tile with none glowing whole. Keyed by texture like `material`, so blocks sharing a tile share its glow (the lamp and blue lamp). See "Emissive textures" in rendering.md |
| `warms` | none | `{ "radius": n, "sheltered"?: bool }`: a warming block (brazier, magma, lava, torch) thaws the cold gauge of a body whose eye is within `radius` cells (`BlockType.WarmRadius`); `sheltered` warms only under a roof (a torch). See "Climate: heat and cold" in player-systems.md |
| `heatsWater` | none | a whole number 1..`SimulationConfig.HeatsWaterReachLimit` on a solid, non-fluid block: the block keeps freezing water hot (`BlockType.HeatsWaterReach`) on its side faces, on its top face and up to that many cells over it (`sulfur_block`, 4). Hot water steams, never freezes and warms a body soaking in it; see "Hot water" in `architecture-and-worldgen.md` |
| `light.emission` | 0 | 0..15 (`LightEmission`) |
| `light.color` | warm torch color | sRGB `[r, g, b]`, 0..255 each, of the block's light; only legal with `emission` > 0. Colors within 0.5/255 share a `BlockLightPalette` slot, and at most 8 distinct colors exist (the default included) - a ninth throws naming the file. `blue_lamp` is the example; five are in use (default, blue lamp, glow mushroom, the hell ember and fungal teal) |
| `light.natural` | false | the emitted light is natural (glowing plants, crystals, magma, lava): it does not keep hostile mobs from spawning the way man-made light (torches, lamps) does (`BlockType.NaturalLight`, `BlockType.ManMadeEmission`; see "Torch-safe ground"); only legal with `emission` > 0 |
| `light.passes` | `!fullCube` | whether voxel light travels through the cell (`PassesLight`) |
| `flame` | none | `[x, y, z]` in 0..16 model units: where a small flame burns (a torch's head, half a pixel above its stick). Authored facing north and pre-turned with a `facing` block (`BlockType.FlamePoints`, `FlamePointAt(state)`); the mesher records each cell's point in `Chunk.FlamePoints` and the world burns a flicker of embers and a wisp of smoke there (see "Animation juice"). Only on the `model` renderer |
| `signFace` | none | `[x, y, z]` in 0..16 model units: makes the block a sign players write on (`BlockType.IsSign`), and names the middle of its writing on the front. Authored facing north like `flame`; needs `facing: "horizontal"` on the `model` renderer (`BlockSchemaParser.ParseSignFace`, `BlockType.SignFaceAt(state)`). `sign`, `wall_sign`; see "Signs" in `player-systems.md` |
| `renderer` | `"model"` | `model` (baked quads), `tree_wood` (a grown tree's wood: its shape, thickness and tree-graph links come from the state byte, see `### Trees`; requires a `wood` object, forces `occludes` and `castsAO` off and `light.passes` on, never meshes greedy, and refuses `cutout`, `translucent`, `fluid`, `falls`, `needsSupport`, `stackMax` and `hitbox`), `pebbles`, `branch_pile`, `snow_layers`, `fluid` or `quern` (procedural emitters), `wheel_rim` (a cell round a water wheel's hub: never meshed, its model only names the chips it breaks into), `multiblock` (the anchor cell of a structure, carrying the whole volume's pre-rotated model), `multiblock_part` (one of its other cells, solid and occluding but never meshed) or `beam` (a timber beam: an 8 px square beam along the axis its state byte names, plus a same-section stub toward every neighbor beam that points at this cell, so beams join in a T or a + like tree branches, derived at mesh time by `BeamEmitter` from `BeamShape`; needs `facing: "horizontal"` and, to be placed like a log, `axisFromFace`) or `pane` (a 2 px post plus an arm toward every horizontal neighbor that is a pane or a solid full cube, derived at mesh time by `PaneEmitter` from `PaneShape`, never stored; a lone pane is just the post, as in Minecraft; the raycast, outline and body collide with the same arms through `BlockShape`; refuses `hitbox`, `fluid`, `falls`, `stackMax` and `needsSupport`, and a solid pane always collides by its arms); a fluid's, layer block's or pane's model only supplies its tile (and the pane's icon) |
| `multiblock` | none | required on, and only legal with, `renderer: "multiblock"`: `{"part": "block/<name>", ...}` — the block filling the other cells (which must use `multiblock_part`), and what the structure is built of and reverts to, in one of two forms: a cube, `"source": "block/<name>", "size": n` (2..4, default 2, the kiln), or any shape of any blocks, `"layers": [["SS", "SS"], ...], "key": {"S": "block/<name>"}` (from the ground up, rows from the front back, cells west to east; a space is no part of the structure, a dot must be air). `BlockSchemaParser.ParseMultiblockPlan` -> `BlockType.Multiblock`; the state byte holds each offset in two bits, so no side is longer than 4 cells, but for a front of 5 to 8 with a height of at most 2 (see "Long ones" under "Multiblocks"). The anchor and its part must both set `hasItem: false` (a structure is built, never held), and `cutout`/`translucent`/`fluid` are rejected, since both halves are ordinary opaque solids to everything but the mesher. An optional `boxes` (one `{min, max}` or an array, in volume cell space, authored facing north) gives the structure a shape that does not fill its cells: see "Multiblocks". Both default `occludes` and `light.passes` to **true** (a structure that fills its cells really does cover its neighbors; every shipped one is shaped and sets `occludes` and `castsAO` **false**), and its quads carry no cullface and are lit from the anchor's own cell, so light has to reach that cell or the whole thing renders black. The model is authored in 16 model units a cell (0..32 for a 2x2x2) with the opening on **north**, no `cullface` on any face and no face covering a whole cell plane — see `### Multiblocks` below |
| `kiln` | none | marks a multiblock anchor as a kiln, which is what gives it `KilnManager`'s fuel, ignition, crucible slot and integrity sweep, and tunes it: `{"fuelCap": n, "meltSpeed": s, "canAlloy": b, "vesselMl": n, "fuels": "<tag>", "bakeCap": n}`, every field optional (`{}` is the plain kiln). `fuelCap` 1..64 (default 4) is how many fuel units the hearth holds, `meltSpeed` above 0 and at most 8 (default 1) divides the melt interval (`KilnProfile.MeltSeconds` = `BaseMeltSeconds / meltSpeed`), `canAlloy` with `vesselMl` (both or neither) makes it a smeltery, its own vessel of that many ml that takes any metal and alloys it, `fuels` names the item tag its hearth burns (default any fuel), `bakeCap` 0..64 the units its bake chamber holds (default 0, none), `bakeSpeed` how many times as fast it bakes (default 1), `reheatCap` 0..64 the cold metal pieces it heats at a time (default 0, none; see "Hot metal") and a smeltery's `carburize` object how it makes steel blooms (`CarburizeProfile`; see "Recipes, cast molds and metalworks"). Compiled into `BlockType.Kiln` (a `KilnProfile`, null on a non-kiln) together with the `KilnLayout` of the anchor's `multiblock.size` (`KilnLayout.ForSize`: 2 is the mud brick kiln's model, 3 the alloy furnace's), so a kiln's model must follow the layout of its size and a size with no kiln layout is refused; an out-of-range value throws naming the file. Only legal on the `multiblock` renderer |
| `faucet` | false | marks the block a smeltery's faucet: set against an alloy furnace, a right-click pours its picked metal into the cast mold under it (`BlockType.IsFaucet`, see "The alloy furnace") |
| `bloomery` | none | marks a multiblock anchor as a bloomery (see "The bloomery and the anvil"): `{"oreCap", "fuelCap", "ore", "bloom", "slag"}` (plus an optional `fuels` tag and a `reheatCap`, as on a kiln), caps 1..64 (default 4), the three names required and resolved at load (`BloomeryProfile`, `BlockType.Bloomery`). Only on the `multiblock` renderer, never with `kiln` |
| `cokeOven` | none | marks a multiblock anchor as a coke oven (see "The coke oven"): `{"loadCap", "fuelCap", "kindleSeconds", "liquid", "tankMl"}`, all required, caps 1..64 (`CokeOvenProfile`, `BlockType.CokeOven`). Only on the `multiblock` renderer, never with `kiln` or `bloomery`, and only in the 2x4x2 volume `CokeOvenLayout` describes |
| `workstation` | none | marks a plain model block as a work station (anvil, fleshing beam, leather table, potter's table): `{"tool", "recipes", "surface", "stack", "pool", "doneSfx"}`, the `recipes/` folder required, `doneSfx` the sound group of the hit that finishes a work (the anvil's `forge_done`, the fleshing beam's and leather table's `leather_done`; unset, the block's place group), `tool` the item tag of its tool or left out for an empty hand, `surface` 0..1 (default 1), `stack` 1..64, `pool` (default false) its stack a pool of one material that lists every recipe and takes its results back at cost (`WorkStationProfile`, `BlockType.WorkStation`; see "Work stations"). Only on a plain model block |
| `spellBuilder` | false | the block is a spell table: a right-click with a staff in hand opens the circle screen (`BlockType.SpellBuilder`, `BlockInteractions.TryOpenSpellTable`, after the other stations and before the staff cast; a block in hand opens it too, only a crouched click places against it). No block entity, no state; legal on any block. `spell_table` |
| `arcanaWork` | none | the block is an arcana work (see "The arcana works" in `arcana.md`): `{"kind": "alembic" \| "orb_table", "tier": 1}` (`ArcanaWorkParser`, `BlockType.ArcanaWork`, `ArcanaWorkProfile.Of`, which also answers for an alembic's glass half). Needs a `model`; an alembic needs an `upperHalf` (its glass). `tier` 1..2 (default 1) caps the gas tier it makes or the orbs it fills. `alembic`, `orb_table` |
| `handStation` | none | `"grind"`, `"spin"` or `"weave"`: the block is a station a right-click or a shaft's end turns (`BlockSchemaParser.ParseHandStation`, `BlockType.HandStation`, run by `QuernManager`): the quern, the spinning wheel, the loom, each working its own recipe folder (see "Spinning and weaving" in `recipes-and-metalworks.md`). `grind` goes with the quern renderer and only with it, the others with a plain model |
| `waystone` | false | the block is a waystone (`BlockType.Waystone`): a right-click discovers it and a discovered one teleports to the others. Its name, first discoverer and lost flag live in `WaystoneManager` (see "Waystones"), so the block keeps no state; legal on any block. With an `upperHalf` (the shipped ones) the upper half carries no flag: a click on it opens the waystone below, and the waystone stands only while both halves do. `waystone_surface`, `_underground`, `_hell`, `_sky`, `_volcano`, `_pyramid` |
| `waystoneName` | null | the pattern a waystone's generated name follows, `{name}` (exactly once) standing for the random part (`BlockType.WaystoneName`, `WaystoneNames.Generate(Random, string?)`, cut to `MaxLength`); only with `waystone`. `waystone_pyramid` ("Tomb of {name}") |
| `pane` | glass pane | only legal with `renderer: "pane"`: the post and arm dimensions in pixels, `{"post": p, "arm": a, "rails": [[bottom, top], ...]}` (`PaneProfile`): a full-height post `p` (1..16) wide, arms `a` (1..`p`, default `p`) wide filling each `rails` height band (ascending, apart, inside 0..16, default `[[0, 16]]`), `"plainRuns": true` for no post in a straight run (the walls). Omitted is the glass pane's 2 px post and arms over the full height, drawn byte-identically to before. Panes join only panes of the same dimensions (interned, so equal dimensions are one `PaneProfile`) and solid full cubes, so a fence never reaches into a glass pane. `oak_fence` is `{"post": 4, "arm": 2, "rails": [[6, 9], [12, 15]]}` |
| `wood` | none | required on, and only legal with, `renderer: "tree_wood"`: how hardness and loot follow the thickness stored in each cell's `WoodState` (code 0 = 1 px across .. 15 = full cube) |
| `wood.tipHardness` | 0.25 | the share of `hardness` the thinnest (1 px) wood keeps, 0..1, rising linearly to the full `hardness` at a full cube (`BlockType.TipHardness`, read by `Mining.HardnessOf`). Player-placed tree wood is a full detached cube and therefore as hard as a trunk |
| `wood.handMaxThickness` | none | the highest thickness code (0..15) at which the block ignores `requiresTool`/`tools` and mines bare-handed (`BlockType.HandMaxThickness`, read by `Mining.CanMine`/`HitDamage` with the cell's state byte; callers with no state assume a full cube). The logs set 6, the same cells that drop sticks, so a baby tree or thin branch is punchable and its whole limb falls and drops only sticks |
| `wood.stump` | none | `tree_wood` only: the stump block (one with `stump: true`) a natural trunk of this wood leaves at its root when its lowest log is broken (`BlockType.StumpId`, resolved by `BlockLinkResolver`; see `### Trees`) |
| `wood.tapHole` | none | `tree_wood` only: the wood shows tap holes a sap extractor drains: `{"tile", "liquid", "minThickness", "chance", "capacityMl", "refillSeconds"}` (`TapHoleParser` -> `BlockType.TapHole`); a trunk cell at least `minThickness` thick carries one on a hashed side when the hash passes `chance` (`TapHoles`), `liquid` names a molten material, and the mesher swaps that face's bark for `tile`. See "Rubber trees and tapping" in `trees.md` |
| `wood.split` | none | `tree_wood` only: the loot table (`loot/log_split.json`: sixteen planks) a log of this wood splits into when an axe splits it on a stump (`BlockType.SplitLoot`, `StumpInteraction`); without it the log only wobbles |
| `wood.splitHits` | 4 | `tree_wood` only: axe blows that split a log of this wood on a stump (`BlockType.SplitHits`, `StumpConfig.DefaultSplitHits`) |
| `stumpLog` | none | `{"split": loot table, "hits": n}`: lets a block that is not tree wood (a hollow log) stand on a stump like a log, split by an axe into that table in `hits` blows (`BlockType.StandsOnStump`; the model block is drawn upright, its Z axis up) |
| `splitFace` | none | the tile the cut face of a log split on a stump wears (`BlockType.SplitFaceTile`, resolved by `ModelBakeSteps.ResolveSplitFaces`, drawn by `SplitLogHalf`): its species' hollow-log inner wood (`hollow_<species>_log_inner`; the logs without a hollow log use palette swaps of oak's, and the logs wearing oak's bark use oak's). Required on every block with `wood.split` or `stumpLog`, refused on any other |
| `stump` | false | the block is a tree stump (`BlockType.IsStump`): what a felled trunk leaves at its root, named by a log's `wood.stump`; `hasItem: false`, loot drops its log |
| `wood.loot` | always drop self | thickness bands `[{"minThickness": n, "loot": l}, ...]`, strictly ascending by `minThickness` (0..15) and starting at exactly 0, so every thickness has loot; `loot` is `self` (drop the block, the default), `none` or a loot table name. The band with the largest `minThickness` at or below the cell's thickness is rolled (`WoodLootBand.Select`, through `LootContext.State` on every destruction path): `oak_log` gives the `wood` table (a stick one time in twelve) under 8 px and itself from there, `cactus` always itself |
| `wood.shellLoot` | the thickness band | `tree_wood` only: a loot table name a girth shell of a wide trunk (`WoodState.IsShell`) rolls in place of its thickness band (`BlockType.ShellLoot`, `DropManager.RollLoot`, so mining, blasts and a felled tree's landing all use it). `baobab_log` names `baobab_shell` (a log one time in four), so a five-wide trunk yields about a hundred logs rather than one per cell |
| `stackMax` | 0 | units that stack in one cell (pebble piles 3, branch piles 4, snow layers 16): the count lives in the chunk state byte, 0 = untouched worldgen (the generator's own default), 1..`stackMax` an explicit stack. 2..16. A `pebbles` pile over 3 (`PebbleGenerator.PackedMax`) keeps its whole count in the byte, so it may not have a `pileSecondary`, and lays its stones smaller to fit |
| `stackSolidAt` | 0 | stack count at which a stack block turns solid, for a block whose partial stacks are walked through (layered snow at 16). Only legal from 1..`stackMax` on a `solid: false` stack block |
| `hasItem` | true | enters the blocks pool and can be hotbarred; false for pebbles, branch piles, layered snow and the kiln's anchor and part (fluids force it off). Every `tree_wood` log and every leaf block keeps its item: placing one writes a detached full cube (`WoodState.Detached`) or a persistent leaf (`LeafState`), which never fells with a tree or decays |
| `needsSupport` | false | pops, rolling its loot, when the block holding it up is emptied (the block below, or behind it with `support: "attached"`; `BlockSupport`), and is only placed against a solid holder; also makes the block replaceable, so a flow washes it away. Mining, blasts, felling and leaf decay pop it; a toppling falls block does not yet |
| `supportBlock` | none | exclusive named block allowed immediately below a floor-supported `needsSupport` block; no ordinary solid-holder fallback when set. The cactus flower names `small_cactus`, and the Dynamic tall fern top names its lower half; both holders are non-solid crosses. The post-load link resolver rejects missing, item and self targets, plus wall/above/full-face/lantern/stack consumers. Mining or blasting the holder pops its dependent; a flow or bucket replacing the tall fern base also clears its loaded top through save-aware edit writers. This two-cell plant does not impose a generic named-chain bound. |
| `breaksHolder` | false | with `supportBlock`: mining this block also breaks the named holder right below it through `BlockEditor.RemoveBlock`, so the holder rolls its own loot and runs every edit hook (the tall fern's top takes its base down; the cactus flower does not set it, so picking the flower leaves the cactus). The link resolver rejects it without `supportBlock` |
| `flowResistant` | false | a `needsSupport` block a flow may not wash away: the fluid tick treats the cell as a wall. Cave formations are rock; `small_cactus` also uses this because a washed-away non-solid cactus would leave its named-holder flower above unsupported. Only legal with `needsSupport` |
| `douses` | optional bool: water puts the block's flame out (`BlockType.Douses`): `BlockPlacer.PlaceBlockAtFace` never sets it into a fluid cell, and held in a hand under water it gives no light (`AmbientEffects.AddHeldLight`); the torch and the wall torch. A placed one is still washed away by a flow like any fragile block |
| `cutBySwings` | optional bool: a blade's swing breaks the block (`BlockType.CutBySwings`): every slice or sword swing breaks each such block in its arc and reach (`Combat.SwingCells`) that the eye has a clear line to (`BlockRaycaster.ClearLineToCell`: a sight-blocking block on the way stops it, but never the cell it sits in), through `World.BreakBlockFor` (`LeftClickAction.CutSwingBlocks`, the authoritative world only, so loot, hatching, support pops and the network follow the ordinary break). The spider egg sac (which hatches), the cobweb and the **breakables**: the `clay_pot` and the rarer `clay_urn` (solid by their hitboxes, `blocksSight: false` so a row goes in one sweep, a pinch of loot from `loot/clay_pot.json`, the urn two of those and a chance of more), which stand in hoards on cave floors (see "Cave dressing" in `biomes.md`). **No plant has it**: a dagger, knife or sword swings past grass, flowers, ferns, vines and crops, which still break by hand (and the ground cover under a scythe). `visual-examples/breakables.json` films one dagger slice through pots and plants |
| `climbable` | false | a player body overlapping the block's strand climbs it instead of falling (`BlockType.IsClimbable`, a rope: see "Climbing" in `player-systems.md`); only on a non-solid, non-fluid block (`BlockFieldRules.ParseClimbable`) |
| `hangsFromItself` | false | a `support: "above"` block is also held by its own kind above it, so it chains downward (a rope): `BlockSupport.CanHold` admits it, and a placement of the block aimed at one of its kind lands under the chain's lowest cell (`BlockSupport.TryChainEnd`, at most `MaxChainCells` down), on a server exactly as on the client since both run `BlockPlacer.PlaceBlockAtFace`; only with `support: "above"` |
| `supportKin` | none | a family name: a `needsSupport` block is also held by any block of the same family in its support cell (`BlockSupport.CanHold`), so a chain of different parts stands, a stalactite's tip under its middle under its base (`stalactite`, `stalagmite`); popping follows the support offset as for every fragile block; only with `needsSupport` |
| `support` | `"below"` | which neighbor holds a `needsSupport` block up: `below`, `above` (the cell over it: a hanging lantern, so it is placed against a block's underside, or wherever a solid block stands over the target cell; `BlockType.SupportAbove`; any non-air holder holds it, so a generated `hell_vine` hangs cell under cell, and emptying any cell pops everything hanging below it, by mining, a blast or leaf decay) or `attached` (the cell behind its front, opposite the `facing` in its state byte: a wall torch). Only with `needsSupport`; `attached` also needs `facing`. An `attached` block with an item of its own (`garden_curtain`) is placed against a block's side only, facing out of it (`Placement.TryMount`) |
| `facing` | none | `"any"`: the state byte is the face the block stands out of (`FaceMount`), its model and `hitbox` authored standing on a floor. `"horizontal"`: the state byte's low two bits are a facing (north -Z 0, south +Z 1, west -X 2, east +X 3); the model (no full-face quads) and `hitbox` are authored facing north and pre-turned to all four (`BlockType.RotatedModels`/`RotatedHitboxes`, `HorizontalFacing`). Only on the `model` renderer, never with `fluid`, `falls` or `stackMax` |
| `supportFullFace` | false | a `needsSupport` block that only a full block face holds (`BlockSupport.CanHold`, `BlockType.HoldsFullFace`): a solid block whose model fills its cell (`BlockType.FullCubeById`), or tree wood at full thickness, so a placement against a branch, a waystone, stairs or a slab is refused and spends nothing. Only with `needsSupport`. `torch`, `wall_torch` |
| `facingFromLook` | false | a placement faces the block along the placing player's horizontal look (`Placement.LookFacing`: the dominant horizontal axis of `PlayerContext.ViewDirection`, so a server replays a `Place` intent by that player's own aim), whatever face was hit: stairs placed looking north climb north. Only with `facing`, never with `support: "attached"` |
| `facesViewer` | false | with `facingFromLook`, the placement faces the block back at the placing player (the look facing turned a half turn, `Placement.TryMount`): a chest's latch faces whoever placed it. Only with `facingFromLook`. The chests |
| `axisFromFace` | false | a log's placement picks its axis from the clicked face (`Placement.LogState`, the player's facing never matters): a floor or ceiling stands it upright, a wall lays it along that wall's normal. On `tree_wood` it writes a detached state whose thickness code names the axis (`WoodState.LyingX` 14, `LyingZ` 13, still `IsFullCube`; upright is the usual `Detached`) and the mesher draws `BlockType.LyingModels` (the end tile across the axis, the bark's grain along it, full-face quads so AO stays) in place of the cube; on a `facing: "horizontal"` block authored along Z (a hollow log) it writes the facing, or `Placement.UprightHollow` (bit 2) for upright, and `RotatedModels`/`RotatedHitboxes` hold eight shapes (`HorizontalFacing.WithUpright`). On a block with exactly three `stages` it writes the stage: 0 upright, 1 along Z, 2 along X (`windcedar_beam`, whose models are the column and its two lying twins `block/cube_column_z`, `_x`). Only on `tree_wood`, a horizontal-facing block or a three-stage one. The ten logs (not the cactus) and the hollow logs |
| `stages` | none | a growth stage per state byte value: an array of 2..`StageFieldRules.MaxStages` models (paths or inline objects), drawn and popped by the cell's state (`BlockType.StageModels`, `ModelForState`), each baked like `model`. Only on a model-rendered block without `facing`, `stack`, `open` or `fluid`; a staged block never merges in the greedy mesher. The block owns its state byte as the stage. The crops (`wheat_crop`, `barley_crop`: 4), `farmland` (dry, wet), `cotton_plant` (ripe, picked), `cotton_crop` (three growing, ripe, picked) |
| `stageNames` | none | what the look-at label calls the block in each of its `stages`, one name per stage (`BlockType.DisplayNameFor`, `StageFieldRules.ParseStageNames`): the cell's own state byte picks it, so it needs no save or wire of its own. Without it every stage reads `name`. `garden_withered_root` (Withered Root, Revived Root), `garden_petrified_key` (Petrified Key, Bare Key Pedestal) |
| `placedStage` | 0 | the stage a player's placement starts a staged block in (`Placement.PlacedStageOf`; an `upperHalf` partner reads its own): a singing flower's blossom and the crown flower are planted open, the leaf tile glowing, though worldgen writes them closed and whole. One of the later `stages`, never with `stageFromLook` (`StageFieldRules.ParsePlacedStage`) |
| `stageFromLook` | false | the first four `stages` are the block's quarter turns, clockwise from above, stage 0 to the world's +x, and a placement takes the one along the player's look (`Placement.LookStage`): what `facingFromLook` is to a `facing` block, for one whose state byte is already a stage. The root channels, spring and basin |
| `stageWork` | none | `{"tool": item tag}`, with an optional `"gives"` and `"sfx"`, only with `stages` (`StageFieldRules.ParseStageWork`, `StageWorkProfile`): either click with a tool of the tag (not spent; the left one goes out as a `Hammer` intent, `LeftClickAction`) moves the cell one stage on, past its last stage the block is gone, and each working hands over a `gives` (`Interaction/StageWorkInteraction`, after the harvest in the right-click chain). The soft cheese and the cheese wheel (a knife cuts a wedge); `CheeseTests` |
| `stageHitboxes` | none | a `hitbox` list per stage, only with `stages`, for a block whose shape changes as it is worked (`BlockType.StageHitboxes`, `BlockShape.BoxesAt`): the cheeses, wedge by wedge |
| `harvest` | none | `{"loot": table, "ripe": stage, "reset": stage}`, only with `stages` (`StageFieldRules.ParseHarvest`, `HarvestProfile`): a right-click on the block in its `ripe` stage (`Farming/CropHarvest`, in the right-click chain's station group, before the item in hand) drops `loot` at the cell and sets it to `reset`, the block staying; a scythe sweep does the same to each ripe cell in its reach instead of cutting it (`World.ReapFor`). Breaking a ripe cell rolls `loot` on top of its own (`DropManager.RollLoot`). A client predicts the stage; the server rolls the loot. `ripe` and `reset` are distinct stages. Crops: ripe 3, reset 0; wild cotton: ripe 0, reset 1 (picked), with `randomTick: ripen` to grow back; farmed cotton: ripe 3, reset 4 |
| `barrel` | none | `{"capacityMl": 1..10000, "stores": [{"item", "count": 1..255, "fill": tile, "explosive": {"radius", "damage"}, "fuse": seconds}], "inside": {"width", "floor", "brim"}}`: the block is a barrel (`BarrelParser`, `BarrelProfile`, `BlockType.Barrel`). `stores` is what it keeps while dry; with `fill` it is drawn as a surface of that tile rising to the brim, without it lies on the floor. One store may have an `explosive`, what a full one of it goes off as, and one a `fuse`, the seconds each of its items burns before that (its `fill` is the tile of the cord). `inside` (model units) is the eight-sided room its contents are drawn in. What it soaks is in `recipes/barrel/`, the same for every barrel. Only on a plain model block, and some block must be its filled form; see "Barrel" in `recipes-and-metalworks.md` |
| `filledFormOf` | none | the barrel this block's item is with something in it (`filled_barrel`): an instance item that carries the contents and is placed as that barrel, so the block never stands in the world. One for each barrel; left out of the creative list |
| `drying` | none | `{"capacity", "hangs": [{"size", "pegs": [[x, y, z, turn], ..]}], "crust": block}`: the block is a drying rack (`DryingParser`, `DryingProfile`, `BlockType.Drying`) that holds one kind of input at a time, as many as its `capacity` (1..16) bears of the recipe's `weight`, each becoming its result after its seconds in the open. What dries is in `recipes/dry/` (`DryingLoader`), the same for every rack that can bear one piece. `hangs` has one entry for each number of pieces that fills the rack (capacity over weight, rounded down), with so many pegs (1..16, model units, authored facing north, the turn in degrees, in the order they fill): a sprite hangs from its peg, a block stands on it; `size` 1 is a block's own. `crust` is what the crumbs of catalyst are made of. Only on a plain model block with a horizontal `facing`; see "Drying rack" in `recipes-and-metalworks.md` |
| `tillsTo` | none | the block a hoe (`use.action: "till"`) turns this one into (`Farming/Tilling`, `BlockType.TillsToId`): refused when the block above covers its top (`BlockShape.CoversCellBelow`); a plant above that a placement would replace (`replaceableByPlacement`, the tall grass) is broken first, and a hoe aimed at that plant works the soil under it. Never a fluid nor the block itself. `dirt`, `grass` -> `farmland` |
| `open` | none | makes the block openable: `{"model": m, "hitbox": h}`, both required (and an optional `"sfx"`, the group a block without a `hinge` plays as it flips on every side that sees it, `BlockType.OpenSfx`, `DoorSwings.Flipped`), authored facing north like the closed model and hitbox. Right-click (`BlockInteractions.TryToggleOpenable`, in the right-click chain after the stations) flips `DoorState.OpenBit` in the state byte whatever is in hand, and the block is then drawn with `m` and hit (and, with `collidesByHitbox`, collided) with `h`; `RotatedModels`/`RotatedHitboxes` hold the four closed facings then the four open ones. Only with `facing`. `oak_trapdoor` |
| `sideHalf` | none | makes this block the main half of a block two cells wide (`TallBlock`, a workbench): the named block goes into the cell to the placing player's right (`TallBlock.SideOffset` of the shared facing, so `facing: horizontal` and `facingFromLook` on both), or, when only the left cell is free, this half moves one cell left so the side half takes the aimed cell; with neither free nothing is placed or spent. Breaking either takes both down and drops this block once (`TallBlock.LowerOf`), and so does a blast or a support pop that reaches either half (`TallBlock.TryClearPartner` clears the other, even one outside the sphere); a side half found alone (split by a save from before that) drops nothing (`TallBlock.DropsWhenBroken`); a held or dropped copy shows both halves side by side (`BlockCubeCache.WholeModel`) at twice a block's size. The side half needs `hasItem: false`, both face horizontally and neither opens, falls, needs support or stacks (`BlockLinkResolver.ResolveSideHalf`). The two halves are aimed at, outlined, cracked and popped as one object (`WholeBlock.BoxesAt` gives a half's boxes followed by the other half's where they stand, `BlockPopGeometry` pops both cells' geometry about their shared middle; the same holds for an `upperHalf` pair). `workbench` -> `workbench_side`, `sarcophagus` -> `sarcophagus_foot` |
| `sideHalfBehind` | false | with `sideHalf`: the side half lies behind the main half instead of beside it (`TallBlock.SideOffset(facing, behind)`, `BlockType.SideHalfBehind` on both halves), which makes a block two cells long. With `facesViewer` the main half's front faces the placing player, so the block lies lengthwise away from them; with no room behind, the main half moves one cell toward the player and the side half takes the aimed cell. Refused without `sideHalf`. `sarcophagus` (the head half; `sarcophagus_foot` carries on with the same cross-section, and its top tile `sarcophagus_foot_top` is the second half of one 32 x 64 lid painting) |
| `upgrades` | none | the upgrades a crafting station can carry, up to six rows `{ "name", "item", "tag", "label", "model", "sideModel", "assembler" }` (`StationUpgradeParser`, `BlockType.Upgrades`): a right-click with the `item` (or a `tag` member) sets one, a recipe's `upgrade` names one, and each sets a state bit beside the facing (so only on a `facing: horizontal` block with no `open`, `axisFromFace`, stages or multiblock); `model` / `sideModel` are the main or side half's look while it is set, the plain half's elements followed by its own (`StationUpgradeModels`); `assembler` lets an assembler work its recipes with the tool in its chests. See "Workbench upgrades" in recipes-and-metalworks.md. `workbench`: `saw`, `jaw`, `wirecutter` |
| `upperHalf` | none | makes this block the lower half of a block two cells tall (`TallBlock`): the named block fills the cell above it. Placement writes both halves with one state byte and is refused, spending nothing, unless the upper cell is free too; breaking either half takes the other down through the hooks mining runs and drops this block once, as does a blast or a support pop that clears either half (`TallBlock.TryClearPartner`; an upper half found alone drops nothing, `TallBlock.DropsWhenBroken`); an openable pair opens and shuts together. The upper half needs `hasItem: false` (it is picked as this block, `BlockType.PickId`; the lower half may have no item either, a worldgen-only pair such as a waystone), the same `facing` and `open` as this block, and neither half may be a fluid, fall, need support or stack. A structure template must stand a pair whole (`StructureLoader`). `oak_door` -> `oak_door_upper`, `waystone_<realm>` -> `waystone_<realm>_upper` |
| `wallBlock` | none | the block a placement against a block's side becomes, facing the hit normal (leaning away from the wall); on top the block places as itself, under a ceiling it is refused (`Placement.TryMount`). The wall block needs `facing` and `support: "attached"`, and is picked as this block (`BlockType.PickId`). The floor block may have a facing only with `facingFromLook`. `torch` -> `wall_torch`, `sign` -> `wall_sign` |
| `hangsOrStands` | false | the block hangs under a ceiling or stands on a floor, whichever it is placed against (`BlockType.HangsOrStands`), the state's low bit saying which (0 hangs, 1 stands) and `BlockSupport` holding it by that side. Needs `support: "above"`; implied by `lantern`. Two `stages` draw the two shapes (`paper_lantern`) |
| `litBlock` | none | only on a `lantern` with an item, which must name one: the block it is while it stands with fuel in it (`BlockType.LitId`), another `lantern` that emits light, has `hasItem: false` and is picked and dropped as this one. `lantern` -> `burning_lantern` |
| `pickAs` | none | the block a middle-click picks instead of this one (`BlockType.PickId`, through the same `ItemBlockId` a `wallBlock` and an `upperHalf` set): a worldgen-only block picked as its plain counterpart. Requires `hasItem: false` on this block and names another registered block that has an item; a block that is already some block's `wallBlock` or an `upperHalf` may not set it (`BlockLoader.ResolvePickAs` refuses each case naming the file). A misspelled field name is ignored silently, like every unknown field. `hollow_oak_log` -> `oak_log` |
| `nectar` | false | a flower in bloom (`BlockType.Nectar`): nectar feeders visit it, so a hummingbird hovers at it (`NectarVisit`) |
| `worms` | false | earth that worms live in (`BlockType.Worms`): mining it now and then turns up an earthworm (`Earthworm`, `WildlifeConfig.EarthwormChance`) |
| `replaceableByPlacement` | false | a block placement aimed at this block fills the block's own cell and discards it, instead of filling the cell across the hit face, so a block placed against a partial snow drift rests on the ground instead of hovering a layer above it. Only fires while the cell is not solid, so a full snow stack stays an ordinary block, and the displaced block drops nothing. Independent of `needsSupport`, which is what a flow or a bucket may overwrite. Illegal on an always-solid block, which could never honor it |
| `farTop` | none | a tile name: from far off this plant hides its ground (`BlockType.FarTop`, a `MapCellKind.Cover` like snow), so the far LOD turns the block under it into the plant with this tile on top (its sides stay the ground's) and the map paints the tile's mean color. For plants that grow in dense stands (`field_wheat`, `goldenrod`); refused on a solid block or a fluid. Without it a plant is not drawn there |
| `falls` | false | gravity-affected (sand, gravel): topples into a `FallingBlock` entity when the cell below stops being solid, sinks through water, slides off lone supports; never combines with `fluid`/`needsSupport` |
| `fluid` | false | the block is a flowing fluid (water, lava): forces `solid`, `castsAO`, `hasItem`, `needsSupport` off, `occludes` off and `light.passes` on, and drops nothing whatever the file says |
| `flow` | water behavior | per-fluid tuning, only legal with `fluid: true`: `tickDivisor` (ticks between updates, lava `4` = one quarter water speed (half its previous speed)), `range` (sideways spread 1..7, lava `3`), `infinite` (adjacent sources birth new ones, lava `false`), and the `hardensTo` + `hardensTouching` pair (lava hardens to `cobblestone` on touching `block/water`; oil to `charred_stone` on touching `block/lava`, which stays lava), `swimSpeed` (the walk and swim factor inside it, 1 for water, lava `0.3`, oil `0.45`), `still` (the simulation never touches it: it stays as laid, and no bucket or pipe takes it; excludes `tickDivisor`, `range` and the hardening pair), `frays` (a `still` fluid's falling cells hold in their level bits how far the fall has thinned into spray, 0..7; see "Fraying falls" in `rendering.md`), `restores` (a `petrified` item lying in it turns back, see "Restoring water" in `layers-and-structures.md`), `wets` (counts as water for everything that asks: drowning's bubbles, dousing fire, fishing, perches, pipes; defaults to a fluid that does not glow, oil sets `false`) `sounds` (`{ "scoop", "enter", "exit" }`, each optional: the groups of a bucket scooping it, a body falling in and one coming out, for a fluid that is not water; unset, the bucket's own scoop and a silent surface; `FluidSounds`; oil's are `oil_*`) and `eyeFog` (`[r, g, b]` 0..255: the fog an eye inside it sees, a murk in place of the water look; lava, oil) and `waves` (the waves on the shores of a larger still body, the first eight fields required: `every` seconds, rising `from` 1..6 blocks out, `approach` seconds to the edge, spilling `reach` 0..2 blocks over level land, `wash` seconds up and back, `height` 0..0.25, `foam` 0..1, `climb` 0..2 blocks up a wall; optional `room` `[none, whole]` (how roomy a body needs to be), `thickness` 0..0.25 blocks of what it spills and `mark`, what it leaves on the ground: `dry`, `edge`, `darken`, `richness`, `sheen`, `film`, `glow`, `glowShare`; see "Shore waves" and "Shore waves of the other fluids" in `rendering.md`) |
| `flammable` | by rule | how the block burns (`FlammableDefinition`, resolved by `BurnRules` into `BlockType.Burn`, a `BurnProfile`; see "Block fires"). `true`: kindling with the soft defaults (`FireConfig.KindlingCatch`, `KindlingBurnSeconds`), what leaves, plants, cobweb, bedrolls and pelts write; `false`: never burns; `[catch, burn]`: the chance 0..1 a spreading fire lights it and its burn seconds; or an object `{ "catch", "burn", "ash" (chance 0..1 of one `item/ash`), "kindling" (a spell's or burning body's fire takes it), "spills" (it drops its whole loot instead of ash) }`, each optional. **Left out, a block whose `sfx` is `hit_wood` burns as wood** (`WoodCatch`, `WoodBurnSeconds`, always ash, no kindling): logs, planks and everything built of them, fences, doors, beams, chests, crates and wooden machines, so a new wooden block needs no flag; the rule skips fluids, multiblock anchors and parts, unbreakable and site-locked blocks. A wooden block that must not burn writes `false` (cacti, torches, the charred log, the charcoal heap, the branch pile). Illegal as burning on a fluid and on a multiblock anchor or part |
| `unbreakable` | false | no gameplay path removes the block (`BlockType.IsUnbreakable`): mining whiffs with no crack progress (`Mining.CanMine`/`HitDamage`), creative swings but never breaks it, the server refuses its break (`BreakVerdict.Unbreakable`, before the creative shortcut), `BlockEditor.BreakBlockFor`/`RemoveBlock` return early, blasts skip it, `Chunk.RemoveBlockAt`/`ClearBlockAt` and placement (`Placement.CanOccupy`, so a falling cube's landing too) refuse it, and buckets (`FluidManager.SetCellImmediate`) and status or spell block actions (`StatusEffectBlockRule`) leave it. Only `Chunk.CollapseWriteAt`, through `TowerBlockWriter` (the battle tower's opened doors and depleted piles, and BT-8's collapse into a ruin through `TryReplace`, which also spills a replaced chest), writes over it; `Chunk.SetBlockRaw` stays raw. Refused with `fluid`, `falls`, `needsSupport`, `replaceableByPlacement`, `flammable`, `meltsTo`, the `tree_wood`/`multiblock`/`multiblock_part` renderers, `upperHalf` and `explosive` (`BlockFieldRules.ValidateUnbreakable`), and as a `multiblock.source`, since each would hand the cell to a raw-write path. The look-at label and outline still target it (the name in red, never mineable). `tower_bricks`, `tower_bricks_sandstone`, `tower_bricks_frost`, `tower_door`, `skeleton_pile`, `tower_altar`, `tower_forcefield` (translucent, the roof dome) |
| `contactDamage` | none | what a body touching the block takes (`ContactDamageDefinition` into `BlockType.Contact`, a `ContactProfile`): a whole number (0..100) is a cactus: that much to a **player** every `ContactDamage.TickSeconds` while the touch lasts. An object names `damage` and any of `seconds` (0.1..60 between two pricks), `whileMoving` (only a body moving inside the cell is pricked; the block must be `solid: false`), `hurtsMobs` (mobs too, except an entity with `thornProof`), `effect` (a status effect each prick applies, checked by `ValidateContactEffects`) and `effectSeconds` (its duration; default the effect's own). `ContactDamage.Touching` finds the worst block of each kind a body box touches, and one `ContactTicker` per body bills it: `LocalPlayer`, `ServerPlayer` and `Mob.UpdateHazards`, never a client. |
| `hotGround` | none | the damage a second the block burns off a player standing on it (above 0, up to 100; solid blocks only, `BlockType.HotGroundOf`): `magma_block`, `ember_crystal`. Heatproof boots soften it, see "Hot ground" in `player-systems.md` |
| `siteLocked` | false | unbreakable only while its structure stands (`BlockType.IsSiteLocked`): `ChunkManager.IsUnbreakableAt(id, x, y, z)` asks the world's `ChunkManager.SiteLock` for the cell (a desert pyramid's `PyramidManager.IsLocked`, true until its pharaoh dies), and while it holds, the removal every break ends in (`Chunk.RemoveBlockAt`, the server's and a creative break's too) and a blast refuse the cell; the look label reads red. A cell a player placed is never held (`ChunkManager.IsPlayerPlaced`). Only removal is gated: a pyramid's blocks are not flammable, freezable or meltable, so no status effect converts them. A two-cell block may be `siteLocked` (never `unbreakable`) when both halves are (`BlockLinkResolver.RequireSharedLock`), and a lock on either half's cell holds the whole (`IsUnbreakableAt` asks for the present partner's cell too), so a pair lying across a site's edge cannot be taken by its free half. Set on the pyramid's bricks, tiles, pillars, sarcophagi, seal, hatches, trap blocks and its waystone (both halves), on a Lost Garden's walls, floors, roots, emblems and puzzle pieces, and on the jungle shrines' stones, doors, bowls, traps and waystone (`SiteLocks` asks all three managers). It goes with `needsSupport` only next to `flowResistant` (`BlockFieldRules.ValidateUnbreakable`): every support pop leaves a cell `IsUnbreakableAt` holds, so a garden's clover stands until the conquest and falls with its ground after it; see "Desert pyramids", "Jungle shrines" and "Lost Gardens" in `layers-and-structures.md` |
| `withers` | false | the block is a Lost Garden gate's (`BlockType.Withers`): never merged by the greedy mesher, left out of the chunk mesh while it stands in `SwingingCells`, and a right-click on it asks `GardenManager.UseGate`. Set on the five `garden_gate_*` blocks |
| `movesInPlace` | false | the block can be seen moving in its cell (`BlockType.MovesInPlace`): never merged by the greedy mesher, left out of the chunk mesh while it stands in `SwingingCells`, when a pass of its own draws it. Set on the three `garden_channel_*` tiles and `garden_withered_root`, and implied by `bell` |
| `bell` | false | a right-click rings the block (`BlockType.IsBell`, `Interaction/BellInteraction`; see "The bronze bell"). The state byte is the last stroke (`BellState`), so nothing else may own it. `bronze_bell` |
| `fightSeal` | false | the block shuts a doorway only while a fight lasts (`BlockType.IsFightSeal`): never merged by the greedy mesher, left out of the chunk mesh while it stands in `SwingingCells`, and saved as air (`FightSealFilter`). Set on the nine `pyramid_slab_*` blocks (`near`, `middle` and `far` columns, three rows each; no item, no loot), one winged scarab cut over them and mirrored so it reads from both sides |
| `sitePlaceable` | false | the block may be placed even where an unconquered structure refuses building (`BlockType.SitePlaceable`, `GardenManager.RefusesPlacing`: a Lost Garden's rooms). Set on the torch and its wall torch |
| `coversSky` | false | legacy tower-brick marker retained in existing content and validation (`BlockType.CoversSkyById`); sky cover now follows `!light.passes` for every full opaque block, whether this marker is set or not. Only legal on a solid, opaque (not `cutout` or `translucent`), `model`-renderer block that is not a fluid and does not set `light.passes: true` (`BlockFieldRules.ValidateCoversSky`). `tower_bricks`, `tower_bricks_sandstone`, `tower_bricks_frost` |
| `freezesTo` | none | the solid block a fluid **source** freezes into under `blocks.freeze` and a spell's `freeze` impact (`BlockType.FreezesToById`; water -> `ice`, lava -> `cobblestone`). Only legal on a fluid, and the target must be a registered non-fluid block |
| `meltsTo` | none | the fluid a block thaws into, as a source, under `blocks.thaw` (`BlockType.MeltsToById`; ice -> `water`). Only legal on a non-fluid, and the target must be a fluid other than the block itself |
| `shatters` | false | a shattering spell (an echo pulse, a phasing spell) breaks the block to air with no drop, through `StatusEffectBlockAction.Shatter` and `StatusEffectBlockWriter`, only where the world generated it (never a cell in `ChunkManager.IsPlayerPlaced`; `BlockType.ShattersById`). Refused on a fluid, a multiblock and an unbreakable block (`BlockFieldRules`). `glass`, `glass_pane`, `ice` |
| `submergedIn` | none | the fluid a plant stands inside (`BlockType.SubmergedInId`/`SubmergedInById`; kelp and seagrass -> `water`). The cell then **holds** that fluid (`BlockType.HoldsFluid`: a fluid or a submerged plant) without being one (`IsFluid` stays false, the state byte stays the plant's): the fluid surface queries (`ChunkFluidQueries`, so the swim and eye probes, the bubbles and the caustic surface), the fluid mesher (`FluidEmitter`, `WaterSurfaceCodes`: no water face is drawn against it and corners treat it as a full cell), the submerged flag of the faces beside it and the fish (`AquaticAnimal`, `FlightSteering`) read it as a source, and `Chunk.ClearCell` (every `RemoveBlockAt`/`ClearBlockAt`) leaves a source of the fluid instead of air, reporting it to the write hook. The fluid simulation still asks `IsFluid`, so give the plant `needsSupport` with `flowResistant` (never washed away, the stalk above a broken cell pops) and no item (`hasItem: false`: nothing places it into air). Only legal on a non-fluid, non-solid block, and the target must be a fluid |
| `randomTick` | none | what a random tick does to a cell of the block (`RandomTickManager`, see "Random ticks" in `architecture-and-worldgen.md`): `{"behavior": "grassSpread" \| "soak" \| "growDown" \| "farmland" \| "ripen" \| "melt" \| "growCrust", "target": block, "becomes": block}`. `grassSpread` (grass), `soak` (dirt) and `farmland` need both links (the `target` of `soak` and `farmland` must be a fluid, and `farmland` needs exactly two `stages`, dry then wet), `growDown` (the vines) neither and only fits a `support: "above"` block, `ripen` (cotton) neither and needs a `harvest`, `melt` (snow, ice: heat takes a layer, or melts a `meltsTo` block to air) neither and needs `stackMax` layers or a `meltsTo`; `growCrust` (the salt flat) a `becomes` alone, the crust it grows in the cell above; `becomes` is never a fluid nor the block itself |
| `explosive` | none | what the block goes off as: `{ "radius": blocks (above 0, at most `ExplosionConfig.MaxRadius`), "damage": at the center, "fuse": seconds }` (`ExplosiveParser` into `BlockType.Explosive`). Fire, a fire starter, a spell's `prime` and any blast set it off while it is dry; breaking it does not. No block has one; a barrel explodes by its `stores`. See "Explosions" in `architecture-and-worldgen.md` |
| `loot` | the table sharing this block's name, else drop self | loot table name; `"none"` drops nothing |
| `footprintVisibility` / `footprintPersistence` | 0.1 / 3 s | how clearly a footprint left on the block shows (0..1) and how many seconds it lasts, defaults `FootprintConfig`: hard blocks take a faint short one, soft ground (dirt, grass, mud, ash, gravel) 0.3 / 15 s, sand and snow 0.6 / 60 s (`FootprintSystem`, `BlockType.FootprintOf`) |
| `stepSfx` | from `sfx` | sound group of the subtle footstep an entity makes walking on top of the block. Unset it follows the hit group (`BlockSounds.StepGroupFor`, `BlockType.StepSfxOf`): `step_stone`, `step_wood`, `step_glass`, `step_leaves`, `step_grass`, `step_gravel`, `step_snow` or `step_sand`; bare earth and mud share grass's hit group, so those blocks name `step_dirt` themselves. The player plays it at every footfall of the gait, a walking mob once per `AudioConfig.MobStrideBlocks` of ground, heard within `MobFootstepRangeBlocks` (`Footsteps`, `FootstepSfx`); an unknown group warns and is silent |
| `sfx` | `hit_default` | sound group played while the block is mined, e.g. `hit_rock` (the stone blocks) `hit_wood` (the logs and cactus), `hit_grass` (grass, dirt, mud, ash), `hit_gravel`, `hit_snow`, `hit_sand`, `hit_metal` (ingot blocks, metal chests, the boiler, pipes; `hit_anvil` rings for the anvil), `hit_glass` (glass, ice, crystal, lamps) or `hit_plant` (leaves, flowers, crops, vines, webs). A group is every `<group>.wav` / `<group>_N.wav` directly under `assets/sfx`, and one variant is picked at random per hit (`SfxManager`). An unknown group warns yellow and uses the default |
| `placeSfx` / `breakSfx` | from `sfx` | sound groups played where the block is set down (by a player, an item's use, or a falling block landing) and where it breaks. Unset, each follows the block's material, which its hit group names (`Audio/BlockSounds`: `hit_rock` stone, `hit_wood` wood, `hit_metal`/`hit_anvil` metal, `hit_glass` glass, `hit_plant` plant, any other soft), giving `place_<material>` and `break_<material>`; so a new block only names its `sfx`. Set one only for a block whose place or break is its own sound (the slime block squelches). An unknown group warns and uses the material's (`BlockLoader.ResolveEditSfx`, `BlockType.PlaceSfxOf`/`BreakSfxOf`) |
| `landSfx` | from `sfx` | sound group of a body (a player or a mob) landing on the block from a height. Unset it follows the block's material: `land_stone` (stone, glass), `land_wood`, `land_metal`, else `land_soft` (`BlockSounds.LandGroupFor`, `BlockType.LandSfxOf`). A fall under `AudioConfig.LandMinDropBlocks` (a hop) is silent and the volume grows with the fall to full at `LandFullDropBlocks` (`Audio/LandingSfx`); a mob with a landing sound of its own does not play it (`Mob.LandsAudibly`: the slime). The slime block names `slime_land` |
| `insertSfx` | from `sfx` | sound group the block plays as an item when it is put into a station (see the item field `insertSfx`). Unset it follows the material: `insert_wood` (wood), `insert_stone` (stone, metal, glass), else `insert_soft` (`BlockSounds.InsertGroupFor`) |
| `hitbox` | full cube | selection boxes in cell-local 0..1 space: one `{"min": [x,y,z], "max": [x,y,z]}` object or an array of them; the outline draws all, the raycast only targets through one, and the face highlight lights every coplanar face connected to the hit one (`HitboxFaceRegion`; a mold's rim top lights as a whole) |
| `floods` | none | `{ "fluid": f, "states": n }`: the fluid `f` stands in and flows through this block's cell as through air (the water wheel's cells). The loader makes a flooded twin `<name>_flooded` (`FloodedTwinExpander`: no item, picked as the block, no loot of its own), whose state is `own + n * fluid state` (`FluidState`, nine levels, so `n` is at most 28), while the block itself is the dry cell and keeps its own state. `FloodedBlocks` is the one reader: `See` turns a cell into the plain fluid or air it is to a fluid (the simulation, its wake and frontier scans, the surface queries, the chunk's padded snapshot, so water meshes across the cell as if nothing stood in it), `TryFill` floods or dries a cell, and `Chunk.ClearCell` leaves the water at its level. Another fluid meets a dry cell as a wall. Unlike `submergedIn` the block is solid and its cell can be dry, flowing or a source |
| `wheelRim` | none | the rim block of a big wheel, on its hub: needs `axisFromFace`, and the rim block `renderer: "wheel_rim"` with `floods` of the same fluid and 24 states. The hub's model reaches over all nine cells. See "The water wheel" in recipes-and-metalworks.md |
| `collidesByHitbox` | false | the body collides with the declared `hitbox` boxes instead of the full cell, the way tree wood collides with its drawn node and tubes (a 0.25 slab is stepped onto and stood on; `BodyCollision.BodyCollides` -> `TreeWoodShape.OverlapsShape`, which tests the registered hitboxes for every block that is not thin or beveled tree wood); requires `hitbox`, `solid: true`, no `stackMax`, not a fluid. Player body only: drops, slimes and falling blocks still see the full cell |
| `swimBreaks` | false | a floating pad (the lily pad): a swimmer whose feet are well under it passes through it and breaks it unless it is surfacing gently, a body above stands on it; requires `collidesByHitbox` (`BlockType.SwimBreaks`; the rule is in `player-systems.md`, "Lily pads") |

Two traps worth repeating: a **model that is not a full cube needs `light.passes: true`** (which
is its default) or its own cell stays dark and the interior quads render black; and a **cutout
block must not occlude**, which the registry enforces rather than trusting the file.

A new low, thin or multi-box block (a stump, a slab) has more traps than the schema shows (the mining pop, the
selection ray, AO): follow the `partial-block` skill.

Partial-block textures are **cropped, never stretched**: the chunk mesher samples `FaceTiles`
crops (`ChunkFaceTables.TiledUv`/`CropUv`). The mining and placement pop needs no work for a new
block or renderer: it is the cell's own chunk geometry (`BlockPopGeometry`, see "Placement pop").
A side of a model with no full face takes the tile of the largest quad facing it (`ModelBaker`), so
the cube copies that stand for the block (break debris, drops, icons) show each side's own tile.

### Block families (`assets/data/block_families/<family>.json`)

A set of blocks that differ only by the rock they are made of is one file, not a file per rock and part
(`BlockFamilyDefinition`, `BlockFamilyExpander`). It holds a `template` (block fields every block shares), `parts`
(keyed by the part's name; each part's own block fields, its `model` the parent model and its `label` the words after the
rock's name), `textures` (the model variables the rock's tile fills), `hardnessShare`, `dropsItself` (mining a part gives the
part, not the rock's loot), `rocks` (one line each: `rock`, and
optionally `prefix`, the made names' start, default the rock's name and an underscore, `label`, the display name's
start, and `parts`, the parts this rock comes in, default all) and `embedded` (`tags` and `blocks` that are no rock but sit in one, read by the family's user). For each rock and
part the expander builds a block named prefix + part key: the template, then the part, then from the rock's own file its
`textures.all` tile (else its first texture), `sfx`, `requiresTool`, `tools`, `material`, `emissive`, its hardness times
the share and its `loot`; a rock with no `loot` field gives the table named like it, else a table made at load that drops
the rock (`family/<rock>`). The made blocks take ids after the block files and load like them (`BlockLoader.LoadBlocks`),
and saves name them like any block; `ContentRegistry.BlockFamilies` maps each rock to its part ids once loaded. A name that
clashes with a file, a rock that is no block or one without a texture is a load error naming the family file. The
families are `cave_formations` (see "Cave formations" in `biomes.md`) and `sky_building` (the slabs, stairs and walls of
the sky people's set); a new rock is one line in a family's `rocks`.

### Multiblocks

A multiblock is **a build of ordinary blocks**, any shape and any mix of them inside 4x4x4 cells
(or up to 8 long and 2 high, see "Long ones"), not an entity:
the **anchor** holds the `multiblock` block and draws the whole structure, and every other cell of it holds its
`multiblock_part`, which collides and raycasts but is never meshed. Everything else in the engine keeps seeing plain solid
cells. (The user's rule: a new structure gets a shape and materials of its own, not one more cube of one block. The
coke oven is the first: a 2x2 tower of three materials. The kiln, the bloomery, the boiler, the stamp mill (2x2x2) and the alloy
furnace (3x3x3) stay cubes.)

**The pattern** (`Content/Shapes/MultiblockPattern`, `BlockType.Multiblock`, null for a block that is no anchor) is the
one thing every structure rule reads, and a cube is one more pattern, not a second path. The anchor's JSON gives either
`source` and `size` or `layers` and `key`; `MultiblockPlan` holds the parsed shape by block name (`Cube`, `Parse`), and
`BlockLinkResolver` compiles it into the pattern once every block is loaded. Each cell is one of `MultiblockCellKind`:
`Block`, `Inside` (the middle of a cube: the block or nothing), `Empty` (a dot: must be air for the structure to form,
and is nobody's afterwards) or `Outside` (a space: whatever stands there is left alone).
`CellsAt(facing)` gives the structure's cells turned to a facing, with each one's offset from the anchor, its state byte and
the block it was built of; `Convert`, `Revert`, `IsIntact`, the sweeps, the pipes and the editor's per-cell hooks all walk
it. A footprint that is not square swaps its width and depth on a quarter turn (`VolumeSize.Turned`).
**The anchor is the first of those cells** (X fastest, then Y, then Z), which is the volume's low corner unless the shape has
no block there; `AnchorAt(facing)` is its offset from that corner and `OriginOf` the way back, so never take the anchor's
cell for the corner a model, a layout or a box is measured from (`ToWorld`). The pre-rotated models are already shifted to
the anchor's cell, and `PartPose.Placement(type, shape)` does the same for parts drawn apart.

The structure lives in the **per-block state byte**: `Multiblock.EncodeState(facing, dx, dy, dz)`
packs the facing into bits 0-1 and each offset (0..3) into two bits, the low bits of dx, dy, dz
in bits 2, 3, 4 and their high bits in bits 5, 6, 7 — so a 2x2x2 cell reads exactly
`facing | dx<<2 | dy<<3 | dz<<4`, the kiln's bytes from before sizes existed. The facing sits in
the low two bits of *every* cell (an anchor in the volume's low corner has just the facing) and one
state read resolves any cell to its anchor — `Multiblock.TryResolveAnchor` goes by the offset to where the part's own
structure has its anchor (`AnchorCellOf`) and checks that it stands there, turned the same way, so an orphaned part left by
a blast reports false instead of pointing at a stranger. `Multiblock.SourceOf(id, state)` is the block a cell was built from. `facing` is the engine face index of the
opening's outward normal (north -Z = 0, south +Z = 1, west -X = 2, east +X = 3), and the anchor's
model is baked **four times** at startup into `BlockType.RotatedModels` (`MultiblockShape.Rotate`,
a quarter turn about the vertical axis after which the volume's low corner is at zero again),
so the mesher picks a pre-rotated model instead of rotating anything per frame. That rotation is
also why a multiblock face may carry no `cullface` and may not cover a whole cell plane
(`ModelBakeSteps.ValidateMultiblockBake`): its quads are culled against nothing and the
per-corner AO path indexes neighbor deltas by `Chunk.CubeFaces` corner order, which rotation
breaks, so a multiblock shades flat on every facing.

**Long ones.** A structure of more than 4 cells along its front (`MultiblockPattern.IsLong`, at most `MultiblockShape.MaxLength` 8 by
`MaxLongHeight` 2 by 4) packs its offsets the other way, `Multiblock.EncodeLongState`: facing in bits 0-1, along the authored front in 2-4, up
in 5, across in 6-7. Always read a structure's state through its pattern (`StateOf`, `OffsetOf`, `CellOf`), never through `DecodeState`.
One cell's chunk could be out of view, or its light another, far from the other end, so here every cell meshes **its own piece** of
the model (`MultiblockSlices.Cut` at the bake, `BlockType.MultiblockCellModels`, `ModelForState`): no element may cross from one cell into the
next, or lie in a cell that is none of the structure's; the load throws naming the face.

**Shape.** The beehive kiln, shaft bloomery, alloy furnace, riveted boiler and stamp mill all leave
part of their volume open. Their anchors and parts set `"occludes": false, "castsAO": false` so
neighbor faces stay visible. Each anchor declares `multiblock.boxes`, axis-aligned boxes in
volume cell space tracing the model's tiers. `MultiblockBoxes.Build` (`Content/Shapes/`) turns them to each
facing and cuts them up per cell at load into `BlockType.MultiblockCellBoxes` (facing, cell, boxes; a box
outside the volume or in a gap of the shape, or a cell left without a piece, throws naming the file, since such a cell could be neither
aimed at nor mined), `BlockLinkResolver` gives each part its `MultiblockAnchorId` and marks every cell of a
shaped structure `CollidesByHitbox`, and `BlockShape.BoxesAt` answers a cell with its piece
(`MultiblockBoxes.At`, from the cell's own state byte: facing and offset). So the raycast, the outline, the
break overlay, the pop and the player's body all meet the shape; mobs, drops and falling blocks still see full
cells, like every `collidesByHitbox` block. `MultiblockBoxesTests` holds every shipped structure's boxes to its
model (every model corner inside a box, on every facing) and a body to the shape; a structure without `boxes`
keeps full-cube cells.

**Conversion** is a right-click with a bare hand, or with the structure's found part
(`Interaction/Upgrades/StationFittingInteraction.TryBuild` -> `BlockEditor.TryConvertMultiblock` ->
`MultiblockPlacement.TryFindVolume`). It names no structure: it tries every multiblock anchor in id order with that
anchor's own pattern, and the first whose build the clicked cell belongs to and whose part is in hand is
converted (2x2x2 `mud_bricks` into the kiln bare-handed, 3x3x3 `alloy_bricks` around an `alloy_crucible` into the alloy
furnace, `bloomery_bricks` around a `trex_windpipe` into the bloomery), so a new structure needs no conversion edit. Structures may share
blocks (stone bricks are an ordinary building block), but none may fit whole inside another, whichever way either faces
(`MultiblockPattern.FitsInside`; the load throws naming both), since a click could then mean either. A structure that needs a part names it in `multiblock.fitting`
(`{"item", "hint"}`, `StationFitting`, `BlockType.MultiblockFitting`, `BlockSchemaParser.ParseFitting`): the part is
spent into it (creative spends nothing), a bare hand on the finished shell claims the click and shows the hint on the
clicker's own screen only, and every revert (mining, the kiln and bloomery sweeps) drops the part back
(`DropManager.SpawnFitting`). The state byte has no room for it, so the part is implied by the structure standing: a
furnace from an older save keeps working and hands a part back when broken. `StationFittingWorldTests`,
`GameServerTests.ARemotePlayerFitsAFoundPartIntoItsShellAndEveryClientSeesTheStructure`. The clicked cell is
a block of the structure with none of its blocks before the clicked face, and the volume always extends **into** the face
that was hit, away from the player; which of the volumes that hold the cell is taken is decided in
screen terms, where `right = Cross(screenUp, hitNormal)`: the one reaching farthest right wins,
then the one reaching farthest down — for a 2x2x2 the order **right-down, right-up, left-down,
left-up** over the four volumes the clicked corner belongs to (a shape with steps can also be clicked on a deeper cell; the
shallowest reading is tried first). The first candidate that holds what the pattern asks for in every cell wins, so
building the structure and clicking any of its front cells converts it. A cell **inside** a cube (`MultiblockCellKind.Inside`:
the 3x3x3's center, nothing in a 2x2x2) may be air or the block,
so a hollow shell converts as well as a solid cube; it becomes a part cell either way, a
block built there is handed back as a drop in front of the clicked face (never on a client, whose
convert is a prediction), and a revert leaves the interior empty, so a convert and a revert make
and lose nothing. The
opening ends up facing the player: on a side face that is the hit normal itself, and on a top or
bottom face (where the normal says nothing about where the player stands) it is the player's own
horizontal view direction, reversed.

**Mining any cell** reverts the rest (`BlockEditor.RemoveBlock` -> `RevertMultiblock` ->
`Multiblock.Revert`): the mined cell is cleared and drops the block it was built from (`DropManager.RollLoot`; a loot
table on the anchor and part overrides it, as the five cubes' do), and
every other cell still holding the anchor or part id becomes its own block of the pattern again with a
**zeroed** state byte, the inside of a cube air. `MultiblockPatternTests` holds all of this to made-up shapes on every facing.
Both `Convert` and `Revert` write through `Chunk.SetBlockRaw` and only collect the chunk
positions they touched, because the remesh follows the `BlockEditor.FellWood` batch idiom — one
`ChunkManager.ImmediateRemeshWithBorders` on the clicked or mined cell's chunk so the click frame
already shows the change, and `Chunk.RemeshAfterBatchEdit` (the asynchronous `MarkLightDirty`
rebuild a felled tree and a blast crater already use) on the rest — never a loop of immediate
remeshes.

Nothing but mining goes through `BlockEditor.RemoveBlock`, so a **blast** would otherwise leave the rest of a
structure standing as invisible solid blocks. `KilnManager.Update` doubles as the integrity sweep
for that: it re-checks `Multiblock.IsIntact` every frame, freezes while any cell is in an unloaded
chunk (`anyUnloaded`, so a half-loaded structure is never mangled) and otherwise reverts,
including when the *anchor* cell itself is gone — which is what `KilnState.AnchorId` remembers.
**Only kilns get that sweep**; a **machine structure** (a multiblock whose anchor is a power block, the stamp mill)
gets `Simulation/Power/MachineStructures` instead, which every `PowerConfig.SweepSeconds` checks each loaded anchor and
part of such structures (`IsIntact`, `TryResolveAnchor`) and reverts a broken one the same way, freezing while a cell is
unloaded. A multiblock anchor may carry a `power` object (its axis is the one across its facing): every cell of the
structure joins its power network through the anchor (`PowerCell.Anchor`), and only the anchor works and draws.

### Museum pedestals

`small_pedestal` (3x1x2, a raptor), `medium_pedestal` (5x1x3, a pterodactyl or a triceratops) and `large_pedestal` (8x1x4 with its corners cut, a
T-rex): plinths of `stone_bricks`, `oak_planks` and a `bronze_plating` plate, multiblocks like any other, whose models are written by
`tools/generate-museum-pedestal-models.py`. The anchor's `pedestal` object (`PedestalParser` -> `PedestalProfile`, `BlockType.Pedestal`) names a
`saveId`, the `space` block, the box `from`..`to` it fills and where the `plate` is.

**The area.** Building one fills that box with `museum_space`: unseen, not solid, never aimed at, and `unbreakable`, so every way a block gets
into a cell (placing, falling, pouring, growing, spells) finds it taken by the rule it has anyway. Hanging wires (`WireRules`) and
tracks (`RailwaySystem.RefusalOf`) ask too. It converts only with that box empty but for plants (`MuseumPedestals.HasRoom`).
`placementRefusal` on a block is what a player is told whose placement it refuses (`PlacementPlanner`).

**What stands on it** is held in the state bytes of the box's first four cells (`MuseumPedestals`): the first has the top bit, the
pedestal's `saveId` and its facing, the others the dinosaur's `saveId` and a bit for each part. So bones are saved, sent and mirrored as cells are:
there is no save record, no wire message and nothing a client could disagree about, and a blast that takes the whole plinth leaves
them. `Update` looks for loaded heads every `MuseumConfig.SweepSeconds` and, on the side that decides, takes down each whose plinth is broken; mining one
does it at once (`TakeDown`: the space goes, every bone drops, and nothing happens while a part of it is not loaded).

**Clicks** (`PedestalInteraction`, first in `RightClickAction`'s chain after the puzzles, on the plinth or into the space): a part goes in its place and
the first locks the pedestal to its dinosaur; crouched, everything comes out, into the inventory or at the feet. A client only claims
the click. A refusal is a toast. The knock is `BlockSounds.InsertWoodGroup`, the dust `PedestalDust`. The click that sets the last
part also plays `SfxLibrary.MuseumCompleteGroup` from the deciding side, so everybody near hears it once, and loading or emptying a
pedestal plays nothing.

**Whether a part fits** is one rule, `Pedestal.RefusalOf` (wrong pedestal, another dinosaur on it, or that part already in), read by
the click, by the preview of the part in hand (`PedestalInteraction.PartInHand`: the main hand's, else the offhand's) and by the
crosshair: while the aim is on a pedestal that would refuse it, the hit marker's red X stands (`RefusesAim`, not while crouched).

**The dinosaurs** are `data/fossils/<name>.json` (`FossilRegistry`, `FossilSkeleton`): `saveId`, `name`, its `pedestal`, the skeleton `model` in
`models/entity` with where it stands (`at`, `yaw`), and up to 14 `parts`, items each named as its group in the model. Never reorder the
parts: a save counts them. The models come from `tools/generate-fossil-models.py`, on the living animals' own joints. `FossilPasses` draws them (see `rendering.md`).

**The parts** are found in the rock ("Fossils" in `biomes.md`: `old_bone`, and `<dinosaur>_fossil`, whose loot is one or two of its parts and needs a
pickaxe). Every part is in the tag `bones` with the plain bone: the recipes that took a bone take any, and the quern grinds any into two
`bone_meal`, which feeds plants as ash does. `MuseumPedestalTests`, `visual-examples/fossils.json` (`VOXEL_TIME=147`).

### Building blocks

Plain construction pieces built from the schema above. `oak_planks` is the first building wood:
made from planks (`recipes/oak_planks_from_plank.json`), a plain `cube_all` block with `sfx: hit_wood`
that is mined by hand. Its tile is hand-authored and is what the wooden pieces below crop their faces from.
`visual-examples/planks.json` (`VOXEL_TIME=147`) builds and shoots them.

**Slabs** (`cobblestone_slab`, `oak_planks_slab`, six from three of their block, and `charred_stone_slab`, two from
one charred stone, the volcano ramp's half-steps and the arena's ribs, with the itemless `cracking_basalt_slab` and
`breaking_basalt_slab` a rib turns into as its piece breaks; walls likewise have `charred_stone_wall`, its railing;
`cobbled_sandstone` has a slab, a wall and stairs and `cobbled_frost_stone` a slab and a wall, from the desert waystone shrine and
the towers' ruins) are bottom half
blocks: the `block/slab` parent (one 16x8x16 box, `#bottom`/`#top`/`#side`, default UVs so each
side crops the lower half of its tile) with a `0..0.5` `hitbox` and `collidesByHitbox`, the molds'
idiom, so the body steps onto and stands on them. There is no top-half or double-slab placement.
A shape-colliding model block is drawn exactly as far as its boxes reach on every facing.

The Lost Garden's sets (`garden_cobble`, `garden_earth`, `garden_turf`, `petrified_cobble`, `petrified_earth`) are cut at the
workbench's saw like the others, `_slab` two from one, `_stairs` four from three, and `_panel` (not of turf) two from one:
`block/panel`, a half block standing against the side the player looks at (`facingFromLook`). Their `_top` twins are worldgen's
only and give and are picked as the shape itself.

**Stairs** (`cobblestone_stairs`, `oak_planks_stairs`, four from six of their block) are a
`facing: "horizontal"` block with `facingFromLook`: `Placement.TryMount`'s look overload writes
`Placement.LookFacing` of the placing `PlayerContext.ViewDirection` into the state byte's low two
bits (`BlockPlacer.PlaceBlockAtFace` takes the view from the placing player, the item-use path from
`WorldItemUse.ActiveContext`), so the step rises the way the player looked. The `block/stairs` parent is
authored facing north (tall step over the north half) and split into three boxes so no face
covers a whole cell side (`ModelBakeSteps.ValidateFacingBake`); the two `hitbox` boxes turn with it
(`RotatedHitboxes`) and the body collides with them, so the walk step climbs them. On a client
in third person the predicted facing reads the camera's view while the server reads the aim,
so a placement near a 45-degree look may be corrected.

A **crucible stand** (`crucibleStand: true`: `crucible_stand.json`, `bucket_stand*.json`, `wooden_bucket_stand*.json`) is a
crucible or bucket set down on the ground: a supported
model block with `hasItem` false that holds no item of its own. The vessel's item names it (`standsAs`, one item to a block,
`VesselLinkResolver`). Right-clicking the top of a block with an empty bucket or a crucible in hand, or crouch-right-clicking
with a bucket of liquid, whose plain click pours (`LiquidVessels.MaySetDown`; an empty bucket aimed at a fluid scoops it, and
a block with a right-click of its own keeps an uncrouched click), places it (`BlockInteractions.TryStandVessel`) through `BlockPlacer.PlaceBlockAtFace` and moves the vessel's `ItemStack`, metal
and all, into `StandingCrucibleManager` (saved in `stations.json`, mirrored to clients in the station snapshot, protocol 52);
right-clicking it lifts the vessel back whatever is in hand (`TryTakeStandingCrucible`), straight into the hand through `Inventory.AddLifted` (the one rule every right-click pickup, lanterns included, goes through: the selected hotbar slot when empty, else the first empty one, never moving the selection); it is `supportFullFace` like a torch, so a slab, a mold or a stair top refuses it; breaking it or losing its block drops
the vessel with its metal, its molten pool glows in the bowl at the height and tint a kiln draws it at
(`StationPasses.RenderStandingCrucibles`, sharing `DrawMoltenPool` with the kiln pass; `visual-examples/crucible-ground.json`),
and the look-at label shows its fill and each metal (`StationBars.StandingCrucible`). A bucket of latex or molten metal is the
empty bucket's block with the same pool at its own level (`PoolBowl.Bucket`); a world fluid is a face of the block's model
(`models/block/bucket_filled.json`, the `#liquid` tile). Standing buckets of lava and of metal give light. A client only
claims the click; the server does the placing and lifting, and the press that did either is spent (`VesselMoved`), so holding
the button does not pick the vessel straight back up.

The **lantern** (`lantern: true`) is a block item carried as an individual Tools instance. It crafts from
six copper rings and four glass panes. It hangs under a ceiling (historical state 0) or stands on the floor
(state bit 0 set); `Placement.TryMount` records the chosen support and every `BlockSupport` pop path honors it.
It is stored as an instance (it carries its own fuel) but listed in the panel's Blocks tab and takes a block's room there: a
tab is `Item.TabCategory`, separate from the pool, so moving an item between tabs changes that one property and not how it is
stored, saved or sent (see "Pools, tabs and room" in `player-systems.md`). It is non-solid. **A placed lantern's light is block light**: with fuel in it the
cell holds its `litBlock`, `burning_lantern` (emission 14 in the default warm color, its glass glowing through a tile of its own),
so it lights and shows as far as its chunk is drawn, any number burn at once, and a client, a save and the mob spawn rules
get it like a torch. `BlockPlacer` places a fuelled one already burning, `LanternManager.ShowFuel` swaps the cell as
the fuel comes and goes (keeping the state byte), and worldgen writes the burning block (`BlockType.LitId` in
`StructureLoader`, `OutpostStamp`, `VolcanoStamp`, `TowerPalette`). Never compare a cell with `lantern`'s id: ask
`LanternState.IsLantern`. Only a held lantern, like a held torch or a burning station, adds
to the warm dynamic point lights (the shader has `MaxPointLights` slots, given to the lights nearest the eye by `FireLightSelection`; `FrameLighting.CullPointLights` then uploads only those whose `FireLightRange` reach box meets the view frustum or the eye's surroundings, `PointLightCull`, swapped to the mirror's frustum around the water mirror, since every world fragment loops over the uploaded lights and a light out of reach adds exactly nothing). The model crops a cage, lid and chain from one opaque tile; a hanging one's chain climbs further, up into the cell it hangs from, until it meets that block's lowest face over the cell's middle (`HangingReach`, read from the block above's id and state alone, so a lantern under a beam lying across its cell gets the chain up to the beam, and a full block adds none; the mesher extends the chain's quads, so a client draws it from the cells it already has); its held
transform keeps it upright below the raised hand. `LanternTests` and
`visual-examples/held-lanterns.json` cover support, progression and visuals (`VOXEL_TIME=1494`), `lantern-distance.json` a field of
them from 10, 32 and 60 blocks. A generated lantern
(a structure's) comes stocked with a fragile everfuel: see "Fragile everfuel" in `player-systems.md`.

The **fence** (`oak_fence`, three from four planks and two sticks) is the `pane` renderer with
its dimensions as block data: the `pane` object (schema table) becomes the block's `PaneProfile`
(`BlockType.Pane`, flat `BlockType.PaneProfileById`), a 4 px post plus two 2 px rails per arm.
`PaneShape` reads the cell's own profile (its profile-less members describe the default glass
pane, so the pane is byte-identical), `PaneEmitter` draws each arm's rails with their caps (a
rail short of the cell's top or bottom always keeps them) and keeps the post's side wherever an
arm does not cover it whole, and `PaneProfile.Boxes` gives the post plus one box per arm and
rail to the raycast, outline and body. Panes join only their own shape. No gate and no 1.5-high
collision. Its icon model is `block/fence_inventory`. 
`visual-examples/fences.json` (`VOXEL_TIME=147`) shoots fences, a dirt block and glass panes
side by side.

The **cobblestone wall** (six from six cobblestone) is the same renderer with a wall's JSON:
`"pane": {"post": 8, "arm": 6, "plainRuns": true}`, an 8 px pillar with 6 px arms over the full height, so stacked
walls meet seamlessly (`cullSelf` hides the caps between them, all but the rim of a pillar over or under a run). With `plainRuns` a cell joined on two opposite
sides and no other has no pillar (`PaneProfile.HasPost`, `RunBox`): a straight run is one 6 px bar, and pillars stand at ends,
corners and crossings. Every wall sets it, `block_families/sky_building.json`'s too. Its icon is
`block/wall_inventory`. `fences.json` builds a short wall run behind the fences, one wall stacked
and one turning away from the fence in front of it.

The **trapdoor** (`oak_trapdoor`, two from six planks) is a 3 px hatch on the cell floor:
`facing` with `facingFromLook` plus an `open` object (schema table), so it opens by right-click
into a panel standing against the side of its cell nearest whoever placed it. The open bit is the
`DoorState` meaning of the state byte (see the state-byte invariant), the toggle is
`BlockInteractions.TryToggleOpenable`, a raw state write through `Chunk.SetStateAt` (saved, journaled to
clients, remeshed at once) with the fluid and leaf-decay schedules and `World.BlockEdited`; a
client predicts it and the server replays the `Use` intent through the same chain. Both models
(`block/trapdoor_bottom`, `block/trapdoor_open`) are split in half-width boxes so no face spans a
cell side.
`visual-examples/doors.json` (`VOXEL_TIME=147`) shoots trapdoors shut and open.

The **door** (`oak_door`, three from six planks) is two blocks, `oak_door` (the lower half, the
item and the drop) naming `oak_door_upper` as its `upperHalf` (schema table, `TallBlock`), both
openable facing blocks. The lower half uses `block/door_closed` and `block/door_open`. The upper half uses
`block/door_window_closed` and `block/door_window_open` with a sill and jambs around the tile's transparent
16 by 18 texel opening. Shut, the door is a 3 px panel
across the side of the cell nearest the placer; open, swung a quarter turn about its left-hand
hinge into the cell. `PlacementPlanner.Plan` works out every cell a placement fills and whether it may (the upper cell:
loaded, free for a placement, no falling cube or player body); `BlockPlacer.PlaceBlockAtFace` writes what it planned, whole
or not at all, each cell with the fluid, leaf-decay and `BlockEdited` hooks, and the outline of a held door shows the same
plan ("One outline round a whole object" in `rendering.md`); `BlockEditor.RemoveBlock` hands either half to `RemoveTallBlock`, which drops the
lower half once and clears the partner through the hooks mining runs (fluid, leaf decay,
`PopUnsupportedAround`, a falls block above it, `BlockEdited`), the multiblock revert in
miniature; `BlockInteractions.TryToggleOpenable` writes the clicked half's new state to its partner too. Both
halves set `"hinge": "side"` in their `open` object (`BlockType.SideHinged`): the state byte's bit 3
(`DoorState.HingeRightBit`) hangs the door on its right-hand edge, drawn and hit with the X-mirrored models and boxes
that follow the plain eight (`HorizontalFacing.MirrorModel`/`MirrorBoxes`, sixteen shapes). `DoubleDoor` (GL-free)
owns the **double door**: a door's latch side is the cell beside its free edge, and two doors are a pair when each
stands on the other's latch side with the same facing and opposite hinges; nothing is stored, the pair is read off
the state bytes, so breaking one leaves a working single door. `PlacementPlanner.Plan` asks
`DoubleDoor.PlacedState`: a door placed on a single same-facing door's latch side takes the opposite hinge and that
door's open bit; beside its hinge, beside a door facing another way or beside an already paired door it is a plain
left-hinged door. The toggle writes the new open bit to all four cells of a pair, each keeping its own hinge.
**The swing** (`Simulation/Doors/`): the state byte still flips at once; `DoorSwings` (GL-free, every side its own,
never saved or sent) carries the `DoorConfig.SwingSeconds` in between. `Start` is called before the state write by
the toggle (`BlockInteractions.SetOpenWithOtherHalf`: singleplayer, a predicting client, the server's replay) and by
`ClientMirror.ApplyNetworkBlockChanges` when a server change flips a door's open bit (chunk streaming never starts
one); a call for the other half or the same direction is a no-op, and a reversed swing turns back from where the
panel stands. While it swings, the door's two cells are in `ChunkManager.SwingingCells`: the mesher leaves them out
(the write's own remesh already does), `BodyCollision.BodyCollides` and `BoxSweep` skip their boxes, and
`DoorPasses` draws both halves as one panel from the shut models turned by `DoorSwingShape.PanelMatrix`, a quarter
turn about a pin half a panel thickness in from the hinge-side end, which lands exactly on the open boxes (entity
pass and near shadow cascade). The turning panel passes through every body. `DoorPush`
moves only those standing where the door comes to rest (`DoorSwingShape.RestingBox`): out of that box the shortest free way, at
most `DoorConfig.MaxPushBlocks` a tick and the rest as the door arrives, the local player on singleplayer and on each client
(positions are client-owned), the mobs (`Mob.Nudge`) and drops (`ItemDrop.Nudge`) on the authoritative side. The tick after the
panel arrives the cells go back to the chunk with one remesh. A player or mob with no free side stays in the panel, and the
door stays passable (`ChunkManager.OccupiedDoors`, `DoorSwings.Release`, `DoorOccupancy`) until they have walked out, so a door
never traps anyone; a drop does not hold it. A door broken or unloaded mid-swing ends its swing at once. Trapdoors still flip. A blast
clears cells without these hooks, so it can leave one half standing (like a multiblock without
a sweep); breaking that orphan drops the door as usual. **Standalone renders** of any multi-cell block come from one
place, `BlockCubeCache.WholeModel` (GL-free): `Get` (icons, held item, drops, every floating copy) and `GetLookAt` (the
look-at label) both draw a two-cell block as both halves stacked and a multiblock anchor as its whole volume, fitted to
one cell, so no consumer can show one cell of an object; a two-cell block is centered sideways on what is drawn, and the
look-at label does the same for every block, so a thin door or a wall torch spins about itself, not its cell. The
**hand** alone undoes the fit for a two-cell block: `HeldItemPose.BlockMatrix` (local and remote players) and
DevStudio's preview multiply the held scale by `HeldItemPose.BlockSizeFactor` (2 for a block with an upper half), so a
held door or waystone stands twice as tall as a held cube; a multiblock stays fitted. The
label's id comes from `WholeBlock.IdAt` (any cell of a multiblock or of a two-cell block names the one object). The
wiki's block view matches: `viewer3d.ts` stacks `upperModel` and frames it through `pivot.ts` (`pivotBox`), which
slides the orbit center onto the drawn shape. `WholeModelTests` and `wiki/scripts/pivot.test.mjs` cover both. The door's pull sits on the center line because of the mirrored uv.
`DoorTests` covers placement, the two-cell refusal, breaking either half, the shared toggle and the double door (the
mirrored second door, the placements that stay plain, the four-cell toggle, the mirrored shapes), the loose-body
collision and the swing (the panel matrix against the boxes, the lifecycle and reversal, a body swept out);
`doors.json` shoots two doors, one clicked open, then a double door open, mid-swing and shut.

**Stone bricks** (`stone_bricks`, four from four stone) are a plain `cube_all` building block on
`stone_bricks`' own tile.

**The sky people's set** (the vanished builders of the sky islands: blue-gray skystone, white plaster, dark red-brown
timber, slate-blue roof tiles; USER_TODO.md;
`visual-examples/sky-building.json` stands all of it in one yard). Slabs, stairs and walls are the `sky_building` family.
- **Stone:** `cobbled_skystone`, `skystone_bricks`, `carved_skystone`, `skystone_tiles`. `skystone` drops
  `cobbled_skystone`, which stands in for cobblestone through the `cobblestone` tag and its own crush, cook and arcana entries.
- **Timber:** the `windcedar` species (`trees.md`), its planks, `windcedar_beam` (`axisFromFace` over three `stages`),
  fence, door, ladder (`block/wall_ladder`, `climbable`, `support: "attached"`) and `carved_windcedar`.
- **Roof:** `slate_roof_tiles` with stairs that read as rows, `slate_roof_eave` (its low outer end curls up, away from the
  roof behind it) and `slate_roof_eave_corner` for the outer corner between two eaves. A corner is a block of its own: an eave
  does not turn into one by itself.
- **Walls:** `white_plaster` and `framed_plaster` with `_diagonal`, `_crossed` and `_post`; every variant carries the same
  half-timber rim, so neighbors join into one frame. `_diagonal` has four `stages` picked by `stageFromLook`, so its brace
  leans one way seen from the front and the other way when placed from a quarter turn on.
- **Fittings:** `paper_screen` (a `pane` that lets light through), `paper_lantern` (`hangsOrStands`, always lit, no fuel),
  `straw_mat` (`block/floor_mat`) and the bell.
- **Furniture**: `everburning_hearth` (a fire that needs no fuel and never goes out;
  light, warmth and a flame, it cooks nothing), `bronze_kettle` and `kettle_hearth` (the kettle on the fire), `low_table` and
  `tea_table`, `windcedar_shelf` (its boards face the room, back to the wall), a floor bed of `sky_quilt` and
  `sky_quilt_pillow` (furniture: nobody sleeps through the night in it), and the `sky_home_chest` (`loot/sky_home.json`).
  The same chest as `sky_heirloom_chest` (`loot/sky_heirloom.json`, better) stands only in worldgen's homes and has no recipe.

**The bronze bell** (`bronze_bell`, cast from bronze, `bell: true`, hung with `support: "above"`): a right-click rings it
whatever is in hand, and that is all it does. The authoritative side writes the stroke into the state byte (`BellState`: the
push's facing in the low two bits, bit 2 turning over with every stroke so two strokes never look alike), so a ring reaches
every client as an ordinary cell change and needs no message of its own. Each side starts the swing and the sound from the
write it sees (`Simulation/Bells/BellSwings`; `ClientMirror` on a client, which only claims the click); while it swings the
cell is in `SwingingCells` and `BellPasses` draws it leaning about its hook. A bell struck less than
`BellConfig.RingCooldownSeconds` ago takes the click and does not ring again. Tests: `GameServerTests`
(the watcher gets the stroke), `ClientIntentFlowTests` (a client's bell waits for the server's).

**Slime block** (nine slimeballs) and the honey mushroom pad carry the `bounce` flag: a body that lands on one is sprung back
up at `SlimeBlockBounceRestitution` of its impact and bills no fall damage (`FallTracker`'s cushioned
landing).

**Sink and soft-landing flags** (the solid `cloud_block` of the sky's cloud slab uses both, see "Solid clouds").
`softLanding` makes a landing on the block free, like the bounce but with no spring. `sink` (0..0.5)
cuts a soft layer off the top of a plain solid cell: the player body collides only with the part
below it (`SinkLayer.SolidHeight`, inside `BodyCollision.BodyCollides`, so the server's endpoint rule
accepts a sunk body), and a body whose feet stand in the layer (`PlayerBodyProbe.SinkLayerTop`) is
grounded while `PlayerPhysics.HoldInSinkLayer` holds its descent to `PlayerConfig.SinkBlockSpeed`
(`SinkLayer.HoldFeet`: a fall is caught at the top) until it rests on the solid part; it jumps, steps
and walks out as from any ground. `PlayerBodyProbe.Grounded` counts the layer too, so the server's
hover rule never corrects a sinking body, and the one cushion rule (`PlayerBodyProbe.LandingCushioned`:
a bounce or soft-landing block under the footprint) feeds the fall tracker in singleplayer and on the
server alike, so a server no longer bills a slime-block landing either. Player body only: mobs, drops
and falling blocks see the whole cell (`SinkBlockTests`,
both driven through the real `cloud_block`).

**Solid clouds** (`cloud_block`, `WorldGen/Sky/CloudPatchGenerator.cs`) are real blocks
in the sky band `CloudSlabBottomY..CloudSlabTopY` (198..203), above every peak but the great ranges, round which the patches
part (`TrailRanges.CloudGap`), and the drawn cloud layer (160). The block is a `translucent`, `cullSelf` glass-like cube (drawn in
the sorted translucent pass, no shadow, no AO, light passes) with `softLanding` and `sink: 0.5`, so a
fall onto it is free and the player sinks half a block into its top cell and stands there; hardness 1,
it breaks by hand and drops itself, so mining through a patch drops the player out of it. Its tile is a soft white mottle whose alpha is about 0.7. Worldgen lays patches where a 2D
OpenSimplex noise (seed offset 166, two octaves, `CloudPatchFrequency`) is above `CloudPatchThreshold`
(about a quarter of the sky, patches tens of blocks across): the further above, the thicker the column
(one cell at a rim, the whole band from `CloudPatchCoreValue`), roughened by a detail noise (offset 167)
that also lifts the top, so a patch is a flat-ish slab with an uneven domed top.
`CloudPatchGenerator.TryGetColumn` is the one rule `IsCloud` and the stamp share, and cloud only
replaces air. A sky chunk in the band (above the terrain and any water) takes a short path that runs
only the cloud stamp, the solid recount and the frontier scan (`Stage.Clouds`); a chunk the full
pipeline reaches stamps it after the foliage, before the barrier. The far LOD draws no clouds (the
realms exist only in full-detail chunks), so they show within the load sphere (256 blocks from the
eye). `CloudPatchTests`, `StampGateTests`; `visual-examples/clouds-solid.json` (`VOXEL_TIME=147`).
The shape is `WorldGen/Sky/CloudLayer.cs`, which the cloud sea below shares.

**Cloud batches** (`WorldGen/Sky/SkyCloudBatches.cs`, shape `WorldGen/Shapes/PuffCloud.cs`, Dynamic only) are puffy
clouds of the same `cloud_block` between the sky islands, y 340 up to the islands' top. Each is a union of overlapping
ellipsoids, rounded below as it is above, in one of two free forms: the **lobed** cloud (`LobedCumulus`: a main lobe and 3 to
6 smaller ones at slightly different heights, 12 to 70 blocks across, small ones common) and, for `CloudWormShare` of them,
the **worm** (`CloudWorm`: a chain of puffs 20 to 60 blocks long and 3 to 7 thick, swelling and thinning along a path that
bends from side to side and runs nearly level, arches, sags or hangs down at one end). The sky is cut into 112-block cells and
130-block slots; each cell's slot rolls at most one batch (`CloudBatchChance`), which tries `CloudBatchTries` places and stays
inside its cell and slot, so `IsCloud` asks one cached batch
(`GenerationalCache`) and the stamp equals it. A slot may first wrap one of its small islands
(`CloudNestChance`, size up to `CloudNestMaxIslandRadius`) in a collar: a lobed cloud round its lower half, its underside rounded, whose flat top stops
under the island's lowest top, never round a landmass, a lake island, a ruin, a waystone or a citadel. Every batch
keeps `CloudBatchGap` from every other island's land, puff by puff and column by column with the flora headroom over it (the islands lie
close, so a whole island's box would leave no room for a cloud), from the ruin on it, from a landmass's whole reach and
from every citadel's bounds, and writes only air, last in `ChunkTerrainFill.StampSky` (`Stage.CloudBatches`). A
cloud's top is soft ground (`softLanding`), which the sky mob spawn refuses (`MobSpawner.TryFindSkySpawn`), and the far
LOD reads the upper rows a batch fills (`LodFarScanner.UpperSkyRows`). `SkyCloudBatchTests`, `StampGateTests`;
`visual-examples/sky-clouds.json`.

**Sky islands** (`WorldGen/Sky/`, `L-12`) float everywhere in
the band `SkyIslandBottomY..SkyIslandTopY` (320..1120, in storeys, see "Sky storeys" below). A Dynamic world's are the
**organic islands** (`WorldGen/Sky/Islands/`, tuning in `SkyIslandBodyConfig`), a Legacy world's the older shapes of
`LegacySkyIslands` and `SkyIslandShapes` (tuning in `SkyIslandConfig`), frozen: `LegacySkyIdentityTests` compares a
Legacy sky with a fixture. `SkyIslands` is the facade over both and over the landmasses: everything that reads islands asks
`CollectIslands`, and an organic `SkyIsland` carries its `Plan`.

*Organic islands.* `SkyIslandSites` cuts the sky's whole volume into 3D cells, one grid per size **tier** (the
rare giants of 98 to 138 blocks reach, great, middle, small: `CellBlocks`, `CellHeight`, `MinReach`/`MaxReach`), each cell rolling one island (`CellChance`, which falls over
`ThinFromY` to `TopChanceShare` of itself at the top of the sky: every island in view costs frame time). An island tries `PlaceTries`
places in its cell for one clear of every bigger tier's island and of the landmasses' real columns
(`SkyLandmasses.Crowds`), then gives way to a lower-hash island of its own tier; two neighbors keep the mean of the space
they rolled (`MinSpace..MaxSpace`, in all three dimensions, measured between the drums round their parts,
`SkyIslandPlan.Crowds`). So the great ones lie loosely spread and the small ones fill the air between. Nothing links them:
the citadels' bridges are the only bridges in the sky. An island is made in two steps, so the spacing never builds one:
- A **plan** (`SkyIslandPlan`, small, cached per cell): the form, the lobes and tubes its body is made of
  (`SkyIslandForms.Lay`), the drums and bounds round them, its feature roll. A `SkyLobe` is an ellipse in plan with a gentle
  rise over it and a rounded hull of its own depth under it (deep hulls get two drums, the lower one narrower, so the air beside a
  belly stays free); a `SkyTube` is a neck or arch of rock, or hollow, a hole.
  From `KeelFromReach` up a hull, cluster or ledge also gets a **keel** (`SkyIslandKeel`): its middle hulls hang deeper and a broad
  round lobe a little off the middle hangs under them, deeper for its size the larger the island (`KeelMinShare..KeelMaxShare` of the
  reach); a crescent only fills out, the other forms keep theirs. `MaxDrop` bounds the land, `MaxHang` what hangs under the deepest.
- The **body** (`SkyIslandPlan.Body`, `SkyIslandBuilder`, cached in `SkyIslandBodies`): the lobes softly joined, bent by a
  broad and a fine 3D noise (227, 228; the hills by 229, the knolls by 238), taken on a 4-block lattice and interpolated, cut into spans
  (`SkySpan`), slivers and low gaps closed, only the biggest connected piece kept. Before the cut into spans some islands of every tier
  get **pockets** (`SkyIslandPockets`, `PocketChance`, `PocketMost`): scoops, slanted slots, low overhangs and pairs of nostrils in the
  underside and low flanks (`SkyPocket`), carved out of the cell mask only where rock stays over, behind and beside them, so none opens
  the land above; the ordinary vines and pods hang in them. The stamp, `BlockAt`, `CollectSpans`, the
  trees, the ruins and the clouds all read the one built body, so they agree by construction. **A column may hold several
  spans of one island** (`SkyIslandBody.At`, bottom up); `SkyIslandGenerator.TryGetColumn` answers the highest.

The **forms** (`SkyIslandForm`, shares per tier in `SkyIslandForms.Shares`): `Hull`, `Flat`, `Tall`, `Cluster` (several bodies
fused) and `Crescent`, and the strange minority `Pierced` (a hole from side to side or top to bottom), `Arch`, `Ledge` (a
shelf on a stem over the land), `Neck` and `Shard` (the old pointed root with stalactites, now the exception).
A **feature** (`SkyIslandFeature`, at most one an island: `None`, `Lake`, `Orchard`, and `Hollow`, `Grove`, `Falls`, `Platform`, `Terrace`,
see "Strange islands" in `layers-and-structures.md`) is rolled with the plan
(`SkyIslandFeatures.Roll`) and built into the finished land (`SkyIslandFeatures.Build`), which refuses it where it does not fit:
a lake whose shore would leak (`Sealed`), an orchard off the meadow or without level ground for its pool. **To add a feature**
give it a value, a band of the roll and a case in `Build` (it gets the built body and returns a changed one,
`SkyIslandBody.With`, or `Carved` where it hollows the land); one that hangs under the land says how far in `HangOf`; one that
reshapes the body before it is built belongs in `SkyIslandForms` as lobes and hollow tubes. **Caves** are no feature: `SkyIslandBodies`
carves them last, into the finished land of a large island whatever it carries (`SkyCaveCarver`, "Sky caves" in
`layers-and-structures.md`). **What stands on or hangs under an island asks `SkyIslandGround`**: `TryFindLevel(island, half, maxStep, roll, ...)` picks
a dry, level square under open sky (sky ruins, citadels and orchard pools use it; the spots are kept with the body), and
`TryUnderside(island, x, z, out bottom)` gives the cell something hangs from. `OrganicIslandTests`;
`visual-examples/sky-chaos.json`, `sky-giants.json` and `sky-storeys.json` (`VOXEL_TIME=147`).

The islands' mobs go by **zones**: one hashed
candidate per `ZoneCellBlocks` cell (`TerrainSites.TryRoll`, salt "SKYZ"), its radius
(`ZoneMinRadius..ZoneMaxRadius`) rolled with a size skewed small, kept `ZoneGapBlocks` clear of every
lower-hash raw neighbor roll (`TerrainSites.YieldsToSizedNeighbor`, radius plus radius plus gap). The
outline wobbles inward (noise offset 168) and the weight is 1 in the core (`ZoneCoreShare`) easing to 0 at
the outline. `SkyIslands.ZoneAt(x, z)` is the pure query the sky spawner of `L-15` reads (sky mobs spawn
only inside zones): a `SkyZone` with that weight and a `Tier` (0 small, 1 medium, 2 big, from the rolled
size by `ZoneMediumSize` / `ZoneLargeSize`; bigger is rarer, and the big zones hold the hardest mobs).


*Legacy islands* (`LegacySkyIslands`) are one hashed candidate per `IslandCellBlocks` cell and per layer (`IslandLayers`, salt "SKYI"
plus the layer) anywhere in the band, accepted when max(`IslandOpenSkyWeight`, the zone weight at its center)
beats a roll (the zone is only asked when the roll is above the floor), so a flying player always has several
within the 256-block load radius and a zone is a
denser cluster on top. **Islands stack**: a candidate (`LegacySkyIslands.TryGetCandidate`) gives way to a lower-hash
neighbor's candidate only when their nominal discs come within `IslandGapBlocks` **and** their reaches in
height meet (`SkyIsland.Floor..Ceiling`: the body, a stalactite and the longest vine below, the flora headroom
above), so two islands either keep the gap or hang clear over one another (`YieldsToNeighbor`). Each rolls a
radius, a **shape** and a base height chosen so its whole reach stays in the band. The radius depends on where
the island stands (`LegacySkyIslands.RadiusOf`): in the open sky it is a **large island**
(`IslandShapeMinRadius..IslandMaxRadius`), the standard one, and where a landmass's weight at its center
(`SkyLandmasses.TryFindInfluence`: 1 over the bounding disc, easing to 0 across the fringe) beats a roll it is
a small **crumb** (`IslandMinRadius..IslandShapeMinRadius`), so the crumbs drift only over and around the
landmasses. `IslandCrumbLayers`
more layers per cell (`LegacySkyIslands.Layers` counts them all) roll only crumbs, accepted where a landmass's weight beats
the roll, so the small islands are sprinkled thickly over, under and between a landmass's plates and across its fringe. From
`IslandShapeMinRadius` up the shape is rolled (`SkyIslandShapes.Pick`; the crumbs are plain
domes): `Dome` (a gentle dome over a tapering cone), `Mesa` (a flat top ending in a cliff over a thick slab),
`Spire` (a tall central peak), `Crater` (by its `Variant` a ring round a hole through the island or a rim round
a basin), `Terraced` (a dome cut into `IslandTerraceStep` steps), `Lobed` (three overlapping lobes), `Shard`
(a low top over a very deep narrow root) and `Lake` (a wooded rim ring round a lake, see below);
`SkyIslandShapes.Size` gives the shape its rise (`SkyIsland.Dome`) and depth. A **lake island**'s basin takes
`LakeShoreShare` of its outline, its floor deep until close to the shore, and its rim climbs from the water level
(`SkyIslandShapes.LakeLevel`, `LakeWaterShare` of the rise) to the full rise midway across before falling to the
outline, so the rim's inner half always stands at or over the water and the lake never spills. The column rule hands out the water
over a basin column (`SkyIslandGenerator.TryGetColumn`'s `water`), which the stamp and the point query both write as
generated water sources (no plant grows under it) and `CollectSpans` counts as island, so no sky tree grows into
it; a tree cell on a lake island roots its biome's tree at least `LakeTreeChance` of the time but never in the water
(`SkyTrees`), and no sky ruin or waystone stands on one (`RuinPlacement.TrySkyTop`). `SkyIslandShapes.TryGetColumn(island, x, z)` is the column rule: the outline is the nominal radius
pulled inward by the fine outline noise (offset 169) and by a few broad lobes round the center (offset 223,
`IslandLobeDepth`, less on a small island), the top rises from the base by the shape's profile (roughened by
offset 170) and the underside hangs from just below the base by the shape's own profile, with stalactites
where offset 171 is high. The blocks come from the island's sky biome's `SkyIslandPalette` (see "Sky
biomes" below). The meadow's grass is biome-tinted by the climate of the ground column below it. The stamp
collects the few islands reaching the chunk once (`SkyIslands.CollectIslands`: the landmasses, then the 2 x 2 island cells
at most of a tier's row, or of a Legacy world's layers, that reach any box up to the sky ruin box, so every caller's
`SkyIslandBuffer` is `SkyIslands.MaxIslandsPerBox` long; a caller passes the heights it can write, and only what can reach
them is visited; a tier's `CellBlocks` must stay above twice `SkyIslandSites.MaxRadius` plus that box's 50 blocks), then writes every island's span of each column into
air, in the collected order; `BlockAt` returns the first non-air block over the same order, so the point query
equals the stamp across seams whether or not islands stack and a chunk reads no neighbor. The one cache is per thread: `CollectIslands` remembers its last 12 boxes and their islands, keyed with the rows and parts
asked (`SkyIslands.BoxMemo`, dropped by every reseed), because one sky chunk asks the ruin box twice (ruins, waystones) and the chunk box twice (islands, trees), and the far LOD's scanner fills a column's 13 sky-band chunks in a row (halved the scanner's cost per column, PERF.md). The stamp keeps the island column shapes the same way (`SkyColumnShapes`, per thread, for the last chunk column it stamped): a shape depends only on the island and the column, so a column's 13 sky-band chunks ask each one once instead of in every chunk, most of which the island does not even reach. An organic island needs neither: its body is built once for every chunk.
`SkyIslandGenerator.TryGetColumn(x, z)` is the highest span of a column and `CollectSpans` every span; a sky
tree roots on one of a column's islands by a roll and grows clear of all of them (`SkyTreeSpace`).

**Sky landmasses** (`WorldGen/Sky/SkyLandmasses.cs`, `SkyPlates.cs`, `SkyIslandConfig.Landmass*` and `Plate*`,
`SkyPlateLand.cs`, seed offsets 175-178, 221-222 and 234-237) are floating continents beside the ordinary islands: one hashed candidate per
`LandmassCellBlocks` (1000) cell (`TerrainSites`, salt "SKYL"; every cell rolls one in a Legacy world, `DynamicLandmassChance` of them in a Dynamic one), a bounding radius spread
evenly from `LandmassMinRadius` (320) to `LandmassMaxRadius` (640), kept `LandmassGapBlocks` (30) clear of lower-hash
neighbors, so a flight across the sky meets one every kilometer or so. The landmasses are most of the sky's land (about
three times the ordinary islands' columns on the default seed): the ordinary islands are accepted at only
`IslandOpenSkyWeight` in the open sky and at most `IslandZoneWeightShare` of a zone's weight, and float between them. A
landmass is a `SkyIsland` with an `Aspect` (`IsLandmass`; `Radius` is its bounding disc, `Dome` its hill height,
`Depth` its keel, `PlateBlocks` its plate spacing), so `CollectIslands` hands it out first and the stamp, flora,
sky trees, ruins and mob spawner read it unchanged. Its coast is a long ellipse of a hashed turn and aspect
(`LandmassMinAspect`..1) whose point is first domain-warped (`LandmassWarp`, noise 175/176 sampled so one wave
spans its length), so it bends and cuts bays, then roughened `LandmassRimWobble` blocks inward
(`TryGetCoastEdge`). Inside the coast it is **shattered into plates** (`SkyPlates.At`): a Voronoi diagram of one
hashed site per `PlateBlocks` cell (salt "SKYP"; the site keeps `PlateSiteMargin` off its cell's sides, so the
nearest site is always in the 3 x 3 cells), read at a point bent by a second warp (221/222) so the borders
wander. Each plate rolls its own shape from its site hash alone: missing (`PlateMissingChance`, a hole or a
bitten coast), a base height up to `PlateHeightSpread` over or under the landmass's (clamped so the plate's
whole reach stays in the band), rolling hills, a terraced plateau that ends in a cliff or a peak round its site,
a scale for the hills (noise 177) and for the keel (noise 178), and the half-width of the open **rift** it
keeps along its border. A column's edge distance is the nearer of the coast and the rift, and the top ramp
(`LandmassTopRamp`) and keel ramp run off it, so every plate is a floating island of its own with the islands'
stalactites. **A Dynamic world's plates** take their land from `SkyPlateLand.Shape` instead: a rounded, lumpy hull (a quarter
circle in from the rim, `HullRampShare`, `HullLumpShare`), tops of broad hills and smaller knolls, terraces that come and go
with a noise, peaks as broad hills, and stalactites in a few patches only. Its biome changes along its length (`SkyBiomes.OfColumn`), an ordinary island stays whole.
A Legacy world's island whose disc (grown by `IslandPlateGapBlocks`) lies over any plate inside the coast
(`SkyLandmasses.TryFindPlates`: a conservative closed-form reject against the ellipse grown by the warp, then
the disc sampled every `LandmassClearanceSampleBlocks`) takes its base height only from the room under those
plates' `Floor` or over their `Ceiling` (closed-form per plate, vines and flora headroom included), or is
dropped when there is none; elsewhere, in the bays, the holes and the open sky of the bounding disc, it rolls
any height. `ZoneAt` reports a landmass as its own zone (tier by radius). Around it lies a **fringe**
(`LandmassFringeShare` of its radius, at most `LandmassFringeMaxBlocks`) whose zone weight eases from 1 to 0, so
a Legacy world's island roll scatters broken-off islands there more densely (`SkyLandmasses.TryFindInfluence`); a Dynamic
world's organic islands fill its bays, holes and coast on their own. A ruin sits only where a landmass's center column is
level land, so most landmasses hold none. `SkyLandmassTests`; `visual-examples/sky-chaos.json`.

**Sky storeys** (`WorldGen/Sky/SkyStoreys.cs`, `SkyIslandConfig` "Storeys"): over the first band (storey 0,
`SkyIslandBottomY..FirstStoreyTopY`, 320..520) a Dynamic world
stacks `UpperStoreys` (4) more, each `UpperStoreyHeight` (240) tall and `UpperStoreyStep` (120) over the one below,
so their bands overlap by half and no empty layer shows between them (521..760, 641..880, 761..1000, 881..1120 =
`SkyIslandTopY`). A Legacy world builds the first band alone (`SkyStoreys.Live`). The storeys are what
the zones, trees, citadels and mobs go by; the organic islands are laid through the whole band at once and belong to the
storey of their ground level (`SkyStoreys.OfHeight`). **High landmasses** are a second landmass set (`SkyStoreys.HighLandmasses`, salt "SKYH", `HighLandmassChance`
of the 1000-block cells, plates salted "SKYQ", noise sampled 7919 blocks off the first set's) with a base anywhere in
521..1120 skewed low (`HighLandmassHeightSkew`), so they are rarer the higher up.
Sky trees and citadels are per storey (cache keys and salts + 0x100 x storey), rooted only on their storey's land.
A mob's zone and tier (`SkyIslands.ZoneAt(x, y, z)`, `SkyDifficulty.TierAt`) are those of the storey at its height
(`SkyStoreys.OfHeight`). `SkyStoreyTests` (bands, clearance, seams, islands seen overhead from first-band island tops
and above and below from the middle of the sky, high landmasses rarer with height, the far scanner's rows, Legacy);
`visual-examples/sky-storeys.json` (`VOXEL_TIME=147`: from land, from between the islands and from the top).

**The cloud sea** (`CloudSeaGenerator`, offsets 172-173) is a second, thick `CloudLayer` of the same
`cloud_block` in `CloudSeaBottomY..CloudSeaTopY` (290..301, from `SkyConfig.SkyCloudSeaHeight` and
`SkyCloudSeaThickness`): a broad, low-threshold cover noise lays it over about three quarters of the
sky with wide holes down to the world below, full thickness over most of it with an uneven top.
Falling off an island lands in it without damage (the block's `softLanding`/`sink`); through a hole the
fall is an ordinary one. Like the patches it exists only in full-detail chunks (it lies below the
sky-island band the far LOD records, so it pops in within the load sphere), and the ground's sun light is unchanged (the sun
seeds from the heightmap, so neither casts voxel shade). Mobs never spawn on either: the surface ring
search reads the heightmap, and the cave search keeps to cells under their column's surface; the spawn
settle and `World.TryGroundHeight` read the heightmap too. Measured with `WorldgenCostProbe`'s
`skyIsland` and `cloudSea` classes: a sky-island chunk about 0.14 ms warm with its flora, trees and ruins (the
island stamp 0.10 ms), a cloud-sea chunk 0.05-0.1 ms warm; cold both are dominated by the column-cache
neighborhood scan every chunk pays (plans/PERF.md). `SkyIslandTests`, `StampGateTests`;
`visual-examples/sky-islands.json` and `sky-density.json` (both `VOXEL_TIME=147`; the second films the island
density over the origin, open sky, a zone core and rim and a continent's coast).

**Sky biomes** (`L-13`; `WorldGen/Sky/SkyBiome.cs`, `SkyBiomes.cs`, `SkyFlora.cs`, `SkyTrees.cs`,
`SkyTreeSpace.cs`, `SkyBiomeField.cs`) are `SkyBiome.Meadow`, `SkyBiome.FrostHighland` and, in a Dynamic world only,
the smaller `SkyBiome.BalancingStones`, an enum of their own like
`HellBiome` (never the surface `Biome`). `SkyBiomeField` (content-free, so `TerrainGenerator.Compute` can read it) holds
a coherent two-octave 2D noise (seed offset 174, `SkyBiomeFrequency`, regions about a zone across): `SkyBiomes.At(x, z)`
cuts it at `SkyFrostMinValue`, and `SkyBiomeField.FrostWeight` smoothsteps it over `SkyFrostMinValue
± SkyFrostBlendHalfWidth` (0 deep in the meadow, 1 deep in the frost, a few hundred blocks of band between). An island
takes the biome at its center (`SkyBiomes.OfIsland`), so every island wears one palette and a zone's islands mostly share
it; a landmass changes biome per column (`SkyBiomes.OfColumn`): in a Legacy world at the hard cut, in a Dynamic one
where a salted column hash falls under the frost weight, so the frost flora thins out across the band instead of
starting at a line.
**What stands on the sky's ground** (Dynamic worlds only; `WorldGen/Sky/Ground/`, every number in `SkyGroundConfig`).
`SkyCover.Of(island, x, z, top, water, slope)` is the one rule for a column: it returns a `SkyDress` (top, soil depth, core,
plant, vine) which `SkyIslandGenerator.BlockAt` and the stamp both read, so the point query equals the stamp. A check that
keeps plants off a spot belongs there (`SkyFlora.BlockAt` is the Legacy rule), one that keeps trees off it in
`SkyTreeSpace.IsFree`, which the balancing stones ask too.
- **Flanks**: `SkySlope` is the farthest drop and rise to the four neighbors. Two blocks of soil on level ground, one at a
  step, none where the land falls `RockDrop` or more; a column that also has land rising beside it is bare skystone. An edge
  keeps its turf, which hangs over the lip.
- **Woods and plains**: `SkyWoods.At` (a noise, raised on big organic islands) is 0 on a plain and 1 in a wood. It decides the
  undergrowth (ferns, tall ferns, bushes) against tall grass and mixed flower clumps, and the trees: `SkyStands` tries several roots
  per 16-block cell, on turf only, each tree grown round those before it and round the stones, so `SkyTrees.TreesOf` returns an
  array. The second tree is the `windcedar`, by a noise of its own. Small islands are plainer.
- **Ponds**: `SkyPonds` digs them into level meadow, at most one per organic island (never one that rolls a ruin, a lake or an
  orchard) and per `PondCellBlocks` cell of a landmass; the whole ring round the water is checked, so none spills.
- **Balancing stones** (`SkyBiomeField.StonesWeight`, about a seventh of the islands): `SkyGravel` lays `raked_gravel` where the ground is level,
  in rings round a stone and in straight lines elsewhere, washed out or taken back by turf where nobody tended it; turf holds the
  knolls. `BalancingStones` puts at most one stone in a `StoneCellBlocks` cell: a boulder on a point, a stack, standing stones or an arch of
  `weathered_skystone` (`StoneCarver`), stamped after the islands and before the trees. The tree is the crooked `dwarf_pine`. A
  landmass with a Lost Garden, and an island that rolled a lake or an orchard, never turns into this biome. A hoe rakes `pale_gravel` and turns the
  lines a step with each further use (`tillsTo`); every raked block drops `pale_gravel`.
`visual-examples/sky-ground.json` (`VOXEL_TIME=147`, and 860 for the evening).
**The sky's own ground** (Dynamic worlds only; `SkyBiomes.OnSkyGround`, so a Legacy world stays byte-identical with
the palettes below): every palette's top, soil and core become `sky_grass` over `skysoil` over `skystone`, the frost
highland keeping its sparkle, ferns, vines and crystal trees. What a column wears and what stands on it is
`WorldGen/Sky/Ground/`, see "What stands on the sky's ground" below. The one
`sky_grass` changes color instead of being two blocks: it is `biomeTint` palette `sky` (see "Biome-tinted grass and
leaves" in `meshing-and-chunks.md`), a muted mint in the meadow to a cold gray-blue in the frost, following
the frost weight; the normal grass, fern and bush take its color where they stand on it. `sky_tall_grass` (the tall grass
with `modelTint: "sky"`) stays in the content, but worldgen no longer plants it. `skystone` drops
`cobbled_skystone` (see "The sky people's set") and crushes to stone pebbles; `skysoil` is dirt (tills, soaks to mud, worms, footprints) and `sky_grass`
spreads over it and drops it. They join the tags that list stone and soil: `stone` (the stone-brick and overgrown-stone
recipes and the `stone_age` quest's break count), `soil` (sapling ground, `TreeGrowthWriter.IsSaplingGround`),
`charcoal_cover`, `stick_ground`, `scythe_harvest`, the mangrove's ground, and the arcana terrain source.
`frost_grass`, `permafrost` and `frost_stone` stay live blocks (Legacy islands and the
surface use them); an old Dynamic save's edited chunks keep the old ground, its unedited chunks regenerate with the new,
so a partly built island can show a seam at an edited chunk's border
(`visual-examples/sky-look.json` and `sky-look-light.json` film the blend at noon, sunset and night; tiles). Each biome's `SkyIslandPalette` (`SkyBiomes.Palette`) names its top, soil, core, a sparkle top,
its plants, vine rate and tree species with its chance: the **meadow** is grass over dirt over stone with
tall grass and flowers (`MeadowPlantRate`), sparse vines and the broad `sky_oak` (`sky_oak_log` wearing the
oak's bark, `sky_oak_leaves`); the **frost highland** is `frost_grass` (frosted turf) over `permafrost`
over `frost_stone`, one top cell in `FrostCrystalRate` a `sapphire_crystal` outcrop, `frost_fern`s, thicker
vines and the `crystal_tree` (`crystal_log` under a cone of `crystal_leaves`, cutout, glowing a faint pale cyan at
3 in a sixth palette slot). The small flora is part of the island's one column rule (`SkyFlora.BlockAt`,
read by `SkyIslandGenerator.BlockAt` and the stamp alike, so the point query still equals the stamp): the
sparkle top, a plant over a plain top cell (one in `PlantRate`, picked by a salted column hash,
`SkyBiomes.Hash`), and a `sky_vine` of 1..`SkyVineMaxLength` cells straight down from the column's bottom
cell (one column in `VineRate`), so every vine cell hangs from the island or the vine over it. `sky_vine`
is `support: "above"` like the hell vine, so a vine cut anywhere drops what hangs below, and the plants
`needsSupport`. **Trees** do not go through `TreeGenerator` (the sky has no heightmap): `SkyTrees` cuts the
sky into `SkyTreeCellBlocks` (16, one chunk column) cells, each rooting at most one tree, a pure function of
(cell, seed): a hash picks the root column `SkyTreeCellMargin` inside the cell, which must be an island
column whose top is its palette's plain `Top` (not a sparkle); the island's biome picks the species and the
chance; the tree roots over the top and grows to maturity in a `SkyTreeSpace` (free only in its own cell's
columns, inside the band and outside every island's cells, memoized per column), so trees never meet,
never enter an island and never leave the band. The shape is cached per cell (`SkyTrees`'
`GenerationalCache`, `SkyTreeCacheCapacity`, cleared by `WorldSeed.Apply`) and `SkyTrees.Stamp`
(`Stage.SkyTrees`, right after the islands in `ChunkTerrainFill.StampSky`) writes each tree's cells with
their state bytes over air and flora only, never over a solid cell. **Pixel art uses a small hand-picked palette, never noise or smooth gradients, so a new tile is a palette swap of the regular tile it mirrors** (the frost turf and stone are the regular grass and stone in an icy palette). Cost (`WorldgenCostProbe` `skyIsland` class): a warm sky-island chunk
0.065 ms (0.034 before the flora), cold dominated by the column scan as before plus about 0.3 ms of
trees grown on a cache miss (plans/PERF.md). `SkyBiomeTests`, `SkyIslandTests`; `visual-examples/sky-biomes.json` (`VOXEL_TIME=147`) frames a
meadow and a frost island from the side, from above, on top and from below.

**Bandage** is the first `use.action: "heal"` item (`HealItem` -> `PlayerHealth.Heal`, refused at
full health), its sprite is committed art (`HealItemTests`). A heal item restores its own `heals`
(`ItemLoader.ParseHeals`, `HealItem.Heals`), or `BandageHealAmount` when it declares none; **cooked venison**
and **cooked boar meat** are the food that uses it, cooked on a lit campfire from the raw meat the deer and
the boars drop (`recipes/cook/raw_*.json`; see "Wildlife" for the drops, `WildlifeDropTests`).
Fruit off trees is the raw food: the **apple** (from a floating orchard's `hanging_apple`, one each, and its fruiting
`apple_leaves`) and the lighter **date** (`item/date`, two or three from each `hanging_dates` cluster under about one oasis
palm in three; camels are tamed with it) and the **coconut** (`item/coconut`, from `hanging_coconuts` under about every
second beach palm; the hand opens one into two `coconut_half`s, the food; a whole one is planted for a new palm). The **taro root** (`item/taro_root`, dug
from the `taro` on the jungle rivers' mud) is food only roasted, and `item/orchid_tea` steeps from three `river_orchid`s. All grow through the tree species schema (`fruitLeaves` and `vines` in
`trees.md`), and a hanging fruit block hangs from its crown (`support: "above"`), so it falls with a decaying or felled crown.

**Ash fertilizer** (`use.action: "grow"`) grows the tree the targeted cell belongs to, resolving
the species from the targeted block (`TreeSpeciesRegistry.ForBlock`, which resolves a wood two
species share to the leafy owner) and refusing, spending nothing, where the cell holds no tree; one use feeds `SimulationConfig.AshGrowthPulses` pulses. On a block with a harvest below its ripe stage it instead grows the crop FarmingConfig.AshCropStages stages toward ripe (HarvestProfile.Advance, written through BlockInteractions.WriteCellState, so the server's write reaches clients), never past ripe, refused on a ripe one. The **acorn** plants an oak sapling the same way,
and `World.TryGrowTree` is the reactive growth path behind them all
(`### Trees`).

**Farming** (`src/Farming/`): a **hoe** (`primitive_hoe`, crafted by hand from flint, branches and vine; one per tool metal, `<metal>_hoe` hafted
from its `<metal>_hoe_head`: copper, tin, bronze, gold, silver and lead cast 200 ml in a `fired_mold_hoe`, iron, magmasteel
and vulcanite forged from two of the metal at the anvil, steel from two steel blooms; the better the metal, the higher
its `durability` and the shorter its `useDelay`) tills `dirt` or `grass` into `farmland` (`tillsTo`, `use.action: "till"`). Farmland is
a full cube that owns its state byte as its moisture stage (dry 0, wet 1, `Farming/FarmlandMoisture`), set on tilling and on
every random tick (`randomTick: farmland`, see "Random ticks"); it breaks into dirt and picks as dirt. **Seeds**
(`wheat_seeds`, `barley_seeds`, `use.action: "plant_crop"`) plant `wheat_crop`/`barley_crop` on farmland only
(`supportBlock: farmland`, `needsSupport`, so a crop pops, dropping its seeds, when its farmland goes). A crop is a cross
with four `stages`; wet farmland grows it a stage per tick to ripe. Its `harvest` gives `wheat`/`barley` and sometimes a seed,
by right-click or scythe sweep, and puts it back to its first stage; broken it drops a seed, plus the harvest when ripe.
The **wild crops** (`wild_wheat`, `wild_barley`, worldgen scenery, see "Wild crops" in `biomes.md`; the big fields' `field_wheat` rarely drops, see "Wheat fields" there; `replaceableByPlacement`)
drop the plant, which crafts into two seeds (`recipes/<crop>_seeds.json`). The **cotton plant** is the same `harvest`
shape the other way round: ripe in stage 0, picked into stage 1 (`cotton_plant_picked`) by hand or scythe, and grown back by
`randomTick: ripen`. Picked or broken in boll it gives cotton and sometimes `cotton_seeds` (no recipe makes them), which plant
**farmed cotton** (`cotton_crop`), a block of its own beside the wild one as with the
grains: stages 0 to 2 grow to ripe 3 on wet farmland, a pick leaves stage 4, and one more growth step takes that back to 3
(`HarvestProfile.NextStage`). Seeds plant a crop in its `placedStage` (0), not its harvest's reset stage. Its spare seed is rarer than
the grains' because it is ripe again so soon. The `cotton` item is a picked boll with a sprite of its own, spun and woven
on ("Spinning and weaving" in `recipes-and-metalworks.md`). Filmed by `visual-examples/cotton-farm.json`.
The **papyrus plant** (oasis shallows, see "Oases" in `biomes.md`) works the same way: 1 to 3
`papyrus` a cut, two of which craft a `papyrus_paper` (also in desert pyramid and desert outpost chests; an empty waystone
scroll, see "Waystone scrolls" in `player-systems.md`). Tests: `FarmingTests`, `FarmlandTickTests`, the loopback `GameServerTests.ARemoteFarmer...` and
`ARemoteScytheSweepHarvests...`; filmed by `visual-examples/farming.json` (every stage on a showcase field) and
`visual-examples/farmstead.json` (the ruin).

**The sky's harvest** is what the sky people lived on, grown by the same rules (art:
placeholders in `USER_TODO.md`). **Foxtail millet** (`millet_crop`, `millet_seeds`, `wild_millet`) is a crop like wheat.
The **tea bush** (`tea_bush`) has the cotton plant's shape: its fresh tips up in stage 0, picked by hand or scythe for 1 to 3
`tea_leaves` into stage 1, grown back by `ripen`; it has an item and drops itself, so it can be moved to a garden, and keeps
its own green (a `modelTint` would color the pale tips too). The **lantern pod** (`hanging_lantern_pod`, `support: "above"`)
hangs under leaves or stone, ripe and aglow in stage 0, so worldgen only places the plain block; picked, it gives a
`lantern_pod` and ripens again. Where they grow wild: "The sky's wild harvest" in `layers-and-structures.md`. What they become:

| Item | From | Does |
|---|---|---|
| `millet_cake` | millet on a campfire or in a kiln | heals 16: one step from the field, between an apple and bread |
| `lantern_pod` | picked | heals 6 raw, like a date |
| `pod_dumpling` | 2 millet and a pod, `kettle_hearth` | heals 32: a little over bread, among the common cooked meats |
| `cloud_tea` | 1 `dried_tea` (off a drying rack) and a `tea_cup`, `kettle_hearth` | `verdant` for 30 s: a point every 1.5 s while standing still; leaves the cup |
| `wasp_honey` | a broken wasp nest or its comb | `honeyed` for 30 s: a point every 0.75 s, moving or not (40 in all); refused while it lasts |
| `cloud_tea`, `pod_dumpling` with honey | a bundle of `dried_tea`, a `wasp_honey` and two cups; 2 millet and a `wasp_honey` | honey makes two cups of one bundle, or stands in for the pod |
| `dried_meat` | any raw land meat and 2 salt, on a drying rack | heals 22 in 0.8 s: less than the cooked meats, eaten faster |
| `soft_cheese_slice` | a knife on a soft cheese (four a cheese) | heals 10: early food, far less than a ripe wedge |
| `pod_cordial` | `dried_tea`, a pod and a `tea_cup`, `kettle_hearth` | `featherfall` for 15 s; leaves the cup |
| `tea_cup` | 1 `fireclay_ball` makes 2 `raw_tea_cup`s, fired in a kiln's bake chamber | holds a tea or a cordial |

The kettle hearth is a crafting station by being named in those recipes (`station`), nothing more. Tests:
`DrinkItemTests`; filmed by
`visual-examples/sky-harvest.json`.

**Bread** is what the grain is for, in three steps that use stations the game already has and no new mechanic. The
quern grinds one `wheat` or one `barley` into one `flour` (`recipes/crush/wheat.json`, `barley.json`; the two grains
share one flour, dough and bread, so either crop feeds the chain and a field of both is not needed); a right-click on
water with flour in hand wets one into `dough` (`recipes/quench/flour.json`, `QuenchInteraction`, the quern's
schema plus the `sfx` group it plays; no bucket is needed and the water stays); a lit campfire bakes
dough into `bread` in 10 s (`recipes/cook/dough.json`) and a kiln's bake chamber in 6 s, eight to a load
(`recipes/bake/dough.json`). Bread is `heal` food like the cooked meats (28 health in 1.2 s: over twice an apple, level with
camel and just under venison), and only the last step is eaten. Being crush, quench, cook and bake recipes, the chain runs wherever
those do: a powered quern, the stamp mill and the pipes take grain as they take ore, and a hammer, which drops a block's
loot ground as the quern would, drops flour off a ripe or wild grain plant it breaks. The quest `bread` ("Daily Bread",
after `quern`) asks for a loaf, the abandoned farmstead's stores hold a few, and the three sprites are placeholders
recorded in `USER_TODO.md`. The loopback
`GameServerTests.ARemoteRightClickOnWaterWetsHeldFlourIntoDough...`; filmed by `visual-examples/bread.json` (the whole
chain by real clicks in survival, baked in a kiln).

**Spell staffs** (`staff` in the item schema): the **wooden staff** (branches and a sapphire crystal) and
the **crystal staff** it is upgraded into (the wooden staff, sapphire crystals and a copper ring), a
higher tier with more slots and the `advanced` part tag beside `basic`. Their sprites are placeholders recorded in `USER_TODO.md`.

**Spell table** (`spell_table`, four oak planks and a sapphire crystal) is a plain `cube_bottom_top` block
wearing the sapphire crystal's tile on top and planks elsewhere, made a station by the `spellBuilder`
flag alone (no block entity). A right-click with a staff in hand opens the circle screen
(`App/ArcanaInput`, `UI/Circle/`, `CircleScreenRenderer`), client-side only; without a
staff a toast asks for one. See "The circle screen" in `arcana.md` for the screen
(`CircleScreenViewTests`).

**Flint from gravel**: the gravel loot table yields the flint inside it sometimes, so a gravel patch
is worth digging.

**Stone pebbles**: every stone (`stone`, `sandstone`, `red_sandstone`, `frost_stone`, `charred_stone`, `basalt`,
`hellrock`, and `scorched_hellrock` into hellrock's) mines into its cobbled block (`cobblestone`, else `cobbled_<stone>`,
`loot/<stone>.json`), which bakes on a campfire back into the stone (`recipes/cook/<cobble>.json`). Crushed, in the
quern or broken with a hammer, the stone gives four `<stone>_pebble` items instead (`recipes/crush/<stone>.json`), and
four press back into its cobble (`recipes/<cobble>.json`); the quern also grinds cobblestone into gravel and gravel into
sand. A pebble builds up its `<stone>_pebble_pile` (`place_stack`, up
to 3, dropping what it holds) and is thrown like flint. Piles also lie on the surface (the `pebbles` field above), commoner
than flint. Art (placeholder, USER_TODO.md).

**Rope and timber supports.** `rope` (a cutout cross, `climbable`, `hangsFromItself`, two from two spider silk or yarn or three
vines) hangs from a block's underside and is lengthened by holding a rope against it; cutting a cell drops the rest below
(the vines' support chain). `oak_support_beam` (an 8 px beam, `block/support_beam`, placed like a hollow log: `axisFromFace`, so a floor or ceiling stands it upright as a post and a wall lays it along the wall; palettes write the upright one as facing `up`; `renderer: "beam"`, so beams that meet join in a T or a +, see the schema table; `visual-examples/beams.json`)
is four from two oak logs
and wears the oak log's tiles; the body collides with its box only. `outpost_chest`
rolls `loot/outpost`. `RopeTests`; `visual-examples/rope-climb.json` (`VOXEL_TIME=147`).

**Overgrown stone** (the jungle caves' walls, see "Cave biomes" in `biomes.md`) mines into `mossy_cobblestone` (which drops
itself); crushed, by a hammer or the quern, it gives four stone pebbles and a vine (`recipes/crush/overgrown_stone.json`, a
`byproducts` entry). Both craft back: four stone pebbles and a vine make mossy cobblestone, a stone and a vine make
overgrown stone. Art (placeholder, USER_TODO.md).

Two small interaction rules round the list out: **a cactus prick** hurts any body standing against
the cactus' side (the `contactDamage` block field),
and **attacks pass through plants**: the punch and slice cones ignore non-solid plants (tall grass,
flowers), so a mob behind one is still reachable. **A placement takes the plant's own cell** when
the targeted block is `replaceableByPlacement` (the layered snow idiom), so building against a plant
fills where it stands instead of hovering beside it. A plant with an item of its own (a flower) gives way only to a
solid block: another flower, a torch or a rope never takes its cell (`Placement.TakesOver`, `PlacementTests`).

**Lost Garden blocks** (placeholder art; USER_TODO.md). Greens are untinted: a
climate tint would turn cold up on the islands.
- *Whose they are.* Once a garden is conquered nearly everything in it is mined, drops itself, is listed in creative and is
  placed like any other block. A copy does nothing: puzzles,
  gates, keys and statues ask for cells of a `GardenSite`, never for a block. Without an item stay the pieces that are
  nothing outside their puzzle: the gate cells, `garden_key`, the garden's own statues, a flower's `_upper` half, and those
  that give the plain thing they are, most of them picked as it too (`pickAs`): `garden_petrified_key` (the pedestal),
  `garden_button_hidden` (`garden_tuft`), `garden_climbing_vine` (`glowfruit_vine`), `garden_mushroom_pad`
  (`honey_mushroom_pad`), `garden_button` (a pebble), `garden_pull_stone` (garden cobble) and the `_top` slabs and stairs.
- *Shapes.* `garden_cobble`, `garden_earth`, `petrified_cobble` and `petrified_earth` come as `_slab`, `_stairs` and `_panel`
  (a half block against the side the player looks at), `garden_turf` as `_slab` and `_stairs`; see "Building blocks".
- *Shell*, all `siteLocked`: `garden_turf`, `garden_earth`, `garden_stony_earth`, `garden_cobble`,
  `garden_leaves` (solid and still, of no species, so it never decays) and `garden_root`. The four earth and stone tiles
  share one earth, so they mix cell by cell. `garden_root` is a facing block with `axisFromFace` over
  `models/block/solid_log.json`, not tree wood (which site locking refuses): state 0 or 1 lies along Z, 2 or 3 along X and
  bit 2 (`Placement.UprightHollow`, 4) stands upright. `garden_loose_earth` is garden earth with a crack: never locked, dug by
  hand.
- *Gate cells*, `unbreakable` with no item: `garden_gate_leaves` round one center, `garden_gate_lock` (small key),
  `garden_gate_bud` (puzzle), `garden_gate_thorn` (fight) or `garden_gate_symbol` (a finished floor). All five `withers`.
  `garden_key` is never placed: it is the model of the floating small key, over `garden_key_pedestal` (`siteLocked`) in a key
  room. `garden_emblem_bloom` and `garden_emblem_antler` (`siteLocked`) name the boss at the entrance.
- *Lights*, dropping themselves: `amber_bellflower` (hangs, sways, 14), `glowfruit_vine` (hangs from itself, climbable, 10),
  `honey_mushroom` (8) and `honey_mushroom_pad` (7; `bounce` on a low multi-box pad). The mushroom cluster, cap
  and rim have matching glow masks. The pad uses the first eight rows of the rim tile and the crown uses the first four.
- *Thorns*: `garden_thorns` and `garden_poison_thorns`, walked through at 0.45 speed, pricking what moves in them
  (`contactDamage` above), cut like a cobweb (`bladeFactor`, `cutBySwings`, `scythe_harvest`).
- `garden_chest` (`garden_room` loot), `garden_treasury_chest` (`garden_treasury`) and `broken_statue` (a facing heap of
  boxes). `garden_statue_figure` (and `_moon`, `_sun`, `_star`) is the whole statue a player places, creative only since a
  garden's own crumble: a block of two cells that faces its placer, its figure a model of boxes from
  `tools/generate-garden-figure-model.py`, apart from the garden's `garden_statue`, whose figure `StatuePasses` draws.
- *Puzzles* (`tools/generate-garden-puzzle-art.py`; see "Lost Gardens" in
  `layers-and-structures.md`). `siteLocked`: `garden_flower_<color>` with its `_upper` half (`stages` closed, open; its base
  `model` is the open one, since `emissive.tiles` may only name a tile of that model), `garden_mural`, `_left`, `_middle`,
  `_right`, `garden_dial`, `garden_sign_stone`, `garden_pull_stone` (`stages` up, pulled), and the counted
  `garden_great_clover`, `garden_great_lily` and `garden_mushroom_pad`. That pad is apart from `honey_mushroom_pad` so
  that the pad growing wild is never locked. The root channels (tiles and models from
  `tools/generate-garden-channel-art.py`): `garden_channel_straight`, `_bend`, `_tee` (a groove cut into the model; `stages`:
  four turns dry, then the four wet), `garden_spring` (`stages`: the side of its outlet), `garden_root_basin` (`stages`: the
  side the rows run to, dry and wet), `garden_root_planter` and `garden_withered_root` (`stages` withered, green). The leaf
  floor and the climb: `garden_leaf_tile` (`stages` whole, giving way,
  lit), `garden_start_stone`, `garden_moss` (`softLanding`), `garden_climbing_vine` (a glowfruit vine that cannot be cut) and
  `garden_crown_flower` (`stages` closed, open). The watching statues' `garden_button` (`stages` up, pressed), and
  `garden_button_hidden`, the tuft that only gardens saved before the buttons lay in the open still hold. Never locked: `garden_curtain` (a wall vine over a mural) and `garden_crumbs`.
- *The waterfall*: `restoring_water` (a fluid without a
  light, since a glowing fluid burns like lava), and `siteLocked` `garden_pool_bed` (the pool's light), `garden_wet_rock` and
  `garden_petrified_key` (the key pedestal; `stages` with the key, bare). `petrified_*` are the stone twins of the garden's
  turf, earth, stony earth, cobble (with their part blocks), leaves and root (`siteLocked`), of its
  loose earth (never locked) and of its grass, fern, bush, flowers, mushrooms and wall vine.

**Crates** are worldgen-only blocks that are mined open for their loot (`hasItem: false`, `sfx: hit_wood`, `breakSfx: crate_pry`, planks'
hardness, no `cutBySwings`, so a punch or a blade's swing does not shatter them the way it does a pot; an axe is the
quick tool). Breaking one spills its table and a plank or two, never the crate. The `wooden_crate` (supplies),
`provision_crate` (food, open slats under a linen cloth, `tools/generate-provision-crate.py`), `tool_crate` (fittings and spares, nothing above copper, tin and lead) and `reinforced_crate` (iron-banded, more than
twice as hard, cast metal and now and then uncommon gear) share `models/block/crate.json`, a 14 px wide, full-height
box that stacks, each in its own tiles; they are `facing: horizontal` (the stenciled face) and all but the reinforced one carry an
`open` state drawn with `crate_ajar.json` (the lid turned 22.5 degrees), so a generated crate can stand with its lid
askew and a right-click knocks it either way (`open.sfx`, `crate_lid`); nothing is stored. The seven **ore crates** (`ore_crate_<copper|tin|lead|iron|silver|gold|coal>`)
share `models/block/ore_crate.json` and name only their heap tile (`ore_heap_<metal>`); their two `stages` are the
state byte (0 heaped, 1 filled to the rim, `ore_crate_low.json`), and their loot tables pick the handful by the loot
pool's `state` (a heaped copper, tin or coal crate 4-6 chunks, lead and iron 3-5, silver 2-4, gold 2-3; to the rim
about half). Where they stand: "Cave dressing" in `biomes.md` and "Abandoned outposts" in `layers-and-structures.md`.
Every tile is a placeholder (`USER_TODO.md`).
`GameServerTests.ACrateOutlastsARemoteSwordSwingAndMinedOpenSpillsItsOreForEveryClient`.

### Item schema (`assets/data/items/<group>/<name>.json`)

Grouped the way blocks are (`tools`, `metals`, `food`...).

```json
{ "name": "Flint", "texture": "assets/textures/items/ores/flint.png" }
```

`name` and `texture` are all a plain pickup needs. An optional `description` (what the item does) shows under the kind line of its hover tooltip (`Item.Description`, `ItemTooltip`); only items with a use of their own carry one (buckets, food, staffs, bows, the wrench, clock and compass, summoning items), never a plain material, tool or piece of gear, whose tooltip already lists its numbers. An optional `use` object gives the item a
right-click behavior (`RightClickAction.TryUseSelected` -> `WorldItemUse.DispatchUse`):

```json
{ "name": "Iron Bucket", "texture": "assets/textures/items/buckets/iron_bucket.png",
  "use": { "action": "pickup_fluid", "fluid": "block/water", "result": "item/water_bucket" } }
```

| field | meaning |
|---|---|
| `use.action` | `upgrade_chest` (a chest upgrade kit: turns a chest of `use.from`, a list of chest blocks with fewer slots, into the `use.block` chest; see "Chest upgrades" in `player-systems.md`), `filter_chests` (the magnifying glass's chest search, see "Magnifying glass" in `player-systems.md`), `pickup_fluid` (scoop the targeted fluid source into the item), `place_fluid` (pour one into the targeted cell), `place_stack` (build a stack block up), `ignite_campfire` (strike a branch pile, or a kiln that has fuel; `use.chance` is the strike's odds: the `firestarter` 15%, its upgrade `flint_and_steel` (flint + an anvil-forged `iron_striker`) 70%; an igniter with no `durability` is spent instead, one unit per fire it lights, and must have a chance of 1 (`IgniteItem.SpendsItself`): the `ember_shard`, for which a wet explosive is no target), `heal` (restore health to the user, refused at full health), `grow` (ash: grow the tree the aimed cell belongs to, its species' `growth.feedPulses` pulses, `AshGrowthPulses` by default, or the unripe crop (a block with a `harvest`) it holds `FarmingConfig.AshCropStages` stages toward ripe; refused, nothing spent, on a ripe crop), `restore_mana` (refill the `restoresMana` share of the mana pool, one unit spent, refused at a full pool), `drink` (give the `drink` object's status effect, one unit spent, refused while it is still on), `till` (a hoe: turn the aimed block into its `tillsTo`, wearing the hoe one use and waiting out its `useDelay`; `Farming/TillItem`), `plant_crop` (seeds: plant `use.block`, a block with a `harvest` and a `supportBlock`, on top of the aimed cell in its `harvest.reset` stage, only when the aimed cell is that support block, spending one; `Farming/PlantCropItem`) `codex` (the book of the new magic: holding right-click scans what is looked at, a short click opens its menu, and while it is in the hand it claims right-click; see "The Codex Arcana" in `arcana.md`), `field_guide` (the early book the codex is made from: any right-click opens it; see "The Field Guide" in `player-systems.md`), `summon` (wake the boss `use.entity` names at the aimed cell, the dragonfly wing's sandworm; refused, and not spent, off desert sand or with one alive) `place_entity` (set up the `fixture` entity `use.entity` names in front of the aimed face, facing the player, one a press; refused, and not spent, where its body does not fit; the training dummy) or `mark_place` (a map: mark the nearest place of its `use.place` kind, `tower`, `volcano` or `pyramid`, the user has not marked yet (nor, for a tower, conquered) on their map, searched in the background and spending one once found; refused, and not spent, with none in range; see "Tower, volcano and pyramid maps" in `player-systems.md`); `discover_waystone` (a waystone scroll: discover the waystone it is bound to and leave the stackable `use.result`; see "Waystone scrolls" in `player-systems.md`); `tap_sap` (a sap extractor: held on a tap hole it drains the hole's liquid into the offhand vessel, see "Rubber trees and tapping" in `trees.md`) |
| `use.pose` | the pose held while a `use.seconds` charge runs: `raise` (default, the hand presenting the item), `eat` (food raised to the mouth with crumbs on each bite), `wrap` (a bandage wound round the other forearm, its strip fading and the heal aura rising as the heal takes effect; see "Bandage wrap" in `animation.md`; the default for a `heal` with `use.seconds`, and it needs `use.seconds`) or `bow` (`UsePose`, `BowPose`): the body side-on, the item arm pushing the bow out along the aim and the other hand pulling the string back to the jaw as the charge rises, holding at full draw until the button is let go (the use never runs by itself; `RightClickAction.UpdateUseCharge`), then the string snaps, the string hand follows through and the arms come down (see "Bow draw" in `animation.md`). Needs `use.seconds`. A draw is sent to the other clients as a `UseCharge` intent and held there until the release (`NetPlayerAction.BowRelease`/`BowLowered`) |
| `bow` | a bow's shot and string (`BowParser` into `Item.Bow`, a `BowProfile`; needs `use.pose` `bow`): `ammo` (the item shot and spent, one per shot, none for a creative player; a draw cannot start without one, `BowShot.CanDraw`), `speed` (blocks per second at a full draw) and `damage` (dealt to a mob at a full draw; the tooltip shows it as a weapon's, "Damage 22 x 2" for a volley and a range for a slingshot whose shots differ, `BowShot.FullDrawDamage`), `gravity` (the share of the usual pull, default 1), `alsoShoots` (more items it shoots and spends when the player carries none of its `ammo`, in order of preference: `BowShot.AmmoIn`, the one the local player shows nocked through `PlayerModel.NockedAmmoId`; a server picks the same from its copy of the inventory), `fork` (a **slingshot**: held upright with its fork facing the shooter, the prong tips across the view and the handle down, its frame never bending, `BowString.HeldFork`; its shot sits centered in the pouch, `NockedArrow(seated)`) and `string`: `top` and `bottom` (the limb tips as `[x, y]` texels of the sprite from its top-left, resolved against the texture's own size, so the sprite has no string painted), `grip` (the texel the bow hand holds and the bow bends about, default a third of the chord off the middle of the string toward the limbs), `thickness` (texels, default 1) and `color` (default a pale cord). Letting the draw go shoots (`RightClickAction.ReleaseUseCharge` to `ThrowAction.ShootFor`): a release at `BowPose.MinReleaseCharge` or less shoots nothing, speed and damage (the bow's own plus the shot ammo's `throwDamage`, so a slingshot's obsidian hits harder than its stone pebble; an arrow has none) climb from `PlayerConfig.BowMinPower` of the bow's at the least release to all of it at a full draw (eased in, `BowShot.Power`), and only a full draw is critical: its arrow flies in the bow's `fullDraw` look (`ShotLook`, `ChargedShotTrails`: `streak` along the path, `curl` in a helix round it, `flash` the ring at the release, `burst` and `chips` where it ends, each a sprite particle of `data/particles`, the parted air's when absent and nothing at all when `"none"`, `tinted` for a burst in the color of what was shot; an unknown one refuses the item; the look is a full draw's, and a shot let go early leaves less of the same, `ShotIntensity`). While a bow is drawn (and while a throw is wound up, both read off `Camera.ThrowCharge`) the walk slows to `PlayerConfig.ChargeMoveFactor` with no sprint (`PlayerPhysics`). A shot or a throw let go on the move strays from the crosshair (`AimSpread`): true standing still, otherwise a random direction inside a cone that widens with the body's speed, falling included (`PlayerConfig.AimSpread*`); the shooter's side strays the aim and sends the strayed direction in its `Shoot`/`Throw` intent, so the server's shot is the one its client predicted. The arrow flies as a thrown projectile (`ThrownProjectile.Shot`, `BowArrowLifetimeSeconds`); one that strikes a mob is spent in the wound, one that strikes terrain stays stuck there to be picked back up (the ammo's own `throwSticks`). A **volley bow** (`antler_bow`) shoots `arrows` (2..5, default 1) of them for that one ammo, parallel and `spread` blocks apart about the aim line (`ThrowAction.LooseArrows`; one whose place beside the line is in a wall starts on the line), each a real projectile with the bow's whole damage, so both can hurt one mob; only the first is an item (`ThrownProjectile.Conjured` marks the others: gone where they land, in no save), so a volley never makes ammo. Its `pin` (`effect`, `seconds` 0.1..5) is put on the first mob that two arrows of one **full** draw strike (`Entities/ArrowVolley`), through `HoldResistance`: bosses and minibosses take none, a big mob a share, and nothing is held again within `TraitEffectConfig.HoldRestSeconds`. A **webshot bow**'s `webs` (`min`..`max` 1..8, `seconds` 0.5..30, `radius` 0.5..4; a `WebShot` on the profile and on each arrow it shoots) strings temporary webs where its arrow strikes a mob or lands, authoritative only (`Simulation/Dens/TempWebs`): that many `temp_web` cells in the open cells (air, or a non-fluid a placement could take over) nearest the hit within the radius, with a little shuffle. A `temp_web` is a real cell with the cobweb's `movementSpeed` and `fallSpeed` (so it holds a body on every side, a server's probes included), `targetable` false (every ray walks through it, so it is never outlined or mined, and a placement aims past it and takes its cell over through `replaceableByPlacement`) and an empty model (`models/block/empty.json`): `ObjectPasses.RenderTempWebs` draws each as the cobweb's cross a little off its cell's grid (`TempWebs.Pose`), springing open over `SpreadSeconds` and drawing shut over its last `CloseSeconds`. Its state byte is its life in quarter seconds, so a client that hears of the cell (`ClientMirror` hands every cell change to `TempWebs.NoteCell`) draws it alike; the server clears each once its life runs out and slows every mob but a spider caught in one (`slowness`, `SpiderDenConfig.TempWebSlownessScale`); the lives left ride `stations.json` (`StationSaveData.TempWebs`). A **locust bow**'s `swarm` (`kind`, `min`..`max`, 1 to `SwarmConfig.MaxPerPlayer`) sends that many insects after the first arrow of each shot, the more the further the draw (`BowProfile.Swarm`; see "Called swarms" in `player-systems.md`) |
| `use.seconds` | seconds holding right-click takes before the use runs: the world charges a use pose (`PlayerModel.StartUseCharge`/`ThrowPose.WithUse`) and only runs the use at completion, so letting go early cancels it and spends nothing (`RightClickAction.TryBeginUseCharge`/`UpdateUseCharge`/`CancelUseCharge`, the twin of `ThrowAction`'s throw charge). 0 (omitted) keeps the old instant use. The firestarter's `useDelay` stays the cooldown after a use. A charge begins only when `Item.HasUseTarget` allows (the ignite items: a target the strike could light and a ready tool, so no wind-up plays at an unfinished pile), and other players see it (`NetIntentKind.UseCharge`, see `multiplayer.md`) |
| `holds` | `{"liquid", "ml", "emptied"}`: a whole container of a cold liquid (the creosote buckets): never part full, burns as long as its liquid does, and turns into `emptied` once a craft, a hearth or a tank took it (`Item.LiquidId`/`LiquidMl`/`LiquidEmptiedId`; implies `single`) |
| `insertSfx` | sound group played at a station when the item is put into it or onto it (fuel into a kiln or bloomery, ore into a quern, food onto a campfire, a hide onto a fleshing beam, salt rubbed into what hangs on a drying rack), heard by the players near (`BlockInteractions.SoundInsert`, `Item.InsertSfx`). Unset: a block's item uses its block's `insertSfx`, a fuel (`fuel` above 0) `insert_wood`, anything else `insert_stone` (`BlockSounds.InsertGroupForItem`); the hides, leather, clay, raw food and plants name `insert_soft`, salt names `salt`. An unknown group warns and uses the default |
| `use.sfx` | For `eat`, each client plays the group once per bite with the crumbs. For other poses the sound group plays at the user when the use is applied, heard by the players near (`WorldItemUse.DispatchUse`; the user's own client plays its own). A use that was made and failed sounds too (`ItemUseResult.Failed`/`Sounds`): every strike of a fire starter at something it could light plays `strike`, and the target then answers with what caught (`ignite`, the fuse) or with `ignite_fail` where the sparks died (`IItemUseWorld.StrikeFizzled`, played by the authoritative side for everyone near, the striker included). Unset, the action picks it (`Audio/ItemUseSounds.DefaultFor`: `heal` `eat`, `restore_mana` `drink`, `pickup_fluid` `bucket_fill`, `place_fluid` `bucket_pour`, `till` `till`, `ignite_campfire` `strike`, `plant_tree`/`grow` `place_plant`; the actions that set a block down are silent here and play that block's `placeSfx`). The bandage names `heal`. `none` silences a use; an unknown group warns and falls back to the action's |
| `rod` | a fishing rod (`RodParser` into `Item.Rod`, a `RodProfile`; needs a `heldModel`, whose tip (`HeldModel.Tip`: a `tip` locator, else the highest point) is where the line leaves, `RodProfile.Tip`): `castSpeed` (blocks per second the lure leaves at on a full wind-up, required) and `line`: `thickness` (model pixels, default 0.4) and `color` (default a pale cord). Its right-click casts and reels, crouched it opens the bait menu; see "Fishing" in `player-systems.md` |
| `bait` | the item can go on a rod's hook (`RodParser.ParseBait` into `Item.Bait`, a `BaitProfile`): `range` multiplies how far a cast lure draws fish from, `bite` how readily a fish at the lure bites (each 0.5..4, default 1). The worm, the crab claw, raw boar meat, raw venison and the slimeball are bait; see "Fishing" in `player-systems.md` |
| `use.block` | for `place_stack`, the stack block it builds; for `place_ingot`, the `ingot_pile` block; for `ignite_campfire`, the firepit block |
| `use.ingot` | for `place_ingot` the data block whose cast model is drawn for this item in a pile (`copper_ingot_block` ...; `hasItem: false`, never placed by a player). One with the `ingot_pile` renderer (copper, bronze, tin) is also what a structure template writes for a generated pile of that metal |

**Ingot piles.** `place_ingot` lays one ingot on an `ingot_pile` block (`renderer: "ingot_pile"`, `hasItem: false`, `needsSupport`, low `hitbox`, an empty loot table; `PlaceIngotItem`) or grounds a fresh one. Metals mix, so the contents do not fit the state byte (left 0): `IngotPileManager` (`Simulation/Ingots/`, `World.IngotPiles`) keeps the ingot item ids per cell in laying order, up to `IngotPileConfig.Capacity` (9 = 3 layers of 3 side by side with a gap, each layer turned 90 degrees). The chunk meshes nothing for the block (`ChunkMeshBuilder` skips the renderer); `StationPasses.RenderIngotPiles` draws each ingot's `use.ingot` model at native size. The hand and pile share a metal-specific child of `block/ingot`, centered in the cell with an eight-texel layer pitch at 32 px per block. A right-click with an empty hand (or a sneaking one, whatever is held) takes the last-laid ingot into the selected slot (`BlockInteractions.TryTakeIngot`, `Inventory.AddToHand`), clearing the block with the last one; a held ingot lays instead, so a lifted ingot ends the one-by-one pickup. The placement pop is skipped for the block (the entity pass draws the ingots, not the cube the pop would flash; `WorldRenderer`; `visual-examples/ingot-pickup.json`). A break (`BlockEditor`) or any other removal (the `Update` sweep: blast, lost support) spills every ingot as a drop and forgets the cell. Saved in `stations.json` (`IngotPiles`) and sent in the station snapshot (protocol 53); a client only predicts the block and waits for the snapshot. A **generated** pile (a forge hall's store and vault) is the metal's own block with the same renderer: `GeneratedIngotPiles` fills each one near a player that holds nothing yet with `GeneratedMin..GeneratedMax` ingots, hashed from its cell, on the authoritative side, after which it is a pile like any other. A template never sets one pile on another (`IngotPileTests`).

| `use.fluid` | the fluid block the action works on; must be a block with `fluid: true` || `use.result` | the item this one becomes on success; must be an item, and the two normally point at each other |
| `display` | how the item sits in the right hand: `rotation` as `[pitch, yaw, roll]` degrees (composed yaw, then pitch, then roll), `translation` in blocks of hand space (for a `blade`, where its grip sits), `scale` as a multiplier; omitted means `{"rotation": [-30, 10, 0]}`, i.e. upright over the hand with a slight sideways cant — the pickaxe yaws to 60 so a tip faces forward, the compass uses rotation `[-60, 0, 0]`, scale `0.67` and a lift to face back up at the holder |
| `blockDamage` | damage one left-click hit removes from a block's `hardness`, on a block the item is a right tool for (see the block `tools` row); on any other block a hit removes the bare hand's 0.5; default 0.5 (the bare-hand baseline). Independent of `tool`, which only gates *whether* the block may be mined |
| `flightTrail` | optional list of particles, `FireParticleKind` names (`flame`, `ember`, ...) or sprite particles of `data/particles` (each once, never empty, an unknown one refuses the item: `ItemLoader.ParseFlightTrail`): the particles a flying copy sheds along its path and bursts into where it ends (`Item.FlightTrail`, `ProjectileTrails`). The fire wisp's `firebolt` uses `["flame", "ember"]`, the `drift_seed` `["drift_fluff"]` |
| `missileEffect` | optional status effect a mob's missile of this item is made of (`Item.MissileEffect`, checked by `ItemLoader.ValidateGear`): sent back by a spell at a mob that shrugs it off (`Mob.ShrugsOff`), it glances off. `ember_shard` and `firebolt` are `burning` |
| `single` | optional, default false: the item never stacks; each copy is its own instance in the tools pool (`Item.Single`), as the saddle |
| `toolsTab` | optional: whether the item is listed in the Tools tab and takes its room (`Item.ToolsTab`). Omitted, `Item.TabCategory` decides: a tool is what has a `tool` block, an `attack` other than punch, a `bow`, `rod`, `staff` or `guard`, a `use.action` that works on something without spending the item (`till`, `configure_sides`, `filter_chests`, `tap_sap`), or a state of its own (`durability`, `use.result`, `single`, `crucible`); everything else is a material. The handsaw, the compass and the clock say `true`, since nothing else in their files tells. It never changes how the item stacks, and wearable gear may not set it |
| `hands` | optional, 1 (default) or 2; anything else refuses the item (`ItemLoader.ParseHands`): a two-handed item (`Item.TwoHanded`) disables the offhand while it is the selected item (`Inventory.OffhandUsable`, see "HUD" in player-systems.md). The `cinder_sword` uses 2 |
| `blade` | object, required on every `slice` and `sword` item (`Item.Blade`, a `BladeHold`, `Content/BladeParser`): `grip` (required), the `[x, y]` texel at the middle of the handle counted from the sprite's top left (a texel inside it, or the item is refused); `edge`, `left`, `right` or `both` (default), the sharp side looking from the grip toward the tip in the image (a blade sprite lies on its diagonal, tip at the top right, so `right` is its lower-right side); `flipped` (default false), the blade held turned half round about its own length, so the side that faced back faces forward in every pose. Wherever a blade is drawn in a hand (first person, the shoulder camera, remote players, the offhand, DevStudio, a mob's `held`) its sprite turns about the grip, so `display.translation` is where the grip sits in the hand and every display rotation, swing and guard turns it about the fist; all blades share one translation, `[0, -0.05, 0.08]`, and so are gripped the same way (`HeldItemPose.SpriteSpace`). A single-edged blade is turned half round by the wrist in any swing that would lead with its back (see "Leading edge" in `animation.md`), and its slice trail runs off that edge. Single-edged: the copper sword (`left`), the cinder sword (`right`, flipped, its hot edge forward at rest) the brood dagger (`right`, its convex edge, flipped) and the fang dagger (`right`, its barbed inner edge, flipped) |
| `guard` | optional object: the item guards when its holder raises it with a held right-click (`Item.Guard`, `ItemLoader.ParseGuard`): `staminaPerBlock` (required, above 0, at most the stamina pool), `raiseSeconds` (0.01..1, default `CombatConfig.DefaultGuardRaiseSeconds`), `blocksHeavy` (default false; a shield turns heavy blows too), `blocksProjectiles` (default false; a shield stops thrown and shot things too), `sound` (the block's sound group, default `CombatConfig.DefaultGuardSound`) and `raisedRotation` (`[pitch, yaw, roll]` degrees the raised guard adds to `display.rotation`, turning the item about the palm; default none: a sword's turns its flat to the front and lays the blade across the body, a shield's turns it from the forearm it is carried on to face the blow). Every sword and every shield has one; see "Guard" in player-systems.md |
| `whip` | object, with `"attack": "whip"` and only with it (`Item.Whip`, `Content/WhipParser`, a `WhipProfile`; the item needs a `heldModel`, the handle, whose `tip` locator the lash leaves from, and may not have an `entityDamage`): `range` (blocks, `WhipConfig.MinRange`..`MaxRange`, always shown in the tooltip) and `damage` (a full charge's), both required; `windupSeconds` (1) and `fullSeconds` (2); `segments`, `thickness` and `tipThickness` (blocks); `segmentModel` (required: one piece of the lash, a block long up from y 0 and a block wide, squeezed to size), `knotModel` with `knotEvery` (what sits on every so many pieces, centered on the origin, the lash along +Y) and `tipModel` (base at the origin, point toward +Y), Blockbench projects at the handle's scale; `soundPitch` (1). See "Whips" in entities.md |
| `heavy` | optional object, swords only: the charged heavy blow (`Item.Heavy`, `ItemLoader.ParseHeavy`): `chargeSeconds` (0.1..3), `damageFactor` (1..10) and `staminaCost` (0..the stamina pool), all required and all a full charge's: a blade let go sooner hits for less and costs less (`HeavyProfile.DamageFactorAt`/`StaminaCostAt`). See the sword in entities.md "Entities" |
| `swingSeconds` | optional, slice and sword items only, 0.2..2: the blade's own slice length (`Item.SwingSeconds`, `Combat.SliceSeconds`; the daggers swing quicker than the shared `PlayerModel.SliceDuration`), or a sword's first cut, its other swings and heavy blow stretched alike (`Combat.SwordPace`; the jaw blade's are slower) |
| `reach` | optional, blade items only (not punch), 1..`Combat.PunchReach`: how far the swing reaches (`Item.Reach`, `Combat.ReachOf`); the daggers reach a block short of the full 6 |
| `sweep` | optional object `{ "radius": 1..ScytheSweep.MaxRadius, "tag": "<block tag>" }` (`Item.Sweep`, `SweepProfile`), with `"attack": "scythe"` (`AttackPattern.Scythe`; only a scythe may have one, and a scythe without one, the `death_scythe`, strikes alike but reaps and cuts nothing, `cutBySwings` blocks included): a **scythe**. It owns the left click like a blade and mines nothing at all (`Mining.Refused`): every press, or the button held, is its one slow swing (`ReapSwing`, `SwordSwing.ScytheReap`, `ScytheConfig.ReapSeconds`; see "Scythe reap" in `animation.md`), which strikes the mobs it reaches once at its impact (`entityDamage`, set to its metal's sword's, up to `ReapTargets` over the forward hemisphere) and, at that same impact (halfway through the sweep from right to left), **reaps**: every block of the tag within `radius` columns and one cell up or down of the block under the crosshair (else of the cell `ReapAheadBlocks` ahead of the feet, `ScytheSweep.Center`) breaks, nearest first, each through the full break path (`World.ReapFor`, inside one `ChunkManager.BatchRemesh` so a chunk is meshed once for the lot instead of once per cell). A swing cut short before its impact reaps nothing, and the hotbar is locked while it is in flight (`LeftClickAction.IsBlowInFlight`). Authoritative only: a client sends the sweep as `NetAttackKind.ScytheReap` and asks for the harvest with a `Reap` intent right after it, which the server grants once per sweep (`ServerPlayer.TryReap`, protocol 110); the cut cells reach every client as cell changes. The metal scythes (`tags/scythe_harvest`: tall grass, ferns, shrubs and cobwebs, all plants a body walks through, never the turf they stand on), one per tool metal like the pickaxes: the head cast in `fired_mold_scythe` (copper, tin, bronze, lead, silver, gold; it melts back to the same 200 ml) or hammered on the anvil (iron, magmasteel, vulcanite; steel comes off hot and is quenched), hafted with a branch and two vines; the sweep widens with the tier (2, 3 from iron, 4 for vulcanite). `ScytheSweepTests`; `visual-examples/scythe.json` |
| `throwBolt` | optional `{"speed", "gravity", "seconds", "cooldown"}` (needs `throwDamage`): a click throws the item at once, with no wind-up, at that many blocks a second with that share of gravity for at most that long, and no sooner than `cooldown` seconds after the last (`ThrowBoltParser` into `Item.ThrowBolt`; `ThrowAction` paces the local player, `ThrowFor` a client's throws by the server's clock less `PlayerConfig.ThrowBoltSlackSeconds`). It is spent wherever it ends. The `drift_seed` flies as the drift spore shoots it |
| `explosive` | what a throw lights (needs `throwDamage`; not with `throwBolt`, `throwSticks`, `throwBlock` or `throwModel`): the block flag's `radius`, `damage` and `fuse`, plus `litTexture`, the sprite it is drawn as while the fuse burns, its spark glowing by the mask of the same name in `items_emissive/` (`ItemMeshCache.TryGetLit`); the fuse must end where `LitStick.SparkOnSprite` has it. `dynamite` |
| `throwSpeedScale` | > 0 (needs `throwDamage`, default 1): multiplier on the launch speed (`ThrownProjectile.LaunchVelocity`). The `javelin` uses 2 |
| `throwChargeNeeded` | 0..1 (needs `throwDamage`, default 0): the share of the throw charge a release needs. Letting go earlier cancels the wind-up and spends nothing (`Item.ThrowsAt`, read by `ThrowAction.ReleaseThrow` and, for a client's throw intent, `ThrowFor`). The `javelin` needs 0.5 |
| `spriteInHand` | `true` (needs `heldModel`): the copy carried in a player's hand stays the flat sprite and the model is what the item is everywhere else in the world: nocked on a bow, flying, stuck where it hit and lying as a drop (`Item.DrawnAsModel`, asked by `ItemMeshCache.TryGetShape` through its `inHand` argument, which the player's and a remote's hand and DevStudio's held preview pass). The arrow (`models/item/arrow.bbmodel`, built in Blockbench over MCP; placeholder, `USER_TODO.md`) |
| `petrified` | what the item turns back into in a fluid with `flow.restores` (`PetrifiedParser` into `Item.Petrified`, a `PetrifiedForm`), exactly one of: `item` (`item/apple`, `block/...`), `entity` (a file name under `assets/data/entities/`) or `key: true` (a Lost Garden's small key, only in an unsolved waterfall room). One of a pile at a time. `petrified_apple`, `_flask`, `_orb`, `_hummingbird`, `_bulb` (a thornling), `_key` |
| `shotOnly` | `true`: the item only flies off a bow (it is a bow's `ammo`, the arrow): `Item.IsThrowable` is false, so right-click never winds it up and a throw intent for it is refused (`ThrowAction.ThrowFor`); it takes no `throwDamage` (the bow sets the shot's damage) but may set `throwAligned` and `throwSticks`, which describe the shot copy |
| `shotDamage` | 0..1000 (needs `shotOnly`, default 0): what this ammo adds to the full-draw damage of the bow that shoots it (`Item.ShotDamage`, in `BowShot.Damage`). The `quill_arrow` adds 5; every bow names it as its `ammo` and the flint arrow in `alsoShoots`, so it is shot first |
| `throwSticks` | `true` (needs `throwDamage` or `shotOnly`): a throw of the item stays where it lands instead of becoming a loose drop (`ThrowAction.Land`/`LeaveInMob`). It is still an `ItemDrop`, with a `DropStick` state, so pickup, the entity snapshot and saves keep working. **In terrain** (`DropStick.Terrain`, only when the flight ended on a block, `ThrownProjectile.Landed`; one that ran out of life in the air drops loose): no physics or spin, drawn at its flight size along `ItemDrop.StuckHeading` through `AlignedRotation` (`ObjectPasses.DrawItemDrops`), its center placed back along the shaft so the tip is `ThrownProjectile.StuckDepth` inside (`StuckCenter`/`StuckImpact`); as it bites it quivers about the buried tip (`ItemDrop.ShownHeading`/`QuiverHeading`, a `MathUtils.DampedWobble` of `PlayerConfig.ThrowStuckQuiver*` on the drop's age, so a client's mirror, spawned at age 0, quivers too), and one that bit into tree wood (`ThrownProjectile.TryStruckCell`) shakes the canopy over it as an axe hit does (`TreeShudder.ShakeCanopy`, cosmetic: singleplayer and a client's copy of the throw, never a server); once a collector is in range after the landed-throw pickup delay it unsticks and flies in like any drop, and it falls loose when the block it hit is gone or a blast shoves it. **In a mob** (`DropStick.Body`, when the hit did not kill; a killing throw drops loose at once): it rides the host's body center and facing, cannot be taken, and `DropManager.ReleaseOrphans` (each `UpdateThrown`) lets it fall when the host is dead or no longer in the world. On the wire a drop entry's `Ammo` is the `DropStick` and its velocity field the heading (protocol 62; a client's mirror of a body-stuck one has no host and only follows the snapshots); a save records the heading of a terrain-stuck one (`DropData.Stuck`) and saves a body-stuck one loose. The `javelin` sticks; `visual-examples/javelin-stuck.json` films it, `visual-examples/javelin-trunk.json` (`VOXEL_TIME=147`) films one biting into an oak, and `StuckDropTests` locks the rules |
| `throwBlock` | A block (`block/pebble`, named like `use.block`; needs `throwDamage`) whose small cube a thrown copy is drawn as instead of the item's sprite (`ThrownProjectile.RenderId`, `ObjectPasses.DrawThrown`): `flint` flies as the pebble's stone cube and `obsidian` as the obsidian cube, the same stones they rest as on the ground |
| `throwSize` | 0.1..4 (needs `throwBlock`): the edge, in blocks, the thrown copy's cube is drawn at instead of a drop's size (`ThrownProjectile.Scale`); the mob-only `volcanic_boulder` flies as a 1.1-block magma cube |
| `throwModel` | An object: the 3D shape a **flying** copy is drawn as, and only a flying one, so the icon, the drop and the copy in a hand stay the sprite (`ThrowModelParser` into `Item.ThrowModel`, a `ThrowModel`; `ItemMeshCache.TryGetThrown`, asked only by `ObjectPasses.DrawThrown`, which the water mirror shares). `model` (required) is a Blockbench project authored like a `heldModel` (tip toward +Y, centered on the origin, skin embedded) that takes the flying sprite's place at the sprite's size, 16 units to its side; `flight` is how it turns in the air (`ThrowFlight`, `ThrownProjectile.Orientation`): `spin` (the default, about the vertical like a sprite), `point` (point first along its velocity, `AlignedRotation`) or `tumble` (end over end in the vertical plane it flies in, `TumbleRotation`, `PlayerConfig.ThrowTumbleRate` radians a second from a phase set by where and how it was launched). The turn is made of the item, the launch state and a flight clock a snapshot never restarts, all of which a client has, so a mirrored projectile turns like the server's with nothing added to the wire. A glowing item's model glows by its skin's brightness (bright texels fully, dark ones barely), and one mesh and one skin serve every copy in the air. Refused beside `heldModel` and `throwBlock` (which already shape a flying copy) and `throwSticks` (whose stuck copy would turn back into the sprite), with an unknown `flight` or a model that does not load. `ember_shard` (`models/item/ember_shard.bbmodel`, `point`: the hell casters', the ashcaller's and the Magma Elemental's bolts) and `bone` (`models/item/bone.bbmodel`, `tumble`: the Skeleton King's volleys, rain and slam shards, and bone shrapnel); both from `tools/generate-projectile-models.py`, placeholders (`USER_TODO.md`); `visual-examples/projectile-models.json` films them |
| `throwDamage` / `throwAligned` | `throwDamage` makes the item throwable (a charged right-click throw, damage at full charge, 0 for a harmless snowball); `throwAligned: true` (needs `throwDamage`) makes the thrown copy fly point first along its velocity (`ThrownProjectile.AlignedRotation`, the sprite's tip on its (1, 1) diagonal along the heading) instead of tumbling about the vertical, which is how the `javelin` flies. The same flag aims the item in the hand while the throw is wound up: `HeldItemPose.Aimed` turns the held matrix by `PlayerModel.ThrowAimWeight` (the cocked arm's weight on the throwing hand) onto the thrower's view through that same `AlignedRotation`, turning about the palm (the spot of the item its `display` puts in the hand stays there, the javelin's cord wrap), so a javelin is carried level over the shoulder and leaves pointing where it flies (the local and remote hands and DevStudio's `throw` mode share it). In first person the cocked hand is beside and behind the eye, so `HeldItemPose.FirstPersonAimShift` slides the aimed item along the aim and part of the way onto the line of sight (`AimedFirstPersonReach`/`Pull`, scaled by the first-person back shift, so the shoulder camera and remote players get none). A thrown 3D item keeps its in-hand size (`ThrownProjectile.ScaleOf`). `visual-examples/javelin.json` films it (the `throw` player action launches the selected throwable at full charge). Gameplay beyond the throw (pickup, durability, a recipe) is `F-4` |
| `entityDamage` | damage one punch or slice deals to an enemy (any `Mob`: a slime or a goblin); default 1 (the bare-hand baseline). A weapon raises it without needing a `tool` block (the obsidian dagger is `7`); it may be a fraction, each blow being rounded to whole points |
| `attack` | left-click attack behavior, an `AttackPattern`: `punch` (default; forward cone, hits the nearest one), `slice` (forward hemisphere, hits the nearest two, two-phase swing — the obsidian dagger) or `sword` (a three-swing chain: a diagonal cut and a rising back cut over the hemisphere, hitting the nearest three, then an overhead chop on the one target in the cone at the highest power with a heavier shove — the iron sword) or `whip` (held, one target, see `whip`). See `Combat`/`SliceCombo`/`SwordCombo`/`SwordSwings` |
| `bindsTo` | the waystone scroll (an item with `use.action` `discover_waystone`) this item becomes on a waystone its holder has discovered (`Item.BindsToId`): the papyrus paper, and the empty scroll itself |
| `wire` | the item can be strung between connectors: `{"flow": kW, "insulated": bool, "strand": "<texture>"}` (`WireParser`, `Item.Wire`; see electricity.md) |
| `cutsWire` | true: a right-click with it takes a hung wire down |
| `rail` | what the item is to the railway (`ItemLoader.ParseRail` into `Item.Rail`, a `RailRole`): `track` (rails: lays track, see railway.md), `cart` or `chest_cart` (set on track). Unknown values are refused |
| `spritesheet` | Item frames in row-major order with `cols` and `rows`. Optional `frames` defaults to the full grid. The `loop` mode advances at `fps` (default 8) and can change the silhouette, as in `wisp_ember`. The `heading` and `clock` modes share a single outline across all frames. A glow mask uses the same layout as the sprite. |
| `emissive` | optional strength (above 0, at most `BlockEmissive.MaxStrength`): the sprite (or held model) glows on its own wherever the item is drawn in the world - held, dropped, thrown, on a station - and feeds the bloom (`Item.Emissive`, `ItemLoader.ParseEmissive`). The mask is the sprite's namesake under `assets/textures/items_emissive/` (red channel, laid out like the sprite and its frames, `Item.EmissiveMaskPath`); without one the whole sprite glows. A `heldModel` or `throwModel` has its own, `<model>.glow.png` beside its `.bbmodel`, laid out like its skin (`HeldModel.GlowMask`); without one it glows by its skin's brightness, squared. Inventory icons never glow. See "Emissive textures" in rendering.md |
| `trail` | optional `{"color": [r, g, b]}`, sRGB 0..255: the color of the glowing slice trail the item's swings leave (`Item.TrailColor`; omitted, `TrailColorOrDefault` falls back to `ParticleConfig.SliceTrailDefaultColor`). Legal only on a `slice` or `sword` item; a trail on a punch item, or a color that is not three ints in 0..255, throws naming the file (`ItemLoader.ParseTrail`). The obsidian dagger is violet, the iron sword pale blue-white |
| `hitSwarm` | optional `{"kind": "scarab", "min": n, "max": n}` (a `SwarmKind`, `locust` or `scarab`): every landed hit with this blade calls that many insects onto the mob it hit (`Item.HitSwarm`, a `SwarmCall`, from `MobStrikes.StrikeMob`; `SwarmCallParser` refuses it on anything but a `slice` or `sword` item). See "Called swarms" in `player-systems.md`. The `pharaohs_khopesh` calls 2 or 3 scarabs |
| `shrapnel` | optional `{"count": n, "damage": d}`: a landed hit with this blade sprays `n` bone fragments (1..32) that each deal `d` damage (1..100) to the first other enemy they touch (`Item.Shrapnel`, a `ShrapnelProfile`). Legal only on a `slice` or `sword` item (`ItemLoader.ParseShrapnel` refuses it on a punch item and refuses a missing or out-of-range field, naming the file). A worn `bone_shrapnel` gear ability adds its own weaker burst to any weapon and raises this blade's by `ShrapnelConfig.TogetherFactor`; see "Bone shrapnel". The bone-breaker blade is `{"count": 6, "damage": 3}` |
| `age` | none | the age of the item's metal (`bronze`, `steel`, `magmasteel`; `Item.Age`): a player who makes one has reached it, and their interface its look (`launch-and-saves.md`). Every item of the three metals carries it |
| `slays` | optional bool, default false, blade items only (not punch): a landed hit kills what it lands on (`Item.Slays`), ruled on in one place, `MobStrikes.StrikeMob`, by `Mob.Slay` instead of `TakeDamage`; see "A blade that slays" in `entities.md`. The creative-only `death_scythe` (no recipe, loot or trade makes it) |
| `onHit` | optional `{"trigger": "on_hit", "effect": name, "chance"?, "scale"?}`, a gear-passive shape, or an array of them (`OneOrManyConverter`): a landed hit with this blade or tool puts each status effect on the enemy, each rolled on its own (`Item.OnHit`, applied in `MobStrikes.StrikeMob`; a thrown item puts none on). Legal only on a `slice`, `sword` or `scythe` item or one with a `tool` (`ItemLoader.ParseOnHit`). One that names `frostburn` also strikes what is weak to frost harder (`Combat.VersusFrost`); every effect name is checked at load (`ValidateGear`). The cinder sword is `burning`; the brood dagger (the broodmother's fang, `recipes/brood_dagger.json`) puts `venom` and `slowness` on together |
| `fuel.burnSeconds` | seconds one unit of this item keeps a kiln lit (coal 60; 1..3600). Writing the object is what makes an item kiln fuel — a kiln takes up to its `kiln.fuelCap` units of **one** kind at a time |
| `crucible.capacityMl` | marks the item a **crucible**: a vessel holding this many milliliters of metal, melted and pending together (100..10000). A crucible stores in the **Tools** pool, one instance at a time, because its contents ride on that instance's `ItemStack` as a `CrucibleComponent`: one `CrucibleMetal(MaterialId, MoltenMl, PendingMl)` per molten material it holds (copper and tin side by side in an alloy kiln, see "The kiln"), the capacity counted over all of them, plus `PendingInputId`, display-only, the last melt input charged in, so the kiln can draw what is waiting to melt; while the vessel stands in a kiln the same struct lives in `KilnState` instead, and taking it out writes it back onto a fresh instance (`CrucibleInventory.Add`). The stack carries no melt timer, so putting a crucible back into a kiln restarts the partial chunk it was melting |
| `crucible.heatproof`, `crucible.handle`, `crucible.emptyForm`, `liquidForms` | `heatproof` (default true) false keeps a vessel to cold liquids (a molten material with `hot: false`, such as latex): it never takes molten metal and never stands in a kiln. `handle: true` (every bucket) also keeps it out of kilns and crucible hearths whatever it holds, and hot metal in it never burns its carrier (`HotCarry`). `emptyForm` names the item the vessel turns back into once poured empty, and an empty vessel's `liquidForms` (`{"latex": "item/latex_bucket", "hot": "item/molten_bucket"}`, `hot` standing for every hot material not named itself) the item it turns into when it takes that liquid, so an iron bucket fills partially with latex or any molten metal up to its form's capacity while it still scoops water and lava as before (both buckets take `milk` too, and the wooden one no latex; `VesselLinkResolver`, `LiquidVessels`: `Judge`, `Fill`, `SettleEmpty`, `MayStandAsCrucible`). Liquids never mix in one vessel |
| `fluidLayer` | what a filled bucket shows over its sprite, which is only ever the empty bucket (`iron_bucket.png`, `wooden_bucket.png`): one of `bucket_fluid_1..3.png` (under half full, from half, full; `FluidLayer.LevelOf`). `{}` keeps the drawn water colors; `ramp` (four `[r, g, b]`, darkest first) recolors them step for step; `liquid` names the molten material a vessel by the ml shows where no contents are known, and what one with an `emptyForm` is made full of (creative, `/give`, loot; `LiquidVessels.FreshContents`, set by the `ItemStack` constructor; one saved empty loads as its `emptyForm`), and otherwise the contents pick the height and the material's own `ramp` (`data/molten/*.json`, required). A look is an item frame (`FluidLayer.FrameOf`), composed at load by `FluidLayerSprites`, so icons, hands, drops and the wiki share it; with `emissive` only the liquid glows, and only a hot one. Never recolor the three drawn files. `IronBucketTests`, `visual-examples/buckets.json` |
| `staff` | marks the item a **spell staff**: `{"slots": n, "tier": t, "tags": [..], "stages": s}`, slots 1..`SpellConfig.StaffMaxSlots`, tier >= 1, non-blank distinct spell part tags, stages 1..`SpellConfig.MaxStages` (default 1: how deep a bound spell may nest payloads, `StaffItem.MaxStages`; the crystal staff holds 3), `"reagents": r` 0..`SpellConfig.MaxReagentSockets` (default 0: reagent sockets per stage, `StaffItem.ReagentSockets`; wooden 1, crystal 3) (`ItemLoader.ParseStaff`, shape only: spell parts load after items). Builds a `StaffItem`, stored in the **Tools** pool one instance at a time, because each slot's bound spell recipe rides that instance's `ItemStack` as a `StaffComponent` (the part keys `<kind>/<name>` per slot plus the selected slot, immutable). `StaffBinding.TryBind` binds a recipe only when MG-2's `SpellRecipe.Compile` finds it valid against the staff's tags (a part passes when any of its tags is allowed), so a tier gates its parts by tag; `Clear`, `Cycle` (wrapping) and `Select` exist; Left Ctrl + wheel cycles the held staff's slot through `HeldStaff` and the server-owned `SelectStaffSlot` inventory action, and the spell table binds and clears a slot (`HeldStaff.TryBind`/`TryClear`, through the server-owned `BindStaffSlot`/`ClearStaffSlot` inventory actions, see "Spell table"). Right-click casts the selected slot (see the **Cast** intent). Saved in `player.json` and carried in the inventory snapshot as `ToolData.Staff` by part key, never id, and re-bound on load against this run's parts (what no longer binds is dropped with a warning). Crafting consumes the least-bound instance first. A Q-dropped instance keeps its components in the drop payload, including spells and crucible metal. May not declare `use` or `crucible`; the tier is shown in the tooltip |
| `restoresMana` | the share of the mana pool one use restores, in (0, 1]; required with, and only legal with, `use.action: "restore_mana"` (`ItemLoader.ParseRestoresMana`; `RestoreManaItem`, `PlayerMana.TryRestore`; the `mana_draught`) |
| `drink` | `{"effect": name, "seconds": s, "returns": item?}` (or a sip out of a vessel, below), required with, and only legal with, `use.action: "drink"` (`DrinkParser`, `DrinkItem`, `DrinkProfile`): gives the drinker that status effect for `s` seconds (at most `StatusEffectConfig.MaxDurationScale` times its own duration, checked at load), spending one. Refused, and not spent, while the effect is still on them, or in creative or flight (`IItemUseWorld.Drink`: the authoritative side applies it, a client only predicts the spend, since its effects are the server's mirror). `returns` is the empty vessel left in the hand (`item/tea_cup`), or at the feet with no room for it. The `cloud_tea` and the `pod_cordial`. **On a `crucible`** it is `{"liquid": "milk", "ml": 100, "heals": 4}` (`SipProfile`, `CrucibleItem.Sip`): one held right-click that no block or animal takes drinks `ml` of that cold liquid and heals, at full health too; with less than `ml` left nothing starts, and an emptied bucket turns back into its `emptyForm`. Both milk buckets, a quarter bucket a sip. Either way one press is one drink (`UseEndsHold`), posed by `UsePose.Drink` (see "Eating" in `animation.md`) |
| `heals` | the health one use restores, 1 or more; only legal with `use.action: "heal"`, where leaving it out heals `PlayerConfig.BandageHealAmount` (`ItemLoader.ParseHeals`, `HealItem.Heals`) |
| `heldModel` | optional Blockbench project path (like `texture`, e.g. `assets/models/item/javelin.bbmodel`): a **3D item**. The sprite stays the icon (inventory, hotbar, quest icons, the flat copies lying in stations); every in-world draw (the player's and a remote's hand, a mob's held item, the thrown copy, the drop, DevStudio's held preview) asks `ItemMeshCache.TryGetShape`, which returns the model's mesh and embedded skin instead of the extruded sprite. `Content/Models/HeldModel` (GL-free, loaded by `ItemLoader`) flattens the project's cubes and meshes into one rigid shape, including element and group rest rotations; the mesh is baked through `HeldModel.ToSpriteSpace` so the model **stands in for the sprite in the sprite's own space**: author it upright, tip toward +Y, centered on the origin, 16 units to the block (the sprite's side), and its +Y axis lands on the sprite's (1, 1) tip diagonal. `display`, `throwAligned`, a mob's held transform and the drop spin therefore pose it exactly as they would a blade sprite. The `javelin` is the first (built in Blockbench over MCP; placeholder, `USER_TODO.md`). A model may name the point something leaves it: a Blockbench **locator** called `tip` (`BbmodelData.Locators`, `HeldModel.TipLocator`), read as `HeldModel.Tip` and, in the sprite's space, `HeldModel.TipInSpriteSpace`; without one the tip is the model's highest point. A fishing rod's line and a staff's magic leave from it (`Magic/Tip/StaffTip`, see "The staff's tip and the aim rule" in `spells-and-effects.md`). Groups named `petal_*` are the petals of a blossom, each with its origin on the petal's hinge: `HeldModel.Petals` keeps them apart (`HeldPetal`), and in a player's hand `PlayerPasses` turns them outward by `PlayerModel.BlossomOpen` (open through a cast's gesture and while a spell is charged or a channel held, for remote players too; every other copy is closed). The living staff has six. The staffs (`wooden_staff`, `crystal_staff`, `living_staff`) are 3D items with a `tip` locator: a new staff needs only its `.bbmodel` (upright, head up, the locator at the head), the `heldModel` line and a `display` block tuned in DevStudio (the staffs share `rotation [5, -90, 52]`, held upright and a little forward), for every staff alike; their icons are to match the models (placeholders, `USER_TODO.md`) |
| `model` | optional `block/<name>` model under `assets/models/`, baked into `Item.BakedModel` so the item can be drawn as real 3D geometry while it sits inside a station (the crucible standing in a kiln's hearth). The sprite stays the inventory icon; this only adds a mesh |
| `modelOnlyInHand` | `true` (needs `heldModel`, refuses `spriteInHand`): the model is only what a player's hand carries, and the drop and every other copy in the world is the flat sprite (`Item.DrawnAsModel`): the open Codex Arcana, whose model is far larger than a sprite |
| `modelInHand` | `true` (needs `model`, refuses `heldModel`): the copy carried in a player's hand (first person, the shoulder camera, a remote's hand, DevStudio's held preview) is that block model instead of the extruded sprite: `ItemMeshCache.TryGetShape` with `inHand` returns the baked mesh (centered on the origin like the sprite, `Primitives.CreateBlockModel`) and the block atlas the cache was built with (`ItemMeshCache(blockAtlas:)`; the UI's icon cache passes none and keeps the sprite). It stands in the sprite's place, so `display` poses it in the hand (and DevStudio's display editor tunes it). The sprite stays the icon, the drop and the thrown copy. The `crucible`, carried as the very bowl that stands on the ground (`block/crucible`); see "Casting" in `recipes-and-metalworks.md` for its pour |
| `hangsInHand` | `true` (needs `standsAs`, refuses `modelInHand` and `heldModel`): every bucket. The copy carried in a hand is the block it stands as (`Item.HandModel`), hung upright from the fist by its bail (`HeldItemPose.BailMatrix`), brought to the mouth by a drink (`EatingPose.Raised`) and tipped about the bail by a pour (`PourPose.Tipped`); what a vessel by the ml holds is drawn in it as a pool (`PoolBowl.Bucket`). The sprite stays the icon and the drop |
| `tool` | optional mining numbers: `power` (the item's mining *tier* — the number a block's `tools` requirement is compared against, default 0.5, the bare-hand baseline; it is **not** a damage number, damage is `blockDamage`) and `hitDelayMs` (milliseconds between hits, for both punches and block hits; omitted, a punch takes 600 ms and a block hit 300 ms) and `mineDelayMs` (the block-hit gap alone, when it differs: the `bronze_hammer` works the anvil every 2.5 s but mines every 275 ms). Writing the object marks the item as a tool; which block `tools` tags it satisfies comes from the tag files, not the item — `assets/data/tags/pickaxe.json` listing `item/primitive_pickaxe` is what makes a block gating on `"pickaxe"` accept it (`Mining.CanMine`); the `bronze_hammer` is listed there too, and a member of the `hammer` tag crushes what it breaks (`BlockEditor.RemoveBlock` -> `DropManager.SpawnLoot` with `crush`: a block the quern takes comes out as its crush result, a stone as four pebbles and cobblestone as gravel, and otherwise each rolled drop a quern recipe takes comes out as that recipe's result, a malachite chunk as crushed copper, `DropManager.Crush`). Bare hand and non-tool items punch at the 600 ms default and mine at the 300 ms block default, and creative ignores the gate |

Both names resolve like a loot entry (`block/` / `item/` prefixes pin the namespace).
`ItemLoader.ValidateItemUses` runs after the blocks are loaded and throws, naming the file,
if the fluid is not a fluid block or the result is not an item. A successful use goes through
`Inventory.MorphTool`, which turns the tool instance into its result in place, so every hotbar
slot holding that bucket flips with it and scooping and pouring alternate on the same button.
Other item actions request input spending only after their effect succeeds: a selected stack loses
one unit, while a saved selected instance is removed with its hotbar and offhand references; a
refused effect and a creative use spend nothing.
A `pickup_fluid` item scoops the fluid it names into its `result`, but an empty bucket also
scoops any other fluid that has its own full bucket (lava becomes `item/lava_bucket`) — the
pour side is what decides the pairing, so new fluids only need a `place_fluid` item to be scoopable. One with
`use.onlyFluid` (the `wooden_bucket`, three planks and two vines by hand) takes the fluid it names and no other
(`Item.OnlyItsFluid`).
A `place_fluid` item pours its fluid and turns into its `result` (the empty bucket), except in creative mode, where it
stays full (`BucketPlaceItem`, `BucketPourTests`). Spent as a recipe ingredient it leaves that empty bucket too
(`Item.CraftRemainderId`; `InventoryCrafting` refuses a craft that leaves no room for it; `CraftRemainderTests`), so the
temporary plastic recipe returns the oil bucket's iron bucket.
`Item.TargetsFluids` (true on `BucketPickupItem`) makes the selection
raycast include fluid sources only while a `pickup_fluid` item is held — otherwise water is
aimed straight through, and mining refuses fluid cells regardless.

### Loot schema (`assets/data/loot/<name>.json`)

```jsonc
{
  "pools": [
    {
      "rolls": 1,                    // int, {"min":1,"max":3}, or {"provider":"pebble_count"}
      "chance": 0.15,                // the whole pool is skipped otherwise; default 1
      "state": 1,                    // only for a broken cell whose state byte is this (a staged block's stage); default any
      "outsidePyramid": true,        // only where no desert pyramid holds the loot's cell (a surface mummy); default anywhere
      "entries": [
        { "item": "cobblestone", "weight": 1, "count": 1 },  // count: int or {min,max}; weight default 1
        { "empty": true, "weight": 3 }                       // weighted nothing
      ]
    }
  ]
}
```

An `item` name resolves against blocks first, then items; a `block/` or `item/` prefix pins it to
one of the two, so a table that means the item says so whenever a block of the same name could
exist: `leaves.json` (shared by every `*_leaves` block) and `wood.json` (the thin-wood band of the
`tree_wood` logs) both write `"item/branch"`, which keeps the stick an item even beside the
`branch_pile` block. The only roll-count provider is `pebble_count`
(`PebbleGenerator.CountAt(x, z)` at the loot context's cell).

Every destruction path rolls through one place: `DropManager.RollLoot` (a block with no table
drops itself, `LootTable.None` drops nothing) and its spawning wrapper `SpawnLoot`. Mining
(`BlockEditor.RemoveBlock`), blasts (`BlastCrater`), felled trees (`TopplingTree.TakeDrops`) and
decaying leaves and crumbling orphaned wood (`LeafDecayManager`) all go through it, with the
cell's state byte in `LootContext.State` so tree wood picks its thickness band, so a block's
yield never depends on how it came down.

A loot entry must have an item form (`Inventory.CategoryOf`): a `hasItem: false` block named in a table could never be
picked up and would warn "Inventory full" at everybody who came near. `DropManager` spawns no such drop, a saved one
included, and the warning (`DropManager.BlockedCollectors`) counts only a drop that could be taken now
(`ItemDrop.IsTakeable`) and that the pool has no room for (`InventoryFullWarningTests`).

### Model schema (`assets/models/block/<name>.json`)

Machine and workstation faces use one tile per block on both axes. A 32-pixel tile gives two texels per model
unit. Default UVs repeat across large surfaces. For a fitting, crop a region of the same width and height as
the face, swapping dimensions for a quarter-turn. `WholeModelTests` checks the baked edge lengths against
their UV spans, including the rotated parts.

Minecraft Java block-model format, i.e. what BlockBench exports: `parent` (chained, cycles
rejected), `textures` (`#var` refs, child entries overriding the parent's) and `elements[]` with
`from`/`to` in 0..16, optional `rotation {origin, axis, angle, rescale}`, `shade`, and `faces`
carrying `uv`, `texture`, `cullface` and `rotation`. A power block's model may name moving **parts**: a top-level
`"parts": { "<name>": { "motion": "turn" | "slide" | "rock" | "squeeze" | "grow", "axis": "x" | "y" | "z", "origin": [x, y, z],
"ratio", "travel", "drive": "network" | "work" | "load" | "unit", "curve": "crank" | "sine" | "hammer" | "stamp" | "puff" | "press",
"offset", "rest" } }` and `"part": "<name>"` on each element that belongs to one (`ModelPart`, `ModelPartParser`, which
refuses an unknown part name, a slide, rock or squeeze without `travel` and a squeeze outside 0..1; `BakedQuad.Part`).
The defaults are a turn about z through the cell center (origin `[8, 8, 8]`, in the model's 1/16 units) at ratio 1,
driven by the network: `"parts": { "rotor": {} }` is a plain rotor. `travel` is 1/16 units for a slide, degrees for a
rock and the share squeezed away (toward the origin, along the axis) for a squeeze; `ratio` multiplies the turn or the
cycles (a saw blade's 3, a gearbox's fast end 2, a cam shaft's 0.5); `drive: "work"` follows the machine's work cycle
instead of the network's angle (one turn of a hand-turned station); a `grow` takes only `drive: "load"` or `"unit"`, how much
material a spinning wheel or a loom holds and how far it is worked, and stands at that share of its length from its origin
(not drawn at 0, and left out of the block's pop and pieces, `BakedModel.Emptied`); `offset` shifts the part along its curve (three stamps a third apart) and `rest` is the
point of the cycle at which the part stands as the model draws it, so the authored pose is one frame of the motion.
An element without a part is the block's still housing. A part's face must not lie in the same plane as a housing face
looking the same way (the two are drawn by different passes and would z-fight): inset one of them. Parts have no
effect on a block without a `power` or a `handStation` object. `tintindex`, `display`, `ambientocclusion`
and `gui_light` are ignored. Texture refs are normalized by stripping `minecraft:` and any
leading `block/` or `blocks/`, then looked up as an atlas tile.

Minecraft's face names map onto the engine's face indices (`Chunk.CubeFaces`) as
`north` = -Z = 0, `south` = +Z = 1, `west` = -X = 2, `east` = +X = 3, `up` = +Y = 4,
`down` = -Y = 5.

Four built-in parents mirror Minecraft's byte for byte, so a BlockBench export referencing them
works unchanged: `cube` (six faces, `#north #south #east #west #up #down`), `cube_all` (all six
`#all`), `cube_column` (`#end` on up/down, `#side` around) and `cube_bottom_top` (`#top`,
`#bottom`, `#side`). `ContentRegistry.BakeModels` self-checks at startup that all four still bake
to six full faces.
