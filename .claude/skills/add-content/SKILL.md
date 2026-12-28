---
name: add-content
description: Add data-driven CSVoxelEngine content or create and edit models, skins and sprites. Covers JSON definitions, low-poly geometry, palettes, ID rules, common pitfalls and tests.
---

# Adding content (JSON, not C#)

`docs/agents/content-blocks-items.md` holds the full schemas. This skill is the procedure and the traps. Read the relevant schema table there before writing a file. Other schemas: trees in `docs/agents/trees.md`, recipes and molten materials in `docs/agents/recipes-and-metalworks.md`, spell parts and status effects in `docs/agents/spells-and-effects.md`.

## Where files go
| Thing | Path |
|---|---|
| block | `OpenGLTest/assets/data/blocks/<group>/<name>.json` (file name = id; the group folder only sorts) |
| item | `assets/data/items/<group>/<name>.json` (a spell staff is an item with a `staff` object) |
| loot | `assets/data/loot/<name>.json` (a block uses the table sharing its name unless `loot` says otherwise) |
| model | `assets/models/block/<name>.json` (Minecraft Java format; 4 built-in parents: cube, cube_all, cube_column, cube_bottom_top) |
| entity | `assets/data/entities/<name>.json` + `assets/models/entity/<name>.bbmodel` + skin png |
| tree species | `assets/data/trees/<species>.json` |
| molten / melt / cast / craft / cook / crush | `assets/data/molten/`, `recipes/melt/`, `recipes/cast/`, `recipes/`, `recipes/cook/`, `recipes/crush/` |
| tags | `assets/data/tags/<tag>.json` |
| spell part | `assets/data/spell/<kind>/<name>.json` (kind = `element`, `shape`, `modifier`, `trigger`) |
| status effect | `assets/data/effects/<name>.json` (HUD icon in `assets/textures/ui/`) |
| spell effect strip | `assets/textures/arcana/fx/<aspect>_body`, `_impact` or `shape_<name>` (`.png` + `.json`), written by `tools/generate-arcana-fx.py` and `tools/generate-spell-shapes.py`; see "Effect strips" in `docs/agents/spells-and-effects.md`. Something bright uses `"blend": "glow"`; `additive` turns white against the sky |
| sprite particle | `assets/data/particles/<name>.json` + its strip `assets/textures/particles/<name>.png` (square frames, 32 texels a block; see "Sprite particles" in `docs/agents/rendering.md`). Soft fire particles are for fire, smoke and dust only |
| block tile | `assets/textures/blocks/<group>/<name>.png` (sprites: `textures/items/<group>/`; a generator imports `tools/texture_folders.py` and names the flat path) |
| normal map / material tile | `assets/textures/blocks_material/<name>.png` (**never** in `blocks/`) |

`assets/**/*.json` is copied by a wildcard rule; a new asset *extension* needs a `<None Update>` entry in the csproj.

## Model geometry
**Use the shrine fox as the reference for mob redesigns** (`OpenGLTest/assets/models/entity/shrine_fox.bbmodel`,
`fox()` in `tools/generate-sky-fauna-models.py`). Preserve the original proportions, expression and posture
when they work. Give the main forms flat sides and stepped outlines. The fox keeps its slender build,
long muzzle and bent hind legs. Tapered ears, cheek markings and small eye highlights carry its expression.
Compare matching front and side views at gameplay scale and check a distinctive animated pose.
Keep the rig, pivots, clips and event timing intact when changing only the art.

Use a few offset boxes for bulk such as the buffalo's hump or the cloud sheep's fleece.
Avoid rounding the whole animal with many-sided rings or continuous curves. Use off-grid placement,
angled pieces, wedges and short tapers where they help features such as horns and joints read clearly.
Rounded facets can set a detail apart, as with the Antlered One's glowing sap growth.
Snap authored model rotations to multiples of **22.5°**. Leave animation interpolation smooth.
Use spikes sparingly and avoid repeating raw pyramids as decoration. Shape armor with overlapping
plates or blunt facets. For a curved fang or claw, join short tapered sections at a shared edge.

For Blockbench rigs, put each cube or mesh in a named group. Cubes use absolute corners. Mesh vertices
are relative to the element origin, with triangle or quad faces and per-vertex UVs in project pixels.
The importer supports element and nested group rest rotations. Check pivot placement in DevStudio
during movement, especially where angled pieces meet. Block JSON has a separate element rotation field.

## Model and sprite palettes
When creating or revising model skins, sprites or their generators, use **4–8 clearly distinct shades
per color family**. Combine colors freely. Reuse a swatch when two shades look nearly identical at
game size. Keep pixel edges crisp and choose highlights and shadows from the palette. Avoid smoothing
and continuous brightness noise. Draw sprites at their native resolution. For a 32x32 item, author
all 32 rows and columns so the contour can use single-pixel steps.
Keep outlines exactly one texel thick, including inner cuts and notches. Trace the final
silhouette after painting details and check for gaps and doubled corners at native scale.

