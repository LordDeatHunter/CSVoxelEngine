# Sandworm: the desert boss

> Guide: plans/README.md

## Status

All phases shipped, and the revamp of 2026-12-26 (more moves, a living body, a death, sounds): the model, content and chain/brain (`SandwormChain`, `SandwormBrain`), the mob, manager and
segment-aware hit testing, the dragonfly-wing summon item, rendering and the sand/boom/earthquake effects, the client mirror,
protocol 23 and saves, and the scenario. How it works lives in docs/agents/tower-and-bosses.md "Sandworm"; this file keeps only the
decisions and what is left for later.
The stand and the hunt's rhythm came on 2026-12-27.
Last updated 2026-12-27.

## In progress

Nothing.

## Open

- [ ] **`SW-1` · Play-tested balance** — P2, S.
  The numbers in `SandwormConfig` are not play-tested: 1450 hp, the share its plates let through, the ranges, warnings and
  cooldowns of its moves, how often and how long it stands (`SandwormStandConfig`) and what its attacks there cost. A simulated fight
  (a swing at it 70% of a stand and 30% of the rest of the time) lasts about 3.5 minutes in bronze, 3 in silver and 2 in iron. Play a few fights with iron gear and retune.
- [ ] **`SW-5` · Hurts more than players** — P3, M.
  The worm bites players only: mobs, blocks and built structures in its path are untouched (a deliberate first scope).

## Reference

Decisions made while planning:

- **Virtual burrow, no block edits.** Terrain is never touched, so no edit-path hook, save, LOD or journal cost; sand
  particles and a boom sell it.
- **Chain of 14 rigid segments, one health pool.** Head hits full damage, body hits `BodyDamageShare` of it; a segment
  is hittable wherever any of it is above the sand.
- **Summoned, never spawned.** A dragonfly wing on desert sand, one worm at a time, no altar or worldgen.
- **Server-authoritative from the start**, saved in `entities.json`, mirrored on clients.
- **Chomp** plus an upward launch (the fall tracker bills the landing); creative, flying and dead players
  are immune like any mob's target.
