# Recipes, cast molds and metalworks

Crafting, cook, crush, melt, cast, alloy and work-station recipes, the kiln, casting, the bloomery and anvil, the work
stations and leatherworking, hell and the barrier.

### Recipes, cast molds and metalworks

Crafting recipes live in `assets/data/recipes/<name>.json` as `{ "result", "count", "ingredients":
[ { "item" | "tag", "count" | "wear" } ], "station", "upgrade" }` (an ingredient with a `wear` is a tool that stays, see "Tools
a recipe wears"; DTO `RecipeDefinition.cs`, compiled by
`RecipeLoader.CompileRecipe` into a `CraftingRecipe`). The optional `station` names the block the crafter must stand near
(`CraftingRecipe.StationId`, the block a player holds, never a pair's other half; plans/TODO.md P-2): the craft needs it
within `PlayerConfig.CraftingStationReachBlocks` of the eye, either half of a two-cell station counting
(`CraftingStations.Refresh` fills `Inventory.NearStations`, which `InventoryCrafting.HasStation` checks for the list
and the craft; the row adds "at a <station>"). That reach covers `World.InteractionReach`, so a bench a click opens
always crafts. The local player rescans every `CraftingStationScanSeconds`
(`LocalPlayer.UpdateCraftingStations`, in `World.Update` and `World.UpdateClient` alike) and at once when the [E] panel
opens, which may pause the world, and a server rescans a player's own surroundings in
its world right before it judges a `Craft` intent (`IntentReplay`), so the gate is the server's. The **workbench**
(`workbench`, six oak planks and two logs; a pair two cells wide, see `sideHalf` in content-blocks-items.md) is the one
station: the hafting of every metal tool and weapon (bronze up to magmasteel, lead, silver and gold), the shields, the
bows, the chests (the wooden one too), the anvil and the clock need it; flint, copper and most wooden things stay
hand-made. The page's HIDE MISSING toggle (`GameSettings.HideMissingRecipes`, saved with the settings) leaves out, of the
list and its search, every recipe whose ingredients are not all on hand (`CraftList.Refresh`,
`CraftOptions.HasMaterials`); one that only misses its station stays. A right-click on either half opens the [E] panel on its crafting page (`BlockInteractions.TryOpenWorkbench`,
for any block a recipe names as its station; `RightClickOutcome.Workbench`, `InventoryPanelInput.OpenCraftingPage`)
whatever is in hand, after an upgrade in hand had its turn; a crouched click with a block places it. `WorkbenchTests`, the workbench case in `GameServerTests`; `visual-examples/workbench.json` (`VOXEL_TIME=147`).

**The crafting list** (`UI/Crafting/CraftList`, drawn by `CraftListRenderer`, clicked through `CraftingPanelInput`) has one
row per item, whatever number of recipes makes it: its name, how many it makes and where, and its parts at the right with
the count each takes, or in red how many of them are there. CAN MAKE NOW comes first, then MISSING PARTS. In survival an
item is listed once an ingredient of one of its recipes is on hand, in creative always; the page button counts makeable out
of listed items.
- *A click makes the item* (`CraftingPanelInput.ClickRow`, the one place that says what a row does): one craft, with shift
  all the stock and the room allow (`CraftOptions.Most`), with ctrl the "how many?" popup (`AmountPurpose.Make`). The row
  turns green and says "made 6, you hold 12".
- *A way* (`CraftChoice`) is a recipe with one item picked per ingredient. A row with several ways and none kept says "pick
  how to make it", and the click opens it instead (`CraftPick`): a line per recipe, and per part that varies a button for
  every item held of it, the ones that cover it first, the kinds not held as one dull box (`CraftWaysLayout`). A button
  makes it; a recipe with two such parts (the fishing rod) takes one pick of each. With one way possible there is nothing to
  ask.
- *The way is kept* (`Inventory.CraftChoices`, by item) when there was a choice, shown on the row and repeated by the next
  click; the arrow at the row's end, or a right-click, opens it again. When the kept way cannot be made any more the row asks:
  it never takes another by itself. Client and server keep it through the same `Inventory.Craft`, it travels in the
  inventory snapshot and is saved with the player (`InventoryData.CraftChoices`).
- *Slips*: rows keep their places for `UiConfig.CraftMadeSeconds` after a craft, the scroll follows the topmost row when they
  do move, and no click counts for `UiConfig.CraftSettleSeconds` after a move or while the list glides (`CraftList.Settled`).
- *A big machine* (`CraftingRecipe.BuiltAtSite`) says "build in the world" and its click gives the ghost, whatever is on
  hand (`CraftPickState.Site`, see "Building sites"); it stands under CAN MAKE NOW, and counts as makeable, once all its parts
  are on hand.
- One item picked for two ingredients must cover both (`InventoryCrafting.CanCraftBatch`).

`CraftChoiceTests`; `visual-examples/quick-list.json` (`VOXEL_TIME=147`).

**The steps to an item** (`UI/Steps/`, drawn by `RecipeStepsRenderer`, clicked through `RecipeStepsInput`) are a popup over the
inventory list that the [?] of a crafting row opens: what to gather and with which tool, each station with what goes in and
comes out, the item's own making last, all for one of it. It only explains and never crafts. The same [?], Esc or a click
beside it closes it (that click does nothing else); another row's [?] shows that item instead. It reads content and the
mirrored inventory only, so there is nothing on the wire.
- *Ways* (`StepWays`, built once from the content): every recipe kind as a `StepWay` (inputs, outputs, where), plus
  `StepSources` for what no recipe makes: blocks and the tool they need, ripe plants, creatures, milking and tapping, chests.
  What the data does not know has no line. A new recipe kind needs its lines in `StepWays`, or the steps miss it.
- *Which way* (`StepResolver`): the one the player flipped to, then the kept crafting way (`CraftChoices`), then the one that
  starts from what they hold enough of, then the simplest (`CostOf`: fewest steps, hand before machine, ground before
  creature, chest last). A step with other ways that lead to the item too has a button that turns it to the next; flips are
  remembered until the world closes.
- *No loops*: things are settled cheapest first and a way counts only once all it takes is settled, so nothing is made of
  itself (ingot and block) and the item is never an input. A flip or kept way that would need the item itself is passed over.
- *Ticks*: what is held also covers everything it was made of; the first step not covered is lit.

`StepResolverTests`; `visual-examples/recipe-steps.json` (`VOXEL_TIME=147`).

**Tools a recipe wears.** An ingredient with `"wear": n` in place of a `count` is a tool the craft uses but does not use up
(`CraftingRecipe.Ingredient.IsTool`): each craft spends n uses of its `durability`, over as many instances as it takes, the
most worn first, and one that runs out is gone. Everything that counts an ingredient counts it in `Ingredient.Units` (items,
or uses of a tool) against `InventoryCrafting.StockOf`: the crafting list, the batch, the craft and the server's replay of it. An assembler wears the instance in its chest alike (`AssemblerStock`). A tool puts
no metal and no aspects into the result (`MeltSalvage`, `RecipeMakings`). The loader refuses a wear on an item without
durability. No shipped recipe names one: the wirecutter is a workbench upgrade, and only an assembler's wire recipes hold it
as such an ingredient (`StationUpgrade.WornIngredient`, below); `WornToolCraftTests`, `AssemblerStockTests`.

**Workbench upgrades.** A station's block lists the `upgrades` it can carry (`BlockDefinition.Upgrades`, compiled by
`StationUpgradeParser` into `BlockType.Upgrades`, one `StationUpgrade` each: `name`, the `item` that sets it and comes
back from an old save, an optional `tag` whose members set it too, the card's `label`, the `model` / `sideModel` it shows on
the main or side half, and `assembler`: an assembler works its recipes too, wearing the tool in its chests); a recipe's optional `upgrade` names one (`CraftingRecipe.UpgradeIndex`, `RecipeLoader.CompileUpgrade`,
only with a `station` that lists it). Whether a placed station carries an upgrade is one state bit beside the facing
(`StationUpgrade.StateBit`, bits 2..7, so at most six; both halves of a two-cell station share the byte, which is
already saved and sent, and an old bench's bits are clear, so it loads plain). `CraftingStations.Refresh` puts each near
station's id and a `StationUpgrade.Key` per upgrade it carries itself into `Inventory.NearStations`, and
`InventoryCrafting.HasStation` checks the recipe's `StationKey`, so two benches with one upgrade each work one recipe
each but never pool them; the card says "at a Workbench with a saw" (`CraftingStations.Where`) and the status line asks
for it while it is missing. **Setting one** (`Interaction/Upgrades/StationUpgradeInteraction`, in the right-click chain
before the work stations): a right-click on either half with an item an upgrade takes writes the bit to both halves
through `BlockInteractions.WriteCellState` (the edit hooks: saved, journaled to every client, remeshed at once) and spends
one (`BlockInteractions.SpendStationInput`; creative spends nothing); one already set is claimed, spends nothing and
toasts on the clicker's own screen; anything else falls through and opens the crafting page. **The tool itself** (the exact
stack, with its uses) is kept beside the block in `World.Stations.StationTools` (`Simulation/WorkStations/StationToolManager`, keyed
by the main half's cell and the upgrade's name; saved in `stations.json`, sent with the works). The state bit alone says
whether an upgrade is there: a tool whose bit is clear is swept away, and a bit without a tool (an older save) stands for an
unworn one. **Wear**: a craft of a recipe naming an upgrade wears that tool by one, if it has durability, on the server and
predicted by a client (`Inventory.NearTools`, a `NearStationTools` filled with `NearStations` by
`StationUpgradeInteraction.RefreshNear`: of several benches in reach the most worn tool, then the first cell). A batch stops at
the craft that breaks it, and the broken tool leaves the bench with the usual sound. **The window**
(`App/StationToolsInput`, `UI/StationTools/`, `StationToolsRenderer`): a crouched right-click on either half that did nothing
else (a crouched block still places, an upgrade's item still goes on) opens a slot per upgrade the station lists; a click on
a tool takes it off, wear and all, into the inventory when it has room (`TryTake`, a `TakeStationTool` intent on a client),
an empty slot only says what goes there. Breaking the station drops its tools as they are (`DropManager.SpawnLoot`
reads the state byte and asks `UpgradeLoot`, so a hand break of either half, a blast or a pop all return them; the side half
drops nothing of its own; a creative break drops neither the bench nor its upgrades). Looks: `StationUpgradeModels` bakes
`4 * 2^n` facing shapes; an upgrade's model is the plain half's elements followed by its own, and a combination draws the
plain half and what each upgrade in it adds.
The workbench lists three: **`saw`** (`item/bronze_handsaw` or any `tags/saw.json` member, lying on the main half,
`models/block/workbench_saw.json`), which the woodworking recipes name: **sawing** (`recipes/plank.json`, any `log` tag
member into the sixteen `plank` items its stump split gives; `plank_from_hollow_log.json`, the eight of a hollow log, no
bark), every block-to-slab and block-to-stairs recipe, the door, trapdoor, fence, support beams, shaft, wooden gear and
wooden shield; **`jaw`** (`item/kings_jaw`, the Skeleton King's guaranteed drop, clamped to the side half,
`models/block/workbench_side_jaw.json`), which the equipment and accessories name: cloud boots, grippy gloves, goggles,
the focus ring, the reserve, wisp and bone charms; and **`wirecutter`** (`item/wirecutter`, two bronze plates and two planks,
128 uses, lying on the main half's top, `models/block/workbench_wirecutter.json`), which the wire recipes name. The bronze
handsaw has 512 uses (one stacked in a save from before it wore loads as unworn ones: `InventorySaveCodec.WasStacked`), the
jaw never wears; a better saw needs a line in `tags/saw.json` and a durability. `WorkbenchUpgradeTests`, `SawingTests`, the upgrade case in `GameServerTests`,
`visual-examples/workbench-upgrades.json`, `workbench-tools.json`.

**Taking inputs back out** (`Interaction/Stations/StationTakeOut`, `BlockInteractions.TakeOut`, in the right-click chain right
after a crouched orb vent). A crouched right-click takes every input out of the station aimed at, into the inventory, and
drops what does not fit at the player's feet; the work done on them is lost and what is finished stays for a plain click. It
is one path for all: each station's manager only lists what it gives up (`TakeInputs`, `TryTake`).
- **What comes out:** a quern's, wheel's or loom's material, a machine's stacks (`MachineKinds.HoldsInput`), a work station's
  stack and second input, everything in a barrel but its liquid (the finished leather too, and nothing while a recipe runs), what still dries on a rack or cooks on a campfire, a
  stump's log, an alembic's input, a bloomery's ore, fuel and heating metal, a coke oven's load (lit or not) and fuel, and a
  kiln's, stove's, boiler's or smeltery's unburnt solid fuel, unbaked and heating inputs, carburizer blooms and coke, and
  unmelted charge. A vessel stays in the hearth with its molten metal and the part of a piece that is melting
  (`CrucibleCharge.TakeUnmelted` with `keepSlivers`), and the fire burning now burns out.
- **What is in hand** does not matter unless its own crouched click works that station (`HasClickOfItsOwn`): a fire starter, a
  vessel at a furnace, a rack or a stump, anything at all at a barrel (only an empty hand takes out of one), a retort to fit, fuel and charge at a coke oven (all that fits goes in), a bake input that also
  burns at a kiln, and a work station's tool with a recipe to pick. Before it in the chain come a held block (it is placed,
  or fills a coke oven), a connector or wire, the wrench and an orb table's screen; a workbench holds no inputs, so its crouched
  click still opens the tool window.
- A crouched press works a station once (`IsHoldSpent`), so a held button does not go on to spin the wheel it emptied. The
  click is a plain `Use` intent: a client predicts it on its mirror and the server judges it.
`StationTakeOutTests`, `visual-examples/station-takeout.json`.

**Spinning and weaving.** Cotton becomes cloth on two one-block wooden stations, each made at a workbench from oak planks, a
`wooden_gear` and a shaft or two: the `spinning_wheel` spins two cotton or cloud wool into a `yarn` in two turns
(`recipes/spin/<input>.json`), the `loom` weaves four yarn into a `fabric` in four (`recipes/weave/<input>.json`). Silk keeps to itself: two `spider_silk`
make a `spider_yarn`, one rare `royal_silk` two `royal_yarn` (four turns), and four of either their own `spider_fabric` or
`royal_fabric` (six turns). Both folders
share the quern's schema with an `inputCount` and a required `turns`. They are the quern's own registry under another kind
(`handStation` on the block, `BlockType.HandStation`, `HandStationKind`; `QuernManager`), so a right-click, a shaft's end, the
pipes, the save, the wire (version 244: a quern's row carries its kind, how many of its input it holds and the turns done) and
the draw (`PowerConfig.QuernDraw`) are one code path. What differs: a click puts in as many as the unit still needs, a turn
counts only once all of them are in, and nothing is rolled: the last turn throws the product out. Pipes work their Fiber
and Output ports ("Item pipes and the wrench" below), so chest, pipe, wheel, pipe, loom, pipe, chest with a spinning shaft
against both stations makes cloth by itself. Broken, a station drops what it
holds. The material and the progress show on the model through parts that grow ("Machine motion" in `animation.md`). A recipe's
optional `model` (`block/spinning_wheel_spider_silk`) brings its own look: only the model's `load` and `unit` parts are drawn, in
place of the station's parts of the same name (`CrushRecipe.BakedModel`, `PowerPartPasses`), so a new fiber is a recipe, a model
with the wheel as its `parent` and a tile. Without one the station shows its own cotton and yarn. Both are
plain early stations, not steps of the machine ladder, and nothing on the way to them takes yarn or fabric
(`ProgressionReachabilityTests`). Every yarn stands in for spider silk through the `thread` tag (the bow, the fishing rod, rope, the
grippy gloves). Recipes take the tags `yarn` and `fabric`, never one kind, unless they mean the silk; the royal ones are listed last, so
a craft spends them last. Yarn binds the straw mat, and fabric goes into the low table, the sky quilt, the windmill's sails and
`bandage_from_fabric` (five from one, against four by hand from the cotton in it and six from a cutter).
Each has a turn sound one turn at speed 1 long, played once a turn (`wheel_turn`, `loom_turn`), and one for its product
(`wheel_done`, `loom_done`). `SpinningAndWeavingTests`; `visual-examples/cotton-yarn.json`, `silk-textiles.json` (every fiber and yarn on its station).

**A campfire's sticks** (`CampfireManager`, tuning `CampfireConfig`): the top stick of a lit pile burns for `BurnSeconds`,
charring from bark to black as it goes. Burnt through, it leaves the cell at once and crumbles for `CrumbleSeconds`; its ash
drops when that ends (the last stick's too, though its fire is out by then). A stick laid on a burning pile burns first, and the
one it covers keeps its time and its char until it is the top again (`Simulation/Fire/BurningPile`). `CharredStickPass` draws the
char as a skin over the sticks the chunk meshes, so a burning fire never remeshes, and the falling pieces as a pure function of the
crumble's progress. The sticks and the crumble are saved, and are in the station snapshot since version 276; a client only runs the
crumble on between snapshots (`CampfireManager.Animate`). `CampfireCookingTests`; `visual-examples/campfire-char.json`.

Campfire recipes in
`recipes/cook/<name>.json` as `{ "input", "result", "count", "cookSeconds" }`
(`CookRecipeDefinition.cs` -> `CookRecipe`, one recipe per input, enforced) and quern recipes in
`recipes/crush/<name>.json` (`CrushRecipe`, likewise one per input, or a `tag` in its place for one per member (`bones` into bone meal): the ore chunks into crushed ore, each stone block into four of its pebbles, cobblestone into gravel, gravel into sand and wheat or barley into flour; a hammer's break applies them too; an optional `byproducts` list of `{ item, count }` adds further drops to one crush, quern recipes only, listed by `CrushRecipe.Outputs`, which a hammer's break drops through `DropManager.SpawnCrushed` and a quern hands to its pipes first) and work-station recipes in
`recipes/<station>/<result>.json` (`forge` for the anvil, `scrape` for the fleshing beam, `cut` for the leather table,
`shape` for the potter's table) as
`{ "input", "inputCount", "extra": { "item", "count" }, "result", "count", "hits", "byproduct": { "item", "count" } }`
(`WorkRecipeDefinition.cs` -> `WorkRecipe`, one per result, `inputCount` and `hits` 1..64, `extra` (a second input laid
beside the stack) and `byproduct` optional; see "Work stations") and drying recipes in
`recipes/dry/<name>.json` as `{ "input" or "tag", "result", "seconds", "weight", "catalyst": { "item", "count" } }`
(`DryingRecipeDefinition.cs` -> `DryingRecipe`, one per input, shared by every rack; see "Drying rack"). Every name resolves
like a loot entry, with `block/` and `item/` prefixes pinning the namespace (`ContentFiles.TryResolve`), so
blocks and items are interchangeable as ingredients, results, inputs and outputs. Craft files are
named by their result, cook files by their input, and a reverse recipe by
`<result>_from_<ingredient>`.

A successful survival interaction transfers one accepted station input from the active hand into station state. Refused insertions and creative interactions do not spend it. The transfer also consumes a restored item instance and clears its hand references.

**Cast molds** are the worked example. No crafting recipe makes a mold: every raw mold (`mold_pickaxe`, `mold_axe`, ...)
is shaped out of three mudballs on the **potter's table** (`recipes/shape/mold_*.json`, see "Work stations": the table's
clay pool, its pattern list and the empty hand's held left button), and a raw mold put back on the table returns its
mudballs to the pool. A raw mold fires into `fired_mold_pickaxe` / `fired_mold_axe` by
right-clicking a lit branch pile with the mold hotbarred (`BlockInteractions.TryCookOrCollect` ->
`CampfireManager.TryPlaceFood`, `recipes/cook/mold_*.json`); a fired mold never goes back. They are all
`hasItem` slab blocks whose models under `assets/models/block/` are generated by
`tools/generate-mold-models.ps1` and never hand-edited: the script reads each sprite's alpha
silhouette (`assets/textures/items/mold_*.png`, copies of the copper tools — silhouette input only,
referenced by no JSON, since a block's icon comes from its baked model via `BlockCubeCache`), maps
it onto the inner 12x12 of the 16-cell top, greedy-merges the rim and pocket cells into box elements
and emits `cullface` only on faces that sit on the cell boundary — a cullface culls against the
*world* neighbor, never a sibling element, so the pocket walls carry none and always draw. Its
constants `$SlabHeight` (4), `$PocketDepth`, `$RimCells` and `$AlphaThreshold` sit at the top of the
file, and re-running is byte-identical until the real sprites arrive. The blocks set
`collidesByHitbox` with a `0..0.25` slab hitbox whose height must equal `$SlabHeight/16` X. Raw and Fired display names identify the two stages.
The generator uses `raw_ceramic` or `fired_ceramic` for the shell and the matching darker `_pocket` tile for the floor.
There are **twenty-two** of them now — pickaxe, axe, ingot, sword, ring, dagger, hammer, saw, scythe, hoe and gear, raw and fired — all generated by the same
script from the same constants.

**Nothing is crafted from a molten metal's ingot.** An ingot is a storage form (cast in `mold_ingot`, melts back
to the same ml) and no crafting recipe takes one (`MetalworksRecipeTests.NoCraftingRecipeTakesAnIngotOfAMoltenMetal`).
Metal reaches an item by being cast (iron, never molten, by being forged on the anvil instead): the heads (pickaxe, axe, sword), the ring (`copper_ring`, `tin_ring`, `bronze_ring`,
200 ml each, one `mold_ring` for all three metals), the dagger heads of the molten tool metals (`<metal>_dagger_head` in copper, tin,
lead, bronze, silver and gold, cast in `mold_dagger`, 200 ml; the iron, steel, rimesteel, vulcanite and magmasteel ones are forged of two
pieces of their metal; each is hafted like a sword head, see "Hafts" below, and no mold or anvil makes a finished blade) and `bronze_hammer_head` (`mold_hammer`, bronze only, 400 ml; the `bronze_hammer` is that head hafted) and
`bronze_saw_blade` (`mold_saw`, bronze only, 300 ml, its silhouette `mold_saw.png`;
the `bronze_handsaw` is that blade hafted like a bronze tool, 512 uses: it is set on a workbench, see "Workbench upgrades"). The ring doubles as the
generic metal part for everything else made of copper, tin or bronze: the bronze armor (cap 5, tunic 8, pants 7, boots 4,
gloves 4 rings), `clock` (4 pewter rings and a glass pane), `lantern`,
the `focus_ring` and `reserve_charm` (2 sterling rings and an amethyst or a jade; see "Lead, silver and gold").

**Hafts.** A metal head becomes a tool or weapon with a grip of its tier's material: tin, copper and lead a branch and 2 vines;
bronze, silver and gold a branch and 2 `thread`; iron a branch and a leather; steel a branch and a rubber bar; rimesteel a
branch and a centipede leather; vulcanite (the Bleeding Edge too) a bone and a centipede leather; magmasteel a dire tusk and a
centipede leather. A new tool of a metal takes the same haft.

**Metal blocks** (`<metal>_block`, `blocks/ores/`) are plain decoration, one of every metal, each worth nine ingots. A molten metal's is cast in the
casting basin (900 ml, `recipes/cast/<metal>_block.json`) and melts back into the same, but for bronze's, which
is hammered from nine ingots on the anvil (the basin casts the bell of bronze) and melts back like the rest; iron, steel, vulcanite, magmasteel and
rimesteel are never molten, so theirs is hammered from nine of their metal on the anvil (`recipes/forge/<metal>_block.json`)
and does not come apart again. A crucible (400 ml) fills the basin in several pours, and only a smeltery has room to melt a
block back. Some lie in the hoards of structures (pyramids, jungle shrines, the deep forge hall's vault).

**Metal plates** are the sheet metal of machinery. Every metal has one (`<metal>_plate`, the `metal_plates` tag): one
ingot hammered flat on the anvil in 8 hits (`recipes/forge/<metal>_plate.json`), so the ingot is still never crafted
from; iron's from one bloom, leaving its slag; steel's from one steel bloom;
rimesteel's and magmasteel's from their ingots and vulcanite's from refined vulcanite. A work that takes one unit caps
the anvil's stack at one, so plates in number are a trip hammer's job: copper, tin, gold, pewter, electrum and sterling
ingots have no other work and need no pick, the others (chain, heads) are picked once and repeated
(`TripHammerWorldTests`). Every machine is built from plates of its stage's metal, how many is "The machine ladder" below:
copper for the first power and the gas pipe; bronze for the windmill, ore washer, trip hammer, spring coiler, cutter, the
alembic (16), and the orb table (2); iron for the stamp mill frame, boiler plating, the
track drive, the item and fluid pipes (4 for eight), and the fluid outlet (2); steel for
the steam engine, the assembler, the sawmill and the mechanical bellows.
The plates replaced the raw crushed iron, the rings and the cobblestone those recipes took. The chest upgrade kits
(`<metal>_chest_kit`) take plates of their own metal too. Not machines, so without
plates: the shaft, the anvil, quern, campfire, hand bellows, faucet, workbench, potter's and leather tables,
barrel, the wrench and the bucket. `ProgressionReachabilityTests` holds the rules: every machine (told by its block data:
a power block other than the shaft, a pipe or outlet, an arcana work, a boiler, or the block such a structure is
stacked from) takes a plate, nothing on the way to a plate takes one, the first power's plates are of a metal open
from the start, and the trip hammer stands by the iron stage. Sprites (one
hand-drawn plate, seven swatches a metal and two tones mixed from them); `visual-examples/metal-plates.json` (`VOXEL_TIME=147`) films them in the
pack, the anvil's list for a bronze stack and a copper plate hammered out. Plates derive their aspects from their metal like every worked part
(see "What carries which aspects" in `arcana.md`).

**Wire and springs.** Every plate metal has a wire (`<metal>_wire`, the `metal_wires` tag) and a spring (`<metal>_spring`,
`metal_springs`), both cold items with no hot form. By hand a plate is snipped into two wires at a workbench with a
wirecutter on it (`recipes/<metal>_wire.json`, `"upgrade": "wirecutter"`; an assembler works it with one in its chest); a **cutter** slits it into
four (`recipes/cutter/<metal>_plate.json`). Two wires are wound into one spring by a **spring coiler** and by nothing else
(`recipes/coil/<metal>_wire.json`): no anvil recipe makes one. They melt back into the least metal any way of making them
takes, the cutter's (25 ml a wire, 50 ml a spring), so no detour gains metal (`MetalworksRecipeTests`). The sprites are
one hank and one coil repainted in the plates' ramps.

**The machine ladder.** The user's rule: every machine costs far more than the one before it, until the last ones are out of
reach without the machines before them. The steps in the order they are met, each finished machine with its raw metal down
the whole recipe tree (ingots or blooms, wire cut by hand; in brackets with a cutter's wire):

| Step | Made from (beside shafts and planks) | Metal |
|---|---|---|
| Hand crank | 3 copper plates, a wooden gear | 3 |
| Water wheel | 8 copper plates, 4 wooden gears, 24 planks | 8 |
| Windmill | 10 bronze and 4 lead plates, 2 bronze gears, 24 planks | 18 |
| Ore washer | 14 bronze and 6 tin plates, 3 bronze gears, 4 magnetite | 26 |
| Trip hammer | 20 bronze and 4 lead plates, 4 bronze gears, a bronze hammer head | 36 |
| Spring coiler | 28 bronze and 8 tin plates, 6 bronze gears, 16 copper wire | 56 |
| Cutter | 40 bronze plates, 8 bronze gears, 8 bronze springs, 2 bronze axe heads, 16 copper wire, 4 obsidian | 76 |
| Stamp mill (8 frames) | 80 iron and 8 lead plates, 16 iron springs, cobblestone | 104 (96) |
| Sawmill | 80 steel plates, 16 steel springs, 8 steel and 8 bronze gears, 2 saw blades, 8 rubber | 122 (114) |
| Mechanical bellows | 112 steel plates, 32 steel springs, 12 steel gears, 12 rubber, 8 leather, a bellows | 156 (140) |
| Assembler | 144 steel plates, 32 steel springs, 24 steel gears, 128 copper and 16 gold wire, 16 magnetite, a workbench | 272 (220) |
| Steam engine and boiler (8 platings) | 224 steel, 96 iron and 8 lead plates, 48 steel springs, 36 steel gears, 256 copper wire, 32 fire bricks, 32 graphite, 16 rubber | 540 (452) |
| Dynamo | 304 steel plates, 96 nickel plates, 40 steel gears, 512 copper and 32 insulated copper wire, 64 magnetite, 16 rubber, 48 graphite | 712 (576) |
| Electric motor | 336 steel plates, 144 nickel plates, 48 steel gears, 640 copper and 32 silver wire, 80 magnetite, 24 rubber, 64 graphite | 864 (696) |
| Battery (lead-acid) | 160 steel, 512 lead and 192 tin plates, 256 copper wire, 128 sulfur, 48 rubber | 992 (928) |
| Electric furnace (2 coil blocks) | 576 steel and 128 nickel plates, 384 nickel wire, 128 nickel springs, 640 copper wire, 64 fire bricks, 64 graphite | 1344 (1024) |
| Lithium battery (optional) | a battery, 160 steel and 384 nickel plates, 128 copper and 32 gold wire, 64 lithium salt, 96 graphite | 1616 (1512) |

What a step takes in bulk an earlier machine makes: plates the trip hammer, springs the coiler, wire the cutter. The parts
laid by the dozen are not on it and stay cheap: shaft (wood), clutch 2, gearbox 3 and power hub 4 copper plates, the pipes
half a plate each, and the electric parts (connector, pole, lamp, wire; see `electricity.md`). The railway's track drive (8 iron plates, 2 iron springs) and the arcana's alembic (16 bronze plates, 8
copper wire) follow their own stage. `MachineLadderTests` holds the rule, not the numbers: each step costs clearly more ore
than the one before, nothing needs what only itself or a later machine makes, and every machine is on the ladder. A new machine goes onto the test's `Ladder` and into this table.

**Building sites** (`Simulation/Building/`, `World.Stations.Sites`). From the stamp mill up a machine is not crafted in the list but
built in the world. The recipe says so with `"site": true` (`CraftingRecipe.BuiltAtSite`); nothing asks for a block by id.
Flagged: the stamp mill frame, sawmill, mechanical bellows, assembler, steam engine, boiler plating, dynamo, electric motor,
both batteries and the nickel coils. The recipe keeps its `station`, so an assembler still makes the machine by itself; a player
needs no station at the site. `RecipeLoader` refuses a site recipe that makes more than one, wears a tool, leaves something
behind, names one item in two ingredients or leaves more than one ingredient a choice.
- **The ghost** (`Interaction/Ghosts/SiteGhost`, `World.SiteGhost`, input in `App/Book/GhostInput`): a click on the row (it says
  "build in the world") closes the panel and gives the machine's ghost, planned by the same `PlacementPlanner` as placing the
  finished block, so it faces the same way. A right-click sets it down for free, whatever is in hand; a left-click puts it away.
  The ghost of a multiblock's block (a frame, a plating, a coil) stays for the next one: a site looked at still takes the
  press, a crouched press sets the next one against it.
- **The site** is one block (`building_site`, renderer `building_site`: the mesher draws nothing) whose state byte is the facing the
  machine will have, with a `BuildingSite` in `BuildingSiteManager` for what is in it. A right-click brings every part the
  player carries, up to the need (`SiteFill.Plan`, then `Apply`: the one rule the click, the sign and the server share). An
  ingredient by tag takes only the member in hand; another member swaps with the one inside, which goes back to the pack.
  Batteries keep their charge (real `ItemStack`s). The last part replaces the block through `BlockInteractions.ReplaceCell` and
  settles it like a placed one (`BlockPlacer.Settle`), makes it known and counts for `craft` and `place` quests; while somebody
  stands in the way nothing is spent.
- **Breaking** gives every part back on the ground, once: the break hook takes the site out before it spills, and the sweep in
  `Update` does the same for a cell a blast cleared. An empty site leaves nothing.
- **Look** (`Rendering/Actors/BuildingSitePass`, `Geometry/SitePartGeometry`): the finished block's own baked model is cut level at
  the height the building has reached, never modeled again. The share of its height that is solid is the share of all units of
  its parts that are in, so a site missing anything has a ghost on top, and the ghost is a see-through verdigris
  shaded by the texture's brightness alone, so it stays one hue over any material and a block's pattern still reads
  (`GhostSweepStyle.Unbuilt`, `HudConfig.Unbuilt*`; the guide's ghosts stay pale). A box the cut goes through is capped. The part
  with a choice is a level band across the cut: what is in of it lies at the foot of the model, what is missing at the foot of the
  ghost, both in the member's texture, so another member in hand shows on the ghost. A new machine needs only the flag.
- **The sign** (`UI/Building/SiteSign`, `SiteSignRenderer`) stands beside a site looked at in place of the look-at label: a row per
  ingredient, and under it what a right-click would do.

`BuildingSiteTests` holds that no part is lost or doubled; film it with `visual-examples/building-site.json`.

**Tin** (`cassiterite_ore`, `TinGenerator`) is the second, weaker metal: commoner than malachite, in the
`TinMinY..TinMaxY` band, mined with any pickaxe; it crushes in the quern into `crushed_tin`, melts as `tin`
(ingot and crushed 100 ml, axe, pickaxe, sword and ring 200 ml; the raw ore does not melt, only crushed ore does) and casts into the five molds. Tin and
copper each have an axe, pickaxe and sword (`attack: "sword"`), the tool ladder runs primitive < tin < copper
< bronze.

**Bronze** is the alloy (3 copper + 1 tin by ml, made only in the alloy furnace, see the recipe kind
below) and the top of that ladder: an ingot (100 ml), ring, axe, pickaxe and sword heads (each 200 ml, melting back
to `bronze`, cast in the same five molds) and the three tools crafted like the others (head + branch + 2
vines), in the `axe` and `pickaxe` tags. It has no ore, no blocks and no armor. Its art is recolored from the copper tools.
`visual-examples/bronze.json` (`VOXEL_TIME=147`) shows the tin,
copper and bronze tools side by side.

**The casting basin** (`casting_basin`, fired on a campfire from `casting_basin_raw`, which is
shaped from four mudballs on the potter's table) is the mold that makes **blocks**: a hand-authored 8 px bowl (a 2 px
floor, a 2 px rim) whose model `assets/models/block/casting_basin.json` is the source of truth for
`CastingRenderer.Basin`, the `Pocket` the render pass uses for any cast whose result is a block
(`CastingRenderer.PocketFor`; item casts keep the mold slab's `Mold` pocket;
the basin's pocket must match its baked model). Nothing else
changed: `CastingManager` keys on the mold block id, so `recipes/cast/glass.json` (mold
`block/casting_basin`, fluid `glass`, 100 ml, result `block/glass`) is all it takes. **Molten
glass** (`data/molten/glass.json`) is the first non-copper material: `recipes/melt/sand.json` melts
a sand block into 100 ml (one kiln melt chunk, so a 400 ml crucible makes four glass) and
`recipes/melt/glass.json` melts a glass block back into the same 100 ml.

**Molten metal is content, not a fluid.** It never enters `FluidManager`, never occupies a cell
and has no block: `assets/data/molten/<name>.json` declares a `MoltenMaterial` as
`{ "name", "texture", "color": [r, g, b] }`, where `texture` is an atlas tile (copper reuses
`lava_still`) and the color tints it; an optional `"spritesheet"` (as a block's) animates it. Ids are handed out **1-based in file-name order** (0 means
"no material"), and the tile is resolved in `BakeModels`, so `MoltenMaterial.Tile` is 0 until
then. `ContentRegistry.MoltenMaterialByName` / `MoltenMaterialById` are the lookups.

**Cold liquids.** An optional `"hot": false` (default true, `MoltenMaterial.Hot`) makes a material a cold liquid:
`latex` (milky, drained from rubber trees, see "Rubber trees and tapping" in `trees.md`), `milk` (see "Milking" in
`entities.md`), `creosote` and `tannin` (see "Barrel") are the shipped ones. It neither
glows nor hisses: its pool, pour stream and cast are lit by the world like any surface (`StationPasses.LiquidLight`).
No melt recipe makes it, so it never comes out of a kiln, smeltery, faucet or alloy furnace, and a cold cast is exempt
from the melt-back rule: a rubber bar never melts back (`MetalworksRecipeTests`). It rides in any vessel, the latex
bucket included (`crucible.heatproof: false`, see "Item schema" in `content-blocks-items.md`), and pours from it onto
a mold exactly as from a crucible: `recipes/cast/rubber_bar.json` sets 100 ml of latex in a fired ingot mold into a
`rubber_bar` in a few seconds. The kiln and the crucible stand refuse a vessel that is not heatproof
(`LiquidVessels.MayStandAsCrucible`) or that has a handle, so neither latex nor any bucket ever stands in a fire. The rubber bar goes into alternative
recipes for early gear (slingshot, goggles, grippy gloves, clutch, fluid and gas pipes, each with more output or a
cheaper second ingredient than the original) and is a required part of the mechanical bellows (its diaphragm). A
minecart can trade one of its iron plates for a rubber bar (`minecart_from_rubber`, its tires).

**Cheese.** Milk is cast like latex: a bucket poured into a casting basin (1000 ml) sets in 45 s into a soft cheese (`fresh_cheese`,
`recipes/cast/fresh_cheese.json`; the basin's bar says "setting" for a cold liquid). A cast block stands in the basin at the size it
has once placed, shrunk only when it is wider than the walls leave room for (`CastingRenderer.Pocket.Rest`): the cheese whole, a
block of glass or gold a little smaller. A knife cuts a placed cheese (`stageWork`, either button, one wedge a press) into four: a
soft one into `soft_cheese_slice` (heals 10), a ripe `cheese_wheel` into `cheese` (heals 36); a cut one broken gives the wedges left
(`loot/fresh_cheese.json`, `loot/cheese_wheel.json`), a whole one itself. A soft cheese ripens into a wheel only on a drying rack
(see "Drying rack"), so ripe cheese comes with the sky islands; nothing ages on the ground any more. The stages of a cheese salted
there in an older save load as a whole soft cheese (`ChunkSaveCodec`, see "Chunk file format" in `launch-and-saves.md`).
`CheeseTests`, `CheeseServerTests`; `visual-examples/dairy-racks.json`.

**Plastic (temporary).** Until oil is refined (plans/TODO.md), `recipes/plastic_bar_from_oil.json` turns an
`oil_bucket` (scooped from a desert oil pool, see "Oil pools" in `biomes.md`) and any coal into four `plastic_bar`s at
the workbench and gives the bucket back (the craft remainder, see "Item schema" in `content-blocks-items.md`). Plastic
only ever opens alternatives, never a requirement, so no step of the ladder waits on a desert pool
(`ProgressionReachabilityTests`): `item_pipe_from_plastic` (a plastic bar for the glass, twelve pipes instead of
eight), `lantern_from_plastic` (one bar for the four glass panes), `compass_from_plastic` (a bar for the glass pane)
and `fishing_rod_from_plastic` (a bar for the line).

Two recipe kinds hang off that. `recipes/melt/<input>.json` is
`{ "input", "fluid", "amountMl" }` — what a block or item melts into and how much, one recipe per
input (`MeltRecipe`, `ContentRegistry.MeltRecipeForInput`). `recipes/cast/<result>.json` is the
metalworks recipe proper, `{ "mold", "fluid", "amountMl", "coolSeconds", "result", "count" }`,
keyed by the **(fired mold block, material)** pair, which must be unique (`CastRecipe`,
`CastRecipeFor(moldId, materialId)`, and `IsCastMold(id)` for "is this cell a mold at all").
Every shipped copper form — crushed copper (the raw malachite chunk does not melt), the ingot and both tool heads —
has a melt recipe, so **a cast melts back into exactly what it took**: `MetalworksRecipeTests`
asserts that conservation as a relation rather than pinning any ml figure. **Finished items melt back too**, with no file of
their own: `MeltSalvage` gives every item crafted or worked from one molten metal (tools, plates, chain, armor, shields,
rings with a setting) a melt recipe for exactly the metal its recipes took, the least of them when there are several, worn
or not. An item of two materials (goggles: glass and silver) and anything of iron or steel (never molten) does not melt, and a
placed block only with a file of its own: the gold block (400 ml, a full crucible) and the copper, bronze and pewter
chests (the metal of their kits, 800 to 1000 ml, so only the alloy furnace takes them). Machine parts such as the faucet have none, since a click on a furnace places them. Such a charge is scrap at once (`MeltRecipe.Salvage`): lifting the vessel before it melted drops crushed ore or
ingots, never the tool. A melt input the kiln refuses tells the player why (`MeltRefusal`: no crucible, another metal, or
no room, since a crucible holds 400 ml and armor is over 1000, which only a smeltery takes).

A third kind, `recipes/alloy/<name>.json`, is `{ "result", "parts": [ { "fluid", "ml" }, ... ] }`
(`AlloyRecipe`, `ContentRegistry.AlloyRecipes`, compiled by `RecipeLoader.CompileAlloyRecipe`): one
full set of the parts becomes exactly their summed ml of the result, so alloying conserves metal by
construction. A recipe needs at least two distinct parts, none of them the result, and a metal may
be a part of several alloys, but no alloy is a part of another and no two alloys take the same parts
(`AlloyRecipeTests`). Four ship: `bronze.json` 600 ml copper + 200 ml tin = 800 ml bronze, `pewter.json` 600 tin +
200 lead, `sterling.json` 700 silver + 100 copper and `electrum.json` 400 gold + 400 silver; only the smeltery alloys,
and it holds a full set of every alloy.

**Progression pacing** (the `PR-1`..`PR-13` rework, rebalanced to one ladder on 2026-12-23). Targets: bronze gear in
1-2 h, iron in 6-10 h, then steel as the last tier before magmasteel. Ground rules: adventure and automation are **one
road** and may gate each other (plans/TODO.md, "The shared-road contract"; the old rule that metalworks are never gated
by a dungeon or boss is gone): a station part, a mount or a cooling ore may wait in a structure, as long as it sits
where the ladder below puts its zone and is reachable with that zone's kit. Effort still goes into longer steps and
structures (the leatherworking steps, the bellows) rather than single chokepoints.

The ladder is the reference for every later number. The player has 100 HP and armor subtracts flat from each mob's blow
(`ArmorRules`; falls, lava and cacti lose only a capped share, so the surroundings stay dangerous in any armor). Each zone names the kit it is made for:

| # | Zone | Kit it is made for |
|---|---|---|
| 0 | spawn, forest | bare hands to flint knife |
| 1 | desert surface (mummies at night) | flint, obsidian or crab dagger, some leather |
| 2 | battle tower, Skeleton King; beside it the taiga's surface | full leather and a primitive dagger (flint, obsidian, crab); hard but fair |
| 3 | desert pyramid, Pharaoh | full bronze and a bronze weapon |
| 4 | jungle and the T-rex of the land below it, then the sandworm (the jaw blade and the fang dagger are about even: an iron sword's pace of damage and a wound on top) | bronze with good trinkets (or the pharaoh's khopesh), up to silver |
| 5 | frozen wasteland | centipede leather (armor about iron's, warm) and an iron weapon |
| 6 | scorchlands, hell | steel or rimesteel and cooling |
| 7 | volcano dungeon, Magma Elemental | rimesteel and a steel, rimesteel or vulcanite weapon (rimesteel's is the best against him) |
| 8 | sky islands | magmasteel |

The taiga is easy on top only: what lies under it keeps its tier, so its frostburn ore still takes an iron pickaxe, and the
yeti of one of its few lived-in igloos is zone 5's. The pyramid's retort is found before the iron it makes into steel.

"Made for" means that against its kit a zone's common hostile mob survives about four to six of the player's blows
and takes about eight to ten of its own to kill the player; one kit below loses the trade clearly (fewer hits to die,
more blows to kill), two below falls in a few blows; a kit above is comfortable; a boss takes 60-120 s of hitting with
its zone's kit. The armor sets total (pieces and set bonus) leather 12, lead 16, bronze 22, silver 27, iron 34, steel 44
and magmasteel 58; the swords run tin 9, copper 11, lead 12, bronze 15, silver 18, iron 22, steel 27, rimesteel 29, vulcanite
(`bleeding_edge`) 32, magmasteel 38, with the daggers flint 6, obsidian 7, crab claw 7.5 and copper 10 (a small step, a very
small one, then metal's larger one, both a hit and a second) and the other metals' each under its own
sword (gold 7, tin 8, lead 10.5, bronze 13, silver 16, iron 19, steel 23, rimesteel 25, vulcanite 28, magmasteel 33), the bows bow 10, webshot 12, the vulcanite-sprung coil bow 16 (a quicker draw) and the antler bow (magmasteel tier) 22 for each of its two
arrows, so a draw of it is worth an average magmasteel swing, the whips (one target, two seconds to a full blow, so about three
and a half swings of the sword beside them a hit and a little more than it a second; range in blocks) hide 32 (6.5), bone 43
(7), barbed 54 (7.5), rimesteel 104 (8), magmasteel 136 (8.5) and the sky's Stormlash 144 (9), and every tier's pickaxe and axe clearing hardness
at least 15% faster than the one below (rimesteel's stand halfway between steel's and vulcanite's instead; an ore breaks in 1-3 s with the weakest pickaxe that mines it). Mobs scale on
top of their base by depth (`CaveDifficulty`), hell layer (`LayerDifficulty`), sky zone (`SkyDifficulty`) and the
regional ladder (`RegionDanger`, whose biome tiers follow this table; a native kind names its `homeTier`, see
`entities.md`). Digging for a kit rises copper < bronze < silver < iron <= steel,
and each tier takes every step of the one it grows from.
`ProgressionReachabilityTests` walks every recipe, station, drop and furnace part from an empty pack, each loot table at
its zone (`TableZones`, which must list every table that drops a furnace part): every item a recipe makes is reachable,
copper, tin and lead from the start, no furnace that alloys before the tower along the intended road (a goblin stash's
lucky crucible aside), and bronze, the bloom and the steel bloom each by the zone its kit is made for. Not measured:
a scripted play-through of the hour targets themselves. Old saves are not migrated: the new deposits generate in Dynamic
worlds only (see "Saves from before the progression rework" in `launch-and-saves.md`).

**Lead, silver and gold** (`PR-1`, `PR-2`) are kiln-cast like copper and tin. Their ores lie in
world-Y bands of stone (`LayeredOres`, `BandedOre`, Dynamic worlds only): `galena_ore` (lead, under `LeadMaxY`, copper
pickaxe and up), `argentite_ore` (silver, under `SilverMaxY`, bronze pickaxe and up) and `gold_ore` (gold, under
`GoldMaxY`, steel and up: nothing on the road to steel takes gold), each deeper and rarer than the metal below it on the ladder, iron's `HematiteMaxY` between
lead and silver. Each ore drops a chunk the
quern crushes into `crushed_<metal>` (100 ml). Each metal casts an ingot (100 ml, with its ingot pile face
`<metal>_ingot_block`), a ring and the pickaxe, axe and sword heads (200 ml each) in the shared molds, crafted into
tools like tin's; the alloys pewter, sterling and electrum cast an ingot and a ring. The tool ladder is tin < copper <
**lead** < bronze < **silver** < iron: lead and silver also have a chain-made five-piece
armor set (`sets/lead.json`, `sets/silver.json`, made like bronze's, see "Chain armor") between none (copper) and bronze
and between bronze and iron; **gold** is the weak, fast tool metal (power under copper's, the shortest hit delay, a weak sword) with
no armor. Their utility: the goggles take a silver ring, the
`focus_ring` and `reserve_charm` sterling rings, the `crystal_staff` an electrum ring, the `lantern` and `clock` pewter
rings. The ore sprites and ore tiles are placeholders (USER_TODO.md).

**Iron** is smelted solid-state, never molten (see "The bloomery and the anvil" below). `hematite_ore` needs a
lead pickaxe or better (`tools: {"pickaxe": 2.25}`, so the primitive, tin and copper pickaxes whiff and lead, bronze
and up mine it)
and drops a hematite chunk (the `hematite_ore` item), which the quern crushes into `crushed_iron`
(`recipes/crush/hematite_ore.json`). There is no melt recipe and no molten iron, so a kiln refuses every iron form
(`MetalworksRecipeTests.IronCrushesInTheQuernButNeverMelts`); the bloomery turns crushed iron into a `bloom`, which no
crafting recipe takes (`IronChainTests.NoCraftingRecipeTakesABloomItIsForgedOnTheAnvil`; there is no wrought iron): blooms
are stacked on the anvil and forged there (`recipes/forge/`, each recipe hammered out in its own `hits`, every bloom leaving
one `slag`) into the heads (`iron_pickaxe_head` 3, `iron_axe_head` 3,
`iron_sword_head` 4, `iron_dagger_head` 2), `iron_chain` (three from two blooms), which with blooms beside it as plates hammers into the
five-piece iron armor set (`sets/iron.json`, see "Chain armor"), `iron_ring` (2), `iron_plate` (1, see "Metal plates") and `iron_striker` (1, crafted
with a flint into the `flint_and_steel`, the firestarter's upgrade). The tools are still crafted
from a forged head (`iron_pickaxe`, `iron_axe`, `iron_sword`, see "Hafts"). The `iron_pickaxe` (power 3, above bronze's 2.5; in the
`pickaxe` tag) is the tool the hell barrier needs, so hell is now reachable in survival.

**Steel** (PR-6) sits between iron and vulcanite and is made from world materials only. The
smeltery **carburizes** (its `kiln.carburize` object, `CarburizeProfile`: `{"input": "item/bloom", "carburizer":
"item/coke", "result": "item/steel_bloom", "seconds", "cap", "tuyeres"}`, only on a smeltery): a bloom or coke in hand
packs into it (`KilnManager.TryLoadCarburize`, up to `cap` of each) once its found part is fitted (the object's
`fitting`, `{"item", "hint"}`: the `sealed_retort`, right-clicked into the furnace, `KilnCarburizer.Fitted`, given back when
the furnace breaks; a bloom offered without it is refused with the hint; see "The alloy furnace"), and while the furnace burns each bloom-and-coke
pair becomes a `steel_bloom` after `seconds` of good heat (`KilnCarburizer`, GL-free). It runs the bloomery's heat model
(`BloomeryRules`, `BloomeryConfig`): lighting starts it at the ignition heat, the heat decays, a landing on a bellows at
one of its tuyeres (the cell beside the middle of either side wall, at the floor; `TuyereCells`, shared with the
bloomery) adds to it at most once per pump cooldown (`World.Stations.PressBellows` -> `KilnManager.PressBellows`), the unit
progresses in the band and runs back under it, never losing a bloom. An empty hand collects the finished steel blooms
(before the bake chamber's results and the metal list). Breaking the furnace drops what it held. Saved as
`KilnData.Carburize` and sent at the end of each kiln record (protocol 78; the retort as `KilnData.Retort`, absent in a
save from before parts and then counted fitted, and the record's last byte, protocol 154); the furnace's bars show the heat, the pair
under way and the steel blooms waiting (`StationBars.Kiln`). The anvil forges a steel bloom (`recipes/forge/steel_*`,
iron's bloom counts, more hits) into the tool and blade heads, two `steel_chain` from two blooms (the steel armor's
chain, see "Chain armor"), and the Arc B material, two `steel_gear` from two blooms and a
`steel_saw_blade` from one (plans/TODO.md P-43; the steel-tier machines of `P-21` build on them, see "Powered
machines"), all of it hot like every forged metal (see "Hot metal"). The steel tools are hafted like iron's
(power 3.5, under vulcanite's 4), the `steel` set is between iron and magmasteel per piece, and nothing in the chain is
looted (`SteelChainTests`, `SmelteryWorldTests`). The bloom and tool head placeholders come, the sword blades. Not yet drawn: the furnace has no tuyere nozzles in its model and no lumps for
the packed blooms (its bars show them).

**Hot metal** (`Content/HotMetals.cs`, tuning `HeatConfig`). Every metal piece has a hot form, `hot_<name>` ("Hot <Name>"),
made at load from the cold item with its sprite and none of its uses; no JSON and no list names them. A piece has one when
a `recipes/forge` recipe takes or makes it or a mold casts it from a molten material that is a metal
(`MoltenMaterialDefinition.metal`, by default whatever is molten hot; glass says `false`), so new metal content gets one with its
recipe; blocks (a cast gold block), slag and linings have none, and a hand-written `hot_<name>` is refused. **Recipes are
written, listed and walked in cold ids** (salvage, the guide, arcana, quests, a station's pick); heat is added where things
enter and leave a station:
- the forge takes only the hot form of its input and gives the hot form of its result (`WorkRecipe.TakenId`/`GivenId`,
  by hand, trip hammer and pipe alike); a second input may lie there cold or hot; cold metal is refused with a hint;
- a mold (`CastRecipe.GivenId`), a bloomery's blooms and a carburizer's steel blooms come out hot; loot and old saves are cold;
- a lit kiln, alloy furnace or bloomery **reheats** cold metal in its bake chamber (`KilnBakeChamber`,
  `HotMetals.ReheatRecipeFor`, `HeatConfig.ReheatSeconds` a piece, up to the block's `reheatCap`), by hand or through the Heat and Heated
  ports. Metal that melts goes into a crucible standing in the hearth (or the alloy furnace's own melt) first, and a
  bloom into a working carburizer; a campfire is too weak;
- melting and carburizing take a hot piece like a cold one.
Hot metal never cools by itself: only a **dropped** pile that touches water does (`HotMetalQuench`, authoritative, any fluid whose
`flow.wets`), whole and in place, so its network id stays (`ItemDrop.CoolInto`) and every client tells from the drop itself that it
boils (`HotMetalQuenchEffects`: steam, spitting droplets, sparks). The hiss is `SfxLibrary.QuenchGroup`. The thrower
(`ItemDrop.ThrownFrom`) is credited for a `quench` quest. Right-clicking water does nothing to it. `HotMetalQuenchTests`. It is left out of the creative list, the item search and the guide
(`give item/hot_<name>` works), and carries its cold form's aspects. A held one counts for an `obtain` quest and a forged
one for a `craft` quest of the cold piece (`QuestLog`).

**Vulcanite** is the tier above iron and steel, worked on the same anvil with no new mechanic. `vulcanite_ore` (hardness 60, above the
basalt it veins; `tools: {"pickaxe": 3}`, so the iron pickaxe and up) drops a `vulcanite_shard` (its loot table). The shard is
a forge metal only because a forge recipe takes it: 3 shards forge into `refined_vulcanite` (`recipes/forge/refined_vulcanite.json`),
and the refined metal forges into `vulcanite_pickaxe_head` 3, `vulcanite_axe_head` 3 and `bleeding_edge_head` 4; no crafting
recipe takes either metal. The tools are hafted with bone (see "Hafts"): `vulcanite_pickaxe` and `vulcanite_axe`
(power 4, in the `pickaxe`/`axe` tags) and `bleeding_edge` (the vulcanite sword), every stat above iron's; no armor. Like the other hand tools they `cinder_sword` (24 ember shards, 30 basalt, 4 cinnabar and a Bleeding Edge Head) hits for twice the Bleeding Edge's base damage and sets its target burning (`onHit`).
have no durability. **Worldgen** (`VulcaniteGenerator`, `Stage.Vulcanite`, tuning `Vulcanite*` in `WorldGenerationConfig`): the
`OreNoiseLattice` deposits of a noise of their own (seed offset 186), stamped over **basalt only** right after hell's stamp, so they
lie in the barrier band and the Magma Caverns' skin, never above `BarrierTopY`, and no hell tree or ruin is veined. The threshold
`VulcaniteThreshold` (almost nothing passes it) drops by up to `VulcaniteNearLavaShift` times `VulcaniteGenerator.LavaProximity`, a
pure field: in hell 1 at the layer's lava level falling to 0 `VulcaniteLavaReachBlocks` rows up (`HellGenerator.RowsAboveLava`;
basalt lines only the all-lava Magma Caverns, so that level is the lava's surface), in the band 1 in the deep lava pockets' patches
(`LavaGenerator.PatchValue`) fading to 0 `VulcanitePatchMargin` under their edge. So the ore gathers by the pools. `HasOre` is the
stamp's point query on basalt (`VulcaniteGenerator.Over`). `VulcaniteTests`, `IronChainTests` (the shard is refined before anything
is forged of it, and every forge recipe is reachable), `MiningTests` (the ore's gate, the tier over iron);
`visual-examples/vulcanite.json` (`VOXEL_TIME=147`) films the ore beside a lava pool. The shard, ingot (refined vulcanite),
pickaxe and axe sprites and the ore tile are committed art; the three heads and the sword are placeholders (USER_TODO.md).

**Magmasteel** is the volcano dungeon's tier (after the battle tower), worked on the same anvil with no new mechanic.
`magmasteel_ingot` is never smelted or crafted: it only comes out of the dungeon (its locked chests and the Magma Elemental).
It forges into `magmasteel_chain` (two from an ingot), hammered with ingots beside it as plates into the five pieces of the
`magmasteel` set (`sets/magmasteel.json`: cap, tunic, pants, boots, gloves, rare, every piece more armor than iron's, the
tunic immune to burning; see "Chain armor"), and into `magmasteel_sword_head`, `_axe_head` and
`_pickaxe_head`, hafted like iron's into `magmasteel_sword` and the axe and pickaxe (power 4, in the `pickaxe`/`axe` tags,
faster than vulcanite's). The ingot and tool placeholders come,
the sword and its blade (USER_TODO.md).

**Frostburn and rimesteel** (the climate's cooling metal, see "Climate protection" in player-systems.md). `frostburn_ore`
(`BiomeOres.Frostburn`, Dynamic worlds only) lies only in stone under a taiga or frozen wasteland column, scarce under the
taiga and clearly more under the frozen wasteland, from near the surface down past the iron depths (`Frostburn*` in
`WorldGenerationConfig`); it replaced tin's extra share in the FrozenEcho caves. It needs an iron pickaxe (power 3) and
drops `frostburn_shard`; 3 shards hammer into `refined_frostburn` on the anvil (a plain item). On the anvil 4
`steel_bloom` with 1 `refined_frostburn` beside them make 4 `rimesteel_ingot`, hammered into `rimesteel_chain` and then the five `rimesteel_*` pieces
(`sets/rimesteel.json`, between steel and magmasteel in armor and health, full cooling as a set); 4 `refined_frostburn` and a sterling ring make the
`rime_amulet` (accessory, full cooling in the scorch, half in the deep heat). `BiomeOreTests` hold where the
ore may lie.

**Nickel, graphite and lithium** (what the electric machines are made from, each fetched from a land of its own; Dynamic
worlds only). `pentlandite_ore` (`BiomeOres.Nickel`, `Nickel*` in `WorldGenerationConfig`) lies in the stone under the frozen
wasteland, about as common there as lead is everywhere, and a bit over a quarter as thick under the taiga. It needs the steel pickaxe
(power 3.5), the same stage as the wasteland's rimesteel, and takes the cast metals' way: chunk, `crushed_nickel`,
`washed_nickel` (with copper flecks), a cast `nickel_ingot`, then plate, wire and spring; no ring, tools or armor, its bulk use is
the machines'. `graphite_ore` (`BiomeOres.Graphite`) lies under the scorchlands alone, needs an iron pickaxe and drops
`graphite` itself. `lithium_salt` is scraped off the desert's salt flats, by hand or sooner with a pickaxe (there is no
shovel), and grows back (see "Salt flats" in `biomes.md`). The lithium battery takes the salt (see `electricity.md`); graphite
goes into the steam engine, dynamo, motor, nickel coils and lithium battery. Ore blocks per 1000 chunk columns (seed 1337, 32 columns of each land, 2026-12-28), in thousands:

| Land | Pentlandite | Graphite | Gold | Hematite |
|---|---|---|---|---|
| Frozen wasteland | 443 | 0 | 270 | 741 |
| Taiga | 122 | 0 | 279 | 694 |
| Scorchlands | 0 | 298 | 285 | 822 |
| Desert, forest | under 6 (at a border) | under 2 (at a border) | 292, 322 | 792, 825 |

`BiomeOreTests` hold where the ores
may lie. Placeholder sprites (USER_TODO.md);
`visual-examples/electric-ores.json` films them.

**The rimesteel tools**: the ingot also forges into the seven heads (`rimesteel_sword_head` and `_hammer_head` 4,
`_pickaxe_head`, `_axe_head` and `_scythe_head` 3, `_dagger_head` and `_hoe_head` 2, in fewer blows than steel's), hafted
like every metal's. Damage, power (3.75, the hammer 3.25) and pace lie between steel's and vulcanite's, and since no block asks for a power
between theirs and steel's (gold and nickel ore ask for the steel pickaxe's own 3.5) they open exactly what steel's open. Every one has an `onHit` of `frostburn` (sword 20%, scythe 15%, dagger 12% as it
strikes more often, the punching tools 8%), all at scale 0.2: 1.6 s, less than the effect's 2 s tick, so one proc slows and
only a chain of them bites. That keeps the share of max health it takes small on every boss. What is weak to frost (the Magma
Elemental) also takes `MobConfig.FrostBlowFactor` (1.25) of the blow itself from anything whose `onHit` names frostburn, held or
thrown, bare rimesteel gloves included (`Combat.VersusFrost`, in `MobStrikes.StrikeMob`, whether or not the effect takes). The gloves' own
frostburn is a bare fist's only, so it never adds to a weapon's. With the full set the sword needs 60 s of
hitting for him where the Bleeding Edge needs 77 and a magmasteel sword 65 (in his simulated fight, crust and dives included, about
105, 140 and 120); against every other boss it stays under magmasteel's.
`RimesteelTierTests` holds the open blocks, the harder blow and his kill time. Placeholder sprites
(USER_TODO.md); `visual-examples/rimesteel-tools.json` (`VOXEL_TIME=147`) films the set.

**Chain armor.** Every metal armor piece is hammered on the anvil, never crafted in the pack: a stack of its metal's
chain with a second input beside it (`extra`, see "Work stations"). The chain comes off the anvil in batches
(`recipes/forge/<metal>_chain.json`): lead, bronze and silver three from two cast ingots, iron three from two blooms (and
their slag), steel two from two steel blooms, magmasteel two from an ingot. Each set takes 20
chain for the cap, 32 for the tunic, 28 for the pants and 16 each for the boots and gloves (112 a set), beside 1, 2, 2,
1 and 1 of its lining: leather for lead, bronze and silver, `centipede_leather` for steel and rimesteel, and plates (iron two blooms a
lining unit, magmasteel an ingot) for iron and magmasteel. A set by hand is 30-80 hammer blows a piece; the trip hammer
(see "Powered machines") is what makes the chain pay. The first smithing hammer is the `copper_hammer` (head cast in the
hammer mold, a blow every 3.5 s, no mining power), so lead chain needs no bronze. The old ring recipes are gone. the `copper_hammer` and
`copper_hammer_head` sprites are placeholders (USER_TODO.md).

**The cave ores** (`CaveOres`, CB-2) are three ores found only in one cave sub-biome each: `amethyst_crystal` in crystal
caves and `jade_crystal` in fungal caves (copper pickaxe and up), which drop themselves, and `cinnabar_ore` in the
magma-touched deep (iron pickaxe), which drops the `cinnabar` mineral
(`loot/cinnabar_ore.json`, one a block, as the metal ores drop their chunks; the magmaborn and the magma ruin's chest give
the mineral too, never the ore block). Amethyst goes into the alembic, the orb table
and the Ring of Focus, jade into the Charm of Reserves, cinnabar into the electric lamp, the crystal staff, the cinder sword and the
magmasteel chest kit.

**The barrier** (the `basalt` block, `BarrierGenerator`) seals the overworld from hell: `requiresTool` with
`tools: {"pickaxe": 3}`, so only the iron pickaxe mines it, hardness 52, and it drops itself (no loot
table, so a player may place it back). Worldgen lays it over `BarrierBottomY..BarrierTopY`: a gapless
core (`BarrierFullBottomY..BarrierFullTopY`) where every cell becomes barrier, carved air, water and
lava included, so no cave lets a player through; over the two ramps its share rises linearly from 0 at
the band's edge to 1 at the core, a ramp cell is barrier where a 3D OpenSimplex noise (seed offset 162,
`BarrierPatchFrequency`) mapped to 0..1 is under that share, and only solid, occluding ground is
replaced there, so caves stay open and the edges break into patches. The stamp runs last of all the
features (`Stage.Barrier`), so nothing but its vulcanite veins (`Stage.Vulcanite`, see "Vulcanite") writes over it; `BarrierGenerator.IsBarrier` is the field it
writes, bit for bit across chunk seams. Hell starts right below the band (see "Hell" next).
`BarrierTests`;
`visual-examples/barrier.json` (`VOXEL_TIME=147`) frames a ramp cave and the core's faces.

**Hell** (`WorldGen/Hell/HellGenerator.cs`) is every cell at or below `HellTopY`, and
it has no bottom. It is a stack of layers repeating downward forever, each `HellLayerHeightPerLayer` taller
than the one above it, from `HellLayerTopHeightBlocks` to `HellLayerMaxHeightBlocks` (`WorldGen/Hell/HellLayers.cs`:
`Top`, `Bottom`, `Height`, `PocketHeight`, `LayerIndex`, 0 right under the barrier, content-free so
`LayerClimate.HellLayerIndex` shares it; `HellGenerator.LayerIndex` forwards to it):
the top `HellLayers.PocketHeight(layer)` rows of a layer are its cavern pocket, the bottom `HellSlabThicknessBlocks` an
unbroken slab of `hellrock` (hardness 30, `tools: {"pickaxe": 3}`, so only the iron pickaxe digs down;
drops itself). A pocket cell opens where a two-octave 3D OpenSimplex noise (seed offset 163,
`HellCavernFrequency`, y scaled by `HellCavernYScale`), sampled on a world-aligned `HellNoiseStride`
lattice and blended trilinearly at the cell's center (`OreNoiseLattice.Trilinear`), exceeds the row's
threshold (`RowThreshold`): the layer's `OpenThreshold`, lower (more open) each layer down to
`HellOpenThresholdMin`, plus an edge bias (`HellEdgeStrength`, quadratic over `HellEdgeBlocks`) that
closes the cells toward the pocket's ceiling and floor, so both follow the noise. A row whose threshold
reaches `RowSolidLimit` is hellrock by definition and never samples. An open cell fewer than
`LavaDepth(layer)` cells above its pocket's floor (`HellLavaBaseDepth`, rising `HellLavaDepthPerLayer`
a layer to `HellLavaMaxDepth`) is a pool cell (`HellGenerator.InPool`), so the floor's dips pond and
deeper layers pond more: lava where the column's pool holds lava, else the biome's soil topped by its
surface (a dry, flat floor). The level is flat across a layer, the biome and pool are constant down a
column of one layer and a dry pool is solid, so every lava cell's sides and bottom are lava or solid and
nothing ever needs waking (a generated hell chunk's fluid frontier is empty).

**Halls** (`WorldGen/Hell/HellHalls.cs`) open broad regions a few hundred blocks across: a low-frequency
3D noise (seed offset 224, `HellHallFrequency`, sampled at each layer's mid row on a stride-16 2D lattice,
blended bilinearly) past `HellHallStartValue` subtracts a smoothstep bias, up to `HellHallMaxBias` at
`HellHallCoreValue`, from the column's threshold, so a hall only ever opens cells and outside halls the
caverns are exactly as before. `RowCanOpen` still reads the base row threshold, so the slab and the
sealed rows at a pocket's very top and bottom stay sealed. `IsOpen` (both overloads) and the stamp's
`FillOpenMask` (`HallBias`, cached per column and layer slot) use the one expression; `InCore` is what
the basalt ruins site on. `HellHallTests`.

**Hell biomes** (`WorldGen/Hell/HellBiomes.cs`, `HellBiome`, `HellBiomePalette`; L-7/L-8) are their own
enum, never the surface `Biome` (whose ordinals ride the column codecs): `Ashlands`, `MagmaCaverns` and
`FungalGrove`. `HellBiomes.At(x, y, z)` reads a two-octave 3D noise (seed offset 164,
`HellBiomeFrequency`) at the layer's pocket middle row, on a chunk-aligned 2D lattice per layer
(`HellBiomeLatticeStride`) blended bilinearly, plus a hashed lean per layer (`HellBiomeLayerBias`), cut at
`HellAshlandsMaxValue` / `HellFungalMinValue`: regions a few hundred blocks across, mixed within a layer,
laid out anew in the next, constant down a column of one layer (floor and ceiling agree). Each biome's
palette (blocks resolved once in `HellBiomes`' static constructor) names its floor `Surface` and `Soil`,
`Wall`, `Ceiling`, lava `PoolBed`, a `CeilingLight` (one ceiling cell right over open cavern in
`CeilingLightRate`, by a cell hash, `HellBiomes.Picks`), an optional `FloorLight` and the `LavaShare` of
its pool columns: 1 for the Magma Caverns (basalt, magma floors and beds), `HellAshlandsLavaShare` (ash
over cinder soil, scorched hellrock walls) and `HellFungalLavaShare` (fungal moss over fungal soil); a
partial share picks lava columns by a single-octave pool noise (seed offset 165, `HellPoolFrequency`, on
an `HellPoolLatticeStride` lattice). The skins (`HellGenerator.Classify`, one rule over two fields): a
solid pocket cell with open cavern within `HellFloorSkinBlocks` above is floor (surface right under air,
soil deeper, the pool bed under lava), else with open cavern within `HellCeilingSkinBlocks` below ceiling,
else (above the lava level) beside open cavern wall; the slab stays hellrock. The stamp computes the open
field once over the chunk plus a one-cell ring and the skin reach (`FillOpenMask`) from the same lattice,
rows and fraction expressions as `HellGenerator.IsOpen`, and caches the row rules and each column's biome
and pool per layer, so `HellGenerator.BlockAt` (the point field) equals the stamp bit for bit across
seams. Every palette block is solid and steady, so lava stays put. The lights glow in two palette colors
of their own: ember (`ember_crystal` 15, `magma_block` 9) and fungal teal (`fungal_glow` 14), five of the
eight `BlockLightPalette` slots then used (the sky's `crystal_leaves` take a sixth, pale cyan). The hell blocks (`hellrock`, `ash`, `cinder_soil`,
`scorched_hellrock`, `basalt`, `magma_block`, `ember_crystal`, `fungal_moss`, `fungal_soil`,
`fungal_glow`) are plain JSON cubes; the soils and
ash mine by hand, the rocks need any pickaxe, hellrock the iron one. Costs about 0.26 ms a warm hell
chunk with the flora below (0.15 before it), plus the hell trees grown on a cache miss, about 0.6 ms a
chunk on the probe's cold samples, which regrow every tree (`WorldgenCostProbe`, plans/PERF.md). The layer index also scales the hell mobs (see "Hell mobs").
`HellTests`, `HellBiomeTests`; `visual-examples/hell.json` (`VOXEL_TIME=147`) frames layers 0, 1 and 4
and a spot in each biome.

**Hell flora** (`L-9`; `WorldGen/Hell/HellFlora.cs`, `HellTrees.cs`, `HellTreeSpace.cs`) is per biome,
named in its palette: `GroundPlant` and `GroundPlantRate`, `VineRate` (0 for none) and the `Tree`
species with its `TreeChance` (the Fungal Grove: `glow_fern`, thick vines, `fungal_tree`; the Ashlands:
`ember_bloom`, sparse vines, `charred_tree`; the Magma Caverns none). The small flora is part of hell's
one rule: `HellGenerator`'s open cell above the lava level asks `HellFlora.AirCell` over the same
`IHellField` (point or stamp), so `BlockAt` still equals the stamp bit for bit and a chunk reads only
itself (the stamp's open mask reaches `HellFlora.ReachUp` = `HellVineMaxLength` rows above the chunk for
the vines). An air cell is a **vine** (`hell_vine`) when the first closed cell over it, at most
`HellVineMaxLength` up, is a ceiling cell whose salted cell hash (`HellBiomes.Hash`) hangs a vine at least
that long (1..`HellVineMaxLength`, stopping at the floor), so every vine cell hangs from a solid cell or
the vine over it; else an air cell over its biome's `Surface` (a floor's top or a dry pool's, never the
floor light) is now and then its `GroundPlant`. Flora only ever takes pocket air. **Trees** grow over
that and do not go through `TreeGenerator` (hell has no heightmap): hell is cut into
`HellTreeCellBlocks` squares (8, dividing the chunk), and each cell of each layer roots at most one
tree, a pure function of (cell, layer, seed): a hash picks the root column at least `HellTreeCellMargin`
inside the cell, the column's biome the species and chance, a hash one of the column's floors in the
layer (`HellGenerator.IsCavernAir` scans, its lattice samples memoized), and the root must stand on the
biome's `Surface`. It grows to maturity in a `HellTreeSpace`: free only in its own cell's columns and
in pocket air before the flora, so trees never meet, never enter rock, and the tree's cells all lie in
its chunk column. The shape is cached per key (`HellTrees`' `GenerationalCache`,
`HellTreeCacheCapacity`, cleared by `WorldSeed.Apply`) and `HellTrees.Stamp` (`Stage.HellTrees`, after
the hell stamp on both the wholly-hell and the mixed path) writes each tree's cells with their state
bytes over whatever flora stood there, so a tree is the same whichever chunk stamps it, and a vine cut by
a tree cell stays held by it. The species are ordinary tree JSON with no `worldgen` block (so
`TreeGenerator` never plants them): `fungal_tree` (oak logic, a pad cap of `fungal_cap`, an opaque-tiled
leaves block that, like every leaf block, passes light, casts no AO and hides no face, glowing teal at 9
in the fungal glow's palette slot, and decays like leaves) on
`fungal_log`, and the leafless `charred_tree` on `charred_log`. The plants are cross models
(`glow_fern` teal light 6, `ember_bloom` ember light 5, both `needsSupport`), and `hell_vine` is
`support: "above"`: each cell is held by the one over it, a solid ceiling or a vine, so a vine cut
anywhere drops what hangs below, through mining's recursive pop and, with this change, the blast scan
(`BlastCrater.PopIfUnsupported` follows a popped block's dependents past the blast box) and leaf decay
(`SupportPop.PopAround`, shared with the random tick, recurses), with no new block flag. Every tile is committed art, except the charred and fungal tree tiles, which are placeholders recorded in `USER_TODO.md`.
`HellFloraTests`; `visual-examples/hell-flora.json` (`VOXEL_TIME=147`) frames the Fungal Grove and the
Ashlands.

**Fireclay, fire bricks and charcoal** (PR-3, PR-4) are the refractory and the fuel of the later
works. `fireclay` (`LayeredOres.Fireclay`, a `BandedOre` in the `FireclayMinY..FireclayMaxY` band of stone, Dynamic
worlds only, see "Worldgen") drops four `fireclay_ball`s; two press into two `fireclay_brick_raw`, which a kiln's **bake
chamber** fires into a `fire_brick`. The alloy furnace's `alloy_bricks` are two fire bricks and the bloomery's
`bloomery_bricks` two fire bricks and two of the `cobblestone` tag (`KilnBakeTests.TheFurnaceAndBloomeryShellsAreMadeOfABakedMaterial`).
Coke is the coke oven's alone (see "The coke oven"). **Charcoal** (`item/charcoal`) is coal
from wood: a log charred in a covered pile ("Charcoal piles" below) or, faster, in a coke oven. It burns as long as coal and
goes wherever coal goes, through data alone: the `coals` tag (the torch takes `{ "tag": "coals" }`), `furnace_fuel` and
`lantern_fuel` (`CharcoalTests`: every recipe, hearth and lantern that takes coal takes charcoal). **Fuel per structure**: a `kiln` or `bloomery` object may name a `fuels` item tag
(`KilnProfile.FuelTag`, `BloomeryProfile.FuelTag`, checked once tags load by `RecipeLoader.LoadWorkRecipes`), and its
hearth then refuses any other fuel (`StationFuel.Accepts`): the alloy furnace burns `tags/furnace_fuel` (coal or charcoal), the
bloomery `tags/bloomery_fuel` (coke), the mud brick kiln anything.

**The sky people's materials** (the blocks: "The sky people's set" in `content-blocks-items.md`) run through stations the
game already has. `cobbled_skystone` is a member of the `cobblestone` tag, which the anvil, the quern, `bloomery_bricks` and
`stamp_mill_frame` take, so an island start loses nothing; it cooks back into `skystone` (`cook/`), the stuff of the bricks,
and crushes like cobblestone (`crush/`). Roof tiles are fireclay: two `fireclay_ball`s and a cobbled skystone make eight
`raw_roof_tile`s, the bake chamber fires them one by one into `roof_tile`s, and four with a plank block make two
`slate_roof_tiles`. The `bronze_bell` is cast in the casting basin from 400 ml of bronze and melts back into as much.
Windcedar logs go through the saw (`saw/windcedar_log.json`) like any log.

**The bake chamber** (`Simulation/KilnBakeChamber.cs`, `KilnState.Bake`) is a kiln's second slot, there when its
profile's `bakeCap` is above 0 (the mud brick kiln's 8). `recipes/bake/<input>.json` share the campfire's schema
(`{input, result, count, cookSeconds}`, `CookRecipe`, `ContentRegistry.BakeRecipes`/`BakeRecipeForInput`, one per input;
a `tag` in place of `input` compiles one recipe per member). Whatever a campfire cooks (`recipes/cook`: meat and fish, cobbled stone, raw molds, mudballs) also
bakes in the chamber, into the same result in `KilnConfig.CampfireTimeShare` of the time, without a file of its own
(`RecipeLoader.BakeWhatCampfiresCook`); a `recipes/bake` file for the input takes its place.
It holds up to `bakeCap` units of one input, bakes them one at a time while the kiln is lit (a dead fire pauses the unit,
never resets it) and keeps the results until collected; a load whose result would mix with a different waiting result is
refused. Right-click: an empty hand collects the waiting results before it lifts the crucible out, an item that melts goes
into a crucible standing in the hearth first (the only way sand turns into glass: molten, poured into the casting
basin), and otherwise a bake input loads the chamber, but one that also burns only while sneaking, so a
plain click still feeds the hearth. An input whose recipe is gone (coal in a kiln saved before the coke oven) stays put and
comes back out to an empty hand (`KilnBakeChamber.TryCollect`). A broken kiln
drops what the chamber held, unbaked and baked. It saves with the kiln (`KilnData.Bake*`), rides the end of each kiln
record on the wire (protocol 76) and shows in the kiln's bars (`StationBars.Kiln`). Its charges are drawn on the
hearth floor beside the bowl (`StationPasses.DrawBakeStack` at `KilnLayout.BakeLocal`): the waiting input stacked on
one side, the baked results on the other, up to `KilnRenderer.MaxBakeShown` each; `visual-examples/kiln-bake.json`
films both (the kiln op's `bake` loads raw fire bricks). `KilnBakeTests`.

**The coke oven** (`coke_oven` / `coke_oven_part`, `CokeOvenManager`, `World.Stations.Smithing.CokeOvens`) dry-burns: it is the only
place that makes coke, and the fast way to charcoal. A tower 2x2 and 4 high, the first structure of mixed blocks: four
`stone_bricks` (the firebox, its arch in front), eight `fire_bricks` (the block of four fire brick items) and four
`bronze_plating` (bronze plates from the anvil) on top, so nothing in it needs iron or coke. Its anchor's `cokeOven` object is
`{"loadCap", "fuelCap", "kindleSeconds", "liquid", "tankMl"}` (`CokeOvenProfile`); where its fire, fuel, trough and vent lie
is `CokeOvenLayout`, mirroring `models/block/coke_oven.json` (`tools/generate-coke-oven-model.py`).
- **Recipes**: `recipes/dry_burn/<name>.json`, `{"input" or "tag", "inputCount", "result", "count", "seconds", "liquidMl"}`
  (`DryBurnRecipe`, `DryBurnLoader`, one an input; the liquid is the oven's). Coal and charcoal give coke, logs, branches,
  bark and sawdust charcoal. No planks: a log saws into sixteen, so any plank recipe would beat the log's.
- **The batch** (`CokeOvenState`, GL-free): up to `loadCap` charges of one recipe char together. A batch owes
  `kindleSeconds` plus the recipe's `seconds` a charge, so a full oven is much cheaper than a single lump, and a load added
  to a burning batch lengthens it. A dead fire pauses it. Products come out all at once and block the next load; units short of a charge
  stay. The firebox burns any fuel and takes its next unit only while the chamber holds a charge. What the trough has no room
  for burns off, never holding the batch back. A full oven must beat a covered pile of as many logs and give no less charcoal
  (`CokeOvenTests`).
- **Clicks** (`Interaction/CokeOvenInteraction`): a click loads one charge or one fuel, a crouched one all that fits (`TryFillWithBlocks` runs
  before the crouched placement, so logs go in instead of being set down against it). What both
  burns and chars (coal) goes by the cell pointed at: the bottom layer is the firebox, the rest the chamber. An empty hand
  takes the products, or the raw load of an oven that is out; crouched, the load and the fuel of any oven. An empty bucket draws a whole bucket of creosote or none.
- **Pipes**: item pipes work its Load, Fuel and Charred ports; a fluid pipe pulls its creosote into a boiler (below).
- It saves in `StationSaveData.CokeOvens`, rides the end of the works in the station snapshot (protocol 237,
  `CokeOvenSnapshots`), warms, lights, smokes from its vent and reverts like a bloomery. A broken one drops its load, fuel and
  products and loses its creosote. `visual-examples/coke-oven.json` (`VOXEL_TIME=147`).

**Creosote** (`molten/creosote.json`) is a cold molten material like latex and milk, so it has no fluid block: buckets, tanks
and pipes count it in ml. Its `burnSeconds` (seconds a liter) makes it a fuel. `creosote_bucket` and
`wooden_creosote_bucket` are **whole** containers: the item's `holds` object (`{"liquid", "ml", "emptied"}`, `Item.LiquidId`,
`VesselLinkResolver`) says what is in it and what it is once spent. Such a bucket has no levels, so a craft can take it as an
ingredient (`tags/creosote_buckets`) and hand the empty one back (`Item.CraftRemainderId`), and it burns in any hearth without a
`fuels` tag, the empty bucket staying in the hand; a hearth that breaks never drops one (`StationFuel.IsSolid`). What it is for: `treated_planks`
and their slab, stairs and fence (`"flammable": false`, so fire neither catches nor spreads on them), rails, 24 torches a
bucket, a long fire in a kiln, and the **boiler**: its `kiln.liquid`/`liquidMl` give it a tank (`KilnState.LiquidMl`, saved
and on the wire) that a bucket fills whole and `FluidPipeManager.MoveLiquid` by up to `PipeConfig.LiquidMlPerTransfer` a
transfer. The fire takes solid fuel first, then sips of `KilnConfig.LiquidSipMl`.

**Charcoal piles** (`Simulation/Charcoal/`, `World.Stations.CharcoalPiles`, tuning `CharcoalConfig`). Stack whole
logs (the `log` tag, a full-cube state: a placed log or a full-girth trunk cell, never a branch or twig;
`CharcoalPileShape.IsLog`), bury every face in a `charcoal_cover` block (dirt, grass, sand, gravel, mud, silt, the clays,
ash; under the pile any full solid block seals too) and strike a fire starter (or a fire spell) on a log through the one
gap left. `CharcoalPileManager.CanIgnite` joins the logs face to face (at most `MaxLogs`), and lights only with at most
`MaxOpenFacesToLight` faces open, so a bare stack or a tree never lights; it reads cells alone, so a client's target
agrees, and `IgniteKiln` (the kiln and bloomery path of `IgniteItem` and `SpellBlockImpact.Light`) calls it after them.
A lit pile smolders `SmolderBaseSeconds + SmolderSecondsPerLog` a log while every face is covered (checked every
`CheckSeconds`); a face open (the lighting gap, or a cover dug away) counts toward `OpenGraceSeconds`, and a closed cover
resets the count; past the grace it **burns** for `BurnSeconds` and falls in. Falling in turns the share that had charred
(`CharcoalCount`, the logs nearest the lit cell first) into `charcoal_heap` (a charred log that crumbles into one charcoal,
`hasItem: false`) and the rest into `ash`, through `RandomTickCells.Replace` (journaled, remeshed, the fluid, leaf decay,
gravity and support hooks); a smoldered-through pile is all charcoal. A pile whose logs were all dug out is forgotten, and
one over an unloaded chunk freezes. Piles save in `stations.json` (`StationSaveData.CharcoalPiles`) and ride the end of
the station snapshot (`CharcoalPileManager.WriteNet`, protocol 163) for a client's look-at label over a log or its cover
(`CharcoalPileReadout`: smoldering, open with the seconds until it catches, or burning, and a charring or burn bar) and its
smoke (`FurnaceEffects.SeepSmoke` puffs through the top cover, thicker while open; a burning pile's top cells join the
hearth flames). `CharcoalPileTests`, `CharcoalServerTests`; `visual-examples/charcoal-pile.json` (`VOXEL_TIME=147`).

**The kiln** (`Simulation/KilnManager.cs`, keyed by the structure's anchor cell) is the furnace half.
How a kiln behaves is its anchor block's `KilnProfile` (the `kiln` object, `BlockType.Kiln`), which
`KilnState.Profile` caches from `KilnState.AnchorId` whenever a kiln is registered, restored or
mirrored (`KilnManager.ProfileOf`; never saved or sent, so the state, `stations.json` and
`StationNetCodec` are shared by every kiln size). Right-clicking it with an item declaring
`fuel.burnSeconds` stores a unit, up to the profile's `FuelCap` of **one** kind; a firestarter only lights a kiln that has fuel
(`CanIgnite`; an `ember_shard` is both, so a plain click with it loads a cold, empty hearth and otherwise strikes, and a
crouched one always loads: `BlockInteractions.LoadsAsFuel`, `EmberShardTests`; a held button stops there and after the last
shard, `RightClickAction.IsHoldSpent`, so a repeat neither lights with a second one nor takes the crucible bare-handed), and igniting spends the first unit at once, so four coal burn for four minutes and
then go out (planks, 8 of which craft one oak planks block via `oak_planks_from_plank`, burns 15 s a unit). The stackable `block/crucible_raw` uses the crucible model with wet clay in hand and on full supports.
It drops itself and has no metal storage. `SaveNames` resolves older `item/crucible_raw` stacks to the block.
**Carrying molten metal.** Every vessel by the ml pours alike: `CastingManager.TryStartPour` reads only the stack's
contents, so a crucible, a latex bucket and the iron bucket (`molten_bucket`, 1000 ml, any one metal or glass) all fill a
fired mold or the casting basin, in part or with some left over. A vessel in hand is filled by a right-click on a kiln whose
crucible holds molten metal, on a smeltery or on a faucet set against one (`Interaction/MetalLadle`: the metal
`KilnManager.PourMaterial` names, as much as fits, once a press). A bucket on a fire that has nothing for it is refused with
a toast: it never goes in. `IronBucketTests`, `SmelteryWorldTests`.

A fired crucible (`crucible_raw` shaped from four mudballs on the potter's table, fired on a campfire,
`recipes/cook/crucible_raw.json`) right-clicked in stands in the hearth, and
anything with a melt recipe right-clicked after that
charges the vessel with **pending** metal — gated by `KilnManager.CanAccept`, which needs room
(every metal, molten and pending, counted together, and at most `CrucibleComponent.MaxMetals` metals) and a metal
that may join the vessel (`AlloyRules.CanMix`): a **plain kiln** (`canAlloy` false) keeps its crucible to **one
metal** and refuses another while any of the first is in it, molten or pending; the **smeltery** (the alloy furnace,
below) takes any. Charging needs no fire. A lit kiln then turns `KilnManager.MeltChunkMl` (the same for every kiln) of
one metal's pending charge molten every `KilnProfile.MeltSeconds` of its profile (the base 2 s over its `meltSpeed`):
the lowest-id metal with pending charge (`AlloyRules.NextToMelt`, `KilnManager.MeltingMaterial`). Melting **pauses**
rather than resets when the fire dies: `KilnState.MeltLeft` simply stops ticking, so relighting resumes the partial
chunk. A vessel **lifted out** (an empty hand, `BlockInteractions.TryKilnInteract`) keeps only its molten metal: its
unmelted charge drops at the kiln as the pieces it was charged as (`Simulation/Crucibles/CrucibleCharge.TakeUnmelted`;
whole pieces only, so a partly melted cast's sliver is lost and no metal is ever made). `MeltProgress01` and `DisplayMoltenMl` are
what the render pass reads and neither depends on `Lit`, which is what keeps the drawn pool rising
smoothly between chunks and stops it dropping the instant the last unit burns out.
`DisplayPendingMl` is their conservation complement (drawn pending + drawn molten = `TotalMl`),
and `KilnManager.PendingPile` turns the charge into the pile of pieces over the rim (at most
`KilnRenderer.MaxPendingLumps`, the top ones kept): a stack per metal with pending ml, each piece drawn as an input
that melts into that metal (`CrucibleCharge.PieceOf`: the last input charged, `CrucibleComponent.PendingInputId`, when it
melts into it, else a crushed ore of it), the metal melting on top, whose top piece shrinks to nothing as its last unit
melts — so a smeltery charged with copper, lead and tin shows all three, and the charge never cuts out. A new kiln's
`MeltLeft` starts at a whole `MeltSeconds` (`KilnManager.Ensure`), since a smeltery never stands the crucible that
restarts it. The pool is every molten metal together, tinted as `KilnManager.PoolMaterial` (the metal with the
most molten ml), and the tooltip of a carried crucible lists each metal's molten and unmelted ml.
Breaking the structure drops the stored fuel, the crucible and its unmelted charge (as pieces) at the mined cell — the
molten metal inside is lost.

**The bloomery and the anvil** (`Simulation/Smithing/`, namespace `VoxelEngine.Simulation.Smithing`, tuning in
`BloomeryConfig`) make iron. `SmithingStations` owns both registries as one unit (`World.Stations.Smithing`), so the frame, the
save and the station broadcast each plumb one object. The flow is crushed iron + fuel -> **bloomery** (kept hot by
landing on a **bellows** at one of its tuyeres) -> `bloom` -> blooms stacked on the **anvil**, a recipe picked with the
smithing hammer's right-click and hammered out with its left (**the forge**, below) -> the part or armor + `slag`. There
is no wrought iron: the bloom is the forge metal.
- **The bloomery** (`bloomery` / `bloomery_part`, a 2x2x2 `multiblock` built from `bloomery_bricks` (fire bricks and
  cobblestone) around a `trex_windpipe` (its `multiblock.fitting`, right-clicked into the finished cube, given back
  when the bloomery breaks; every T-rex drops one and nothing else does, see "Multiblocks" in `content-blocks-items.md`); a stepped shaft with a tapping arch in front and an open throat on top, whose arch, throat and
  prop spots are `BloomeryLayout`, mirroring `models/block/bloomery.json`) is declared by a
  `bloomery` object on the anchor block: `{"oreCap", "fuelCap", "ore", "bloom", "tuyeres"}` (`BloomeryProfile`, parsed by
  `BlockSchemaParser.ParseBloomery`, `BlockType.Bloomery`; the two names resolve to ids at load and a missing or unknown
  one throws naming the file; `tuyeres` is at least one `[x, y, z]` cell in the authored, north-facing local space, each
  just outside a side face of the volume, refused otherwise; it is only legal on a multiblock anchor and never with
  `kiln`). It does **not** reuse `KilnProfile`/`KilnLayout`, which carry crucible semantics. `BloomeryManager` (keyed by
  anchor, main thread only) copies the kiln's pattern: `Ensure`, `Update` as the integrity sweep (a blast reverts the
  structure and drops what it held), `Capture`/`Restore` (`StationSaveData.Bloomeries`), `WriteNet`/`ReadNet`,
  `NotifyBlockRemoved`. Right-click (`BlockInteractions.TryBloomeryInteract`, in the chain after the kiln) loads the
  profile's ore and any fuel one unit at a time, a firestarter lights it (`IItemUseWorld.CanIgniteKiln`/`IgniteKiln` cover
  both structures, so a fire spell does too) once it holds ore and fuel, an empty hand collects the finished blooms, and
  no new ore goes in before that. **Heat model** (`BloomeryRules`, GL-free): a lit bloomery loses `HeatDecayPerSecond` of
  its 0..1 heat a second; at or over `BandMin` the unit progresses one second a second (`ProgressRate`, the same at full
  heat: **nothing is too hot**, every finished unit of `SecondsPerOre` is a bloom and the fuel burns at one rate), and
  under it the unit's progress **runs back**, linearly faster the colder the fire, up to `ColdReverseRate` for a dead one,
  never under 0 and never losing the ore. A jump on the spot onto the bellows once per `PumpCooldownSeconds` (or a
  second) beats the decay.
- **The bellows** (`bellows`, a pleated leather bag between boards, crafted from oak planks and hide) carries the
  `"bellows": true` flag (`BlockType.IsBellows`). It **gives under a weight**: `"sink": 0.5` makes it a sink block, so a
  player's body settles slowly into its top half (`SinkLayer`, the same rule on a client and a server), and
  `BellowsSquash` (`SmithingStations.Bellows`, display only, fed every player's feet by `LocalPlayer.UpdatePlayerModel`)
  holds the bag down to the lowest feet standing in it and swells it back at `BloomeryConfig.BellowsExpandSpeed` once
  they leave (raising `Released`, the `bellows_return` intake, the step a bag pressed far enough is let go). While it is not a full block its cell sits in `ChunkManager.SwingingCells`, so the mesher leaves it out
  (the bellows never joins the greedy pass for that) and `SmithingPasses` draws its model squashed; it sets
  `occludes: false`, since a squashed bag must not hide the face of the block beside it. Only player bodies sink, so a
  mob standing on it does not press it down (`visual-examples/bellows-squash.json`). It works only from a **tuyere**: the cells the profile names, turned with
  the structure's facing (`BloomeryProfile.IsTuyere`, through `MultiblockShape.RotatePoint`); the shipped bloomery's two
  sit beside the back lower cell of each side wall, where `models/block/bloomery.json` stands a brass-rimmed nozzle out of the
  inset hearth tier to the face of the volume, its end the `bloomery_tuyere` tile (`BloomeryLayoutTests` holds a nozzle
  to every tuyere cell). Heat comes only from a body
  **landing** on it: `World.Stations.PressBellows(feet, halfWidth, fall)` finds the bellows a hair under the feet
  (`BellowsProbe`: the middle, then the footprint's corners) and calls `BloomeryManager.PressBellows(cell, fall)`, which
  adds `BloomeryRules.LandingHeat(fall)` (nothing under `BellowsMinFallBlocks`, so a settle or an auto-step never pumps;
  `BellowsBaseHeat` plus `BellowsHeatPerBlock` a block fallen, capped at `BellowsMaxHeat`) to every lit bloomery with a
  tuyere at that cell whose own `PumpCooldownSeconds` has run out. The callers are the authoritative simulation only, never
  a client: the local player's `FallTracker` landing (`LocalPlayer`, beside the fall damage; not in water), a server
  player's accepted state (`ServerPlayer.ObserveAcceptedState` returns the landing's drop, `PlayerSessions.PressOnLanding`), and every non-flying mob's dry landing (`Mob.NoteLanding` keeps the fall for
  `Mob.TryTakeDryLanding`, taken in `World.Update` apart from the cosmetic landing dust; the same landing sounds, see `landSfx`). Item drops never press. A later
  automation (a mechanical bellows, automated feeding) is `P-59` in plans/TODO.md; `PressBellows` takes any source.
- **The anvil** (`anvil`, a plain model block made of cobblestone so the chain can bootstrap) is a **work station**
  (see "Work stations" below) with `"workstation": {"tool": "hammer", "recipes": "forge", "surface": 0.9375}`: forge
  metal (any item a `recipes/forge/` recipe takes, `ContentRegistry.IsWorkInput("forge", id)`: ingots, chain, blooms,
  vulcanite shards and refined vulcanite) stacks on it, with a chain armor piece's lining or plates beside the stack, a
  right-click with a member of the `hammer` tag (the `copper_hammer`, a blow every 3.5 s, and the `bronze_hammer`,
  bronze-headed, `tool.hitDelayMs` 2500, so there is no spamming; the iron, steel, rimesteel, vulcanite and magmasteel hammers are the same tool with a
  shorter delay, their heads forged from 4 blooms, steel blooms, rimesteel ingots, refined vulcanite or magmasteel ingots) opens its recipe list, and the hammer's hits forge the pick, dropping
  its result and `byproduct` (a bloom's slag, one per bloom) on top of the anvil. Recipes are data
  (`recipes/forge/<result>.json`, see the top of this file), so another solid metal plugs in with its own files.
- **Persistence and the wire.** The bloomeries save into `stations.json` (`Bloomeries`) beside the work stations
  (`Anvils`, see "Work stations") and ride the **end** of the `StationState` frame, after the cast molds
  (`World.Stations.WriteTo`, `ClientMirror.ApplyNetworkStations`); a bloomery carries no overheat or slag. A client's copies
  are display-only mirrors that never tick.
- **Look and feel.** `RenderManager.Smithing.RenderSmithing` (`SmithingPasses`) draws the ore charge as a pile in the
  throat, its top piece shrinking as the unit smelts (`BloomeryLayout.ChargeStack`), the fuel as a bed on the hearth
  inside the arch, the finished blooms piled at the arch's front with the metal heating on one side of them and the heated on the other, and an anvil's
  stack as one face-up piece per unit, each resting on the one below and turned a little against it. A lit bloomery's
  hearth and throat glow with an ember bed whose brightness follows the heat (`BloomeryRules.GlowAlpha`, dull under the
  band, full at `BloomeryConfig.GlowFullHeat`), it smokes out of its throat, and a jump in its heat (a landing on the
  bellows, or lighting it) throws a burst of sparks out of the throat (`Particles/FurnaceEffects`, `BlastSparks`; it
  reads the heat alone, so a client's mirror plays it with nothing on the wire). A lit bloomery joins
  `AmbientEffects.FireCells`, so it throws embers and a point light.
  The look-at label shows a status line (`LookLabelState.Detail`, `SmithingReadout`): a lit bloomery's heat with
  `too cold` / `good`, its ore and smelt percentage, a done run's blooms, or a work station's line (see "Work
  stations").
- **Slag** (`slag`, the byproduct of every bloom hammered into a part) crafts into `slag_bricks`, a plain building block, beds rails (4 for 24) and
  grinds into gravel (`recipes/crush/slag.json`).
- `IronChainTests` (the chain's relations, including that the anvil, hammer and bellows need no iron, that no crafting
  recipe takes a bloom and that every forge recipe is reachable), `BloomeryManagerTests` (no
  too-hot, the cold run-back, the tuyeres and their facing), `IronWorksWorldTests` (a bellows landing, the last hit's drops and
  the right-clicks in a live world, sneaking included), `GameServerTests.APlayerLandingOnABellowsAtATuyereWorksItOnTheServer`;
  `visual-examples/bloomery.json` (`VOXEL_TIME=147`, the `bloomery` op's `bellows`, the `anvil` op's `select`/`hits`
  and the `hammer` op) films the tuyere hole, two landings blowing a cold fire good and a head hammered out;
  `visual-examples/anvil-forge.json` (`VOXEL_TIME=147`, the `anvil` op's `metal`/`count` and the `forge` op) films two
  bloom stacks, the recipe list on each, a pick and the hits that forge it.

**Power networks** (`Simulation/Power/`, tuning `PowerConfig`) turn machines. A block's `power` object
(`{"kind": "shaft" | "crank" | "water_wheel" | "windmill" | "steam_engine" | "machine" | "gearbox" | "clutch" | "hub" | "motor", "output",
"capacity", "draw"}`,
`PowerProfile`, `BlockSchemaParser.ParsePower`; the output, 0..4, and the capacity only on a source, the draw only on a
machine, both above 0 and at most `PowerProfile.MaxLoad`) makes it a power block: it needs `facing: horizontal` and
`axisFromFace` (upright on a floor or ceiling, or lying out of the wall it is placed against: the axis it turns about,
`PowerNetworks.AxisOf`). What moves on one is its model's **parts** (the `parts` schema and its motions are in
"Models" in `content-blocks-items.md`; the pose rules and the pace in "Machine motion" in `animation.md`): the chunk
meshes a power block's elements that name no part (a casing, a bed, a frame) with the light, shadows and reflections
of any other model block, leaves the part elements out (`VoxelEmitter`, the cell recorded in `Chunk.PartCells`), and
`PowerPartPasses` (`StationPasses.PowerParts`) draws each part posed at its cell, instanced per part and lit at the
cell, in the entity pass and as a shadow caster (not in the water reflection, like the chests). A shaft, crank, wheel
or windmill is one part, so the chunk draws nothing of it; a gearbox turns its fast and slow stubs, a hub one stub
pair per axis. The item icon, the held and dropped item and the place and break pop show the whole model as authored
(`BlockPopGeometry.TryBuild` pops such a cell as its static model), and `BlockCubeCache` still scales an oversized
rotor's icon down (`PowerDisplayScale`).
`PowerNetworks.Build` (GL-free, deterministic) joins a
block to the block in the next cell along its own axis, either way, when that one lies along the same axis (a shaft carries
the turn end to end; two side by side or across never touch), and a machine to a block on any of its six sides that lies
along the axis toward it, whatever the machine's own axis (`PowerNetworks.Joins`: a shaft's end drives a sawmill placed on a
floor, and a machine between two shafts on different axes links them like a gearbox; two machines join only end to end), up
to `MaxNetworkCells`; a network's key is its lowest cell. A **clutch** (`clutch`, two shafts, a wooden gear and a copper plate) is a shaft
a right-click disengages and engages again (`BlockInteractions.TryToggleClutch`, the state byte's
`PowerProfile.ClutchOpenBit` written through the edit hooks, so a client's `Use` intent does it on the server and every
client sees the cell change): disengaged it joins nothing. A **power hub** (`power_hub`, kind `hub`, three wooden gears,
a shaft, four planks and two copper plates; drawn standing still by the chunk, its model a casing with an axle stub out of every face) takes
the turn on any side and gives it out of every side at the same speed: it joins like a machine on all six sides (any
block lying along the axis toward it, whatever the hub's own axis) and also joins a machine or another hub on any side
(`PowerTests.AHubGivesTheTurnOutOfEverySide...`). A **gearbox** (`gearbox`, two wooden gears, a shaft, four
planks and two copper plates; drawn standing still by the chunk) joins like a shaft, but its fast end, its model's north face (the side it faces,
`PowerNetworks.FastSignOf`; the bottom when upright), turns `PowerProfile.GearboxRatio` times as fast as its slow end:
`Build` gives every cell a shift, a power of that ratio of the key cell's speed (`PowerNetworks.ShiftAcross`,
`PowerNetwork.RatioOf`/`SpeedOf`), and a loop whose gearboxes bring it back at another speed, or a shift past `MaxShift`,
**jams** the network (`PowerNetwork.Jammed`). The **load model** is Create's: every running source (a crank while its
spin lasts, a wheel with water in its rim) adds its `capacity`, every machine its `draw` times its ratio (and a quern at the end of a spinning
block `PowerConfig.QuernDraw`), and a network whose draw is over its capacity **stalls**: it stands still, as a
jammed one does, until a source is added or a machine taken off (`PowerManager.RunSources`). A source's output is taken
back to the key cell's side of the gearboxes before the strongest one wins. The look-at label of a machine says so
("Stalled, overloaded", "Jammed by its gearboxes"), and every other power block shows its speed and its network's load
(`StationBars.PowerDetail`: "Speed 3, load 4 of 8", "Disengaged"). The crank carries 4, the water wheel 8; the ore washer
draws 4, the sawmill 8, the mechanical bellows 2; the windmill carries 12, the steam engine 32
(`SteamEngineWorldTests`, `visual-examples/steam.json`).
`PowerManager` (`World.Stations.Power`) rescans the loaded chunks whose palette holds a power block every `SweepSeconds` and rebuilds
the networks, so no edit path needs a hook. On the authoritative side a right-click on a `hand_crank` (`BlockInteractions.
TryTurnCrank`, so a client's `Use` intent turns it on the server) starts its spin over: its network turns at its output
scaled by the spin left, running down to still over `CrankSpinSeconds`; a `water_wheel` turns at its output while water
stands in or runs through its rim (`PowerManager.WaterRunsThrough`, see "The water wheel" below); a `windmill` (a bronze gear, a shaft, eight planks and two bronze plates; its sails
reach two cells round the hub, so its model is far bigger than its cell and it collides as a plain cube) turns at its
output scaled by the wind (`PowerManager.WindStrength`: 0 while anything solid stands in the disc of
`PowerConfig.WindmillSweepRadius` round its hub across its axis, else from `WindmillCalmShare` at sea level up to all of
it at `WindmillFullHeight` above); a `steam_engine` (the last step of "The machine ladder"; the
largest capacity) turns at its output while it touches a lit **boiler** with water at it (`SteamSupply.Steams`, handed to
`PowerManager` by `World`): the boiler is a 2x2x2 kiln of `boiler_plating` (two iron plates and two fire bricks each)
whose `kiln.boiler` flag marks it, so it is tracked, fuelled (by hand or its pipe Fuel port), lit, saved, swept and
mirrored like any kiln, and it counts as watered while a water cell stands against any of its cells or a fluid pipe
reaching into one (`PipeShape.IsPort` takes every boiler cell) belongs to a network with a pulling end in water, which is
never used up (`SteamEngineWorldTests`; the same boiler steams alembics, by touch or gas pipe: see "The arcana works"
in `arcana.md`); a network turns at its strongest source unless it stalls or jams, and
a machine reads its cell's speed with `PowerManager.SpeedAt`. A client builds the same networks, shifts and draws from its
mirrored cells and takes only each network's speed, capacity and stall, by key, from the end of the station snapshot
(`WriteNet`/`ReadNet`, a byte of `PowerProfile.MaxOutput`, a float and a bool, protocol 130); both sides turn each
network's angle at `RevolutionsPerSecond` per unit of speed, within `PowerNetworks.AnglePeriod` so every ratio's angle runs
on without a jump. The `shaft` (four from two oak planks), the
`hand_crank` and the `water_wheel` (a shaft, planks, one or two `wooden_gear`, four planks sawn into a cog, and one or two
copper plates; the shaft and the gear at a workbench with a saw) are the first blocks, so power needs the bronze handsaw and is useless until a machine
stands on it; machines come with P-21 (below). A **quern** with the end of a power block that spins (not a machine) against it, from above, below or any side
(the block lies along the axis toward the quern), turns by itself at that block's speed (`PowerManager.QuernSpeed`,
`QuernManager.Update`: `RevolutionsPerSecond` at speed 1, so a faster network grinds faster), rolls `SuccessChance` as each
rotation ends, and stands still where it is when the block does. A turn by hand runs at speed 1, a shaft's own pace
(`FullRotationSeconds`), to the end of the rotation. A top a shaft keeps turning sounds its grind again only once the last
is over. The quern's own snapshot carries its turn by hand and its speed (version 221), and a client's driven top eases
toward the server's angle (`QuernTests`, `StationNetCodecTests`). A spinning wheel and a loom are driven the same way (next section). `PowerTests`, the crank, quern and clutch cases in `GameServerTests`;
`visual-examples/power.json` (`VOXEL_TIME=147`, with the gearbox, stall and clutch labels).

**The water wheel** (`water_wheel`, `water_wheel_rim`) is a disc one cell thick and three across: a hub, the power block that
joins its networks, and a rim block in each of the eight cells round it (`wheelRim`, `WheelShape`: a rim cell's state is
the axis and its place, so it names its hub with no search). Water flows into, through and out of every one of its cells as
through air (`floods`, `FloodedBlocks`: see the block schema in `content-blocks-items.md`), and the wheel turns while **any
rim cell** holds water, a source, flowing or falling; water beside, below or only in the hub's own cell does nothing, more
of it changes nothing, and lava and oil stop at the wheel. The hub's model is the whole wheel, one turning part drawn from
the hub's cell (`tools/generate-water-wheel-model.py`), so the rim draws nothing itself. `Interaction/Wheels/` holds its
edit paths: `WheelEdits.Plan` plans nine cells or a refusal with its toast (each must be air, water or what a placed block
takes over, free of bodies, falling cubes, tracks and garden rules), each cell keeping its water; `TakeDown` (from
`BlockEditor.RemoveBlock`) takes the whole wheel with any cell for one item, `WheelCells.TryClearRest` does it for a blast,
and both leave the water at its level. `WheelEdits.Update` sweeps the loaded wheels every `PowerConfig.SweepSeconds` on
the authoritative side: a hub with **no** rim (a one-cell wheel of an older save, or one a scenario sets down raw) grows
its rim where all eight cells are loaded and free, waits while only a body is in the way, and else drops as its item; a
wheel a raw writer took a cell of comes down for one item, and a rim whose hub is gone for none. With a wheel in hand
the round outline of the one it would place shows, red where something is in the way ("One outline round a whole object" in
`rendering.md`). The look-at label, outline and pop cover the whole wheel from any cell (`WholeBlock`,
`BlockPopGeometry`, turned as it stands), and the cracks draw on its drum. A bucket neither fills from nor pours into its
cells. A refused prediction is corrected `WheelShape.Reach` cells round its target. `WheelEditsTests`,
`PowerTests`, `GameServerTests.AWaterWheelPlacedInWaterTurns...`; `visual-examples/water-wheel.json`.

**Powered machines** (`Simulation/Power/MachineManager`, `World.Stations.Machines`, tuning `MachineConfig`, plans/TODO.md P-21) are
power blocks of kind `machine` with a `machine` (`"crush" | "saw" | "bellows" | "wash" | "hammer" | "assemble" | "drive" | "coil" | "cut"`, `MachineKind`; a `drive` is the railway's track drive and a `dynamo` the electric networks' source, which `MachineManager` skips: see "Drives and buffers" in railway.md and electricity.md) and, for a stamp mill or a
sawmill, `seconds` a unit at speed 1 (`PowerProfile.Machine`/`Seconds`, `BlockSchemaParser.ParseMachine` refuses either on
the wrong block). They join their network like a shaft, and also take a shaft's end against any side (`PowerNetworks.Joins`), and their casings stand
still while their parts work ("Machine motion" in `animation.md`); `PowerManager.Machines()` lists each with its network's speed.
Each kind's recipes are `MachineRecipes.For` (GL-free, a fixed order, so an index means the same everywhere; each a
`MachineRecipe`: accepted inputs, an input count a unit, the result and byproducts): a `stamp_mill`'s are the quern's
`recipes/crush` (every unit), a `sawmill`'s are all woodworking: its own `recipes/saw` (the quern's schema with byproducts:
a log into 16 planks and 2 `sawdust`, a quick fuel) followed by every crafting recipe of one ingredient that needs the
workbench's `saw` upgrade (planks from a hollow log, the slabs, stairs, doors and trapdoors, the wooden gear, shafts and
support beams; the stone slabs and stairs a saw bench cuts too; the fence and the wooden shield take two ingredients, so
no machine works them), less the inputs a saw recipe of the same result already covers. A **spring coiler**
(`spring_coiler`, kind `coil`, a spring in 2 s) works `recipes/coil`, wire into springs, for a draw of 4: all one hand crank
gives, so it needs nothing past the bronze stage. A **cutter** (`cutter`, kind `cut`, a unit a second for a draw of 6) works
`recipes/cutter` (plates into wire, glass into panes, papyrus into paper, cotton and cloud wool into bandages, each with a
better yield than by hand) followed by the saw bench recipes of a block that is not wood (stone slabs, stairs and panels,
which a sawmill cuts too; `BurnRules.IsWood` on the input). Both folders share the quern's schema with an `inputCount`. An **assembler** also works `recipes/assemble`, crafting recipes no
bench lists (`ContentRegistry.AssemblyRecipes`: the insulated wires). A
machine works the recipe its
player **picked** with the wrench (`MachineManager.Pick`/`PickAt`, below), or on auto the first that takes what it holds
(`MachineRecipes.Resolve`). On the authoritative side only, a machine holds up to `MaxMixParts` stacks, each up to
`InputCap` (`MachineManager.MachineState.Held`): one input, or the parts of a **mix**. A crush recipe may list
`ingredients` (`{item, count}`, at most `MaxMixParts`, `CrushRecipe.Ingredients`, `MachineRecipe.Mix`) and must then be
`machineOnly`, the tier flag: no quern or hand hammer works it (`ContentRegistry.CrushRecipeForInput` skips it; the quern
refuses a part with a toast, `BlockInteractions.QuernRefusal`). `recipes/crush/black_powder.json` stamps 3 saltpeter, a
sulfur and a charcoal into 4 black powder. A machine takes an item only when some recipe (its pick, or on auto any)
takes it together with what it already holds (`MachineManager.Takes`, `MachineRecipe.TakesAll`), so a stranger never
joins a mix and a chest feeds only the missing part (`PullInput` tries each slot in turn); a mix works once every part is
in (`MachineManager.Missing`) and each unit spends every part. A right-click with an input it takes puts as much of the
stack in as fits, anything else takes every stack back
(`BlockInteractions.TryMachineInteract`, so a client's `Use` intent does it on the server). While its network turns its
progress runs at its cell's speed, a stack too small for one unit (the recipe's input count) or that the pick does not
take waits, and each finished unit spends the input count and throws the recipe's result and byproducts out on top of it;
a machine whose block is gone drops what it held. An **ore washer** (`ore_washer`, kind `wash`; `MachineKinds.HoldsInput` is the one rule for the machines that hold a stack) works
`recipes/wash` only while water reaches it (`MachineManager.Watered`: a water cell against it, or a fluid pipe against it
whose network pulls from a water source, `FluidPipeManager.SuppliesWater`; the water is never used up): each crushed ore
becomes its `washed_<metal>` (melting into 150 ml against crushed ore's 100) and the trace its ore carries as
`<metal>_flecks` (20 ml: copper gives tin, tin copper, lead silver, silver lead, gold silver); iron is not washed (the
bloomery takes crushed iron). The **stamp mill** (`stamp_mill`, a 2x2x2 machine structure of `stamp_mill_frame`, each
of forged iron plates, iron springs, planks and cobblestone, so iron tier) is the powered crusher: a `crush` machine on
the multiblock anchor, a unit a second for a draw of 8. A shaft's end against any of its cells drives it, a
right-click, a pipe or the wrench on any cell works its anchor (`MachineManager.AnchorOf`; `KindAt` answers a part with
its anchor's machine), and its results come out over the whole structure (`StampMillWorldTests`;
`visual-examples/machines.json`'s `stamp_mill`). A **trip hammer** (`trip_hammer`, kind `hammer`, bronze tier, its draw within a water wheel's give) set on a work station lands one hit
there every `seconds` at speed 1 (0.8 s, three times a bronze hammer's pace) while its network turns, through the hand's
own `BlockInteractions.WorkStationHit` (handed to `MachineManager` as its strike, `machine: true`), so it works the recipe
picked on the station, the only one its stack offers, or with nothing picked the one the station last finished
(`WorkStationManager.State.MachineWorkable`, `RepeatResultId`), and the last hit drops the result; pipes feed the
station's Stack port and the second input's Extra port, so a chain line runs unattended without picking again
(`TripHammerWorldTests`; it runs on an early source's give and at no less than twice a hand hammer's pace). An **assembler** (`assembler`, kind
`assemble`) holds nothing of its own: its recipes are every
workbench recipe a plain workbench crafts and the wire, whose wirecutter it wears in its chests, none that needs another upgrade, so it is no way round one (`MachineRecipes.For`, `MachineRecipe.Whole` with its `Ingredients`), its
wrench picks one (`MachineKinds.HasRecipes`: it has side roles and a recipe grid, but takes no stack), and once a stroke
(`seconds` at speed 1) it crafts that recipe out of the chests on its pulling sides when they hold every ingredient
(plain stacks only, and any instance of a tool the recipe wears: "Tools a recipe wears"), pushing the result out like a stamp mill (`MachineManager.Assemble`; the label says
what it makes; `MachineTests`, `visual-examples/assembler.json`). A `mechanical_bellows` set at a tuyere
strokes every `BellowsStrokeSeconds` at speed 1, each stroke a press of `BellowsStrokeFallBlocks` through the same
`World.Stations.PumpBellowsAt` a landing body uses (`BloomeryManager.PressBellows`, `KilnManager.PressBellows`). What a machine holds
is saved (`StationSaveData.Machines`) and rides the station snapshot ahead of the machines' side roles
(`MachineManager.WriteNet`/`ReadNet`, protocol 117; since protocol 163 a stack count and each stack; since protocol 148 the stroke clocks of the bellows, trip hammers
and assemblers follow the picks, so a client's hammer falls with the server's hit), so a client's look-at label reads the same: a stamp mill or sawmill shows
what it holds and how many after that item's icon (`LookLabelState.DetailIcon`; or that it is empty; a mix lists every
stack and then what it still needs, or that no recipe takes them together) and a bar of the
unit's progress captioned with its network's speed ("... into <result>" or "makes <result>" once a recipe is picked),
a bellows its speed (`StationBars.Machine`/`MachineDetail`); a quern
likewise names the crushable waiting on it after its icon (`StationBars.QuernDetail`), a spinning wheel and a loom with how
many of the unit's are in ("3/4 Yarn"). Every machine is made at the workbench
with a shaft, at its tier on the metal ladder and at its price on "The machine ladder": the ore washer,
trip hammer, spring coiler and cutter from `bronze_gear`s (bronze cast in the fired `mold_gear`, which melts back), like the
windmill; the stamp mill from iron; the sawmill (with `steel_saw_blade`s forged from steel blooms), the mechanical bellows
(from a hand bellows) and the assembler from steel. The ore washer also takes magnetite pebbles (its lodestones sort the
ore), like the clutch and the power hub: the machines past the deep caves the magnetite lies in.
`MachineTests`, `MachineMixTests`, the sawmill, spring coiler and cutter cases in `GameServerTests`, the mill's mix in `CharcoalServerTests`; `visual-examples/machines.json`, `visual-examples/wire-machines.json` (`VOXEL_TIME=147`).

**Machine side roles** (`Simulation/Logistics/`, plans/TODO.md P-20): each of a machine's six sides (`SideRoles.Faces`, the
mesher's face order: north, south, west, east, up, down) has a `SideRole` (`Disabled`, `Input`, `Output`, `Both`), kept per
cell in `MachineManager.Ports`; a side nobody set keeps its store's default (`SideRoles.MachineDefault`, hopper-like: the
top an input, every other side an output; a machine of several cells has the blocks against its whole face on a side,
`MachineSides.Against`), and only the sides set away from it are stored and saved
(`StationSaveData.SideRoles`). Every
`MachineConfig.PortSeconds` a stamp mill or a sawmill with room pulls from the chests against its pulling sides the first
stack it has a recipe for (and that matches what it holds), up to its cap; each finished unit's result and byproducts go
into the chests against its pushing sides (`ChestTransfer.Place`), and what none takes falls out on top as before. The
chests are the server's, so a client with one open sees it fill through the chest versions (`ChestSessions`); a pushing
side against an item pipe hands the output to the pipe (`PipeManager.Deliver`). The machine's screen sets the roles (below).
`MachinePortTests`, the sawmill case in `ChestServerTests`; `visual-examples/machine-chests.json` (`VOXEL_TIME=147`).

**The machine screen** (`UI/Machines/`, `MachineScreenRenderer`, `App/MachineScreenInput`). A wrench's right-click on a machine
with recipes opens it; so does an empty hand on the assembler, which holds no stack a bare hand could take out
(`SideConfigInteraction.MayConfigure`, which the server judges role changes, picks and watching by). It shows the machine
between the chests and pipes that stand at its pulling and pushing sides, joined by glass with the items in it (running,
standing still without power, packed red when the output is full, empty red when it starves), and three cards: a tile for each
of the six sides, the roles of the picked one, and the recipe with CHANGE RECIPE, which puts the recipe grid in place of the
rest (AUTO first, the hovered one with its parts in the hint). The big line on top is the reason `MachineManager` itself
recorded when it decided to work or wait (`StatusAt`, `MachineStatus`: a `MachineWait` with the item and count it is about;
worded by `MachineStateText`), never one the UI worked out. A `MachineReport` holds it and what the chests against each side
hold: singleplayer takes one every `MachineConfig.ReportSeconds`, a client is sent one while its screen is open
(`MachineSessions`, see "The machine screen's watch" in `multiplayer.md`). What a machine runs on stands in one line over it
(`MachineScreenRenderer.DrawSupplies`: the shaft, an ore washer's water), where a new need gets its entry. `MachinePortTests`,
the machine screen case in `ChestServerTests`; `visual-examples/machine-screen.json` (`VOXEL_TIME=147`).

**Item pipes and the wrench** (`Simulation/Logistics/PipeManager`, `World.Stations.Pipes`, tuning `PipeConfig`, plans/TODO.md P-20).
A block with `renderer: "pipe"` and a `pipe` object (`{"kind": "item" | "fluid" | "gas"}` (gas: see "The arcana works" in `arcana.md`), `PipeKind`, `BlockFieldRules.ParsePipe`,
`BlockType.PipeKindById`) is a pipe: `PipeShape` (GL-free) gives it a 6 px core and an arm toward every pipe of its kind and
every container it reaches into (an item pipe: a chest, a stamp mill, a sawmill or a station with ports, below), on the sides
its state byte leaves on (bit
`d` switches the connection toward `CubeFaces` direction `d` off, so two pipes join unless either cut the side between
them); `PipeEmitter` meshes exactly those boxes, closing an arm's end (`PipeEmitter.CapsArm`) unless it joins a pipe of
its kind or meets a full opaque cube, so an arm into a quern, a chest or water shows no hollow
(`visual-examples/pipe-ends.json`), and `BlockShape` hands them to the raycast and collision. Its model only
gives the tile and the icon (`block/pipe_inventory`). Every `TransferSeconds` the authoritative side finds the item pipes
(`PaletteSweep`, shared with the power sweep; the clock and the cleanup of a gone pipe's roles are `PipeSweep`, which every pipe kind shares), and each network's ends (an arm into a container) move items by the pipe
side's role (`PipeManager.Ports`, default `SideRoles.PipeDefault`: deliver): a pulling end takes up to `ItemsPerTransfer`
of the first stack in its chest that another end takes, and hands them to the delivering ends in turn (a chest by
`ChestTransfer.Place`, a stamp mill or sawmill by `MachineManager.TryInsert`); a machine's output rides in through `Deliver`.
Items move at once, nothing travels inside a pipe. **Stations** are containers too: every station with an inventory has
**ports** by what its block is (`StationPortCatalog`, GL-free, `StationPort`; a multiblock part has its anchor's): a kiln
(the mud brick kiln, the alloy furnace) its Fuel and Melt and, by its profile, Bake/Baked,
Carburizer/Steel and Heat/Heated (cold metal in, hot metal out), a bloomery Ore, Fuel, Bloom and Heat/Heated, a coke oven Load, Fuel and
Charred (no port takes a bucket of liquid, since nobody could take the empty one back), a campfire Food and Cooked, a quern Grind and Output, a spinning wheel and a loom Fiber and Output, a barrel
Hides (what it soaks into an item), Bark (what turns its water) and Leather (black powder is not piped), a work station Stack and Output (and Extra, the second input beside the stack, when a recipe
of its folder takes one; appended last, since ports save by index), a stump Output, a cast mold or basin Cast, an
alembic Smelt, an orb table Orbs and Filled.
`Simulation/Logistics/StationPorts` (built by `World` over the station managers) works them by each station's own one-unit
rules, after tracking a station nobody touched yet (`BlockInteractions.TrackStationAt`). Each pipe side also names a
**port** (`SideRoles.PortOf`, `AutoPort` by default): a delivering end puts an item into that in-port, or on auto into
the first in-port that takes it (so fuel finds a kiln's hearth and ore a bloomery's charge); a pulling end takes
everything waiting at that out-port, or on auto at each out-port in turn, hands it on, and what no end takes falls out
on top of the station, like a machine's output (an orb table's Filled orbs stay on it, `StationPorts.PutBack`). **Output** (`StationPort.Product`) is the port of the stations that
throw their product out the moment it is made instead of holding it: a quern's crush, a spinning wheel's yarn and a loom's fabric (hand turned or shaft driven), a
work station's finished work (by hand, or a trip hammer's stroke through `BlockInteractions.WorkStationHit`) and a stump's split. They all go through one helper,
`Simulation/Logistics/StationOutput` (`World.Stations.StationOutput`, authoritative only): `PipeManager.DeliverFromStation` hands
the result, then each byproduct, to the item pipes against any cell of the station, first the sides that pull from it
(on auto or on Output, the wrench's PULL), then every other linked side that is not NONE, each to the delivering ends of
its network that are not the station itself; what none takes drops where it always did, as one pile per kind. One case waits instead (`StationOutput.TryThrowOut`,
`PipeManager.LeadsToFullStation`): a quern, wheel or loom whose pipes lead to another one that works its product but is full
(a loom takes no yarn while it weaves) keeps its finished unit unspent and hands it over at the end of a later turn. So an
unconfigured pipe from an anvil to a chest carries its work, while a pipe that only feeds the station (its chest side
PULL) has no other delivering end and leaves the output to drop, never back into the feeding chest. A tool or gear
piece (an anvil's iron ring) goes too: it is new, so `ChestTransfer.Place` gives it a chest slot and an instance of its own; one
already lying in a chest as an instance is never pulled back out. Nothing waits at Output, so a pulling transfer finds it empty
(`StationOutputTests`, the forge case in `GameServerTests`; `visual-examples/station-outputs.json`). The port rides with the side's role on the station snapshot and in the
save (`SideRoles.WriteNet`, a byte after each role; `StationSaveData.SideRoleData.Ports`; protocol 132)
(`StationPortTests`, the port case in `GameServerTests`; `visual-examples/station-pipes.json`). The `wrench` (`use.action: "configure_sides"`, `ItemUseAction.
ConfigureSides`) right-clicked on a pipe opens its side configuration, on a machine its screen (above; `SideConfigInteraction.
TryOpen` claims the click first in the right-click chain, `RightClickOutcome.SideConfig`, `App/SideConfigInput`,
`UI/SideConfig/`, `SideConfigRenderer`): one row per side, after EnderIO's conduit screen, with what stands against it, its
LINKED/CUT toggle and the PULL/PUSH/BOTH/NONE roles, the picked one polished; a pipe side facing a station names the
port it works before the station ("Fuel: Kiln"), and a click on that name cell cycles auto and each port in
turn (the `SideConfig` intent carries the port, plus one, in `Recipe`). A click in a machine's
recipe grid picks one (`SideConfigInteraction.ApplyPick`: singleplayer here, a connected client predicting it and sending a
`NetIntentKind.PickRecipe` intent with the index in `Slot`, -1 auto, which the server judges like a side change). The
picks ride the station snapshot after the machines (`MachineManager.WriteNet`, each with its machine kind, protocol 131)
and save by recipe name as `StationSaveData.MachinePicks` (`MachineRecipeTests`, the pick case in `GameServerTests`;
`visual-examples/sawmill.json`). Each click is one `SideConfigInteraction.
Apply` (the role in the pipe's or machine's `SideRoles`, a pipe's connection as a state write through the edit hooks):
singleplayer here, a connected client predicting it and sending a `NetIntentKind.SideConfig` intent (cell, side in `Slot`,
role and an off bit in `Material`; the server judges the wrench in hand and the reach). The cut reaches every client as a
cell change and both role stores ride the end of the station snapshot (`SideRoles.WriteNet`/`ReadNet`, protocol 115); the
pipes' roles save as `StationSaveData.PipeRoles`. `item_pipe` (eight from three iron plates and a glass) and the wrench
(two iron plates, a steel gear and a rubber bar) are made at the workbench. `PipeTests`, the wrench case in `GameServerTests`;
`visual-examples/pipes.json` (`VOXEL_TIME=147`, with the `sideconfig` scenario op).

**Fluid pipes** (`Simulation/Logistics/FluidPipeManager`, `World.Stations.FluidPipes`, plans/TODO.md P-20) are the `fluid` pipe kind,
which never joins an item pipe (both walk their networks through `PipeNetworks`). A fluid pipe reaches into fluid cells,
fluid outlets (a block with the `fluidOutlet` flag, `BlockType.IsFluidOutlet`), barrels, ore washers and any cell
of a boiler (`PipeShape.IsPort`; the washer and the boiler only drink from it, see `FluidPipeManager.SuppliesWater`).
Every `PipeConfig.FluidTransferSeconds` a network moves one source: a pulling end (a side the wrench set to pull or both;
`FluidPipeManager.Ports`, default deliver, its own store on the station snapshot and saved as
`StationSaveData.FluidPipeRoles`, protocol 116) in a fluid source scoops it, and the first delivering end that takes it
(`FluidPipeManager.Takes`: an outlet over air or that fluid flowing, a barrel with room for a whole source of it) gets
it: an outlet pours it into the cell under it, a barrel holds 1000 ml more (`BarrelConfig.SourceMl`).
What a barrel's recipe made (tannin) runs from a barrel at a pulling end into the barrels at delivering ends by the ml
(`FluidPipeManager.MoveBetweenBarrels`, `PipeConfig.LiquidMlPerTransfer` a transfer); its water stays, since it only moves by the source. The scoop and the pour are the bucket's own edit paths
(`IItemUseWorld.ScoopFluidCell`/`PourFluidCell`, which run the fluid, leaf-decay and edit hooks), so every client sees the
cells change. `fluid_pipe` (eight from three iron plates and a fireclay ball) and `fluid_outlet` (a fluid pipe and an
iron plate) are made at the workbench. `FluidPipeTests`, the fluid wrench case in `GameServerTests`;
`visual-examples/fluid-pipes.json` (`VOXEL_TIME=147`). **Molten metal** rides the same (metal) pipes, though it never
becomes a cell: a fluid pipe also reaches into a smeltery (a kiln that is its own vessel, any of its cells) and a cast
mold or basin (`PipeShape.IsPort`), and each transfer a pulling end in a smeltery holding molten metal starts a pour of
the metal its faucets would pour (`KilnManager.PourMaterial`) into every delivering end's idle mold that casts it
(`FluidPipeManager.PourMolten` -> `CastingManager.TryStartFaucetPour` with `stream: false`: the faucet's drain at its
pace, drawn with no stream, the mold's pool rising as it fills), which rides the cast's own snapshot
(`SmelteryWorldTests.AFluidPipePullingFromItPoursItsMetalIntoAMoldAtTheOtherEndWithNoStream`;
`visual-examples/smeltery.json`'s `pipe_pour`). A crucible kiln has no drain, so only the smeltery pours down a pipe.
A pulling end in a coke oven moves its creosote into a boiler the same way, straight from tank to tank.

**Work stations** (`Simulation/WorkStations/WorkStationManager`, namespace `VoxelEngine.Simulation.WorkStations`) are
one mechanic behind the anvil, the fleshing beam, the leather table and the potter's table: any plain model block with a
`workstation` object `{"tool", "recipes", "surface", "stack", "pool", "doneSfx"}` (`WorkStationProfile`, `BlockType.WorkStation`, parsed by
`BlockSchemaParser.ParseWorkStation`; `tool` is an item tag, checked once tags load, or left out for an empty hand
(`WorkStationProfile.BareHanded`, `Mining.IsStationTool`), `recipes` a folder under `recipes/`
whose files `RecipeLoader.LoadWorkRecipes` loads for every folder some block names, `surface` the height its stack is
drawn at). Every work recipe (`WorkRecipe`, `Station` = its folder) uses the schema at the top of this file plus an
optional `"extra": {"item", "count"}` second input (`ExtraId`/`ExtraCount`; a
registered item other than the input and the result, 1-64, never on a pool folder), and one result is made by one
recipe across all folders.
- **The stack.** A station holds a stack of one input (`State.InputId`/`InputCount`) and the recipe picked for it with its
  hits (`SelectedResultId`, `Hits`, `CooldownLeft`). Right-click (`BlockInteractions.TryWorkStationInteract`): an input of
  the station's folder in hand stacks one more (`TryStack`, refused for another input or at `StackCap`, the largest recipe
  of that input), a second input one of the stack's recipes takes (`ContentRegistry.IsWorkExtra`) lies beside the stack
  (`State.ExtraId`/`ExtraCount`, up to `ExtraCap`, the most any recipe of the folder takes of it; nothing lies beside an
  empty stack), and anything else, an empty hand included, takes one back, the second input first (`TryTake`; a crouched
  click takes all of both, see "Taking inputs back out"; a pick the smaller stack no longer covers is forgotten with its hits); the station's tool never claims this click and a
  bare station none at all, where a held block is spent rather than placed (see "use before place" under the right-click
  chain) and only a crouched click places against it.
- **The pick and the hits.** The tool's right-click on a station whose stack has more than one recipe offered
  (`BlockInteractions.TryOpenWorkList`, `RightClickOutcome.Forge`; a single-recipe stack, every fleshing beam input, needs
  no pick and opens nothing) opens the recipe list (`App/ForgeInput`, `UI/Forge/ForgeView` + `ForgeLayout`, drawn by
  `ForgeRenderer` under the block's name: one card per recipe `WorkStationManager.Offered` gives the stack, that input's
  and no more than it holds). A card **picks** (`SmithingStations.Select` -> `TrySelect`; nothing leaves the stack yet),
  and the list closes on a pick, CLOSE, E, Escape, the pause menu, death, another item in hand, leaving reach or the stack
  running out. The tool's left button then works it (`LeftClickAction.UpdateWorkStationHit`, `Mining.IsStationTool`; a hammer winds
  its blow up first and the hit lands as it comes down, see "Hammer strike" in `animation.md`):
  `TryHit` needs a recipe to work (`State.Working`: the pick, or the only recipe offered, which the first hit picks, so a
  fleshing beam needs no list; paid for, the second input included, `Affords`; a trip hammer's hit, `machine: true`, works
  `State.MachineWorkable`, which with nothing picked picks again the result the station last finished, `RepeatResultId`)
  and the gap since the last hit run down (`State.CooldownLeft`, ticked in `Update`, with
  `BloomeryConfig.HammerSlackSeconds` of jitter allowed on a server); the hit that reaches `hits` takes the input off the
  stack (and its second input) and throws the result and byproduct out, into the pipes against the station first and on top of it what they
  leave (`BlockInteractions.WorkStationHit`, `World.Interactions.WorkStationHit`, `StationOutput`; see "Item pipes and the wrench").
- **Persistence and the wire.** Saved in `stations.json` as `Anvils` (`AnvilData`, the anvil's old names kept so older
  saves load: `Metal`/`Count` the stack, `Selected`/`Hits`/`Cooldown` the pick, `Extra`/`ExtraCount` the second input, `Repeat` the last result), clamped on load and a pick
  that no longer resolves forgotten (a station holding only a last result still saves; `Finished`/`FinishedCount`, in older saves
  the scraped hides waiting on a beam for salt, load as raw hides on the stack); on the wire after the
  bloomeries: block id, input id and count, pick, hits, cooldown, second input id and count,
  last result (protocol **63**, the last three since **152**, no waiting result since **277**). Connected,
  a pick is predicted on the mirror and sent as `NetIntentKind.Forge(cell, result id)` and a hit predicted (from the
  mirrored `Working`) and sent as `NetIntentKind.Hammer(cell)` (`IntentReplay.ForgeFor`/`HammerFor`: the station's tool in
  hand, the player's own ray on it, and for a hit its gap run down); stacking and taking back ride `Use`.
- **Look.** `SmithingPasses` draws the stack on the station's surface as one face-up piece per unit (at most ten, each
  an even share past that, so a stack of chain stays a pile), the second input as a pile spread toward -X; the look-at line (`SmithingReadout.WorkStation`)
  names the work and its hits, the stack, the second input and what the pick still lacks of it; the recipe list's cards price the second input on a third line, the hits beside the name
  (`ForgeView.ExtraId`; `visual-examples/chain-armor.json`, `VOXEL_TIME=147`, films a chain batch, a tunic with its
  lining, a trip hammer making chain from a pipe, a crucible fitted into its shell and the centipede set worn), and the station bar (`StationBars.WorkStation`) fills with the picked hits.
- **Pools and the potter's table.** `"pool": true` makes the stack a pool of one material (`ContentRegistry.IsPoolStation`
  by folder; `RecipeLoader` refuses a folder some stations pool and others do not, and a pool folder whose recipes do not
  all take one input and make one result with no byproduct or collect item). Its list (`Offered`) is every recipe of the
  folder whatever the pool holds, so it opens on an empty pool too, and a card the pool cannot pay for prices it in red; a
  hit needs `State.Workable` (the pick, paid for: `Affords`), so working short of clay is refused; the pick survives the
  pool running short and stays picked once made (its hits back at 0), so holding the button makes another while clay
  lasts; and a result of the folder's recipes put on the station (`TryReclaim`) goes back into the pool at its recipe's
  input count, refused past the pool's cap. A bare-handed station picks with an empty hand's right-click, works with the
  empty hand's held left button at the bare hand's pace (`Mining.HitGapSeconds(null)`, punching it, never mining it),
  takes its stack back only to a crouched click (all of it), and lets any other item's click fall through. The
  **potter's table** (`potters_table`, three logs and two mudballs; a throwing wheel on a spindle above a foot wheel,
  `models/block/potters_table.json`) is both, with `stack` 32: mudballs fill it, its `shape` folder makes every raw mold,
  `casting_basin_raw` and `crucible_raw`, and the raw piece put back returns its mudballs, so it replaced the mold craft
  and uncraft recipes. `SmithingPasses` draws a pool as a low heap (one piece per `PoolUnitsPerPiece`); once a piece is
  picked, one lump of clay is set out where it will be shaped and the rest of the heap moves aside, and the lump shrinks
  as the piece grows out of it in the same spot (`Juice/ClayShaping`, tuned in `StationDisplayConfig`): each hit eases
  the progress on, squashes the lump and the piece flat and lets them stretch back (`MathUtils.SquashStretch`), and
  throws off a few bits of clay; the finishing hit drops the piece and sets the next lump out. It reads only the mirrored
  hits and the time since the last one (`WorkHitPulses`), so every player sees the same
  (`visual-examples/clay-shaping.json`). `SmithingReadout` names the pick, its hits and its cost against the pool.
  Nothing new rides the wire or the save: the pool is the stack.
- `GameServerTests.ARemotePlayersSecondInputBesideTheAnvilsStackReachesEveryClient`, `IronWorksWorldTests`,
  `BarrelWorldTests`, `PotteryWorldTests` (the table's right-clicks and the empty hand's held left button),
  `GameServerTests.AHammerHitIsJudgedByTheHammersGapOnTheServer`,
  `GameServerTests.APottersTableIsFilledPickedAndShapedBareHandedOnTheServerAndItsPoolReachesTheClient`;
  `visual-examples/potters-table.json` (`VOXEL_TIME=147`) films the table, its list and a raw mold shaped on it.

**Leatherworking** turns a hunted hide into the leather set in five visible steps, the way the iron works do:
**skin -> scrape -> salt and dry -> tan -> cut**.
- **Skin.** Deer and boars drop `hide` (shown as Raw Hide; the id is kept for older saves) and the dire boar a pile of
  them (`loot/<species>.json`); a giant centipede (the jungle's caves) always leaves 1-3 `centipede_hide`, a champion
  more (it rolls its loot again).
- **Scrape** on the **fleshing beam** (`fleshing_beam`, a strapped log on splayed trestles, crafted from a log and planks), a work
  station with `{"tool": "knife", "recipes": "scrape"}`. Raw hides stack on it; a knife (`tags/knife.json`: the
  `flint_knife`, crafted from flint and a branch, and the metal, obsidian and fang daggers, and the King Crab's `sharp_crab_claw`) scrapes the one recipe
  of its stack (`recipes/scrape/scraped_hide.json`, and `scraped_centipede_hide.json` in more strokes) in a few left-click strokes, with no pick (a knife's slice never claims a click on
  the station its tag works: `LeftClickAction` checks the station tool before the blades), and each `scraped_hide` (or
  `scraped_centipede_hide`) pops off the beam as it is done.
- **Salt and dry** on a **drying rack** (see "Drying rack"), one salt a hide: the scraped hide becomes the `salted_hide` (or
  `salted_centipede_hide`) the barrel takes. The branch rack holds one, the windcedar rack two.
- **Salt** comes from **rock salt** (`rock_salt`, any pickaxe, drops 1-3 salt), which `WorldGen/Features/RockSaltGenerator`
  lays in the top `WorldGenerationConfig.RockSaltDepth` cells of bare surface stone: the deep sea floor (an ocean column
  below the gravel band) and every soil-stripped column (`DirtDepth` 0: bare-rock crests, ravine walls), in patches of a
  2D noise (seed offset 189, `RockSaltFrequency`/`RockSaltThreshold`), replacing stone only so a carved cave stays open.
  It runs after the cave ores and before the water (`Stage.RockSalt`).
  Highlands start far from spawn, so early salt comes from the sea. `RockSaltTests`.
- **Tan** in a **barrel** of tannin (see "Barrel"): bark turns its water into tannin, and 500 ml of that turn a salted hide
  into two leather (a salted centipede hide takes a full barrel and twice the time into two `centipede_leather`). Bark is
  split off with the planks when an axe splits a log on a stump (`loot/log_split.json`, `hollow_log_split.json`) and burns
  as a little fuel.
- **Cut** on the **leather table** (`leather_table`, a stitched mat over a drawer), a work station with
  `{"tool": "knife", "recipes": "cut"}`: leather stacks on it, the knife's right-click lists the patterns
  (`recipes/cut/leather_<piece>.json`, and `centipede_<piece>.json` from centipede leather) and its strokes cut the pick.
  No crafting recipe makes the leather set any more (the cotton and raw-hide recipes are gone), and the `bellows` takes
  leather. The **centipede set** (`sets/centipede.json`, cap 6, tunic 9, pants 8, boots 4, gloves 3 and 4 more as a set,
  about iron's) keeps leather's speed and swings quicker (a 2-piece move speed bonus, attack speed at 3), gives max
  health like the metal sets do (tunic and full set, a little under iron's) and is fully warm (`warmth`, see "Climate
  protection" in `player-systems.md`); centipede leather also lines the steel armor (see "Chain armor").
- `IronChainTests.EveryWorkRecipeIsReachableFromTheRawWorld` covers every station folder.

**Barrel** (`barrel`, five oak planks; `src/Simulation/Barrels/`, declared by the `barrel` object in `content-blocks-items.md`).
It holds up to its `capacityMl` of liquid by the ml with what soaks in it, or keeps the items of its `stores` dry (10
`black_powder` and the rope of its fuse; several stores lie side by side).
- **Contents** are one value, `BarrelContents` (immutable: liquids by the ml, items by kind, the running recipe's progress),
  the same in the placed barrel (`BarrelManager`), on a carried one's `ItemStack`, in the save and on the wire. A liquid
  is a world fluid or a cold molten material (`BarrelLiquid`); a barrel takes only those some barrel recipe names.
- **Recipes** (`recipes/barrel/<name>.json`, `BarrelRecipeLoader`, `BarrelRecipe`): `{"liquid", "liquidMl", "input", "seconds",
  "working", "verb"}` and either `"resultLiquid"` (with an optional `"resultMl"`) or `"result"` (with an optional
  `"count"`), all per unit of input, one recipe an input. Shipped: `tannin` (250 ml water and a bark, 25 s), `leather`
  and `centipede_leather`. The rules are `BarrelRules`: every unit in the barrel soaks in one run, which starts by itself
  once there is liquid for all of them; a unit that joins later sets the run back by its share; a run keeps its liquid
  and its units until it is done. `StepWays` lists them for the steps to a recipe.
- **Right-click only puts in** (`Interaction/Stations/BarrelInteraction`): a bucket of water or tannin pours, an input or a
  store's item goes in one a click (as many as fit while crouched), an empty bucket scoops, tannin before water. **Water
  moves by the whole bucket only** (`BarrelConfig.SourceMl`: 1000 ml of room to pour, 1000 ml free to scoop), so a part of a
  barrel never becomes a full water bucket; bark uses up a smaller rest. Tannin moves by the ml. A refused click is
  claimed and says why in a toast. The crouched empty hand takes the items out unless a run has begun (`StationTakeOut`).
- **A barrel is never spilled.** Whatever takes its block away leaves its **filled form** (`filled_barrel`, a lidded barrel,
  `filledFormOf`): an instance item (`BlockType.KeepsContents`) carrying the contents (`BarrelManager.NotifyBlockRemoved`,
  `DropRemoved` for the paths that roll loot), in creative too. Setting it down places the `barrel` and hands them back
  (`BlockPlacer.TransferPlaced`). An empty barrel is the plain stacking block. The tooltip lists what is in one
  (`BarrelReadout.Lines`).
- **Powder explodes.** The store with an `explosive` is the charge and the one with a `fuse` its fuse, a second a rope; rope
  only goes in once there is powder. `BarrelRules.ChargeOf` makes the `ExplosiveProfile`: a full barrel's radius (10) and
  damage (240) times the share of powder to `BarrelConfig.BlastRadiusPower` and `BlastDamagePower`, so 1 powder is a smaller
  blast than a stick of dynamite, 2 about the same and 10 far larger. Fire or a blast lights it, breaking it never does; it
  burns as a `PrimedBlock` (see "Explosions" in `architecture-and-worldgen.md`), which cannot be broken, emptied or picked up,
  and goes off at once without rope. One lit by a blast takes the short chain fuse.
- **The fuse is drawn** along `BarrelFuse` (GL-free): out of the powder, over the rim and once around the staves, longer with
  every rope, swept as a cord by `CordSweep`. On a lit one it burns back from its end, where `PrimedBlock.Spark` is, and the
  radius of the charge tells how high the powder stands (`BarrelRules.PowderShare`), which is all a client is sent.
- It ticks with the works (`SmithingStations.Barrels`), saves as `Barrels` in `stations.json` (`BarrelSaveCodec`, which a carried
  one's `ToolData.Barrel` uses too) and rides the `StationState` frame after the work stations (protocol 282). A save's
  `tanning_vat` loads as a barrel (`SaveNames`, `BarrelSaveCodec.FromVat`): its bark is tannin, its batch comes out tanned.
- `BarrelPass` draws what is in it: the liquid at its height, the made one fading in over the one it soaks in (which is
  stained its color), the soaking things afloat, the powder rising with its count. The look-at bars are `BarrelReadout`.
  The models and tiles are `tools/generate-barrel-art.py`'s.
- `BarrelTests`, `BarrelWorldTests`, the loopback `BarrelServerTests`, `FluidPipeTests`; `visual-examples/barrel.json`,
  `powder-barrel.json`.

**Drying rack** (`branch_drying_rack`, five branches and a rope, capacity 3; `windcedar_drying_rack`, three windcedar planks, capacity
6; `src/Simulation/Drying/`, declared by the `drying` object in `content-blocks-items.md`; the igloos' `drying_rack` is only a
decoration). What dries is the same on every rack (`recipes/dry/`, `DryingLoader`) and each recipe has a **weight**; a rack holds
**one kind of item at a time**, as many as its `capacity` bears (`DryingProfile.FitsOf`, capacity over weight), and refuses what is
heavier than that: `tea_leaves` weigh 1 (30 s), any raw meat of the tag `raw_meat` 2 (into `dried_meat`, 300 s), a scraped hide 3 (into
a `salted_hide`, 150 s, the centipede's 210 s) and a soft cheese 4 (into a `cheese_wheel`, 600 s), so a cheese needs the windcedar
rack. A recipe may name a **catalyst** and how much of it each piece takes, salt for hides (1), meat (2) and cheese (6): a
right-click with it rubs one into the first piece that lacks some, and a piece starts only at its full amount. Otherwise any hand
takes the dry ones off, and an empty one the fresh when none is dry (`BlockInteractions.TryRackInteract`, `DryingRackManager.TryUse`,
`RackState.TryHang`, `TryRub`). A piece taken down before it started gives its salt back, whichever way it comes off (a click, a
crouched click, a broken rack: all through `RackState.Take`); once started the salt is spent. Every started peg dries on its own
clock (`DryingRules.Step`) while the rack stands **in the open** (`DryingRules.AirAt`, looked at once a second): no solid block but leaves
within `DryingConfig.RoofSearch` cells over it (`Roofs.IsOpen`, which `FireRules.OpenToSky` shares) and no rain or snow falling
on it, which never happens above the clouds. A pause loses nothing. The rack ticks with the works
(`SmithingStations.Racks`, given the world's weather), saves as `Racks` in `stations.json`, rides the `StationState` frame after
the barrels and drops what hangs on it when its block goes. A save without `Catalyst` is from before racks took salt and held one
kind: what hung then counts as salted, dries and comes off, however mixed, and only nothing more goes on until the rack is empty.
`DryingRackPass` draws the load as its `hangs` entry says: a sprite by the stem (`SpritePose.HungByTheStem`), a block (the cheese)
at its own size in a rope sling between the poles, with crumbs for the salt rubbed in, and the result once dry. The look-at line and
bar are `DryingReadout` ("Salt 2 of 6", what keeps it from drying). Tests: `DryingRackTests`, the loopback `DryingRackServerTests`;
`visual-examples/dairy-racks.json`, `hide-drying.json` (the branch rack, a hide from the beam to the rack to the barrel).

**The alloy furnace** (`alloy_furnace` / `alloy_furnace_part`, `multiblock.size` 3) is the second
kiln and the **smeltery** (PR-5): a 3x3x3 hollow shell of `alloy_bricks` (two fire bricks each,
`recipes/alloy_bricks.json`) built around a found `alloy_crucible` (its `multiblock.fitting`: right-clicked into the finished
shell, spent, given back when the furnace breaks; a bare hand on the shell shows where it is found; the battle tower's
roof treasure always holds one and a goblin hideout's stash one in ten; see "Multiblocks" in `content-blocks-items.md`),
so bronze waits for the tower, with
`{"fuelCap": 8, "meltSpeed": 1.5, "canAlloy": true, "vesselMl": 3200, "fuels": "furnace_fuel"}`. It is the same
`KilnManager` state, save and wire shape; only its profile and its model differ.
- **Its own vessel.** `vesselMl` (`KilnProfile.VesselMl`/`IsVessel`; `canAlloy` and `vesselMl` come together or not
  at all, `BlockSchemaParser.ParseKiln` refuses either alone) makes the structure the vessel: it refuses a crucible
  (`TryPlaceCrucible`), and a melt input in hand charges `KilnState.Contents` straight in (`KilnManager.HoldsMetal`).
  Any metal goes in; every pending charge melts, and each lit tick then turns the **molten** full sets of an alloy's
  parts into the same ml of the alloy, molten (`AlloyRules.Resolve`). When alloys compete for a metal they share (tin
  is in bronze and pewter, copper in bronze and sterling, silver in sterling and electrum) the alloy the vessel holds
  the most full sets of goes first, the recipe order breaking a tie, so what the player put in decides; whatever makes
  no full set stays as it is (`AlloyRulesTests`). Breaking it loses the metal, like a crucible's.
- **The metal list.** An empty hand on any of its cells claims the click as `RightClickOutcome.MetalList`
  (`SmelteryInteractions.TryOpenMetalList`, after the work list in the chain; `TryKilnInteract` lets an empty hand fall
  through on a smeltery) and the local player opens the anvil's list screen in its metal mode (`ForgeInput.OpenMetals`,
  `ForgeView.Kind` `ForgeListKind.Metals`, `ForgeRenderer.DrawMetals`): one card per molten metal (its ingot's icon,
  `ContentRegistry.IconOfMaterial`, its name and ml). A pick is the metal its faucets pour (`KilnState.SelectedMaterial`,
  `KilnManager.Select`, `SmelteryInteractions.Select`; connected, predicted and sent as `NetIntentKind.SelectMetal`);
  the list stays up after a pick. It finds its smeltery by the clicked cell itself, never its center cast back to ints,
  which at a negative coordinate lands outside an edge cell and closed the list the frame it opened, snapping the look.
  With nothing picked the faucets pour the metal with the most molten ml, and a picked metal that ran out pours nothing
  (`KilnManager.PourMaterial`). The pick is saved (`KilnData.Selected`) and sent (protocol 77). The look-at bars of the
  furnace and of its faucets say what pours (`StationBars.Kiln`, `StationBars.Faucet`), the furnace's also each metal.
- **The faucet** (`faucet`, `"faucet": true`, `BlockType.IsFaucet`; fire bricks and a copper ring, placed facing the
  player so its spout points away from the wall; `models/block/faucet.json`, a valve above a centered spout) works set against any side
  of a smeltery (`SmelteryInteractions.FurnaceOfFaucet`). A right-click on it (`SmelteryInteractions.TryFaucet`, in the
  station chain after the molds) starts pouring the smeltery's pour metal into the cast mold or basin **directly under
  it** (`CastingManager.TryStartFaucetPour`, the cast recipe of that mold and metal) and a second click stops it. The
  pour drains the furnace (`KilnManager.Drain`) at the crucible's `PourMlPerSecond` until the mold is full (then it
  cools as any cast) or the metal runs out, keeping what it poured either way (`CastState.Faucet`; a faucet pour is
  saved paused like a crucible's). The render pass draws the molten stream from the spout's underside
  (`CastingRenderer.FaucetSpoutY`) to the pool (`StationPasses.DrawFaucetStream`); a client's mirror knows a pour is a
  faucet's from the cast record (`CastState.FromFaucet`, protocol 77). `SmelteryWorldTests` (the clicks in a live
  world),
  `visual-examples/smeltery.json` (`VOXEL_TIME=147`) films a charge, bronze alloyed beside glass, the metal list and a
  faucet pouring into an ingot mold.

Where the render
pass (`StationPasses.RenderKilns`) draws the crucible (a smeltery's own basin is drawn as the crucible bowl on its
pedestal), the pending lump and the fuel row, where the
fire burns (`KilnManager.LitCells`, the flame and point light `AmbientEffects` gathers) and where
the hearth's light is sampled are its `KilnLayout` (`KilnProfile.Layout`), which mirrors its model
`assets/models/block/alloy_furnace.json` (a plinth, a body between four corner buttresses, a copper
course, a stepped roof and a chimney). The deep chamber spans x 10..38, y 5..24, z 0..36 in 0..48
model units. The raised gate leaves an opening at x 15..33, y 5..16. A pedestal supports the crucible
between two rows of four fuel units (`KilnLayout.FuelSlotLocal`). The mud brick kiln's beehive dome
and the boiler's riveted jacket share `KilnLayout.Kiln` (chamber x 8..24, y 4..19, z 0..20).
The boiler's dial is decorative. For both layouts, the crucible bowl's
own sizes stay on `KilnRenderer`. A lit kiln of either kind glows with an ember bed on its hearth floor
(`KilnLayout.EmberLocal`/`EmberSize`, `StationPasses.DrawEmberBed`, tiled by `KilnRenderer.EmberGrid`)
and smokes out of its flue (`KilnLayout.FlueLocal`, `KilnManager.FlueCells`, `Particles/FurnaceEffects`).
`mud_brick_kiln.json` declares the shared `ember_bed` sheet once. Its 24 frames play at 8 fps in fuel-burning
kilns, the boiler, the coke oven and both bloomery openings. The electric furnace uses its own heating coils.
`KilnRendererTests` and `KilnContentTests` hold both kilns to their layouts (every prop on a surface the
model has and clear of the model); `AlloyFurnaceTests` converts and reverts one in
a live world; `visual-examples/alloy-furnace.json` (`VOXEL_TIME=147`) stands one (the `kiln` op), loads, lights
and alloys it, and `visual-examples/multiblock-models.json` films all three structures cold and lit,
from the front, above and behind.

**Casting** (`Simulation/CastingManager.cs`, one `CastState` per mold cell) is the other half.
Pressing right-click on a fired mold with a crucible binds that tool instance (`CastingManager.TryStartPour`, the click's
outcome `RightClickOutcome.Pour`, which swings no punch and repeats no click), and the pour is a **hold**: the metal runs
at `CastingManager.PourMlPerSecond`, draining the stack a little every frame, only while the pourer's right-click stays
down (`PlayerContext.UseHeld`) and its aim is on that mold (`CastState.Flowing`, re-judged every frame from the pourer's
own raycast). Looking away keeps the pour bound but stops the metal until the aim comes back; letting go unbinds it, and
only the next press runs it on, both losing nothing.
The local player's `GameplayInput` feeds the button to `RightClickAction.SetUseHeld` every frame and does not repeat the
click while a pour holds (`RightClickAction.PourHoldCell`); a client's `Use` press sets the server player's `UseHeld`
and its release raises a `UseRelease` intent that clears it (`IntentReplay`;
`GameServerTests.APourRunsOnTheServerWhileThePourersButtonIsHeldAndTheOtherClientSeesIt`). The pourer lowers and tips
the crucible over the mold and a molten stream runs from its lip (see "Crucible pour" in `animation.md`). An empty mold takes, of
the vessel's molten metals it has a cast recipe for, the one with the most ml (`CastingManager.PourRecipe`,
the lowest material id on a tie), and a half-filled one only more of the metal it was started with,
so a mixed crucible pours one metal and keeps the rest. The pour also **stops**
(losing nothing) when the crucible is deselected, carried out of `World.InteractionReach` or emptied
of that metal, and another held right-click resumes it. The frame that completes
the fill starts the cooling instead of cooling in the same frame, so the two phases are never
ambiguous; `Cool01` then runs 0..1 over the recipe's `coolSeconds` and the liquid dissolves into
the result through `CastingRenderer.LiquidAlpha` / `ResultAlpha`, a complementary `MathUtils.SmoothStep`
pair that always sums to 1 (no hard cut at the end of the pour). A finished cast is picked up with
another right-click, and breaking the mold — **creative included** — drops a finished cast and only
a finished cast; metal still cooling is lost. Like the campfire, quern and kiln registries, cast
progress is saved with the world (`stations.json`, see "Saves"; a pour comes back paused and a right-click resumes it), and an unloaded mold cell freezes
rather than being forgotten. Hovering a mold shows its progress as a bar per cell (`StationBars.Mold`): a pour reads `Copper 23/100ml`, a cooling one `..., cooling` and a finished one `..., ready`, and an empty mold reads just `0/<ml>ml`, naming no metal until one is poured (a casting basin, whose recipes differ, `0/100 or 400ml`).

The right-click chain in `RightClickAction.TryUseSelected` runs `TryCookOrCollect` -> `TryQuernInteract` ->
`TryKilnInteract` -> `TryCastInteract` -> `TryToggleOpenable` -> `TryOpenChest` -> `TryOpenSpellTable` -> `TryOpenWaystone` -> `TryUseAltar` (all on `BlockInteractions`) -> a held spell staff's cast (which never places) -> the item's own `use` action or block placement, and the
first one that claims the click wins (`TryUseSelected(maxDistance, out RightClickOutcome)` hands back which). **Use before
place:** a block in hand never places against a block that does something on a right-click (`Content/Blocks/BlockActivation.HasRightClickActivation`,
read from the block's data: a chest, waystone, spell table, door or trapdoor, work station, barrel, kiln, bloomery or
machine structure, crank, clutch, machine, crucible stand, faucet, quern, ingot pile, cast mold or lantern; plus a lit
campfire, `BlockInteractions.AimsAtActivatable`). Its interaction runs as for an empty hand (a waystone, spell table or
altar opens, a smeltery opens its metal list, an ingot pile hands an ingot over, a faucet pours), and a click it refuses
(an empty work station, a barrel or a mold with nothing to give) is spent as `RightClickOutcome.Spent`: no swing, nothing
placed, in either hand. A client predicts the same chain, so it raises a `Use` intent there and never a `Place`
(`TowerAltarWorldTests`, `WaystoneServerTests`). A crouched
click with a block in hand (`PlayerContext.IsSneaking` and a `BlockItem`) skips every block interaction after the lantern's
and places, so a chest goes on top of a machine, a chest or a door (aimed down at the edge underfoot it bridges into the cell
beyond, see "Crouch edge" in `player-systems.md`); a client raises a `Place` intent for it, which the
server never routes through an interaction. On a kiln: an empty hand lifts the crucible out into the hand, equipped exactly as a crucible lifted off the ground (and puts it
straight back when the tools tab is full), a crucible stands one in, a melt input charges it, fuel
goes into the hearth, a **firestarter falls through** to its own `Item.OnUse` so it can strike and
spend durability, and a block in hand it does not take falls through unclaimed (to a smeltery's metal list, else
spent by the use-before-place rule above) — any other click on a kiln is spent. On a mold: a crucible click is spent either way (a started pour as
`RightClickOutcome.Pour`, its cell in `BlockInteractions.LastPourCell`), so a refused pour never places anything, and a block in hand is spent by the use-before-place rule, so molds stack
against each other only from a crouched click. After the mold step comes `TryToggleOpenable`: a click on an openable block (a
trapdoor, either half of a door, which swings both) flips its open bit whatever is in hand, so
nothing places against it. Then `TryOpenSpellTable`: a click on a `spellBuilder` block with anything
in hand is claimed as `RightClickOutcome.SpellTable` with no side effect and no swing (the
local player's `GameplayInput` opens the builder from that outcome; a server's replay changes nothing),
so a staff in hand never casts at the table. Then `TryOpenWaystone`: a click on either half of a whole waystone, whatever
is in hand unless sneaking (`PlayerContext.IsSneaking`, so a server's replay agrees), is claimed as `RightClickOutcome.Waystone` the same way, its cell kept in
`RightClickAction.LastWaystoneCell`; the local player's `GameplayInput` hands it to `WaystoneInput.OpenFromStation`,
which discovers it and opens the waystone screen (see "Waystones"); a server replaying a client's `Use` discovers it for that
player instead (`World.RightClick.LastWaystoneCell`, see "Waystones on a server"). Then `TryUseAltar`: a click on a battle tower's
altar, on the same terms, is claimed as `RightClickOutcome.Altar` and judged or begun through `World.Landmarks.UseAltar` (see
"Battle tower").
