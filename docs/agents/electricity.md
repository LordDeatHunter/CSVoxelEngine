# Electricity: connectors, hanging wires, dynamos, batteries and what they run

Source: `OpenGLTest/src/Electricity/` (file list in `layout-1-src-core.md`), drawn by `Rendering/Actors/WirePasses.cs`,
tuned in `Config/ElectricConfig.cs`, tested in `OpenGLTest.Tests/Electricity/` and
`Networking/ServerSide/WireServerTests.cs`, filmed by `visual-examples/electricity.json`. Power is in kilowatts, charge in
kilojoules, lengths in blocks. Costs are on "The machine ladder" in `recipes-and-metalworks.md`.

## Electric blocks

A block's `electric` object (`ElectricDefinition`, compiled by `Content/Stations/ElectricParser` into
`BlockType.Electric`, an `ElectricProfile`) makes it a node of an electric network:

| `kind` | Block | Fields |
|---|---|---|
| `connector` | `wire_connector`, the head of a `utility_pole` | `wires`, `attach` |
| `dynamo` | `dynamo` (also a power machine of kind `dynamo`) | `supply` at speed 1 |
| `motor` | `electric_motor` (also a power source of kind `motor`) | `draw` |
| `battery` | `battery` (lead-acid), `lithium_battery` | `capacity`, `rate`, `keeps` |
| `furnace` | `electric_furnace` (a kiln, see below) | `draw` |
| `lamp` | `electric_lamp` | `draw`, `levels`, `wires`, `attach` |

`wires` is how many wires hang from it at once and `attach` the points of its model they are tied to (model units, turned
with the block). Anything with `wires` can be strung; a machine without them is reached through a **connector** set on one
of its faces: a block with `facing: "any"` (`BlockType.FacesAny`, the state byte is the face it stands out of,
`Content/Shapes/FaceMount`) joins the electric block it stands on, any cell of a multiblock counting as its anchor. Two
electric blocks side by side do not join. The **utility pole** is four cells raised by one placement (`raises`: the blocks
above the placed one, refused without room; breaking any takes them all), so its crossarm is out of reach of whoever
walks under it.

## Wires

**A wire** (`WireSpan`) is an id, two cells, the item it was hung from and its line (`WireCurve`, a parabola sagging by
`SagShare` of the level distance; the preview, the drawn wire, the blocked check, the wirecutter's aim and the shock all
read this one curve). Only a preview that cannot be hung yet, too long or not on a second connector, is drawn straight
(`WireCurve.Taut`), since its sag would hide it in the ground. `WireGraph` (`World.Electricity.Graph`) holds them beside the blocks, like the railway's track, with
lookups by connector, by chunk column and by coarse block of space. It never writes a cell.

**What can be strung**: an item with a `wire` object (`{"flow": kW, "insulated": bool, "strand": texture}`,
`WireParser`, `Item.Wire`). Copper 256, sterling 896, silver 1024, gold 1536, electrum 2048, and each in rubber with the
same flow. Every other metal's wire has no `wire` object, conducts too poorly and cannot be strung. The reach is
`MaxWireBlocks` (10) for all of them.

**Hanging** (`WireClicks`, `WireRules`): the first right-click on a connector with a wire in hand takes hold of it, the
second hangs the wire. Between the two the ghost shows the planned line, in its own color or red with the one reason
(`WireVerdict`: too far, blocked, full, already wired, no wire left) as the look-at label. Blocks count where their boxes
are solid, sampled along the sag, the connectors' own cells aside; a block built into a wire later does not cut it. A wire
costs its length over `BlocksPerWire`, rounded up. A crouched click or another held item lets go. Only the start is kept,
and only by the player's own side: the click that hangs names both ends (`NetIntentKind.WireHang`) and the authoritative
side judges it again.

**Taking down**: a right-click with an item flagged `cutsWire` (the wirecutter, which does not wear by it) gives the wire
back. A connector that goes, whatever took it, drops its wires as items under their middles (`WireWatch`, on
`CellWriteHook.Track`, so no edit path has to know of wires).

## Networks

`ElectricManager` runs on the authoritative side only. It finds the electric blocks of the loaded chunks every
`SweepSeconds` and whenever a wire changed, joins them (`ElectricNetworks.Build`, a tree over the best conductors) and
balances each network every `SolveSeconds` (`ElectricNetwork.Balance`): dynamos first, then batteries; the surplus charges
the batteries, losing `1 - keeps` of it. Short of power, or asking more of a wire than its metal carries, **everything gets
the same share** (`Satisfaction`): motors turn slower, furnaces heat slower, lamps dim. Nothing trips or burns.

