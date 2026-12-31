# Content schemas

Ids are `ushort`s: id 0 is air, then blocks sorted by file name, then items sorted by file name. Blocks and items share up to 65,535 ids and the registry throws on overflow. The per-block state stays a byte. Every content error names the file it came from. Files tolerate comments and trailing commas.

## Block (`assets/data/blocks/<group>/<name>.json`)

Only `model` is required. Commonly used fields:

| Field | Meaning |
|---|---|
| `model` | A `"block/cube_all"`-style path, or an inline model object |
| `name` | Display name (defaults to the file name) |
| `description`, `lore` | The tooltip's text and the Field Guide page's text, both shown on the wiki. `"guide": false` keeps a block or item out of the Field Guide |
| `hardness` | Damage the block absorbs before breaking (default 5; 0 breaks on first contact) |
| `requiresTool` + `tools` | The tool tag and minimum tier needed, e.g. `{"pickaxe": 1.0}` |
| `solid`, `friction`, `movementSpeed` | Collision and movement feel |
| `light.emission`, `light.color` | Block light 0 to 15 and its color |
| `cutout`, `translucent`, `occludes`, `sway` | Rendering behavior |
| `biomeTint` | Color the block by climate (grass or foliage palette) |
| `renderer` | `model` (default), `tree_wood`, `pebbles`, `branch_pile`, `snow_layers`, `fluid`, `quern`, `multiblock`, `multiblock_part`, `pane`, `pipe`, `beam`, `ingot_pile`, and more (`building_site`, `crate`, `signpost`, `track`, `wire`...) |
| `multiblock` | What a structure is built from: a `source` block filling a cube, or a `key` and `layers` for any shape and mix, and an optional `fitting` item it is finished with |
| `stepSfx`, `breakSfx` | Footstep and breaking sounds, when not those of `sfx` |
| `barrel`, `drying` | A barrel's capacity and dry stores; a drying rack's capacity and pegs |
| `facing`, `open`, `upperHalf`, `wallBlock` | Rotation, openable and two-cell blocks |
| `power`, `pipe`, `kiln`, `arcanaWork`, `workstation` | What a machine or station block does |
| `chest` | Slots, skin, loot table and lock of a chest |
| `loot`, `sfx` | Drops and sound group |
| `explosive` | What fire or a blast sets it off as: radius, damage and fuse |

When a block must behave differently, add a **data flag** that call sites read, instead of another per-id branch in code.

## Models (`assets/models/block/<name>.json`)

Minecraft Java block-model format: `parent` (chained), `textures` with `#var` references, and `elements` with `from` and `to` in 0 to 16, optional `rotation`, and `faces` with `uv`, `texture`, `cullface`. The four built-in parents match Minecraft byte for byte: `cube`, `cube_all`, `cube_column`, `cube_bottom_top`. Faces name the engine's directions: north is -Z, south +Z, west -X, east +X.

## Item (`assets/data/items/<group>/<name>.json`)

`name` and `texture` are all a plain pickup needs. Optional: `use` (right-click action), `display` (held pose), `heldModel` (a 3D model in the hand), `blockDamage`, `entityDamage`, `attack` (`punch`, `slice`, `sword`), `tool`, `durability`, `fuel`, `crucible`, `staff`, `guard` (a sword or shield that blocks), `heals`, `throwDamage`, `rarity`, `hands`, `bow` (ammo, speed, damage, the drawn string), `rod`, `whip`, `drink`, `bait`, and `age` (the material age that making it brings a player to).

Gear carries an `equip` object: `slot`, `armor`, `modifiers`, `set`, `abilities`, and its shares against the weather, `warmth`, `cooling` and `deepCooling`. The set bonuses live in `assets/data/sets/<name>.json`.

## Recipes (`assets/data/recipes/...`)

