# Combat rework

> Guide: plans/README.md

## Status

A rework of combat, to give the player defensive options, make weapons play differently and make the bosses fair.
It adds stamina, shield and sword blocking, one- and two-handed items, charged heavy attacks and faster daggers.
Elites are renamed to champions. Tower skeleton warriors, golem-like brutes and a new goblin chieftain gain guards,
and the Skeleton King and Sandworm fights are reworked. Stages land in order, one commit each.
Last updated 2026-11-24.

## In progress

- [~] **`CB-2` Stamina** - P0, M.
  A `PlayerStamina` pool next to mana. It regenerates faster the less the player does, and sprinting and jumping
  spend it. It is server-authoritative in multiplayer and has a HUD bar.

## Open

- [ ] **`CB-3` One- and two-handed items** - P0, S.
  `"hands": 2` in item JSON (the cinder sword first) disables the offhand. The hotbar marks two-handed items, and the
  offhand slot shows the held item's shadow.
- [ ] **`CB-4` Blocking** - P0, M.
  Holding right-click raises a guard: an offhand shield (wood, copper, bronze, iron, steel) or a sword. A guard turns
  frontal `Melee` hits, and only a shield turns `Heavy` ones. A blocked hit costs stamina (more for a sword) and
  spends the guard. Raising it costs a little.
- [ ] **`CB-5` Charged heavy attack, faster daggers** - P1, M.
  Holding a sword charges an overhead heavy strike. The dagger swing length comes from the item.
- [ ] **`CB-6` Champions** - P1, M.
  Elites are renamed to champions. Every champion is bigger, with more health and damage, and may roll a trait.
  Every hostile can be one except bosses.
- [ ] **`CB-7` Skeleton warrior shield and guard AI** - P1, M.
  A shared, GL-free `MobGuard` core gives readable, punishable guards.
- [ ] **`CB-8` Skeleton King rework** - P1, L.
  A weighted attack pick, a telegraphed cone bludgeon that a shield blocks, a leading volley, a charge, a bone cage,
  a whirlwind, and a visible second form.
- [ ] **`CB-9` Sandworm rework** - P1, L.
  Continuous aggression as health falls, re-targeted breaches that lead the player, phase 2, a sand ridge, a tail
  slam and encircle.
- [ ] **`CB-10` Champion loot** - P2, S.
  Champions roll their loot twice and have a chance at a champion table. The table's tier follows the killer's age
  quests (`copper`, `bronze`, `iron`, `hell`), and completed boss quests add bonus tables.
- [ ] **`CB-11` Golem-like guards** - P2, M.
  The cloudgolem, hellbrute, magmaborn and cinder knight block with crossed arms, through `MobGuard`.
- [ ] **`CB-12` Goblin chieftain** - P2, M.
  A miniboss at every goblin camp, also roaming rarely with an escort. It has a shield and a flint or obsidian
  dagger, and guards.

## Reference

- Mob hits carry a `HitKind` (`Entities/HitKind.cs`), and `IMobTarget.TakeHit` returns whether the hit landed.
  Managers bill damage and apply on-hit effects only for a landed hit.
- The worm's chomp from below is `Area`, because no guard faces down. The worm's dash and the magma elemental's
  strikes are `Heavy`. The king's slam stays `Area` until `CB-8` turns it into the bludgeon.