**Unloaded chunks**: only what is loaded counts. The loaded part of a network runs alone, a wire to an unloaded connector
hangs but carries nothing, and a battery out of the loaded world keeps its charge untouched.

**Dynamo and motor.** A dynamo gives `supply` times its shaft's speed and loads the shaft with its `power.draw`. A motor is
a shaft source whose speed follows its share and whose draw follows the load on its shafts, never below `MotorIdleShare`.
Through both, well under two thirds of the power is left, so a loop of the two always runs down. A new dynamo or motor
must keep the product of the two ratios clearly below 1 (`ElectricityTests` runs the loop).

**Battery.** The charge lies in `BatteryCharges` by cell. A block with `KeepsContents` moves it onto its item when broken
(`ChargeComponent`) and back off when placed; it is saved with drops, packs and chests and sent with them. The block's
state byte is only its gauge (0..4, a model each), set by `LevelGauge` with slack.

**Lamp.** `levels` names its lit blocks from dim to bright. `LampShares` with `LevelSlack` pick the level at most every
`SweepSeconds`, so light changes in a few steps and a wavering supply never relights a chunk over and over.

**Electric furnace.** A kiln (`KilnManager`, all the same recipes and slots) whose fire is its network's share:
`KilnLayout.Electric` has no fuel, `kiln.bakeSpeed` and `meltSpeed` make it three times as fast as a kiln, and with no
power it is out. Its shape is a 2x2x2 of fire bricks with a step of two `nickel_coils` along one foot. The bed draws the
`heating_element_hot` tile where a kiln has embers.

**Hum.** A dynamo that turns, a motor that turns and gets power and an electric furnace that heats hum (`dynamo_hum`,
`motor_hum`, `electric_furnace_hum`) out to `AudioConfig.MachineHumRangeBlocks`. `MachineHums` reads them off the speeds,
readings and kilns every side has, so nothing is sent, and holds one loop a kind however many run ("Loops" under "World
sounds" in `multiplayer.md`). The shaft-driven machines run the same way (`machine_gears`, `machine_saw`, `machine_stamp`,
`machine_wash`, `machine_steam`, `machine_sails`; `AudioConfig.ShaftMachineRangeBlocks`, `SailsRangeBlocks`), pitched by their shaft's
speed between `MachineMinPitch` and `MachineMaxPitch`.

**Label.** Supply, demand and flow of the block's network, and a battery's charge (`ElectricReadout`).

## Danger

A bare wire is live while its network has a source with power: a turning dynamo or a charged battery. Twice a second
(`ShockSeconds`) `WireShock` looks up the wires near each player and mob (`WireGraph.Near`, not all pairs) and gives the
`electrocuted` effect to whoever's body comes within `ShockBlocks` of one, anywhere along the sag. The effect does the rest:
a share of health a tick, sparks, the icon, the cause of death. Creative players are spared. Insulated wire never shocks.

Birds like to sit on wires and cannot tell a live one ("Footholds and wires" in `entities.md`). One on a wire, flying to it or just off it
answers for that wire alone (`FlyingAnimal.WireAtFeet`), so a bird on rubber is safe with a live bare wire beside it. A shocked
mob is told (`Mob.OnShocked`): a bird squawks, flees and never sits on a wire again. The effect's share of health is the same as
for anybody, 1 HP a tick for a crow of 8, so a healthy bird lives to remember it.

**Insulated wire** is made only in the assembler: `recipes/assemble/` holds recipes no bench lists
(`ContentRegistry.AssemblyRecipes`, appended to the assembler's in `MachineRecipes`).

## Saves and the wire

Wires and charges are `Electricity` in `stations.json` (`Electricity/Saves/`); a damaged entry is dropped alone. Clients
get wires as `NetMessage.Wires`: the changes each pump and a column's wires with the column (`WireSessions`,
`WireNetCodec`). A client keeps a wire whose column it unloads (every change reaches every client, so none goes stale)
but draws it only while a chunk at either end is loaded. Each network's reading and the batteries' charges ride at the end of the station
snapshot. Protocol 246.

## Drawing

`WirePasses` keeps a wire's pieces (matrices and light) until it changes and draws all wires of a strand texture as
instances of one box, culled by frustum and `DrawDistance`; far off a wire is held to about a pixel so it does not crawl.
Light is refreshed a few hundred pieces a frame. Near wires cast shadows. It goes through `EntityInstanceBatch`, so both
renderers draw it alike.

## Art

Tiles, strands, wire sprites and the effect icon come, the block models from
`tools/generate-electric-models.py`; both are placeholders (`USER_TODO.md`).

## Scenario ops

`wire` (`pos`, `to`, `item`) hangs a wire by the player's rules and `charge` (`pos`, `share`) fills a battery
(`VisualTest/ScenarioWires`).
