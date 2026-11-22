# Progression rebalance

## Status

In progress: PR-3 and PR-4 built. Last updated 2026-11-22. Tracks the pacing rework that stretches the arc up to (not including) magmasteel, which is still work in progress.

**Problem.** A player who grinds ore is fully in iron gear in about 2-3h, which makes most surface mobs, the battle tower plus Skeleton King and the sandworm trivial. The Bone Breaker blade is underwhelming next to bronze or iron gear.

**Pacing targets.**

| Stage | Target |
|---|---|
| Bronze gear | 1-2h |
| Tower (Skeleton King) | just before iron; beatable in bronze (copper for a skilled player) or in non-real-life gear found by adventuring |
| Iron gear | 6-10h |
| Steel | after iron, the last tier before magmasteel |

**Ground rules (from the design talk).**
- Metalworks, automation and factory material is **never gated by dungeons or bosses**. It comes from world deposits only, with steps consistent with real-life processes (no magic items). Real-life metals later branch into the automation gameplay.
- Effort goes into longer steps and structures (as with the leatherworking steps and bellows), not a single hard gate.

## In progress

(none)

## Open

### Metalworks chain

- [ ] **`PR-1` Lead and silver** - P0, L. New kiln-cast metals, ladder `primitive < tin < copper < lead < bronze < silver < iron < steel < magmasteel`. Lead is slightly better than copper, silver the best kiln-cast metal. Each gets tools (axe, pickaxe, sword), a full ring-based armor set, a place as alloy inputs and utility uses (silver for lenses and jewelry-type items, lead for weights and pipes later). **Hook:** `data/molten/`, `recipes/melt/`, molds, `sets/`, the tool tags, `MiningTests` ladder relations.
- [ ] **`PR-2` Ore depths and the iron pick gate** - P0, M. Lead spawns a bit deeper than copper, iron deeper than that (verify it already is), silver a bit deeper still. `hematite_ore` needs a lead pickaxe or higher (`tools: {"pickaxe": ...}`; bronze outranks lead so it also mines iron). **Hook:** worldgen ore placement, `biome-worldgen` skill, existing tests that assume the copper pick mines hematite.
- [ ] **`PR-5` Alloy furnace and bloomery structures** - P1, M. Each multiblock needs more than a cube of one material: fire bricks plus leather (the bellows) so they cost real effort. Both use no dungeon or boss material. **Hook:** multiblock definitions in `content-blocks-items.md`, `recipes-and-metalworks.md`.
- [ ] **`PR-6` Steel** - P1, L. Wrought iron carburized with coke in the fire-brick alloy furnace (needs a bellows) gives steel ingots, then forged on the anvil and quenched in water for tools and armor. A tier above iron and below magmasteel. No new station.
- [ ] **`PR-7` Iron buff** - P1, S. Iron ends up clearly the top pre-steel tier, so the longer chain is worth it. Numbers after reading the current stats.

### Combat

- [ ] **`PR-8` Bone Breaker blade** - P1, M. Keeps firing bones on each hit. The bones now stick on the ground, deal slight damage to entities passing through, and break after enough damage dealt or despawn after a set time. Base damage raised to match its tier by **DPS**, not raw damage: it is dagger-like, so faster than the swords and lower per hit. **Hook:** `tower-and-bosses.md`, the weapon's JSON, a new ground-hazard entity.
- [ ] **`PR-9` Skeleton King** - P1, M. More HP and damage, mechanics over stats (phases, summons, telegraphed attacks), tuned so bronze is a tight fight. Its unique reward is the Bone Breaker above.
- [ ] **`PR-10` Sandworm** - P1, L. It sits past the tower, so it needs more HP and damage, new attack mechanics and a better reward. Boss armor on every piece except the tail and the head. **Hook:** `plans/SANDWORM.md`, `tower-and-bosses.md`.
- [ ] **`PR-11` Jungle mobs** - P1, M. Retune the existing jungle roster to tower-level difficulty and add 1-2 new mobs (new attack behaviors). Make their drops feed gear or station materials only if the retune alone does not do the job. **Hook:** `realm-mobs.md`, `entities.md`.
- [ ] **`PR-12` Regional danger ladder** - P2, L. The starter surface stays easy (iron may trivialize it). Jungle matches the tower, and farther regions and depths get tougher variants and new mobs, so gear keeps mattering by where you go.

### Validation

- [ ] **`PR-13` Check the pacing** - P1, S. Not yet discussed: how to measure the 1-2h and 6-10h targets (a scripted run, ore rates, recipe costs) and what to do about existing saves, where the iron pickaxe gate changes behavior.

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
- Lead sits between copper and bronze, silver between bronze and iron.
- Alloy furnace burns coal, bloomery burns coke.
- Steel is made in the existing furnace by carburizing, not in a new station.
- Jungle gets retuned first, the jungle-drop route only if needed.

**Ruled out.**
- Hard-gating metalworks behind a dungeon or boss.
- Magic or dungeon-only materials in the metalworks chain.
- Flattening the armor curve (the regional ladder was chosen instead).
