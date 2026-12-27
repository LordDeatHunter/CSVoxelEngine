# Machines and automation

> Guide: plans/README.md

## Status

Tracks the power and machine line of Arc B (plans/TODO.md P-20, P-21), which since 2026-12-23 shares one road with the
adventure arc: a station or machine may need a part found in a structure (plans/TODO.md, "The shared-road contract";
the alloy furnace, the bloomery and the smeltery wait on the tower's, the jungle's and the pyramid's parts). The batch of 2026-11-30 is built and its
design lives in `docs/agents/recipes-and-metalworks.md` ("Power networks", "Powered machines", "Machine side roles",
"Item pipes and the wrench", "Fluid pipes") and `content-blocks-items.md` ("Multiblocks"): the tier rebalance (sawn
wooden gears, cast bronze gears, the steel saw blade), the powered quern, the load model with the gearbox and the clutch,
the recipe picker and the all-woodworking sawmill, item ports on every station, molten metal down fluid pipes, the
windmill, the ore washer, machine structures with the stamp mill, the trip hammer, the assembler and the boiler-fed
steam engine. What is left is the residue that batch knowingly skipped and the machines parked while it was chosen.
Last updated 2026-12-23.

## In progress

Nothing.

## Open

### Residue of the first batch

- [ ] **`MA-1` Machine models and animation.** P2, L. Every machine, the gearbox, the windmill, the boiler and the steam
  engine are placeholder boxes (`USER_TODO.md`), and nothing moves but what the power pass spins whole: no stamps
  rising, no trip hammer lifting, no washer churning, no steam. Pairs with `V-13`. The windmill's icon draws its whole
  sail span past the slot.
- [ ] **`MA-2` Film the unfilmed.** P3, S. The ore washer and the trip hammer have no scenario.
- [ ] **`MA-3` Boiler semantics.** P3, M. The boiler is a kiln flagged `boiler`, so it also takes a crucible and melts;
  it has no steam or pressure quantity (lit and watered is all), and its water is never used up.
- [ ] **`MA-4` Stamp mill depth.** P3, S. It works the quern's recipes at a unit a second; the planned extra byproduct
  (gravel, a second crushed unit) is not there, and its output leaves only through the anchor cell's sides.
- [ ] **`MA-5` Washer trace as a chance.** P3, S. Every wash gives one trace's flecks; the recipe schema has no chance
  field for a rarer trace. Iron is not washed.
- [ ] **`MA-6` Pipes and the hand-collected results.** P3, S. A work station's finished result that waits for the hand
  item its recipe names cannot leave by pipe, and the trip hammer needs a recipe picked by hand unless the stack offers
  one; a crucible kiln has no drain, so only the smeltery pours down a pipe.
- [ ] **`MA-7` Assembler feed.** P3, S. It crafts only out of the chests on its pulling sides (pipes feed those chests),
  needs a picked recipe (auto does nothing) and ignores items with their own wear, but for the tool a recipe wears.
- [ ] **`MA-8` Loopback coverage.** P3, S. The molten pour, the windmill, the washer, the stamp mill, the trip hammer and
  the steam engine ride existing snapshot data and have no loopback case of their own.

### Parked machines

- [ ] **`MA-10` Grindstone.** P3, M. A powered wheel that restores a tool's durability for a little metal or a
  whetstone.
- [ ] **`MA-11` Pug mill / brick press.** P3, M. Clay and sand into fireclay in bulk; mud into bricks four at a time.
- [ ] **`MA-12` Mechanical pump.** P3, M. A powered fluid pipe end that lifts faster and from below.
- [ ] **`MA-13` Conveyor belt.** P2, L. Items you can see moving, and the player carried along (`P-20`).
- [ ] **`MA-14` Drill / quarry.** P3, L. Mines in front of it while powered and pushes the drops out; every edit-path
  hook and a pickaxe-tier gate.
- [ ] **`MA-15` Block breaker / placer.** P3, M. Breaks or places the one block in front: the building block for tree
  farms and cobble generators.

## Reference

- The lathe was folded into the sawmill on purpose (the sawmill works every saw recipe).
- Costs climb along one ladder ("The machine ladder" in `docs/agents/recipes-and-metalworks.md`, `MachineLadderTests`): place
  a new machine on it before writing its recipe.
- Tiers as built: wooden gear (needs the bronze handsaw) for the crank, water wheel, gearbox and clutch; bronze gear for
  the windmill, ore washer, trip hammer, spring coiler and cutter; forged iron for the stamp mill and the boiler plating; forged steel for the
  sawmill, mechanical bellows, assembler and steam engine. `MachineTierTests` holds the line.
