# Critters and wildlife

> Guide: plans/README.md

## Status

Tracks the small life of the world: the critters (one hit point, harmless, a budget and spawn clock of their own)
and the passive animals beside them. The first batch is built and its design lives in `docs/agents/entities.md`
(the critters' sections, "The shy birds", "Small flyers", "The squirrel" and their neighbors). What is left is the
polish the first batch skipped and the ideas parked while it was chosen. Last updated 2026-12-21.

## In progress

Nothing.

## Open

### Residue of the first batch

- [ ] **`CR-1` Film the unfilmed.** P2, S. No scenario shows the duck afloat, the water strider, the cave bat's
  roost or the squirrel's climb: the known sea coordinates are underground or frozen now, and no trunk stood within
  reach where the squirrels were spawned. **Hook**: find a pond and a tree by coordinates, then
  `visual-examples/`.
- [ ] **`CR-2` Habits left out.** P3, M.
  - [ ] Ladybug: walks leaves and takes short flights (it is a ground walker only).
  - [ ] Snail: crawls trunk sides (`TrunkClimb` exists now).
  - [ ] Penguin: huddles in groups and really swims (it paddles like any walker).
  - [ ] Owl: keeps the night (it is about by day too) and turns its head after the player.
  - [ ] Surface bat: leaves cave mouths at dusk (it just spawns by night).
  - [ ] Squirrel: sits on a branch, runs round the trunk.
  - [ ] Duck: dabbles; a raft that takes off together.
  - [ ] Wind seed: rides the wind (`Animal.FeelWind` exists now).
- [ ] **`CR-3` Sounds.** P3, M. The critters' hits and deaths have a voice now (`small_hit` and `small_death`; the duck
  and the tumbleweed have their own), but none of the batch has an ambient call: bird songs, bat squeaks, a rat's
  squeal, a squirrel's chatter.
- [ ] **`CR-4` Hand-made art.** P3, L. Every model and skin of the batch is a generated placeholder
  (`USER_TODO.md` lists them), and the shared `feather` sprite is still the crow's dark one.
- [ ] **`CR-5` Rats in the hostile budget.** P3, S. The rats are wildlife species, so living rats count in the
  wildlife population; they only spawn while the hostile cap has room. **Hook**: `WildlifeManager.TrySpawnRats`,
  `MobCaps`.

### Reusable behaviors still to build

- [ ] **`CR-10` Burrow pop.** P3, M. Pops out of the ground and ducks back (gopher, lemming, meerkat, marmot,
  sand skink).
- [ ] **`CR-11` Rider.** P3, M. Sits on another animal (an oxpecker on a boar).
- [ ] **`CR-12` Trail.** P3, M. A moving line between two points (ants between a mound and a tree).
- [ ] **`CR-13` Swarm body.** P3, M. One body drawn as many specks (gnats, termites, snow mites).
- [ ] **`CR-14` Catchable.** P3, M. A net or a jar turns a critter into an item (a firefly jar lantern, bait for
  fishing).
- [ ] **`CR-15` Sentinel.** P3, S. One of a group stands watch and the whole group ducks at its alarm (prairie
  dog, meerkat, marmot).

### Species ideas, by where they live

Each needs the behavior named with it; "flock" and "school" reuse what the birds and the fish already do.

- [ ] **`CR-20` Universal.** P3.
  - [ ] Songbird flock (sparrow): pecks on the ground, flushes into the nearest tree.
  - [ ] Ant trail: a moving line between a mound and a tree (`CR-12`).