| Kind | Location | Shape |
|---|---|---|
| Craft | `recipes/<result>.json` | `{ result, count, ingredients: [{ item or tag, count }], station, upgrade, site }` (`station` is the block it is made at, `upgrade` what that workbench must hold, such as `jaw` or `saw`; `site` has a player build the machine in the world, part by part) |
| Cook | `recipes/cook/<input>.json` | `{ input, result, count, cookSeconds }` |
| Crush | `recipes/crush/<input>.json` | `{ input, result, count, byproducts }`, or a mix: `{ ingredients: [...], machineOnly, result, count }`, which only the stamp mill grinds when `machineOnly` is set |
| Spin, weave | `recipes/spin/<input>.json`, `recipes/weave/<input>.json` | `{ input, inputCount, turns, result, count }`: `turns` whole turns of the spinning wheel or the loom a unit |
| Melt | `recipes/melt/<input>.json` | `{ input, fluid, amountMl }` |
| Cast | `recipes/cast/<result>.json` | `{ mold, fluid, amountMl, coolSeconds, result, count }` |
| Alloy | `recipes/alloy/<name>.json` | `{ result, parts: [{ fluid, ml }] }` |
| Bake | `recipes/bake/<input>.json` | `{ input or tag, result, count, cookSeconds }` (the kiln's bake chamber, which also takes every cook recipe) |
| Forge | `recipes/forge/<result>.json` | `{ input, inputCount, result, count, hits, extra, byproduct: { item, count } }` (the anvil; `extra` is a second thing laid beside the input) |
| Shape, Cut, Scrape | `recipes/shape/`, `recipes/cut/`, `recipes/scrape/<result>.json` | `{ input, inputCount, result, count, hits }` (clay by hand, leather on the leather table, hides on the fleshing beam) |
| Dry | `recipes/dry/<name>.json` | `{ input or tag, result, seconds, weight, catalyst: { item, count } }` (the drying racks; a rack holds its `drying.capacity` over the `weight`, and each piece takes its `catalyst` first) |
| Saw, Wash | `recipes/saw/`, `recipes/wash/<input>.json` | `{ input, result, count, byproducts: [{ item, count }] }` |
| Barrel | `recipes/barrel/<name>.json` | `{ liquid, liquidMl, input, result or resultLiquid, count, resultMl, seconds, working, verb }`, all per unit of the input |
| Dry burn | `recipes/dry_burn/<name>.json` | `{ input or tag, inputCount, result, count, seconds, liquidMl }` (the coke oven) |
| Coil, Cutter, Assemble | `recipes/coil/`, `recipes/cutter/`, `recipes/assemble/` | the spring coiler's and the cutter's one input a unit, and the assembler's `ingredients` |
| Quench | `recipes/quench/<input>.json` | `{ input, result, count, sfx }` (flour, right-clicked on water; `sfx` replaces the hiss; hot metal needs no recipe, it is thrown in) |

A kiln block's `kiln` object holds its station data: `fuelCap`, `meltSpeed`, `canAlloy`, an optional `fuels` tag, and
for a smeltery `vesselMl` (it holds the metal itself, no crucible) and `carburize` (`{ input, carburizer, result,
seconds, cap, tuyeres }`, bloom and coke into steel bloom).

Names resolve like loot entries, with `block/` and `item/` prefixes pinning the namespace. Craft files are named by result, cook files by input.

## Loot (`assets/data/loot/<name>.json`)

`pools` with `rolls`, `chance` and `entries` (`item` with `weight` and `count`, or `empty`). Every destruction path (mining, blasts, felling, decay) rolls through one place, so a block's yield never depends on how it came down.

## Entities (`assets/data/entities/<name>.json`)

`name`, `description`, `lore`, `hp`, optional `loot`, and an optional `model` (or `variants`). Sounds are `hitSfx`, `deathSfx`, `music` and a `voice` object (`idle` calls, `hum` and `wings` loops, and `clips`, which tie sounds to animation events). Behavior flags include `attitude`, `ambient` (a critter nothing can hurt), `immune`, `weakTo`, `miniboss`, `boss` and `homeTier`; `tame` (`items`, `chance`) and `mount` (`kind`, `seats`, speeds, `stamina`) make an animal tameable and rideable, and `milk` (`capacityMl`, `refillSeconds`) makes it one to milk. The Blockbench `.bbmodel` carries the rig and its animation clips. It may be built of cubes and meshes, with rest rotations.

## Tree species (`assets/data/trees/<species>.json`)

`wood`, `leaves`, `growth` (logic, signal energy, up probability, maturity steps), `thickness` (pipe model), `leafCluster`, `features` (roots, buttress), `lod` (far crown proxy) and an optional `worldgen` block with the placement gates. Trees are grown by a deterministic step-based engine and stored as plain blocks plus a state byte.

## Structure templates (`assets/data/structures/<name>.json`)

`kind` (`surface`, `underground`, `hell`, `sky`, the battle tower's `towerFloor` and `towerAltar`, or `room`), `weight`, a `palette` (a key to a block, or a block and its facing) and `layers`, bottom first, each a list of rows of palette keys (a space writes nothing, `.` writes air). Footprints are square, at most 17 wide and 24 tall; a template is turned a quarter at a time as it is placed.

A `room` is one room of a room `set`: layer 0 is its floor and its top layer its ceiling, `doors` lists its door cells (`side` and `offset` along the wall, never a corner), and `stairsUp` the cells whose ceiling opens to the room above. A layout joins rooms of one set door to door, rooms of different sizes leaving gaps, and stacks floors over the stair rooms; the basalt ruins in hell are built from the `basalt_ruin` set this way. A new room is a JSON file.

## Dungeons (`assets/data/dungeons/<name>.json`)

A room `set` sunk under the ground, with a `heart` room, `floors`, `maxRooms`, `cover`, `biomes`, and a way in: an `entrance` template over a rope shaft, or an `adit` tunnel from a slope. `mapIcon` and `mapLabel` put it on the map, and `banner` names it on the screen.

## Arcana and status effects

Everything magic reads lives in `assets/data/arcana/`:

| File | Contents |
|---|---|
| `aspects/<id>.json` | `name`, `adjective`, `color`, `group`, `opposite`, `studies`, `heart` (its spell form), `ring` (traits by strength), `greater` |
| `fusions/<id>.json` | `name`, `adjective`, `color`, `parents`, `ring`, `greater` |
| `traits.json` | Each trait's text and what one strength of it costs and adds |
| `moments.json` | Events that can be studied, with their aspects |
| `sources/*.json`, `families.json` | What raw things and whole families carry. Anything else derives its aspects from its recipes |

Status effects live in `assets/data/effects/<name>.json` with `durationSeconds`, damage over time, speed factors and block actions. A new effect is a JSON file, never a `switch` on its name.

## Quests (`assets/data/quests/<id>.json`)

`title`, `description`, `icon`, `page`, `pos` on the page, `parents`, and `requirements` (`{ type, item, count }` and the like; `anyOf` needs only one of them). `gateways` shows a quest on another page as well, and `readable: false` keeps its text secret until it is done. The pages are `quests/pages/<id>.json`. DevStudio edits the graph.

## Other folders

`tags/` (named lists of items), `block_families/`, `molten/` (metals and other pourable fluids), `particles/`, `look/` (hair, clothes and faces of the character page) and `railway/`.