For all sprites and model textures, keep saturation and contrast moderate for the material.
Use clearly separated midtones. Reserve strong value jumps and saturated accents for details
that need emphasis, such as a lit core. For oak, sample the existing plank sprite and reuse
the oak planks tile wherever it fits. Judge the palette under normal in-game lighting.

Keep a consistent pixel scale across the model. A 32x32 block tile maps to a 16-unit face
at two texels per unit on both axes. Use default block UVs or same-size crops for small faces.
Align details across seams and check narrow trim, edges and end grain for stretched pixels
and mixed pixel sizes in front and rear views.

Compare against the sprites in `OpenGLTest/assets/textures/items/`. The plank (`plank.png`) uses seven
browns. For multiple materials, see `iron_pickaxe.png` and `primitive_pickaxe.png`. Check the opaque
pixels in the exported PNG for stray shades before judging the lit result in-game.

### Drawing something good, not just correct
Learned over the aspect icons, the spell effects and the crystal blocks (2026-12), from what the user picked and rejected:

- **The existing idea done better usually wins.** Keep the subject and silhouette, and put the work into volume, color and
  texture. Do not add props or scenes to rescue a flat sprite. Draft that version first (A), then one new take (B).
- **Give it volume.** Shade from one light, upper left. For rocks, crystals, metal and shards, render a real convex solid
  (`solid3`, `turn3` in `tools/arcana_fx_forms.py`): flat facets, a lighter ridge where two meet, a dark line only on the
  shadow side where one part passes in front of another. Rim parts before overlaying them, but never outline the lumps of
  one body (a cloud's puffs).
- **Shift the hue along the ramp.** Shadows lean cool or toward the neighboring hue, lights lean warm or pale: sapphire runs
  navy, blue, cyan. One hue in seven brightnesses looks flat. The outline is the ramp's darkest shade, never black.
- **Texture follows the form**: threads along a crystal, growth bands parallel to its point, grain along steel. Per-texel
  noise reads as grit; when a face looks dirty, lower the noise before changing the shape.
- **Leave room for the glow.** Emissive and shiny blocks come out far paler in game than in the PNG. Keep the two lightest
  shades under about a tenth of the tile, and give a glowing block a `blocks_emissive/` mask with dark gaps, or it burns
  out to one white patch.
- **It must read at its real size and place**: effects are drawn as small as a third of a block, a tile repeats on a wall.
  Judge a tile as 2x2 and in the game, a sprite on dark, on grass and on sky.
- **Pixel Composer** is good for texture inside a shape (flame, smoke, foam, dust). Shapes come out better from code. The user
  wants to know plainly which part came from it. Its noise is committed under `tools/arcana-fx-src/` for reuse (`field`).

**Showing drafts.** Put now, A and B side by side, enlarged by whole texels, on one page or picture you open for the user, with
full paths. An animation is shown as a GIF at game speed, never as two frames. Say what each draft is and which one you
would take, wait for the pick, then install all picks in one commit. Drop a draft that fails your own look. Draft in the
scratchpad; once picked, move the drawing code into the `tools/` generator and compare its output with the approved pixels.

### Metal, glass and cylindrical parts
Use the approved item and fluid pipes in `OpenGLTest/assets/textures/blocks/` as the reference
for machine fittings. See `item_pipe.png` and `fluid_pipe.png`.

- Shade across the tube to suggest curvature. Give the lit shoulder a broad midtone, break the
  reflection into short stepped clusters along its length, and darken the underside and the
  contact shadow beneath each collar. Keep the brightest pixels sparse.
- Reuse the same blue-gray iron on matching sleeves and sockets. Worn brass identifies the
  item pipe. The fluid pipe uses an iron barrel and a small teal glass inset with an offset
  glint. Each material uses seven distinct shades here. Let the shading carry the shape
  without heavy outlines, continuous bright stripes or scattered noise.
- Paint for the visible UV area. These 32x32 tiles expose a 12-texel-wide cross. Check straight
  runs, ends and junctions in-game from above and the side. The highlights should follow the
  tube through each fitting, and both pipe types should be easy to distinguish at play distance.

## Placeholder art
If the tile, sprite, model or skin you add is a stand-in, record it in `USER_TODO.md` at the repo root
in the same change: one checkbox with the file path(s), what generated it (a `tools/` script, if any),
and what a replacement must keep (canvas size, alpha/cutout, the UV regions its model crops, palette
rules). Never leave a placeholder unrecorded. If a `tools/` generator wrote the file, remove or repoint
that generator too, or a re-run puts the placeholder back. Sound is not tracked there: a feature that
needs audio waits in `plans/TODO.md` (`M-26`).

## Procedure
1. **Prefer a data flag over code.** If the block must behave differently, add a field on `BlockDefinition`/`BlockType` and have every call site read it, instead of a `switch` on the block id. Hot paths read flat per-id mirrors (`BlockType.IsSolid`, `Emission`, ...), so new flags follow that shape.
2. **Ids are assigned, never chosen.** Blocks and items share one `ushort` id space (up to 65,535; id 0 = air, a block may not be named `air`), handed out by file name at startup, so a new file shifts the ids after it: never hardcode or persist a numeric id (saves and the wire name content or resolve it per run), and never write a test that counts ids. The registry throws on overflow at startup.
3. Write the JSON. Names in loot/recipes resolve blocks first, then items; use `block/` / `item/` prefixes whenever both could exist (`"item/branch"` vs the `branch_pile` block).
4. **New tile?** Tiles are atlas slices in sorted file-name order. Adding one renumbers later tiles, which is fine for code (it asks `TileOf(name)`) but never put non-tile PNGs in `blocks/`.
5. Build, then run a scripted visual check (`visual-verify` skill) for anything visible. A bad file fails **content load**, which fails every test through `TestContent`, and every error names its file.
6. **Stand-in art?** Record it in `USER_TODO.md` (see "Placeholder art" above) before you finish.

## Traps (all enforced by the registry, but cheaper to avoid)
- A non-full-cube model needs `light.passes: true` (default) or its cell and interior quads render black.
- A `cutout` block must not occlude. `translucent` forces occludes off.
- Partial-block textures are cropped, never stretched (`FaceTiles` crops); a new partial block needs no mining-pop work if its `FaceTiles` are sensible.
- `biomeTint` only on blocks that bake to a plain full cube, not translucent; overlay not on cutout. Textureless tint tiles must be gray (see the biome tint section).
- `multiblock` anchors/parts: `hasItem: false`, model authored in 0..32 units, no `cullface`, opening on north.
- Two blocks sharing a texture share its material (warned at startup).
- Fluids force `solid/castsAO/hasItem/needsSupport` off; `hardensTo` pairs live under `flow`.
- Tree species: `wood` must be a `tree_wood` block; two species may share a wood only if they agree on `thickness.rim`. Species with no `worldgen` block never generate.
- Entities: a new `Mob` kind's manager implements `IMobPopulation` and joins the world's `MobCaps` (the shared natural and hard caps); it gets no cap of its own.
- Recipes: cook and crush are one per input; craft files are named by result, reverse by `<result>_from_<ingredient>`; a cast must melt back into exactly what it took (`MetalworksRecipeTests`).
- Spell parts: every part needs a `costShare` in (0,1], a `complexity` >= 0 and at least one tag; `damageFactor`/`rangeFactor` only on modifiers; keep typical spells at 20-40% of `ManaConfig.StartMax`. What a spell does is data too, never a switch on a part name: an element's `impact` is a list of distinct flags (`ignite`, `freeze`, `thaw`, `prime`, `light`, `grow`) and only an element may carry one; `plant` (a loaded tree species) is element only and needs `grow`; a shape's `delivery` is `projectile` (the default) or `self` and only a shape may carry one. Every refusal names the file.
- Status effects: at most 8 files (`StatusEffect.MaxKinds`, every wire form is a byte mask; the id is the file-name order). `durationSeconds` is required; `tickSeconds` is required exactly when the effect has a `damageShare` or a `blocks` flag and refused otherwise; factors only slow, in (0,1]; the effect must do something; `particle` is a `FireParticleKind` name or a sprite particle of `data/particles`; `icon` a `.png` path. An element part's `effect` must name a loaded effect, and only an element may carry one.
- Status block flags: `flammable` never on a fluid or a multiblock cell; `freezesTo` only on a fluid and names a non-fluid; `meltsTo` only on a non-fluid and names another fluid. Flag only what a burn may safely remove (leaves, plants), never builds or stations.
- Tools tab: a new tool or weapon lands in the Tools tab (32 places) by its own fields; one whose JSON does not show it (the handsaw) says `"toolsTab": true`.
- Staffs: an item with a `staff` object (`slots` 1..`SpellConfig.StaffMaxSlots`, `tier` >= 1, non-blank distinct `tags`) stores in the Tools pool and may not declare `use` or `crucible`. It must be craftable (never loot only), and a higher tier needs more slots and a superset of the lower tier's tags. Their sprites are placeholders recorded in `USER_TODO.md`.
- Nothing teaches the old spell runes anymore (the new magic is `assets/data/arcana`, see `docs/agents/arcana.md`); a reagent (`spell/reagent/`, an `item` and a `count`) is never learned. A trigger needs `onHit` (`burst`/`chain` with a `radius`, `chain` with `targets`, or `payload`); an `aura` shape needs a `radius`.
- Mana items: `use.action: "restore_mana"` needs a `restoresMana` share in (0, 1] (`ItemLoader.ParseRestoresMana`), and no `use.result`, `use.fluid` or `use.block`. The one item is `mana_draught`, its sprite a placeholder recorded in `USER_TODO.md`.
- Spell stations: any block with `spellBuilder: true` opens the circle screen on right-click with a staff in hand (a JSON flag, no code, no block entity). It must have an item and be craftable. Do not give it a `material`: its tile is shared with the sapphire crystal, and two blocks sharing a texture with a material warn.

## Tests to extend
`ContentTests` (schema rules), `TreeSpeciesContentTests`, `KilnContentTests`, `MetalworksRecipeTests`, `ScrollSchemaTests`. Assert the **rule** the new content must satisfy; do not pin its literal values (see the `functional-tests` skill).