- [ ] **`CR-21` Forest and taiga.** P3.
  - [ ] Hedgehog: night walker, curls into a ball when approached (the shell critters' withdraw).
  - [ ] Woodpecker: clings to a trunk and pecks (needs sound; `TrunkClimb`).
  - [ ] Snow finch flock (taiga).
- [ ] **`CR-22` Frozen.** P3.
  - [ ] Seal: lies on the shore ice, galumphs to the water.
  - [ ] Lemming: burrow-pops out of the snow in groups (`CR-10`).
  - [ ] Ptarmigan: white ground bird, flushes late.
  - [ ] Snow mite swarm: glinting specks on ice (`CR-13`).
- [ ] **`CR-23` Steppe and savanna.** P3.
  - [ ] Gopher or prairie dog colony: a sentinel, the colony ducks together (`CR-10`, `CR-15`).
  - [ ] Lark: hovers high over one spot, drops back.
  - [ ] Oxpecker: rides boars (`CR-11`).
  - [ ] Meerkat: a sentinel that ducks (`CR-15`).
  - [ ] Termite or locust swarm: one swarm body, many specks (`CR-13`).
- [ ] **`CR-24` Desert and charred.** P3.
  - [ ] Sidewinder: a small passive snake.
  - [ ] Vulture: circles high; lower over a corpse or a low-health player.
  - [ ] Ash skink: a lizard variant beside lava (a `SkittishCritter` kind).
- [ ] **`CR-25` Jungle.** P3.
  - [ ] Gnat cloud: a swarm over pools (`CR-13`).
  - [ ] Leafcutter ants (`CR-12`).
- [ ] **`CR-26` Highland.** P3.
  - [ ] Marmot: a sentinel on a rock (`CR-15`).
  - [ ] Pika: carries a grass tuft.
  - [ ] Eagle: circles the peak very high.
- [ ] **`CR-27` Shore and waterside.** P3.
  - [ ] Sandpiper: runs along the waterline in a row.
  - [ ] Turtle: basks on the bank, slides into the water.
  - [ ] Heron: stands dead still in the shallows.
  - [ ] Newt or tadpoles: tiny swimmers in shallow pools.
- [ ] **`CR-28` Ocean, underwater.** P3. The whole group was skipped in the first batch.
  - [ ] Reef fish school: tiny bright fish in tight schools (the `Fish` contract).
  - [ ] Seahorse: an upright drifter among sea plants.
  - [ ] Starfish or sea urchin: a seabed crawler.
  - [ ] Sea turtle: a slow glider, mob sized.
  - [ ] Glow plankton: night shallows, more a particle.
- [ ] **`CR-29` Caves.** P3.
  - [ ] Glowworm threads: emissive ceiling danglers that only sway (likely a worldgen block, not an entity).
  - [ ] Cave cricket: a hopper on cave floors (a `SkittishCritter` hopper).
  - [ ] Blind cave fish: a pale swimmer in cave pools.
  - [ ] Sand skink (DesertEcho): burrow pop (`CR-10`).
  - [ ] Prism moth (Crystal): emissive wings, drawn to crystals (a `Moth` kind).
  - [ ] Glow grub or spore gnat (Fungal): drifting emissive specks.
- [ ] **`CR-30` Hell.** P3.
  - [ ] Puffball drifter (FungalGrove): a floating spore ball that pops when hit.
  - [ ] Lava strider (MagmaCaverns): the water strider on lava.
- [ ] **`CR-31` Sky islands.** P3.
  - [ ] Sky finch flock (Meadow).
  - [ ] Cloud moth (Meadow, night).
  - [ ] Ice dragonfly (FrostHighland).

## Reference

### Adding a species

A new species is a class, or better a kind of a shared one (`Moth`, `Beetle`, `ShellCritter`, `SkittishCritter`,
`Bird`, `Bat`, `Deer` with a `GrazerTuning`), plus: a `WildlifeKind` and its row in `WildlifeSpecies` (same order),
a `NetEntityKind` at `Deer + index` and a protocol bump, a spawn rule (`WildlifeSpawnRules.All` on the surface;
`CritterSpawnRules.Cave`, `Hell`, `Sky` or `WaterSurface` elsewhere), its numbers in `WildlifeConfig`, an entity
JSON, a model, a line in `USER_TODO.md`, a loopback case in `GameServerTests` and a section in
`docs/agents/entities.md`.

### Decisions of the first batch

- Any species may have a behavior of its own and do mild harm, but every behavior is built to be shared.
- Critters have their own cap and spawn clock (`MobCaps.CritterCap`, `CritterSpawner`); proper animals (hare, goat,
  penguin, the birds) stay in the wildlife budget.
- A step squashes a ground critter no taller than `CritterSquashMaxHeight`.
- Light-drawn species go to placed light blocks; lava and fire draw only the ember and frost moths.
- "Windy" is Storm weather.
- Gore scales with body size (`GoreAmount`), so a critter leaves a speck.

### Art

Models are built in Blockbench over its MCP plugin from throwaway scripts. A generated skin is never a flat fill:
each main color becomes a three-step ramp, mottled texel to texel, darker on undersides and lower edges, with the
marks left crisp and at most 14 colors in all. `assets/models/entity/deer.png` is the look to match.
