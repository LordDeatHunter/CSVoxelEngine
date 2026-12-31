# Machines

Past bronze, the work that wore your arms out can turn by itself. A **power source** spins **shafts**, the shafts carry
the turn to **machines**, and **pipes** move what the machines need and make between chests, machines and the stations
of [From fire to steel](/game/metalworking). Every machine is put together at a [workbench](/game/blocks/workbench), from
[plates](/game/metalworking#_8-the-anvil) hammered on the anvil.

The quest book ([P]) follows this page on its **Primitive machines** page; each section below names its quests.

## The tiers

Each machine sits on a rung of the [metal ladder](/game/progression), by the plates and the gear it is built from:

| Plates | Gear | Unlocks |
|---|---|---|
| Copper | [wooden gear](/game/items/wooden_gear), four planks sawn at a workbench with a [bronze handsaw](/game/items/bronze_handsaw) on it | [hand crank](/game/blocks/hand_crank), [water wheel](/game/blocks/water_wheel), [gearbox](/game/blocks/gearbox), [clutch](/game/blocks/clutch), [power hub](/game/blocks/power_hub), [gas pipe](/game/blocks/gas_pipe) |
| Bronze | [bronze gear](/game/items/bronze_gear), cast in a fired gear mold | [windmill](/game/blocks/windmill), [ore washer](/game/blocks/ore_washer), [trip hammer](/game/blocks/trip_hammer), [spring coiler](/game/blocks/spring_coiler), [cutter](/game/blocks/cutter), and the [alembic and orb table](/game/arcana#filling-orbs) |
| Iron | [iron spring](/game/items/iron_spring), wound in a spring coiler | [stamp mill](/game/structures/stamp_mill), [boiler](/game/structures/boiler), [item](/game/blocks/item_pipe) and [fluid pipes](/game/blocks/fluid_pipe), [track drive](/game/blocks/track_drive) |
| Steel | [steel gear](/game/items/steel_gear), forged from a steel bloom, and [spring](/game/items/steel_spring), wound from steel wire | [sawmill](/game/blocks/sawmill), [assembler](/game/blocks/assembler), [mechanical bellows](/game/blocks/mechanical_bellows), [steam engine](/game/blocks/steam_engine), the [wrench](/game/items/wrench) |

Every machine costs far more than the one before it. A hand crank takes three copper plates; a steam engine with its
boiler takes hundreds of steel and iron plates, dozens of gears and springs, and hundreds of wires. Nobody hammers that by
hand. Let the trip hammer make the plates, the spring coiler the springs and the cutter the wire, and feed them with
pipes, before you start on the steel machines.

The biggest machines are not made at a bench at all: the stamp mill, boiler, sawmill, mechanical bellows, assembler,
steam engine and everything electric that makes or stores power are put up where they will stand, at a
[building site](/game/crafting#building-sites) that takes their parts a load at a time.

## 1. Shafts and the first turn

*Quests: Saw Teeth, Saw Bench, Turning Point, Running Water, Shifting Gears*

Two oak plank blocks make four [shafts](/game/blocks/shaft) at a workbench with a saw. A power block turns about one axis: placed on a floor or a ceiling
it stands upright, placed against a wall it lies out of it. Shafts join end to end along that axis, never side by side, so
a line of them carries the turn as far as you lay it.

The sources:

| Source | Turns while | Capacity |
|---|---|---|
| [Hand crank](/game/blocks/hand_crank) | you right-click it; each turn runs down to still over a few seconds | 4 |
| [Water wheel](/game/blocks/water_wheel) | water stands in or runs through its rim; it is three blocks across and stands in the water, and water only beside or below it does nothing | 8 |
| [Windmill](/game/blocks/windmill) | nothing solid stands in its sails' sweep; the higher above the sea, the harder it turns | 12 |
| [Steam engine](/game/blocks/steam_engine) | it touches a lit, watered [boiler](/game/structures/boiler) | 32 |

Every running machine draws from its network's capacity:

| Machine | Draws |
|---|---|
| [Quern](/game/blocks/quern), [spinning wheel](/game/blocks/spinning_wheel), [loom](/game/blocks/loom), [mechanical bellows](/game/blocks/mechanical_bellows) | 2 |
| [Ore washer](/game/blocks/ore_washer), [spring coiler](/game/blocks/spring_coiler), [track drive](/game/blocks/track_drive) | 4 |
| [Trip hammer](/game/blocks/trip_hammer), [cutter](/game/blocks/cutter) | 6 |
| [Sawmill](/game/blocks/sawmill), [stamp mill](/game/structures/stamp_mill), [assembler](/game/blocks/assembler) | 8 |

A network that draws more than its sources carry **stalls** and
stands still until you add a source or take a machine off. Look at any power block to read its speed and load
("Speed 3, load 4 of 8"); a machine's label also says when it is stalled.

A [gearbox](/game/blocks/gearbox) joins like a shaft, but its fast end (the face it was set facing) turns faster than its
slow end. Gearboxes that bring a loop back round at a different speed **jam** the network. A
[clutch](/game/blocks/clutch) is a shaft you can right-click to disengage, cutting off everything past it, and click again
to engage. A [power hub](/game/blocks/power_hub) takes the turn on any side and gives it out of every other at the same
speed, so it turns corners and splits a line.

A [quern](/game/blocks/quern) with the end of a spinning block (a shaft, a wheel, a crank) against it, from above or any side, grinds on its own while the network turns, as fast as that block spins. Turning it by hand is as fast as a shaft at speed 1. A [spinning wheel](/game/blocks/spinning_wheel) and a [loom](/game/blocks/loom) are driven the same way; see [cotton to cloth](/game/farming-and-fishing#cotton-to-cloth).

<RecipeCard kind="craft" id="wooden_gear" />
<RecipeCard kind="craft" id="hand_crank" />

## 2. Grinding and washing ore

*Quests: Tilting at Windmills, Wash Day, Tireless Smith, Stamp Mill, Black Powder, Blasting Rock*

A machine joins a shaft end to end like another shaft, and also takes a shaft's end against any of its sides. Right-click
an input into it to load a stack, right-click with anything else to take the stack back. Crouch and right-click any
machine or station, a quern, loom, kiln or barrel too, to take out everything you put in that is not finished yet; what
does not fit in your inventory drops at your feet. While the network turns it works
one unit at a time, as fast as its speed, and throws the result out on top (or into the chests and pipes around it, see
below).

- The [ore washer](/game/blocks/ore_washer) needs water against it, or piped to it. It rinses crushed ore into washed
  ore, which melts into half as much metal again as crushed ore, and sifts out flecks of the metal the ore carries:
  copper gives tin, tin copper, lead silver, silver lead, gold silver, nickel copper. Iron is not washed
  ([ore washing](/game/reference/crafting#ore-washing)).
- The [stamp mill](/game/structures/stamp_mill), a 2×2×2 structure of stamp mill frames, crushes everything the quern does ([crushing recipes](/game/reference/crafting#crushing)), a unit a second, for
  8 power. It is also the only thing that mixes [black powder](/game/items/black_powder), from three
  [saltpeter](/game/items/saltpeter), one [sulfur](/game/items/sulfur) and one [charcoal](/game/items/charcoal). Black
  powder, paper and rope make [dynamite](/game/items/dynamite): a thrown stick explodes three seconds later and hurts
  whoever stands near, the thrower too.
- **Powder barrels**: right-click black powder into a dry [barrel](/game/blocks/barrel), up to 10, then
  [rope](/game/blocks/rope) for a fuse, up to 8, each a second. Light it with a fire starter, an ember shard or a fire spell;
  without rope it explodes at once. The more powder, the larger the blast: one powder is less than a stick of dynamite, a
  full barrel reaches 10 blocks. Any explosion sets off the powder barrels and dynamite near it. Breaking a barrel is safe,
  and it keeps its powder and rope.
- A [trip hammer](/game/blocks/trip_hammer) set on a work station (the anvil, the fleshing beam, the leather table) lands
  the station's hits by itself, three times as fast as a bronze hammer: pick the recipe on the station as usual, or let it
  work the only one its stack offers. Fed by a pipe, a line of ingots becomes plates or chain unattended.

<RecipeCard kind="cast" id="bronze_gear" />
<RecipeCard kind="wash" id="crushed_copper" />

## 3. Wire and springs

*Quests: Snip, Wound Up, Clean Cut*

Right-click a workbench with a [wirecutter](/game/items/wirecutter) to lay it there, and that bench snips any metal plate
into two wires of that metal. Each plate wears one of the wirecutter's 128 uses, and it breaks when they run out.

- The [spring coiler](/game/blocks/spring_coiler) winds two wires into a spring of the same metal. It is the only way to
  make one, and one hand crank is enough to turn it. The cutter and every machine after it need springs.
- The [cutter](/game/blocks/cutter) gets four wires out of a plate instead of two. It also cuts glass into panes, papyrus
  into paper and cotton or cloud wool into bandages with less waste than you do by hand, and any stone slab, stair or panel
  that a workbench with a saw makes. Wood stays the sawmill's work.

<RecipeCard kind="craft" id="bronze_wire" />
<RecipeCard kind="coil" id="bronze_wire" />
<RecipeCard kind="machinecut" id="bronze_plate" />

## 4. Steel machines

*Quests: Springs and Cogs, Mill Work, Second Wind, Full Steam*

Steel gears come off the [anvil](/game/blocks/anvil) glowing hot, like all forged metal. Throw them into water to cool
them. Steel springs are wound cold, from steel wire.

- The [sawmill](/game/blocks/sawmill) does every woodworking job: a log into sixteen planks and sawdust (a quick fuel), or
  any one-ingredient recipe of a workbench with a saw (slabs, stairs, doors, trapdoors, shafts, support beams, the wooden
  gear) once you pick it with the wrench.
- The [mechanical bellows](/game/blocks/mechanical_bellows), set at a bloomery's or a smeltery's tuyere, blows the fire on
  every stroke, so nobody has to jump on it.
- The [boiler](/game/structures/boiler) is a 2×2×2 structure of boiler plating that burns fuel like a kiln. Lit, with water
  against it or piped to it, it steams a [steam engine](/game/blocks/steam_engine) set against it, the strongest source.
  The water is never used up. A fluid pipe pulling from a [coke oven](/game/structures/coke_oven) keeps its fire fed with
  creosote.

<RecipeCard kind="forge" id="steel_gear" />
<RecipeCard kind="craft" id="sawmill" />
<RecipeCard kind="craft" id="steam_engine" />

## 5. Chests, pipes and the wrench

*Quests: Plumbing, Waterworks, Assembly Line*

Each of a machine's six sides has a role. Untouched, the top **pulls** (a stamp mill or sawmill takes from a chest on it) and
every other side **pushes** (results go into a chest against it). [Item pipes](/game/blocks/item_pipe) join each other and
reach into every chest, machine and station they touch; an item never travels inside a pipe, it moves from one end to the
other at once.

Right-click a pipe or a machine with the [wrench](/game/items/wrench) to open its side configuration: one row per side,
showing what stands against it, with **PULL**, **PUSH**, **BOTH** or **NONE**, and for a pipe **LINKED** or **CUT** to
connect or cut it toward that side. A pipe side facing a station also names the **port** it works, and clicking the name
cycles through them:

| Station | Ports |
|---|---|
| Kiln, smeltery, boiler | Fuel, Melt, Bake / Baked, Carburizer / Steel |
| Coke oven | Load, Fuel, Charred |
| Bloomery | Ore, Fuel, Bloom |
| Campfire | Food, Cooked |
| Quern | Grind, Output |
| Spinning wheel, loom | Fiber, Output |
| Barrel | Hides, Bark, Leather |
| Anvil, fleshing beam, leather table | Stack |
| Cast mold, casting basin | Cast |

A quern, a spinning wheel and a loom push their Output into any pipe that leads on to a chest or another station. Set only
the pipe side at the supply chest to PULL, and a chest, a wheel, a loom and a chest joined by pipes turn cotton into cloth
by themselves while a shaft spins both. A wheel whose loom is busy holds its yarn until there is room.

On auto a pushing pipe fills the first port that takes the item, so fuel finds the hearth and ore the charge. On a
machine, the wrench's **RECIPE** button opens a grid of what it can make: pick one, or AUTO to take the first recipe that
fits what it holds.

[Fluid pipes](/game/blocks/fluid_pipe) never join item pipes. A pulling end in a fluid source scoops it and a
[fluid outlet](/game/blocks/fluid_outlet) pours it out below, or a pipe into an empty
[barrel](/game/blocks/barrel) fills it. Pulling from a barrel, it carries the tannin into another one. A fluid pipe pulling from a smeltery pours its molten metal straight into
the molds at its other ends, no faucet needed.

[Gas pipes](/game/blocks/gas_pipe) carry steam from a boiler to an alembic and gas from an alembic to an orb table (see
[Arcana](/game/arcana)).

The [assembler](/game/blocks/assembler) holds nothing of its own: pick a plain workbench recipe for it with the wrench
(none that needs a saw or the King's Jaw on the bench) and, once
a stroke, it crafts it from the chests on its pulling sides, pushing the result out like a stamp mill. For a recipe that
needs a wirecutter, leave one in the chest: it wears down there as it would on a bench.

<RecipeCard kind="craft" id="item_pipe" />
<RecipeCard kind="craft" id="wrench" />
<RecipeCard kind="craft" id="assembler" />

## 6. Tracks

A [track drive](/game/blocks/track_drive) on a network pushes [minecarts](/game/railway) along its rails for 4 power.

## 7. Electricity

*Quests: Spark, Live Wire, Rubber Gloves Off, Power Anywhere, Saved for Later, No Smoke*

Past the steam engine, power no longer needs a shaft to travel. A [dynamo](/game/blocks/dynamo) on a shaft turns its
motion into electricity, more of it the faster it turns, and wires carry it on. Most electric machines take a lot of
[nickel](/game/items/nickel_ingot), and the batteries lead.

**Hanging a wire.** Set a [wire connector](/game/blocks/wire_connector) on any face of a machine, a wall or a ceiling, or
raise a [utility pole](/game/blocks/utility_pole), four blocks tall. Right-click one with a wire in hand and look at the
next: a ghost shows how the wire will hang, red with the reason when it is over ten blocks long or a block is in the way.
Right-click again to hang it. It costs a wire for every two blocks; six wires fit on a connector. Crouch and click, or put
the wire away, to let go. A [wirecutter](/game/items/wirecutter) takes a wire down and gives it back.

| Wire | Carries |
|---|---|
| Copper | 256 kW |
| Sterling silver | 896 kW |
| Silver | 1024 kW |
| Gold | 1536 kW |
| Electrum | 2048 kW |

Lead, tin, iron and steel conduct too poorly to be strung.

**Bare wires shock.** While the network has power, any player or animal within about a block of a bare wire is hurt again
and again until it moves away. Hang wires high, or have an [assembler](/game/blocks/assembler) coat them in rubber: insulated
wire is safe to touch.

| Block | What it does | Power |
|---|---|---|
| [Dynamo](/game/blocks/dynamo) | loads its shaft with 16 | gives 8 kW at speed 1 |
| [Electric motor](/game/blocks/electric_motor) | turns shafts like a water wheel anywhere a wire reaches | takes up to 24 kW |
| [Battery](/game/blocks/battery) | stores what is left over and gives it back; keeps its charge when you carry it | 4800 kJ, 16 kW |
| [Lithium battery](/game/blocks/lithium_battery) | a better battery, never required | 19200 kJ, 32 kW |
| [Electric furnace](/game/structures/electric_furnace) | everything a [kiln](/game/structures/mud_brick_kiln) does, three times as fast and without fuel | takes 16 kW |
| [Electric lamp](/game/blocks/electric_lamp) | light, on a floor, a wall or a ceiling | takes 1 kW |

Ask for more than the sources give and everything slows down together: motors turn slower, furnaces heat slower and lamps
dim. Nothing burns out. Look at any electric block to read its supply and demand.

<RecipeCard kind="craft" id="dynamo" />
<RecipeCard kind="craft" id="wire_connector" />
<RecipeCard kind="assemble" id="insulated_copper_wire" />

## In multiplayer

Machines, networks, side roles and recipe picks all run on the server. Every player sees the same shafts turning at the
same speed, the same labels and the same side configuration, and a wrench change made by one player shows for everyone.
