# Combat rework

> Guide: plans/README.md

## Status

A rework of combat, to give the player defensive options, make weapons play differently and make the bosses fair.
It adds stamina, shield and sword blocking, one- and two-handed items, charged heavy attacks and faster daggers.
Elites are renamed to champions. Tower skeleton warriors, golem-like brutes and a new goblin chieftain gain guards,
and the Skeleton King and Sandworm fights are reworked. Stages land in order, one commit each.
Last updated 2026-11-24.

## In progress

Nothing.

## Open

- [ ] **`CB-13` Sandworm tail slam and encircle** - P2, M.
  The rest of `CB-9`: a telegraphed tail slam (a heavy blow a shield blocks) when the player stands by the body after a
  breach or a dash, and an encircle in phase 2 (it circles the player under the sand, then a ring of eruptions with one
  gap closes in). *Hook:* `SandwormBrain` phases (append after `Ridge`), `SandRidge`-style GL-free hazards, the chain's
  tail segment for the slam point.
- [ ] **`CB-10` Champion loot** - P2, S.
  Champions roll their loot twice and have a chance at a champion table. The table's tier follows the killer's age
  quests (`copper`, `bronze`, `iron`, `hell`), and completed boss quests add bonus tables.
- [ ] **`CB-11` Golem-like guards** - P2, M.
  The cloudgolem, hellbrute, magmaborn and cinder knight block with crossed arms, through `MobGuard`.
- [ ] **`CB-12` Goblin chieftain** - P2, M.
  A miniboss at every goblin camp, also roaming rarely with an escort. It has a shield and a flint or obsidian
  dagger, and guards.

## Reference

- Stamina is simulated by the side that moves the body (singleplayer, and a client for its own player) and never
  sent. The server never sees it: a client reports a guard only while it could pay a block, and pays for each block the
  server counts back to it (`PlayerStatus.GuardBlocks`). A heavy attack (`CB-5`) can follow the same pattern.
- Remote players see a heavy blow only once it comes down (the charge pose is not sent).
- The king's second form has no glow of its own yet (a crown and eye emissive change was planned); its roar and new
  attacks mark it. A feel pass on every number of the rework is still owed.
- A blocked blow does not yet make the attacker recoil (the hit has no mob reference); `CB-7`'s mob guard can add it.
- Mob hits carry a `HitKind` (`Entities/HitKind.cs`), and `IMobTarget.TakeHit` returns whether the hit landed.
  Managers bill damage and apply on-hit effects only for a landed hit.
- The worm's chomp from below is `Area`, because no guard faces down. The worm's dash and the magma elemental's
  strikes are `Heavy`. The king's slam stays `Area` until `CB-8` turns it into the bludgeon.
