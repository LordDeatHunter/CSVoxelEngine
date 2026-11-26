# Progression rebalance

## Status

Shipped: the metalworks chain (PR-1..PR-7), the Bone Breaker (PR-8), the Skeleton King (PR-9), the sandworm (PR-10), the jungle mobs (PR-11), the regional danger ladder (PR-12) and the pacing checks (PR-13) are built; nothing is open. Last updated 2026-11-22. Tracks the pacing rework that stretches the arc up to (not including) magmasteel, which is still work in progress.

**Problem.** A player who grinds ore is fully in iron gear in about 2-3h, which makes most surface mobs, the battle tower plus Skeleton King and the sandworm trivial. The Bone Breaker blade is underwhelming next to bronze or iron gear.

**Pacing targets.**

| Stage | Target |
|---|---|
| Bronze gear | 1-2h |
| Tower (Skeleton King) | just after copper; comfortable in bronze, beatable in copper-tier gear or in non-real-life gear found by adventuring |
| Iron gear | 6-10h |
| Steel | after iron, the last tier before magmasteel |

**Ground rules (from the design talk).**
- Metalworks, automation and factory material is **never gated by dungeons or bosses**. It comes from world deposits only, with steps consistent with real-life processes (no magic items). Real-life metals later branch into the automation gameplay.
- Effort goes into longer steps and structures (as with the leatherworking steps and bellows), not a single hard gate.

## In progress

(none)

## Open

(none)

## Reference

**Current state found in the docs (2026-11-21).**
- Tool ladder: primitive < tin < copper < bronze < iron < vulcanite.
- Hematite needs a copper pickaxe, is crushed in the quern, bloomed in the bloomery and forged on the anvil.
- Iron is never molten. Vulcanite is the tier above iron (power 4, no armor). Magmasteel only comes from the volcano dungeon.

**Decided.**
- The alloy furnace becomes a Tinkers-style smeltery: metals go straight in (no crucible), it alloys whatever full sets
  it holds and leaves the rest, a list on the furnace picks the metal to pour, and a faucet on its side pours it into the
  mold or basin under the faucet; the furnace's and the faucet's look-at lines show the pick. The mud brick kiln keeps
  its crucible.
- Alloys: bronze, pewter (tin + lead), sterling (silver + copper), electrum (gold + silver); a metal may be in several.
  Solder is dropped.
- Gold is a jewelry metal and a weak, fast tool tier, with no armor.
- Steel sits between iron and vulcanite: blooms carburized with coke in the alloy furnace (bellows heat at its
  tuyeres), forged into hot parts, quenched in water.
- Old saves are not migrated. The new deposits generate in Dynamic worlds only (Legacy keeps its frozen output), so a
  Legacy world has no fireclay.
- The combat designs (PR-8..PR-12) are the ones in the approved session plan, summarized in each item below once built.
- Built (PR-3, PR-4): fireclay in a stone band (`LayeredOres`), the kiln's bake chamber (`recipes/bake`: raw fire brick
  to fire brick, coal to coke, coal loaded while sneaking), fire-brick shells for the alloy furnace and the bloomery,
  the `fuels` tag per structure (alloy furnace coal, bloomery coke). Fireclay under coal seams and in riverbeds was left
  out to keep the stamp cheap; the kiln draws no lumps for the bake chamber yet (its bars show it).
- Built (PR-5): the alloy furnace is the smeltery (its own vessel, any metal, molten full sets alloy, the most sets
  first), its metal list and the faucet pouring into the mold under it. The alloy furnace needs a bellows only for steel
  (PR-6); the bloomery's bellows was already its leather cost.
- Built (PR-1, PR-2): lead, silver and gold (ores in bands deeper and rarer up the ladder, `LayeredOres`), their tools,
  the lead and silver ring armor sets, pewter, sterling and electrum, the utility rings; hematite needs a lead pickaxe
  (`HematiteMaxY` -40). Gold is a weak, fast tool metal with no armor.
- Built (PR-6): the smeltery carburizes blooms with coke into steel blooms under bellows heat (the bloomery's model,
  tuyeres at its side walls), the anvil forges hot steel parts and water quenches them; steel tools (power 3.5) and the
  steel set sit between iron and vulcanite/magmasteel. Not drawn yet: tuyere nozzles on the furnace model, packed
  blooms. A drop landing in water does not quench (only a right-click does).
- Built (PR-8): the blade slices with iron's DPS (WeaponPace) and less per hit; shrapnel that comes down stays as bone
  spikes hurting mobs walking through, wearing out or crumbling.
- Built (PR-9): hp 1100, slam jumpable, ward while minions live (phase 2), the bone eruption (phase 2) and the bone rain
  (phase 3) on the volley and summon clips, the blade a guaranteed drop. The ward has no look on a client.
- Built (PR-10): hp 900, a plated body (head and tail take full damage), the sand spit (slowness; there is no blind
  effect), a jumpable dive shockwave, an enraged double breach and faster dash, and a guaranteed unique (the wormscale
  tunic or the venomous fang dagger; there is no bleed effect).
- Built (PR-13): `PacingTests` walks each kit's recipes back to ore chunks (`RawOreCost`) and weighs each chunk by how
  many cells of its band hold one: digging rises copper < bronze < silver < iron <= steel, iron at about 2.9x bronze
  (iron armor was doubled to a bloom per chunk of bronze's ore for this; before, iron cost 1.7x bronze); each tier takes
  every step of the one it grows out of and more. Bosses in a stand-and-trade model: bronze outlasts the king's
  kill time (retuned 2026-11-26: his tower comes just after copper; before, bronze lasted about a third of it) and lasts
  about as long as the worm's (dodging decides), iron outlasts both. Old saves: see
  docs/agents/launch-and-saves.md "Saves from before the progression rework". Not measured: a scripted play-through of
  the 1-2 h and 6-10 h targets themselves.
- Built (PR-12): `RegionDanger` gives the surface's goblins, slimes and wild animals a tier 0..3 (distance from the origin,
  the jungle, cave depth, the barrier) that scales health and damage. Cave, hell, sky and boss mobs keep their own scaling.
  The elites it rolled became champions (plans/COMBAT.md CB-6).
- Built (PR-11): centipede and corpse bloom retuned to the tower's level; the jungle stalker (hidden stalking, crouch tell,
  pounce, retreat) and the venom spitter (keeps its distance, venom globs, poison puddles) spawn in the jungle. Their
  drops stay minor (hides, slimeballs): no gear route was needed.
- Built (PR-7): iron sword 18, iron armor +1 on cap, tunic and pants, a stronger iron set; magmasteel's armor, set and
  sword and the Bleeding Edge raised so the ladder stays strict once steel goes between iron and them.
- Lead sits between copper and bronze, silver between bronze and iron.
- Alloy furnace burns coal, bloomery burns coke.
- Steel is made in the existing furnace by carburizing, not in a new station.
- Jungle gets retuned first, the jungle-drop route only if needed.

**Ruled out.**
- Hard-gating metalworks behind a dungeon or boss.
- Magic or dungeon-only materials in the metalworks chain.
- Flattening the armor curve (the regional ladder was chosen instead).
