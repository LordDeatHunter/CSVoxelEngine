# Hell, flying, sky and cave mobs, the volcano dungeon, crawlers

The hell mobs, the flight rules, the sky mobs and the cave mobs.

### Hell mobs

Every hell mob, the magmaborn and the volcano's mobs are `fireProof`: lava, fires, `burning` and spells and bolts of fire do nothing to them (`Mob.IsFireProof`, see "Fire and water" among the shared mob rules in `entities.md`). An entity file's `immune` list (`EntityDefinition.Immune`, `EntityType.Immune`, checked against the effects by `EntityLoader.ValidateImmunities`) makes `Mob.Effects` refuse any other effect.

Hell's cavern pockets hold two harder kinds (`L-10`), both `HellMob`s
(`src/Entities/HellMobs/`), which are `RealmMob`s (the chase frame they share with the sky mobs: facing,
`Decide`, `Locomote`, the throttled line of sight) and like the goblin `RiggedMob`s: a walking body animated from its
`.bbmodel` clips through an `EntityAnimator` (`RiggedMob` owns the walk, auto-jump and float physics, the
facing, the death, spawn and hurt clips, a mirror's animation and `BodyEffect`; `Goblin` derives from it
too). Both models, their skins and the `ember_shard` sprite come from `tools/generate-hell-mob-models.py`
(deterministic, `--check`); both are humanoid rigs (`EntityContract.HumanoidParts`, head and arms under the
torso) checked at startup (`Hellbrute.ValidateContent`, `Cinderwitch.ValidateContent` over
`EntityContract.RequireHumanoid`).
- **The hellbrute** (`hellbrute.json`, hp 240, loot ember shards and coal) is slow and tanky: it walks at
  its target, charges at `HellbruteChargeSpeedFactor` once it sees it (a clear line from its eye to the
  chest, `RealmMob.SeesTarget`, throttled) within `HellbruteChargeRangeBlocks`, and in reach plays its
  `melee` clip, whose `impact` event bills `MeleeDamage` with a heavy knockback to every non-immune target
  still in reach (`HellMobManager`). A player walking into it barely moves it (`HellbruteShoveSpeed`).
- **The cinderwitch** (`cinderwitch.json`, hp 110, loot ember shards) wears a bent hat and a flame-trimmed skirt. It keeps
  `HellCasterMinRange..HellCasterMaxRange` and, grounded off its cooldown with a clear line, plays its cast
  (the `throw` clip) **even inside the band**: a target that hugs it still gets burned instead of the caster
  only backing away; at its `release` event the manager launches a **fire bolt**: a `ThrownProjectile`
  of the `ember_shard` item on `GoblinAim`'s low arc (the band stays inside `v^2/g`), merged into the
  projectile list like the goblin stones (`HellMobManager.Bolts`, flown and touch-tested by the shared
  `MobMissiles`, which the skeleton's arrows use too), shedding embers in flight. A bolt that
  touches a non-immune target deals the caster's `BoltDamage` and applies `burning` through
  `StatusEffects.Apply(IMobTarget, "burning", HellBoltBurnScale)`; any touched target or block stops it.
- **Layer difficulty** (`LayerDifficulty`, GL-free): `1 + layer * MobConfig.LayerDifficultyPerLayer`,
  capped at `LayerDifficultyMaxMultiplier`, scales a mob's pool (`HellMob.MaxHealth`), its damage and a
  caster's cooldown, from the hell layer of its spawn height (`HellMob.Layer`, fixed for life, so a save
  restore and a client mirror at the same spot agree); a ring spawn rolls a pack of up to
  `LayerDifficulty.PackSize(layer)`.
- **Spawning** (`HellMobManager`, one manager for both kinds on the shared `RealmMobManager<TMob>` frame,
  joined to the world's `MobCaps`): every
  `HellSpawnIntervalSeconds`, under the natural cap, around a target standing in hell only,
  `MobSpawner.TryFindHellSpawn` scans ring columns for an open cavern floor whose two standing cells are in
  hell and whose man-made light (`MobSpawner.IsLitByManMadeLight`, see "Torch-safe ground") is at most
  `HellSpawnMaxBlockLight` (lava's natural light never counts; no skylight reaches hell); the overworld
  cave slimes stop above `HellTopY`. `HellCasterShare` of the spawns are casters. Despawn and the shared
  hazards work as for the goblin.
- **Plumbing**: `World.Populations.HellMobs`, `MobDirector` (update, damage billing, `RefreshMobs`, the `spawn` op names),
  `MobPasses.RenderMobs` and the near shadow cascade (no mirror: hell lies far under the water plane),
  `entities.json` by kind name, the `EntityList` kinds above and `ClientMirror`'s reconcile, and DevStudio's
  ENTITIES tab. Tests: `HellMobManagerTests`, the hell round trip in
  `WorldLifecycleTests.EntitiesRoundTripThroughSaveAndReload`, `NetworkEntitySyncTests` and the loopback
  `GameServerTests.HellMobsReachTheClientsEntityListAndItsMirrorKeepsTheirLayerAndAttacks` (a deep, scaled
  mob keeps its scaled pool on the client, since the mirror reads its layer from where it stands).
- **A mirror's attack clip** (every realm mob, hell, sky and the tower's skeleton alike): a kind starts its attack clip
  (`RealmMob.AttackClip`: the brute's melee, the witch's cast, the raptor's dive tell, the golem's slam) through
  `RealmMob.StartAttack`, which counts it (`AttackCount`). A kind with several attack clips declares
  `AttackVariants` and `AttackClipOf(variant)` (the skeleton: 0 its melee, 1 its shot): `StartAttack(variant)` moves
  the count to the next value whose remainder modulo the variant count is that variant (so by 1 up to n; with one
  variant it is the plain +1), and the count's remainder names the clip (`AttackClipFor(count)`); the server sends that count in the mob's
  `EntityList` `Ammo` field (no protocol bump: the layout is unchanged), and `ClientMirror` hands it to
  `RealmMob.MirrorAttackCount`, which plays `AttackClipFor(count)` whenever the count moves (the first count it sees only
  sets it, a dying mirror keeps its death), so the mirror swings, casts, dives and slams with the server and
  falls back to its locomotion when the clip ends. Its events are never consumed there: the blows, bolts and
  shockwaves stay the server's. `NetEntityCodecTests` (the entry codec,
  `NetEntityCodec`, the server's writer and the client's reader).
- Known gaps: a goblin's mirror still shows no throw or melee clip; the casters walk. (The bolts, like every projectile,
  reach clients as `EntityList` entries: see "Projectiles" in `multiplayer.md`.)

### Flying mobs

The shared mob layer can fly (`L-14`): the galeraptor (see "Sky mobs") is the shipped flyer,
and the rules are also exercised by a test-only flyer. A `RiggedMob` kind
opts in by passing a `FlightTuning` to the base constructor (cruise and vertical speed, the
`MathUtils.Damp` acceleration, a hover band, a minimum clearance and a bob; `Validate` refuses a misordered
one). `Mob.Flies` follows from that, so it is a property of the kind and needs no wire bit. A flyer's update
calls `RiggedMob.Fly(goal, chasing, speedFactor, ...)` instead of `Walk`:
- **No ground rules.** No gravity (`BodyMotion.Steer` eases the 3D velocity toward the steered one), no
  ground friction, auto-jump or buoyancy, no fall damage (`Mob.NoteLanding` never bills a flyer) and no ledge
  caution (`Mob.IsLedgeAhead` is false); fire, lava and thorns it still steers clear of (`HarmProbe.AvoidInFlight`, see
  "Keeping out of harm" in `entities.md`). A dying flyer drops out of the sky under gravity.
- **Steering** (`FlightSteering`, GL-free and state-free): a chased target's goal is
  `ChaseGoal(eye, HoverHeight)` (each flyer rolls its own `HoverHeight` inside the band at spawn, so a flock
  spreads out); with no goal it hovers where it is at `HoverHeight` over the floor. `GroundBelow` probes down
  (up to `MobFlightGroundProbeBlocks`) for the first solid or fluid cell, and `GoalHeight` keeps the goal in
  the hover band over that floor while idle or wandering and above the minimum clearance while chasing (so it
  follows a target up a cliff); `BobOffset` adds the gentle bob first. `DesiredVelocity` flies at cruise
  toward the goal, easing off within `MobFlightArriveBlocks`, and climbs by `MobFlightAltitudeGain` per block
  of height error; `AvoidSolids` probes `MobFlightProbeBlocks` ahead on each axis, dropping a component into a
  solid (so it slides along a wall) and climbing over a wall it is blocked by. The body then sweeps through
  `BoxSweep` like every mob, so it never enters a solid cell. It faces its goal.
- **Wander**: `Mob.WanderGoal(count, dt, chunks)` gives a flyer a 3D goal (`MobInterest.FlyingWanderPoint`,
  up to `MobFlightWanderRiseBlocks` above or below), rerolled up to `MobFlightWanderTries` times until it is
  an air cell, reached in 3D. Interest, idle despawn (in 3D) and the notice rule (horizontal) are every mob's.
- **Hazards and hits**: `Mob.UpdateHazards` still burns a flyer touching lava. `Mob.Shove` knocks a flyer
  along the whole direction (a ground mob keeps the horizontal part): `MobStrikes.StrikeMob` passes the 3D
  direction from the striker for a flyer, and `MobDirector.PushFromBlast` the whole blast impulse. The punch
  and slice cones, the projectile overlap and the healthbar were already 3D.
- **Animation**: `EntityAnimator`'s moving clip is chosen per mob (`moveClip`: `WalkClip`, or `FlyClip`,
  `fly`, for a flyer) and crossfaded with idle by the speed the owner hands it, horizontal for a walker and 3D
  for a flyer (`RiggedMob`, its mirror too). `BodyEffect` pitches a flyer into its speed and nose-up in a
  climb and banks it into a turn (the velocity lagging the facing), about its body center; a walker's effect
  is unchanged.
- **Mirrors**: a client mirror takes the snapshot's full `Vector3` position and velocity
  (`NetworkSetState`) and never integrates or ground-snaps it, so a flyer keeps its height between snapshots.

### Sky mobs

The sky islands hold two kinds (`L-15`), both `SkyMob`s (`src/Entities/SkyMobs/`): `RealmMob`s
like the hell mobs, scaled by the **tier of the island zone** they spawned in (`SkyIslands.ZoneAt(x, y, z)`: the zones of the sky storey at
its height, read once where it spawned into `SkyMob.Tier`; a save keeps it in the mob's `Tier` field and the wire carries
it in the danger byte's tier bits, which a sky mob's own danger tier never uses (`Mob.CarriedTier`, protocol 172), so a
restore and a client mirror agree wherever it flew since; `ASkyMobKeepsTheTierItSpawnedWithOnTheClientWhereverItFlewSince`).
Both models' rigs and clips come from `tools/generate-sky-mob-models.py`
(deterministic, `--check`; it loads the hell script's rig, UV and clip machinery from that file, whose
`main` takes the outputs to write); it writes only the two `.bbmodel` projects, never the skins or the
`cloud_shard` sprite, which are painted by hand. Both rigs carry the humanoid groups, head and arms under the torso.
- **The galeraptor** (`galeraptor.json`, hp 280, loot its quills and sometimes a cloud shard) is a flyer and a duel
  (`Galeraptor.Tuning`, a `FlightTuning`; tuning in `GaleraptorConfig`; its wings are `ArmL`/`ArmR` and its talons the
  legs). **It never lifts a target**: no attack passes any lift, and every knockback it deals (rake, feather, rock,
  gust) is cut by `GustPush.CapSpeed` to the ground the target has left in that direction, so none carries a player
  over an island's edge. It notices a target only within `NoticeRadiusBlocks` (shorter than the shared range since
  the open sky never blocks its view). `Galeraptor.Locomote` runs a phase machine (`RaptorPhase`, wire values 0-12):
  it hovers at `StandoffBlocks` circling its target, and when it holds the turn (`HasTurn`) and has rested,
  `ChooseAttack` picks one of four (`RaptorAttack`; `Begin(attack, victim, chunks)` is the seam for tests and the
  `raptor` scenario op):
  - **Raking swoop**, the default. It plays `dive` (a climb and a screech, then the wings fold; the clip's `lock`
    event), stretched by `CalmTellStretch` until enraged. At the lock it fixes a `SwoopPlan`: a straight line through
    where the target stands then, ending `SwoopTailMin..MaxBlocks` past it on ground it can land on, and from then
    on the line never moves: the folded wings are the sign to step aside. After
    `SwoopLockSeconds` (shorter enraged, never under the readable floor the tests hold) it `Rush`es the line at
    `SwoopSpeed` with the `rake` clip; `RaptorAttacks.Land` bills `RakeDamage` (`+ RakeDamagePerTier` per zone
    tier) once to each target within `RakeReach` of the line as it passes.
  - **The opening.** A swoop that touched nobody ends in `skid` then `grounded` on the ground for
    `OpeningSeconds`, within sword reach of where the target stood (`IsOpen`); a rake a shield or blade turned
    (`TakeHit` false) stuns it for the longer `StunSeconds`; a rake that landed gives none (it climbs away and
    rests `RestAfterHitSeconds`). `takeoff` brings it back up.
  - **Feather volley** at `VolleyMinRange..MaxRangeBlocks`: the `volley` clip's `release` event throws a level fan
    of `VolleyFeathers` (more enraged) `raptor_feather` projectiles at `VolleySpeed`, slow enough to sidestep; a
    feather stops at the first solid cell, so cover blocks it.
  - **Wing gust** inside `GustTriggerBlocks`: the `gust` clip's `blow` event pushes every target in the cone it fixed
    as it reared (`RaptorMarkKind.Gust`) along the ground by at most `GustPushBlocks`, cut by `GustPush.SafeBlocks` to end
    `GustEdgeMarginBlocks` short of the first ledge deeper than `GustLedgeDropBlocks`; a target gusted within
    `GustStackSeconds` is not pushed again (two raptors never stack), and it deals `GustDamage` (none).
  - **Boulder drop**: it fetches a rock from nearby ground (`BoulderFetch`, the `carry` clip, a `sky_boulder`
    projectile pinned to `RockPoint`), hauls it over the target, fixes a disc (`RaptorMarkKind.Boulder`,
    `BoulderRadius`) that stays put from the moment it aims, and lets go after `BoulderAimSeconds`; the rock hurts
    only targets inside that disc when it lands. While it aims the rock crumbles: `Particles/RaptorEffects` sheds chips
    of it onto that spot (`BoulderCrumb*`), read from the phase and the raptor's place, so on a client too.

  Two raptors on one target **take turns** (`RaptorAttacks.GiveTurn`: one holds the turn, the other waits farther
  out and higher at `WaitingStandoffBlocks`). Below `EnrageHealthShare` of its health it is enraged
  (`IsEnraged`): faster, shorter rests, tells at clip speed, a shorter opening. Its poses are its tells: nothing is
  marked on the ground, as for every mob that is no boss ("Ground marks are a boss's" in `tower-and-bosses.md`), and its
  `RaptorMark` (the gust's cone, the boulder's disc) is only what the authoritative attack steers and strikes by. On a
  server the Galeraptor entry's item field is its phase; the client mirror takes it (`MirrorPhase`) and plays the same
  clips, and feathers and rocks
  mirror as thrown projectiles. It is heard by its file's `voice` (the screech, the gust's wind, the feathers) and
  `RaptorEffects` plays `boulder_burst` where its rock ends. `ValidateContent` requires every clip and event above. Zone ladder: the big-zone
  raptor is a zone 8 foe. Tests: the loopback `GameServerTests.AClientSeesTheRaptorsSwoopFeathersAndBoulderAndIsHitOnceByEach`;
  `visual-examples/raptor-attacks.json` films each attack and `raptor-fight-sword.json` / `raptor-fight-bow.json`
  a whole fight (`VOXEL_TIME=147`).
- **The cloud golem** (`cloudgolem.json`, hp 230, loot cloud shards and cobblestone) is a slow ground bruiser,
  tougher and harder-hitting than a first-layer hellbrute. In `CloudgolemSlamTriggerReach` and off its
  cooldown it plays `slam`; at its `impact` the **shockwave** bills `SlamDamage` with a big shove and lift to
  every non-immune target within `CloudgolemShockwaveRadius` horizontally whose feet stand within
  `CloudgolemShockwaveHeight` of its own (`Cloudgolem.InShockwave`, over the shared `MobTargets.InShockwave(feet, eye, radius, height)` the Skeleton King's
  slam uses too), none beyond. It walks with the shared
  ledge caution, so the island's edge (a drop to the cloud sea far below, or unloaded cells: bottomless)
  stops it unless its target is lower; a player barely shoves it.
- **Zone difficulty** (`SkyDifficulty`, GL-free): `1 + tier * MobConfig.SkyDifficultyPerTier` scales a sky
  mob's pool and damage (through `LayerDifficulty.ScaleBy`), a ring spawn rolls a pack of up to
  `PackSize(tier)` (`SkyPackExtraPerTier` more per tier, capped), and only a big zone (`SkyZone.BigTier`)
  takes the golem (`AllowsBruiser`, `KindFor`: `SkyBruiserShare` of its spawns); a galeraptor spawns in any
  zone.
- **Spawning** (`SkyMobManager` on the shared `RealmMobManager<TMob>` frame, joined to the world's `MobCaps`):
  every `SkySpawnIntervalSeconds`, under the natural cap, around a target whose feet stand in the sky band
  (`MobSpawner.InSkyBand`, `SkyIslandBottomY..SkyIslandTopY`) only, `MobSpawner.TryFindSkySpawn` scans ring
  columns for an island top: solid ground under two clear dry cells, all three in the band (so never the cloud
  sea, the overworld or hell), inside an island zone (islands also float in the open sky outside every zone,
  and those hold no mobs), not in a cave of one (`SkyCaveSites.Holds`: no kind of the sky, critters, foxes and jellyfish
  included, spawns under an island's roof) and not torch-lit. A golem stands on it, where the air is clear to its full height; a galeraptor
  appears in open air `SkyFlyerSpawnLiftMin..Max` blocks over it. The overworld's surface and cave searches
  never land on an island (the surface search reads the terrain heightmap, the cave search wants a floor under
  its column's surface). Within `SkyHomeCalmRadiusBlocks` of a home, hamlet or shrine of the sky people
  (`SkyHomes.IsNear`), or `HangingPlatformConfig.CalmRadiusBlocks` of a platform hung under an island
  (`HangingPlatforms.IsNear`), only `SkyHomeSpawnShare` of the ring's turns spawn, and none on the decks of a waystone terrace (`IsOnTerrace`). Despawn and the shared hazards work as for the other mobs.
- **Plumbing**: `World.Populations.SkyMobs`, `MobDirector` (update, damage billing, `RefreshMobs`, the `spawn` op names
  `galeraptor`/`cloudgolem`, exact feet with `[x, y, z]`), `MobPasses.RenderMobs` and the near shadow
  cascade, `entities.json` by kind name, the `EntityList` kinds (protocol 18) and `ClientMirror`'s reconcile,
  and DevStudio's ENTITIES tab (its `fly` mode moves the mirror like `walk`). Tests:
  the realm round trip in `WorldLifecycleTests.EntitiesRoundTripThroughSaveAndReload`,
  `NetworkEntitySyncTests.SkyMobsMirrorByKindAndAFlyerKeepsItsHeight` and the loopback
  `GameServerTests.SkyMobsReachTheClientsEntityListByKindAndAFlyerAtItsHeight`.
  `visual-examples/sky-mobs.json` (`VOXEL_TIME=147`) films the ring's own spawns, then both kinds on a
  frost highland island in a zone core (that island no longer stands under its spot: the camera drops to the cloud sea).
- A client's mirror plays the dive and the slam with the server (see "A mirror's attack clip" under "Hell
  mobs").
- Known gaps: the slam's shockwave hits players only (no mobs, no blocks); `cloud_shard` has no use yet; the overworld's hostile ring spawners still spawn on the ground far below a
  player standing on an island (the wildlife spawner does not: its turn there is the sky's own, see
  "The sky islands' animals" in `entities.md`).

### Cave mobs

The overworld's cave sub-biomes (see "Cave biomes") each hold one kind (`CB-4`), all `CaveMob`s
(`src/Entities/CaveMobs/`): `RealmMob`s like the hell and sky mobs, scaled by a **depth tier**. Their models and palette skins
come from `tools/generate-cave-mob-models.py` (deterministic, `--check`; on the hell script's rig, UV, PNG and clip machinery,
with its own small-palette painters). The sporeling has a layered cap with mint spots and a fluted stem.
The shardling has a crystal crown and paired spires. The magmaborn has split basalt over a furnace core.
All three are humanoid rigs (head and arms
under the torso) checked at startup (each kind's `ValidateContent` over `EntityContract.RequireHumanoid`).
- **The shardling** (`shardling.json`, hp 30, loot amethyst and sometimes a sapphire crystal; crystal caves) is a caster
  copied from the cinderwitch: it keeps `CaveShardlingMinRange..MaxRange` (inside the level range of `CaveShardSpeed`), and
  grounded, off its cooldown (a fresh one waits `CaveShardlingFirstCastDelaySeconds`) with a clear line, also inside the band,
  plays its `throw` clip; at its `release` event the manager launches a `sapphire_crystal` **shard** on `GoblinAim`'s low arc
  through `MobMissiles` (`CaveMobManager.Shards`, merged into `ThrowAction.RefreshProjectiles`), which deals `ShardDamage` and
  applies `frostburn` (`CaveShardChillScale`) to the non-immune target it touches.
- **The sporeling** (`sporeling.json`, hp 32, loot jade, sometimes fungal glow and a bone; fungal caves) walks at its
  target and, within `CaveSporelingTriggerReach` and off its cooldown, plays `melee`; its `impact` is a **spore burst**: every
  non-immune target within `CaveSporeBurstRadius` horizontally and `CaveSporeBurstHeight` of its feet (`Sporeling.InBurst`,
  the shared `MobTargets.InShockwave`) takes `BurstDamage` with a shove and the `spore` status effect.
- **The magmaborn** (`magmaborn.json`, hp 130, loot cinnabar, ember shards and sometimes coal; the magma deep) is a slow
  brute: in `CaveMagmabornMeleeReach` and off its cooldown it plays `melee`, and at its `impact` every non-immune target still
  in reach takes `MeleeDamage`, a heavy knockback and `burning` (`CaveMagmabornBurnScale`). A player barely shoves it.
  It stands in lava unhurt and water is what hurts it (`weakTo: ["soaked"]`, `MobWater`): it steams and hisses in a pool or
  a stream and dies of it in a few seconds, and a water spell hits it double and leaves it dripping. The cinder knight has
  no such weakness, and the Magma Elemental's is frost.
- **The depth tier** (`CaveDifficulty`, GL-free): 0 at or above `WorldGenerationConfig.CaveEchoBottomY`, one more per
  `MobConfig.CaveDifficultyBandBlocks` below it, clamped to `CaveMaxTier`; `1 + tier * CaveDifficultyPerTier`, capped at
  `CaveDifficultyMaxMultiplier`, scales the pool and damage through `LayerDifficulty.ScaleBy`. It is fixed at spawn
  (`CaveMob.Tier`): a ring spawn takes the tier of its floor, the `spawn` op the tier of its feet unless its `tier` is above 0, a
  save restore the saved `MobData.Tier` (an old file the saved position's) and a client mirror the `ItemId` byte, so a mirror
  and a restore keep the server's pool wherever they stand.
- **Spawning** (`CaveMobManager`, `src/Simulation/Caves/`, on the shared `RealmMobManager<TMob>` frame, joined to the world's
  `MobCaps`): every `CaveMobSpawnIntervalSeconds`, under the natural cap, around a target standing underground
  (`MobSpawner.TargetUnderground`) outside hell, `MobSpawner.TryFindCaveSpawn` searches a dark cave floor (a `CaveSpawnSearch`
  with the `CaveMob*` radii and light limits and `CaveSpawnRules.CaveMobMask`); the cave biome it reports picks the kind
  (`CaveSpawnRules.CaveMobKindFor`: plain and the echoes hold none) and a pack of up to `CaveMobPackMaxSize` is ringed on the
  leader's floor with the mask narrowed to its biome, at its tier.
- **The cave spawn filter** is shared: `TryFindCaveSpawn` resolves the standing cell's cave biome last, only for a floor that
  passed the floor, hell, depth and light checks (`CaveBiomes.At` over the world source's stored column, or an injected
  `CaveBiomeResolver`), and refuses it unless the search's mask allows it, so it costs one `CaveBiomes.At` per light-passing
  try and nothing per frame. Cave slimes take `CaveSpawnRules.SlimeMask` (everywhere but the magma deep); goblins now spawn in
  caves for a target underground (caves first, then the night-gated surface path), skipping the night gate and accepted against
  a roll of `CaveSpawnRules.GoblinWeight` (favored in crystal and fungal caves, `GoblinCaveOtherWeight` in plain and the
  echoes, never the magma deep), their pack mates held to the leader's biome. The fungal caves' glowing accents do not starve
  their spawns at the shared torch-safe limit (measured on the default seed over 200 spawn turns: the fungal spot still
  lands a fungal floor on 33 turns at block light 8, and a limit of 15 only lifts that to 63, so
  `CaveMobSpawnBlockLightLimit` stays at `MobSpawnBlockLightLimit`).
- **Plumbing**: `World.Populations.CaveMobs`, `MobDirector` (update, damage billing, status block actions, `RefreshMobs`, the `spawn` op
  names `shardling`/`sporeling`/`magmaborn` with the optional `tier`), `ThrowAction` (the shards), `MobPasses.RenderMobs`
  and the near shadow cascade, `entities.json` by kind name with the tier, the `EntityList` kinds (protocol 29) and
  `ClientMirror`'s reconcile (a different tier replaces the mirror), and DevStudio's ENTITIES tab (tier 0). Tests:
  `CaveMobManagerTests`, the realm round
  trip in `WorldLifecycleTests.EntitiesRoundTripThroughSaveAndReload`,
  `NetworkEntitySyncTests.ACaveMobMirrorTakesItsTierFromTheSnapshotNotWhereItIsFirstSeen` and the loopback
  `GameServerTests.CaveMobsReachTheClientsEntityListByKindAndAMirrorKeepsItsTierPool`. `visual-examples/cave-mobs.json`
  (`VOXEL_TIME=147`) films each kind at its biome's spot.
- A client's mirror plays the cast and the blows with the server (see "A mirror's attack clip" under "Hell mobs").
- Known gaps: the burst and blows hit players only; the numbers are first
  guesses. (The shards, webs, spits and bolts reach clients like every projectile, see `multiplayer.md`.)

### Volcano dungeon mobs

A volcano's dungeon (its shaft and arena, see "Charred" under "Biomes" and `VolcanoShaft`) holds two kinds of its own,
`CaveMob`s managed by `CaveMobManager` like the cave mobs, scaled by the same depth tier (`CaveDifficulty`), with base pools
and blows above the battle tower's top floors (it comes after the tower). The two cave bases they share with the cave mobs
hold the behavior once: **`MeleeBrute`** (the magmaborn and the cinder knight: walk in, swing in reach off the cooldown, the
blow at the melee clip's `impact` on a target still in reach, billed with the kind's knockback and `burning` share) and
**`CaveCaster`** (the shardling and the ashcaller: keep the band, cast inside it too with a clear line, the missile at the
`throw` clip's `release` on `GoblinAim`'s low arc), each kind a sealed subclass naming its `BruteTuning` or `CasterTuning`
from its `MobConfig` block. Both models and skins come from `tools/generate-volcano-mob-models.py` (on the cave script's
clip helpers). The knight uses the magmaborn's clips. The ashcaller wears a split, ember-lit stole and uses the
shardling's cast with a wider wind-up to clear its hood.
- **The cinder knight** (`cinder_knight.json`, hp 280, `fireProof`): an obsidian-armored brute, tougher and harder
  hitting than the magmaborn, whose blow sets its target burning.
- **The ashcaller** (`ashcaller.json`, hp 150, `fireProof`): a robed caster that lobs magma bolts (`ember_shard`
  missiles, `CaveMobManager.Bolts`, drawn by `ThrowAction`) that deal `AshcallerBoltDamage` and set the target burning.
- **Keys**: both loot tables carry a small chance at the `volcanic_key` the dungeon's locked chests take (see "Chests
  (I-4)"), so the dungeon pays its own way.
- **Garrisons** (`Simulation/Caves/VolcanoGarrisons`, rules in `VolcanoShaftSpawns`): encounters belong to rooms.
  Each hall has fixed posts (`VolcanoRooms.Posts`, a kind per post); when a target comes within `VolcanoGarrisonWakeRange`
  blocks above a hall's floor (`TryRousedHall`) `CaveMobManager` raises that hall's guards at their posts, once, at the
  hall's tier (`TierOf`: 0 gate hall, 1 foundry, 2 vault), and the hall then stays quiet for `VolcanoGarrisonQuietSeconds`
  (in memory only, so a reload re-arms it). Nothing spawns at random anywhere in the complex: not on the stairs, in the
  waystone court, the antechamber or the arena. The whole complex is theirs alone: `MobSpawner.TryFindCaveSpawn` refuses
  a floor anywhere in it (`InComplex`: `VolcanoShaft.InShaft` or `InArena`), so cave slimes, goblins and the cave kinds
  keep out. A guard keeps to the halls: `CaveMobManager` drops its target and its wander goal when that lies below the
  vault's floor in the deep box (`VolcanoShaftSpawns.OffLimits`: the stairwell down, the antechamber, the gate, the whole
  boss chamber), so none follows a player there, also mid-chase (`GuardFollows`; one that already stands below is free).
  A boss's own calls spawn directly and are not this rule's. Raising runs on the authoritative side only; a
  client mirrors the guards as entities (`NetworkEntitySyncTests`).
- **Plumbing** as for the cave mobs: `World` hands both types to `CaveMobManager`, the `spawn` op takes `cinder_knight` and
  `ashcaller`, `MobPasses` builds their rigs, the `EntityList` kinds `CinderKnight` and `Ashcaller` (protocol 71) with the tier
  in the item byte and `ClientMirror`'s reconcile, saves by kind name with the tier, DevStudio's ENTITIES tab (tier 0).
  Tests: `VolcanoDungeonMobTests`, `VolcanoGarrisonsTests`.
  `visual-examples/volcano-shaft.json` films the guards in their halls.
- **The Magma Elemental** (`magma_elemental.json`, hp 4300, `fireProof`, `weakTo` frostburn: its ticks bite double and go
  through the crust, a frost spell's own hit is doubled too, `FormWorld.WeaknessFactor`, and a weapon that
  leaves frostburn strikes him `MobConfig.FrostBlowFactor` as hard, `Combat.VersusFrost`; see "The rimesteel tools" in
  `recipes-and-metalworks.md` for the balance; never scaled:
  `CaveMobManager` builds it at tier 0) is the dungeon's boss, a `CaveMob` that lives in the chamber's lava and never
  walks. Its tuning is `Config/MagmaElementalConfig`. Three classes share the job:
  - **The body** (`MagmaElemental`, the same on both sides): its seventeen clips are all counted with the attacks
    (`MagmaMove`, the melt variant 0, so a fresh count is down and the count alone says whether it is: `IsSubmerged`,
    its height, its `under` gait); its state (`Phase` 1..3, `Spent`, `Shielded`, `Dormant`) packs into the wire's item
    field (`PackNet`/`MirrorNet`); it holds the live ground marks of its attacks (`Marks`, `MagmaMark`: a kind, an
    outline and a clock) and reports each one that struck (`TryTakeStruck`) and each clip moment (`TryTakeCue`:
    `surface`, `roar`, `melt`, `sink`) for the show. Its **death** is its `death` clip alone (4 s, `ShapeEffect` drops
    the shared topple and shrink while it dies): it melts as a slime does, slower and in parts (the jaw falls and the
    head lolls, the arms hang, stretch and run down, head and shoulders sag into the torso, the body slumps flat and
    wide down onto the lava, the mound sinks and draws in to nothing; nothing is left on the lake). `Locomote` keeps its feet on the lava's surface and, down, glides it to
    `Destination` at `TravelSpeed`. Damage: none while down, asleep or shielded; `CrustDamageShare` of a blow through
    its crust, all of it while spent; and never past the phase's threshold (`Phase2Share`, `Phase3Share`): there its
    health stops, it is shielded at once and `PhaseDue` asks for the transition. `BodyTint` (the new `Mob.BodyTint`,
    read by `MobPasses.StatusTintOf`) shows it: a glow that grows with a wind-up, a pulse while shielded, a dark crust
    while spent. It is a boss (bar within `BossBarRangeBlocks`) only while awake.
  - **The arena** (`MagmaArena`): the one place that reads the chamber (`VolcanoArena.OpeningCell`, `RisingSpots`,
    `GroundHeight`, `FootingDistance`, `PieceAt`, `PieceCells`, `VolcanoLayout.Forward`): a round lava lake with a deck
    hanging `VolcanoArenaDeckRise` over it (the well in its middle, the core ring, the outer ring's eighths, four walks
    on the cardinals out to the gallery, each a span with a breakable wing either side), a shore at the lava's level
    and a gallery at the deck's. It answers the center and the lava's and deck's heights, the walks' bearing (walk 0
    is the entrance's), the stations it rises at (the well and the lake's eight bays), which walk or which sector of
    the deck's round part a point is on, the breakable piece over a point, the ground height there and where a
    boulder leaves the wall. Outside any volcano (a scenario's or DevStudio's spawn) it is the same plan laid flat
    round the body (`Flat`). The body stands on its foot `StandRise` (the deck's rise) over the lava its feet are in
    (`MagmaElemental.PoseParts`), so its arms work at the deck's level. In a bay it stands in the corner between a walk
    and the outer ring (`VolcanoArenaBayAlong`/`Across`), near enough that a sword reaches it from the edge of either
    and its arms reach some way in over both; its trunk is clear of the deck and the chains, its hands do rest on the
    deck. The deck's **ribs** (`Ribs`, see `biomes.md`: single half slabs jutting out over the lava) are the closest
    place to hit it from and the easiest to be thrown off. A rib is footing at its own height, half a block under the
    deck, and part of the breakable piece it grows from.
  - **The fight** (`MagmaFight`, authoritative only, built on the body's first frame and ticked by
    `CaveMobManager.RunFight` against every target): a loop with a beat. It sleeps in the opening until a fighter comes
    within `WakeRadius`, makes its **entrance** (shielded), then: rise at a station, play a **phrase**
    (`MagmaPhrases`: a phase's first phrase first, then a random other one, never the one just played; each ends on its
    one heavy attack), **slump** spent for `SpentSeconds`, **dive** under a ring that marks where it will rise
    (dark ember red, clear over the glowing lava; the lava itself shows the body gliding there) to the station nearest the next phrase's fighter. Each attack
    squares up to its target, starts its clip and lays its marks; a mark strikes whoever stands in it when its clock
    runs out, the clock being the clip's `impact` time, so the blow lands when it looks like it lands. The attacks and
    their answers: **slam** (one fist, a disc: step out), **crush** (both fists after a feint, phase 2 on: wait it
    out), **sweep** (a wide low arc: jump or back off), **smash** (both fists, then a **boulder** on every fighter's
    spot and spare ones near them, each under its own disc: keep moving), **surge** (lava running down the walk with
    the most fighters, gallery to the deck's rim in segments, from phase 2 the opposite walk too: jump it, or leave the
    walk for the ring or the gallery), **erupt** (the eight sectors of the deck's round part, core and outer ring,
    bursting in order from the focus' own, the way round alternating: walk ahead of it or step out onto a walk;
    `MagmaGroundAttacks` lays both, on disjoint ground; a rib gets its own mark with its piece's attack, a wing's a
    short surge from its tip that throws back onto the walk, a ring eighth's a wedge that bursts with its sector), **spit** (three bombs lobbed at the far fighters in turn) and phase 3's **cataclysm** (the
    eruption and the surge together, on disjoint ground). **Standing off is no shelter** (the ranged set,
    `MagmaRanged`, aimed at the fighters farthest off, in every phase's book): the **lance** (a jet along a strip from
    the body to the wall, as tall as the chamber, three in a fan in phase 3: step aside), the **barrage** (five bombs
    in a row along the line to the target, from short of it to past it: step aside, not back) and the **geysers**
    (three to five bursts, a disc under each of the three farthest fighters where they stand at that moment: keep
    moving). A bomb or a geyser aimed at a fighter lands at that fighter's own height (`MagmaRanged.GroundUnder`), so
    a ledge or a tower of placed blocks is no cover, and none of the three asks for a line of sight. The close blows'
    and the lance's marks lie at the ground height of the fighter they are aimed at (`MagmaFight.AimedGround`), so from
    a bay they show on the deck and not on the lava under it. A close attack
    with nobody in the arms' reach is played as its stand-in (`MagmaPhrases.AtRange`: slam to lance, sweep to barrage,
    crush to geysers), and after `FarPatienceSeconds` with nobody in reach geysers come before the phrase goes on.
    **No free kill from outside**: a blow struck from outside the arena's volume (`MagmaArena.InFight`: the gate's
    tunnel, the shaft over the chamber's roof) deals nothing (`MagmaElemental.ScaleDamage`), since nothing of its reaches
    there; inside, every spot is in reach of the ranged set. Leaving the arena to breathe is still possible, at the
    price of the reset below. Fairness rules, each tested: no attack is launched while another's
    marks are live, no mark strikes sooner than `MinAnnounceSeconds` after it is laid (wind-ups stretch by
    `WindupFactor` in the early phases), and the fighters share it (the focus moves on every phrase, the arms take
    those in reach in turn, bombs go round the far ones). A threshold reached calls everything off and plays the
    **enrage** roar, untouchable, into the next phase. With no living fighter in the arena for `ResetSeconds` it heals,
    melts and sleeps again (it never distance-despawns: `StaysForever`). It bills nothing itself: each frame leaves
    `Blows` and the boulders and bombs to fly (`Falls`, flown by `Simulation/Caves/VolcanoRockfall` as
    `volcanic_boulder`/`ember_shard` projectiles in `CaveMobManager.Boulders`, which only show the fall: the mark
    decides where and when it lands). Its loot falls on the ring (`LootPointOf`).
  - **Breaking platforms**: its heavy blows break the deck. `MagmaBreaks` (in the fight, GL-free) holds the rules per
    breakable piece (`MagmaBreakStage` Whole, Cracked, Glowing, Gone; the 16 pieces are the outer ring's eighths and
    the walks' wings, never the core or the spans, so everything stays connected): a smash's fists and each of its
    boulders crack the piece they land on and a surge the wings of its walk (`MagmaFight.Crack`), the cracks show for
    `BreakCrackSeconds` (glowing for the last `BreakGlowSeconds`) before the piece falls, and at most
    `BreakCap[phase - 1]` pieces are cracked or gone at once. `Simulation/Caves/VolcanoDeck` (authoritative, ticked by
    `MobDirector` after the summoning) writes the cells through `RandomTickCells.Replace`, the full edit path (saved,
    journaled to clients, remeshed, fluid, gravity and support hooks): a cracked piece's cells become
    `cracking_basalt`, then `breaking_basalt` (emissive, lit), then air, and its ribs' cells the same as half blocks
    (`cracking_basalt_slab`, `breaking_basalt_slab`), so nobody on one is lifted; the arena's blocks drop nothing
    (`"loot": "none"`), a block a player put in a piece's cell (the player-placed mark, or any other id) drops as its
    item. It keeps no record: with no awake boss in a chamber somebody stands in, every missing or cracked cell is
    written back as generated (`VolcanoStamp.OriginalAt`), `DeckMendCells` every `DeckMendSeconds` so it is seen to
    grow, never over another block and never into a cell a body is in, and a rib only once the block it hangs on is
    back; an unloaded cell waits for a later pass. So a chamber saved before the ribs were there grows them the first
    time somebody stands in it with no fight on; until then the fight takes its deck for a whole one. A
    fight that begins (again, or from a save) surveys the deck as the world holds it (`MagmaBreaks.Adopt`: a piece
    mostly missing is gone and counts under the cap; a crack frozen by a save is closed).
  - **The wire** (protocol 150): the attack count plays every clip on a mirror, the item field is the state, and each
    live mark follows the boss as a `NetEntityKind.MagmaMark` entry sharing its id (`NetMagmaMark`); a mirror holds
    exactly the listed marks, runs their clocks between snapshots and takes one that vanished with its clock all but
    out as struck. A client joining mid-fight gets all of it from its first snapshot.
  - **The show** (`Particles/Collapse/VolcanoBossEffects`, from `AmbientEffects.UpdateBossEffects`, never on a server):
    a burst, a jolt by distance (`JuiceConfig.Magma*Shake`) and a `magma_*` sound per struck mark and per cue (the wind-ups `magma_heave` for a blow and `magma_charge` for whatever
    it drives out of the lake, each bomb's launch and the slump are the entity file's `voice`), sparks
    over it while it glides, chips where a boulder ends. Its **lava** is real lava, stirred (`VolcanoBossEffects.Stir`
    into `Particles/LavaStirs`, see "Lava stirs" in `rendering.md`) from the body's mirrored position, move, wind-up
    and marks, so no wire data: a mound with the texture dragged along and a wake that widens and settles while it
    glides, a slow turning over it while it sleeps, a swelling hot spot under the filling ring, a bulge and a slow
    ring where it breaks the surface, a turning round its waist that quickens with a wind-up, the surface sagging
    under a ring that closes in where it dives, and, as it dies, a swell under the melting body that widens and calms,
    with a ring rolling out, a few thick gouts at each `melt` event and heavy drops between them
    (`JuiceConfig.MagmaStir*`, `MagmaMelt*`). Marks are drawn by `WorldRenderer` through
    `Particles/Telegraphs/MagmaGroundMarks`. They share the King's animated borders and advancing fill
    (see `tower-and-bosses.md`) and retain the dark ember tint for surfacing over lava.
  Its model and clips are described under "Modeled" in `entities.md`; its boss table `loot/magma_elemental.json` drops
  two epic-or-better magmasteel pieces, ingots and volcanic keys.
- **The summoning** (`Simulation/Caves/VolcanoBoss`, built by `MobDirector` only where the world is authoritative, ticked
  right after the cave mobs) keeps no state of its own: the boss is summoned by its item, the `ember_heart` (a rare find
  in the dungeon's volcanic chests, guaranteed in one per volcano; see "Charred" under "Biomes"). A heart drop lying in
  an arena's lava opening (`VolcanoArena.InOpening`: thrown in with Q, or dropped there) is taken and one elemental is
  spawned asleep in the opening, unless one already lives in that chamber (a summoned one or a save's restored one: it is
  saved like any cave mob, position and health, and wakes in the phase its health says), when the heart is left lying;
  after a kill another heart summons it again. The boss spawns directly, so the platform's no-spawn rule is the
  spawner's alone. Plumbing as for the dungeon kinds (the `EntityList` kind `MagmaElemental`, the `spawn` op name
  `magma_elemental`, DevStudio, which drives it through the mirror path so every clip shows with its wind-up stretch
  and the `under` and `spent` loops as stances). Tests: `MagmaFightTests` and `VolcanoDeckTests` (the deck's cells in the real chamber: crack, glow, fall, the ribs with their piece,
  the cap, drops, the journal and the save flag, regrowth round a player's block and a body, a fight on a broken deck,
  an unloaded chunk), `VolcanoBossTests` (summoning, and the fight in the real chamber),
  `NetworkEntitySyncTests` and a `GameServerTests` loopback case (the mirror). `visual-examples/volcano-boss-fight.json`
  (`VOXEL_TIME=294`) films the whole fight twice a second (phase 1 from over the outer ring, phase 2 from the gallery, phase 3 and the
  deck growing back from high over the lake), `volcano-boss-lava.json` its lava from the core ring's edge and from above,
  and `volcano-ribs.json` the ribs, one walked out onto, and the boss in the bay beside them.
- Known gaps: the numbers are first guesses; a falling piece
  has no burst or sound of its own (the cells just go); blocks a player stacked on top of a piece are left hanging.

### Spiders

The crawlers (`src/Entities/Crawlers/`) are the mobs that walk on every surface on solved legs: the spiders here and the
scorpion (see "Scorpion" below). What they share is the abstract `CrawlerMob` (a `CaveMob`, so the depth tier scales the
pool and the blows; shared numbers in `CrawlerConfig`): the clinging, the legs, the drawn body, the knock off a wall and
the wire stance, everything in this section that is not the bite or the spawning. A kind adds its body size, speed,
attacks and death roll.
The giant spider (`spider.json`, hp 24, loot spider silk) and the broodmother (`spider_broodmother.json`, hp 220, loot
silk, bones, always her `broodmother_fang` (the brood dagger) and one or two `royal_silk` (the webshot bow), a
miniboss) are one class, `Spider` (numbers in `SpiderConfig`), told apart by its `SpiderKind`; the third kind is the
**spiderling** (`spiderling.json`, hp 7, loot a silk now and then), what an egg sac hatches: the giant spider's own
model at the entity file's `scale` 0.5 (so it is drawn and collides at half the size; `CrawlerMob` sizes its
`CrawlDrive` by that scale, or the small body would never find the floor it stands on), quicker than a grown spider
(`SpiderlingCrawlSpeed`), biting often for little with a weak venom, and too young to shoot a web (`Tuning.Webs`).
It never spawns in the open. Crawler models embed their skins. Keep the tapered leg segments on their existing
animated pivots. The giant spider has red eyes and the broodmother has green eyes and red abdominal markings.
- **Clinging** (`SurfaceCrawler`, GL-free): the body is a cube (`SpiderBodySize` 0.64, the broodmother 1.5), so it
  collides the same on a floor, a wall and a ceiling, and every move is a `BoxSweep`. It holds one face of the grid at a
  time (`Normal`) and follows the part of its goal direction that lies in that face; a goal straight through or away
  from the face (under `MinTangentShare`) keeps the heading it has, which is what carries it up a wall toward a target
  beyond it. Walking into a wall that carries `ClimbShare` of its heading it **climbs** it (the new heading is the old
  normal); walking off an edge it **wraps** onto the face it left (`TryWrap`: the body is tried `EdgeDropBlocks` past the
  edge and the face behind it there is taken, heading on along the old down), keeps that heading for `CommitSeconds` and
  may hang unsupported for `WrapGraceSeconds` while it rounds the corner. With nothing to hold it **falls** (gravity,
  buoyancy and paddling in water, `BodyMotion`), lands on a floor or grabs the first wall it is carried into (out of
  water it climbs up). A floor under water is let go of, so it floats rather than walking a lake bed.
- **The mob**: `CrawlerMob.Locomote` replaces the realm walk through a `CrawlDrive` (the crawl, the leap and the path
  below, shared with the giant centipede, whose head it drives; see `entities.md`): it aims the crawl at the chased
  target's chest (or the wander point), lets go of a ceiling once the target stands under it within `CeilingDropRadiusBlocks`, and lets go of a wall
  or ceiling when dying. `Mob.Facing` is the heading's angle on the held face (`CrawlFrame`: on a floor the usual yaw).
  In `BiteReach` of the chest (from any side) and off its cooldown it plays `bite`; at the clip's `impact` the manager
  bills every non-immune target still in reach `BiteDamage` (tier-scaled) with a shove and the `venom` status effect
  (`VenomScale`). Out of bite reach, holding a surface, with the chest `WebMinRange`..`WebMaxRange` from `ShotOrigin` in
  a clear line and off its own cooldown (`WebFirstDelaySeconds` after it appears, then `WebCooldownSeconds` jittered),
  it shoots a **web** (attack variant 1, replayed on the `bite` clip until it has one of its own): at the `impact` the
  manager launches a `MobMissiles` missile drawn as `spider_silk` (`CrawlerMob.ReleaseShot`, aimed through an
  `AimTracker` locked at the clip's start, `WebSpeed`), which stings for `WebMinDamage`..`WebMaxDamage` (a random roll,
  not tier-scaled) and applies the `slowness` status effect (`WebSlownessScale`). A blow knocks it off a wall or ceiling (`Shove` lets go and throws it); on a floor it slides like
  any walker, and only there does a player walking into it shove it. It never takes fall damage (`SafeFallBlocks`
  infinite).
- **Keeping out of harm**: a crawl whose next cell (or the block under it) would hurt it (`CrawlOrder.Harm`) stops and plans
  the path below at once, out of the searches all mobs share; the path takes no foothold in harm or on a burning block, and
  a leap does not land in any.
- **Getting unstuck** (`CrawlerNavigator`, `CrawlerPathfinder`, both GL-free): the straight crawl hovers level with a
  target off the face it holds (a crawler on a wall beside a player across the room keeps turning back past the
  player's height) or presses into a dead end. The navigator watches the chase: no `StallProgressBlocks` closer to the
  chest in `StallSeconds` is a stall. A stalled crawler first **leaps** (`CrawlDrive.TryLeap`): off
  `LeapCooldownSeconds`, holding a surface, the target's feet `LeapMinBlocks`..`LeapMaxBlocks` off in a clear line, on
  the arc `SurfaceCrawler.LeapVelocity` solves (the horizontal distance at `LeapHorizontalSpeed`, in the air long
  enough to come down onto the spot, `LeapMinSeconds`..`LeapMaxSeconds`), launched away from the held face and no
  faster than `LeapMaxSpeed`; it then flies as a falling crawler, landing on a floor or grabbing the wall it hits. Else
  it **plans a path**: A* over `CrawlerFoothold`s (an open cell against one solid neighbor's face; a body wider than a
  cell also needs the cell in front) whose moves are the crawler's own (along the face, the climb onto a wall in the
  same cell, the wrap round an edge, and from a wall or a ceiling a fall of up to `PathMaxDropBlocks` onto the floor
  below), at most `PathMaxNodes` expanded and one plan every `PathRetrySeconds`, ending within the kind's melee reach
  of the chest or at the foothold nearest it (refused without a block's gain). The navigator hands out the next
  foothold as the crawl's aim (into the new face for a turn in the same cell; a fall step lets go), skipping ahead to
  wherever the crawler is found, and gives the path up when it reaches no further foothold for `PathStallSeconds` or
  the target moves `PathRetargetBlocks` from where it was planned to.
- **Legs** (`CrawlerRig`, `CrawlerLegs`, `LegIk`, `CrawlerPose`): the model contract is four legs a side, `LegR1..4` on
  +X and `LegL1..4` on -X, each a **top-level** group whose cubes run straight out along X from its origin (the hip),
  with a child `...Lower` whose origin (the knee) sits straight out from the hip (`Spider.ValidateContent` checks it at
  startup through `CrawlerMob.RequireCrawler`, with `Body`, `Head`, `Abdomen`, idle, walk and `bite` with `impact`). The legs rest flat because the loader
  has no rest rotations. Each foot stays planted where it took hold while the body moves over it and steps once its
  rest point (fanned by `LegAzimuthDegrees`, `LegStanceShare` of the leg out) is `LegStepShare` of the leg away, to a
  **hold probed in the world** (`FindHold`: a wall between hip and rest point, else the ground under the rest point,
  else the side of the ledge the body stands on, else it hangs), unless that hold is the one it already has; the two
  alternating groups of four take turns. `LegIk.Solve` (analytic two-bone, knee toward the model's up) turns the holds
  into bone rotations, and `CrawlerPose` hands a leg bone back to the clip by the action's weight when the running
  action keys it (the raised front legs of `bite`, every curled leg of `death`). The drawn body eases toward the held
  face leaned into the plane of the planted feet (`FeetNormalWeight`), so it tilts over steps and corners.
- **Shared hooks it added**: `RiggedMob.PoseParts` (virtual; the entity and shadow passes ask the mob through
  `PoseFor`), a virtual `RiggedMob.BodyEffect` (a crawler pops in and has no lean; a spider rolls onto its back to die, `DeathRollRadians`),
  `Mob.AnimateCosmetics` (called for every mob by `AmbientEffects.UpdateSplashes`, so never on a server: the spider
  turns its drawn body and walks its legs there) and `EntityAnimator.ActionKeys`.
- **Spawning** (`CaveMobManager`): with spiders registered the cave ring search accepts every cave biome and
  `CaveSpawnRules.KindFor` rolls the kind: `SpiderConfig.CaveSpawnChance` of the floors in a cave with no kind of its own
  (plain and the echoes; the rest stay empty) and `BiomeCaveSpawnChance` where a kind lives, in packs of up to
  `CavePackMaxSize`. On the surface they are rare: at night only, every `SurfaceSpawnIntervalSeconds` one try with
  `SurfaceSpawnChance` on the dry surface ring of a target that is not underground. Inside a spider den
  (`SpiderDenSites.TryFindAt`, which an authoritative world hands the manager as `CaveMobManager.InDen`) a spawn floor
  rolls a spider at `SpiderDenConfig.DenSpiderSpawnChance` whatever the cave, the rest rolling as anywhere else
  (`KindFor`'s `inDen`), and the den's spawn boost (see "Spawn boosts" in `entities.md`) adds spiders of its own on
  the den's floor round a player inside, every `SpawnBoostConfig.SpiderIntervalSeconds` up to its headroom, past the
  local crowd cap (`CaveMobManager.UpdateBoosts`). **The broodmother spawns only in her den** (`SpiderDenManager`, see "Spider dens" in
  `layers-and-structures.md`): each den raises its own by its heart for a player standing in it, past the miniboss
  rules, and after her death only once `BroodmotherRespawnSeconds` have passed; the `spawn` op and DevStudio raise her
  anywhere.
- **Plumbing**: the cave mobs' own (saves by kind name with the tier, the `spawn` op names `spider` and
  `spider_broodmother`, `spiderling`, `MobPasses`' rig list), plus `NetEntityKind.Spider` 64 and `SpiderBroodmother` 65 (protocol
  39) and `Spiderling` 67 (protocol 109; since protocol 48 the attack count names bite and web shot by its remainder of 2): the item field packs the
  held face above the tier byte (`CrawlerMob.PackStance`, 0 = airborne) and the yaw is
  the heading's angle on that face, which `ClientMirror` hands to `CrawlerMob.MirrorSurface`; a crawler that lets go
  (`SurfaceCrawler.Detach`) lays its heading flat (a climb up a wall turns to face that wall), so a falling one's yaw
  alone names its heading on a mirror too. DevStudio's ENTITIES tab
  shows both with the legs walking on the spot (no world: the ground slides back under the body). Tests: `SpiderTests`.
  `visual-examples/spiders.json` (`VOXEL_TIME=147`) films a surface chase, a climb up a pillar and both kinds in a cave;
  `visual-examples/spiderlings.json` an egg sac's brood hatching and a spiderling beside a grown spider.
- Known gaps: the web shot replays the `bite` clip and is drawn as a spider silk sprite (no clip or sprite of its own
  yet); webs, like every mob missile, are not sent to clients; the pathfinder's room check for the broodmother's
  1.5-block body is only the cell in front of the face, so she may plan through a gap she cannot pass; the healthbar sits above the body
  in world up, so under a ceiling it is inside the rock; the legs do not
  avoid each other; the numbers are first guesses. Silk strings a bow (`recipes/bow.json`) and binds a bandage with vine
  (`recipes/bandage_from_silk.json`), and a cobweb (`blocks/nests/cobweb.json`) drops it now and then.

### Scorpion

The giant scorpion (`scorpion.json`, hp 30, loot sometimes a scorpion stinger, sometimes a bone) is the desert's
crawler: `Scorpion` (`ScorpionConfig`), a `CrawlerMob` like the spiders, so it clings, climbs and steps exactly as
they do (see "Spiders"). Its model adds claws (`ArmL/R` > `ClawL/R` > `PincerL/R`) and a tail chain (`Tail1..4` >
`Stinger`) under `Body` > `Abdomen`, all clip-driven; `Scorpion.ValidateContent` requires `Body`, `ClawL`, `ClawR`,
`Tail1`, `Stinger`, the leg contract and `pinch` and `sting`, each with `impact`.
- **Three attacks** over one count (`AttackVariants` 3: pinch, sting and spit by its remainder, the spit on the
  sting's clip, so a mirror replays the right clip; protocol 48): in
  `AttackReach` of the target's chest it **stings** when the sting is off its `StingCooldownSeconds` (`StingDamage`,
  tier-scaled, and `venom` for `StingVenomScale`), else **pinches** when the pinch is off its own (`PinchDamage` and a
  hard shove, no venom). Each lands at its clip's `impact` (`TryTakeStrike` reports which) on every non-immune target
  still in reach. Out of reach, holding a surface, with the chest `SpitMinRange`..`SpitMaxRange` off in a clear line
  and off its own cooldown (`SpitFirstDelaySeconds`, then `SpitCooldownSeconds` jittered) it **spits** venom: at the
  `impact` (`TryTakeStrike` reports a `ScorpionStrike`) the manager launches a missile drawn as `scorpion_stinger`
  (`SpitSpeed`, aimed like the spider's web) carrying `SpitDamage` (tier-scaled) that applies `venom`
  (`SpitVenomScale`). It gets unstuck like the spiders (see "Spiders"). A fresh scorpion's first blow is therefore the sting. It dies upright (no roll): the body drops,
  the legs curl and the tail falls forward.
- **Spawning** (`CaveMobManager`, `CaveSpawnRules`): in the desert's echo caves the first `CaveSpawnChance` of the kind
  roll is a scorpion's (`KindFor`; the rest of the roll is judged as in any plain cave, so spiders still turn up), in
  packs of up to `CavePackMaxSize`. On the surface one try runs every `SurfaceSpawnIntervalSeconds` around a target not
  underground, always at night and with `DaySpawnChance` by day (`ScorpionSurfaces`), and is kept only on a desert
  column (`ScorpionSurfaceBiome`), at tier 0.
- **Plumbing**: as the spiders', plus `NetEntityKind.Scorpion` 66 (protocol 40) and the `spawn` op name `scorpion`. `visual-examples/scorpions.json` (`VOXEL_TIME=147`) films one on the deep desert.
- Known gaps: the spit replays the `sting` clip and is drawn as a stinger sprite (no venom-glob clip or sprite yet);
  the tail and claws do not collide (the tail passes through a low ceiling); the stinger goes into the `barbed_whip`, `stinger_brooch` and `antivenom_locket`;
  the numbers are first guesses.

### Desert pyramid mobs

The desert pyramid's undead (`Entities/PyramidMobs/`, tuning `Config/PyramidMobConfig`, pyramid in "Desert pyramids" in
`layers-and-structures.md`); numbers follow the zone 3 ladder, right after the battle tower, against plain full bronze and a bronze sword
(130 health, 22 armor off every blow, about 20 a blow and 22 a second while hitting). A mummy of the pyramid lands about 8-10
blows before that player falls and takes 4-6 of theirs; the pharaoh is a fight of 2 to 3 minutes for one who dodges and
strikes in the openings (his pool stands between the Skeleton King's and the sandworm's). Both are
`IsUndead`, weak to fire (entity files' `weakTo: ["burning"]`) and run as cave mobs (`CaveMobManager.SpawnMummy` /
`SpawnPharaoh`, net kinds `Mummy` 81 and `Pharaoh` 82).

- **Mummy** (`Mummy`, a `MeleeBrute`): slow and tough; swings in reach (`melee`) and lunges at a target a few blocks off
  (`lunge`: a leap at its `leap` event, the blow at `impact`). Its `MummyEntrance` picks the opening clip: `rise` from a
  sarcophagus (woken by a body within `PyramidConfig.SarcophagusWakeBlocks`, a sand trap or the pharaoh's crook; each
  sarcophagus once, `PyramidRecord.Risen`, saved) or `spawn` out of the sand on the desert surface. One that rose inside a
  pyramid (`GuardsPyramid`, set again when a save restores it in one) hits harder (`PyramidMummyMeleeDamage`,
  `PyramidMummyLungeDamage`) than one out on the sand, where players still wear leather.
  The surface turn (`CaveSurfaceSpawns.TryDesertTurn`, `PyramidMobRules.Surfaces`) runs at the scorpions' interval: by night
  with `NightSpawnChance`, the scorpions' daytime chance times `NightCrowdFactor` (what the night's other mobs cost it under
  the shared caps), so as many mummies turn up on a desert night as scorpions on a desert day, and by day with the small `DaySpawnChance`. Its ring starts nearer than the scorpions', as a mummy raised
  past its notice radius is too slow to reach anyone. By day a mummy outside every pyramid sinks away
  (`PyramidMobRules.Sinks`, `BeginSink`, without loot): one from the night at dawn, one that rose by day (or was summoned)
  after its leave (`Mummy.DayLeave`, `DayRiserStaySeconds`, saved as `DayLeave` in `entities.json`). Only the authoritative
  side judges it; a client mirrors the sinking bit. Drops `mummy_wrap` and, outside a pyramid, rarely a `pyramid_map`
  (`loot/mummy.json`).
- **Pharaoh** (`Pharaoh`, a miniboss, boss bar within `PharaohBossBarRangeBlocks` once risen): raised on its throne by
  `PyramidManager` and seated (`throne_idle`, on the spot: `RealmMob.Wanders` is off while it sits or is held), its eyes dark
  (`SkinGlows`), until the fight for its chamber begins (see "The fight for the burial chamber" in
  `layers-and-structures.md`): its eyes light (`Stir`), and it `stand`s with its pool scaled by the players in the chamber
  (`PharaohHealthPerExtraPlayer`, up to `PharaohMaxScaledPlayers`). A blow on the seated one only provokes it (`Provoked`,
  which starts the fight) and costs it nothing. While its rise is watched it is held (`IsHeld`: no move, no turn, no damage).
  Its death conquers the pyramid. It is not saved: set aside when its fight is lost, or after `PharaohAbandonSeconds` with
  nobody near, it is raised fresh on the next visit. Drops `pharaohs_mask` (worn as its own headdress, see "Worn armor" in
  `player-systems.md`), mummy wraps and gold, and about one time in three the Bow of the Eighth Plague
  (`plague_bow`, see "Called swarms" in `player-systems.md`; `loot/pharaoh.json`); the khopesh and the retort wait in the treasury it unseals.
- **The pharaoh's fight** (tuning `Config/PharaohMovesConfig`; authoritative side only, `Pharaoh.Fight`): `PharaohCombat`
  keeps a `FighterTrack` per living player in the hall (`PharaohArena`, from `BurialChamber.Arena`) and picks the next move,
  `PharaohMoves` plays one as beats timed by its clip's own events (`Pharaoh.EventSeconds`), `PharaohStrikes` bills what lies
  on the floor and `PharaohWard` answers shooting. `CaveMobManager.RunPharaoh` lands the blows, flies the orbs
  (`PharaohCurses`) and wakes the guards. The moves (`PharaohMove`, a clip each, replayed by a mirror from the attack count):
  - in reach: two cuts, then by turns a cleave down a long strip (`combo`) or a spin all round (`combo_spin`);
  - answers to somebody far off: `sand_step` (he falls to sand, runs over the floor and forms beside them with a cut), `pull`
    (the spectral crook down a strip to the wall drags whoever it catches to his feet, then nothing but an orb already in the air can strike
    them for `PullMercySeconds`), `throw` (the khopesh out and back round a bow, gone from his hand meanwhile), `curse` (a fan
    of cursed orbs, or by turns one slow orb that turns after its prey) and `scarabs` (a swarm out of a side wall that runs
    after its prey, slower than a walk; a block that warms burns it, a jump clears it);
  - great works, on a clock and one at a time: `summon` first (the chamber's sleeping sarcophagi, or at once another work
    with none left, `PharaohCombat.GuardsCalled`), then in shuffled rounds `obelisks` (three break out of the floor and
    join with sunbeams), `scarabs` and `storm` (driving sand everywhere but in an eye that wanders to him and back);
  - past half health the mask cracks (`phase`, the `MaskShard` group hidden from then on; a blow then plays `pharaoh_hit_bare`, without the gold of `pharaoh_hit`) and at once the `judgment` of the
    sun: a disc under the ceiling flares three times over the whole hall, and only the shade behind an obelisk saves. From
    then on it also comes in the rounds, obelisks fire turning rays, two swarms run, the fan has five orbs, and a combo may
    run straight into a sand step (`RageFollowChance`);
  - a `stagger` after a blow of `PharaohStaggerHit` or more, at most every `PharaohStaggerCooldownSeconds` and never out of the
    sand step, the throw, the judgment or the mask's break; it lifts the marks the move had not struck with yet.
  Obelisks stop orbs, beams and the sun but not a body: they, the scarabs, the disc, the hook and the thrown khopesh are
  parts of his rig posed from the marks (`PharaohProps`), so no block of the hall is ever written. An obelisk's signs are cut
  dull into its granite and once more as light, a group a row: `PharaohProps.LitRows` lights them from the foot up while its
  beam or a flare of the sun is on its way and darkens them from the top at its end.
- **Marks** (`PharaohMark`, held in a `MarkLedger`, see `Entities/BossMarks`): every blow but an orb's is one, a lead in which
  it warns (never under `LeastLead`) and then a run or a single strike; `PharaohGround` says what each covers and draws them
  (`PharaohGroundMarks`). At most one blow, the hardest, lands on a fighter a frame, and one kind spares them a moment after.
  A mark lies at the height its prey last stood on.
- **Standing off is no shelter**: whoever stays out of his reach (by distance or height) longer than his patience
  (`FighterTrack.Neglect`, `Patience`) gets a move meant for them, whoever else he is fighting, and the wait shrinks each time
  until they have fought close for a while. Only the curse needs to see its prey. Much damage from past `WardFarBlocks`
  within a few seconds raises the sand ward (`ward`, `Warded`): it swallows far shots and sends them back as curses, never
  stops a blow from close by, falls when a fighter comes near or after `WardSeconds`, and then stays down for a while. Nothing
  from outside the hall hurts him (`ScaleDamage`), and nothing at all while he is sand.
- The show (`Particles/Collapse/PharaohEffects`) reads the body alone: its cues (`PharaohCue`, taken from the clips'
  events), struck marks and live marks; its beams of light are drawn with the spell beams (`AmbientEffects.BossBeams`).
- Tests: `PharaohTests`, `PharaohRulesTests` (in `Support/PharaohHall`), `NetPharaohMarkTests`,
  `NetworkEntitySyncTests.A_mummy_mirrors_...`, `PharaohFightServerTests`; films `visual-examples/pyramid-fight.json`, `pharaoh-moves.json`
  (every calm move, ordered by the `pharaoh` scenario op) and `pharaoh-rage.json` (`VOXEL_TIME=147`).

### Lost Garden mobs

The five mobs of the Lost Garden's rooms (`Entities/GardenMobs/`, tuning `Config/GardenMobConfig`), made for zone 8 (the
magmasteel kit): the statue and the boar are worth a cloud golem each, the fragile three are weighed as the group they come
in. All are `thornProof` and extend `GardenMob` (a `RealmMob`), run by `GardenMobManager`
(`Simulation/Garden/`, `World.Populations.GardenMobs`).

**Raising a room.** Nothing spawns on its own. `TrySpawn(name, feet)` is the plain call (also the `spawn` scenario op and
`World.Director.SpawnEntity`): a statue or thornling hidden, a bloom on the first face of that cell with a block behind it (false in
open air), a random quarter turn. The overload with a `GardenMobState` says it all: `Dormant`, a bloom's `Face`, a boar's
`Harry`, a spore's `HomeHeight`, and an optional yaw. `WakeWithin(center, radius)` is a room's call. The manager has its own
cap (`MaxAlive`); its mobs are `IsBoosted`, so they never take the natural spawns' room. They are let go, without loot,
past `DespawnRadiusBlocks` of every player and never for idling. A fight's waves (`GardenFights`) and the posts in unfinished
rooms (`GardenGarrisons`, which raises them again) are who calls it in a garden; no save keeps the mobs of either.

**Hiding** (`GardenMob.Hide`, `Mob.IsConcealed`): the dormant state of the sleepers with the `sleep` clip as the disguise: no
name label, map pin or healthbar, no shove, no target. It ends (`Wake`, the `wake` clip) when a living player who is not
immune comes within the kind's `WakeRadius` with a clear line (a sneaking one gets closer), at a blow (which bites no
harder, unlike a sleeper's), or at the room's call.

- **Woken statue** (`WokenStatue`, model `garden_statue.bbmodel`, the dungeon's shared statue figure): slow, heavy, commits
  to its blows. A fist in front (`melee`, `HitKind.Heavy`) or, on its own cooldown, both on the ground (`slam`,
  `HitKind.Area`, jumped or walked out of). `arrowProof`: a plain arrow glances off and lies there
  (`ThrowAction.GlancesOff`, `ThrownProjectile.IsPlainArrow`; a webshot's arrow and thrown weapons work). `effectProof`
  over `immune` burning, poison and venom: a spell led by one of them does no damage (`Mob.ShrugsOff`); it still wakes it.
- **Thornling** (`Thornling`): sunk in the ground with its tuft showing; one a wrong note hid under a singing flower is held
  there (`GardenMob.IsHeld`: neither a player near nor its pack wakes it, a blow does) until the flowers close; the plant in its cell cut away wakes it too, and one
  that wakes calls every thornling within `ThornlingPackWakeRadius`. Claws (`melee`) and small leaps (`leap`, one hit by touch
  while airborne).
- **Spitter bloom** (`SpitterBloom`, `GardenFace`, `GardenFaces`): rooted on a floor, wall or ceiling, dies with that block.
  The rig stands along the face's normal and only the `Head` group turns to the aim. It spits a fan of `BloomSeedCount`
  seeds in an arc, then shuts for `BloomShutSeconds` (a blow does `BloomShutDamageShare`). Up close only a weak `snap`.
- **Moss boar** (`MossBoar`, `BoarStance`): paws (the tell), fixes its line at stroke `BoarLockStroke` and charges straight past where its
  target stood; each player is run down once a charge. A wall stuns it (`BoarStunSeconds`, blows times
  `BoarStunDamageFactor`), a one-block step is jumped. `Harry` picks the farthest player with a bow or staff in hand, else
  the farthest (`PickHarried`), for an add in a boss's hall.
- **Drift spore** (`DriftSpore`, a flyer): drifts on a ring round its target, fast sideways and slow up and down, within
  `SporeHeightBandBlocks` of the height it was raised at. It fills with light (`BodyTint`) and shoots one seed, without
  gravity, at where its target stands. It drops a few `drift_seed`s, which a player throws the same way (`throwBolt` in
  `content-blocks-items.md`).

**Both sides.** The attack count replays the clips; the item field carries `GardenMob.PackNet` (hidden bit, then the kind's
pose: a bloom's face, shut petals and pitch, a boar's stance). `GardenCue`s raised from the clips and stances drive
`Particles/GardenMobEffects` (chips, shakes, sounds), so nothing cosmetic is sent. Saved with their state
(`EntitySaveData.GardenData`). Models, skins and seeds come from `tools/generate-garden-mob-models.py`.

Tests: `Entities/GardenMobs/*Tests`, `GardenMobManagerTests`, `GardenMobServerTests`; film `visual-examples/garden-mobs.json`
(`VOXEL_TIME=147`). Existing sounds stand in for their own.

### Lost Garden bosses

One of two bosses waits in the garden dungeon's last hall: the **Old Bloom** or the **Antlered One**. Tuning for both:
`Config/GardenBossConfig`; damages: `GardenBlows`. The bodies and fights are in `Entities/GardenMobs/`, the manager in
`Simulation/Garden/GardenBossManager`. Both are `thornProof` and made for the magmasteel kit.

- **The hall** is a `GardenArena`: floor middle, half widths, ceiling row and pillar boxes, plain data the dungeon hands over
  with `GardenBossManager.TryRaise(entityName, arena)`. A boss placed by hand (the `spawn` op, a test) makes its own from
  the blocks around it (`GardenArenaSurvey`: a flood fill at chest height, up to 22 blocks out).
- **The manager** raises one living boss to a hall, ticks its fight, bills the fight's blows and calls `Defeated(entityName,
  arena)` once per death. A boss sleeps (`Dormant`, no boss bar, unhurt) until a fighter is within `WakeRadius` of the
  middle or strikes it, its pool then scaled by the players in the hall (`HealthPerExtraPlayer` each). With the hall empty
  for `ResetSeconds` it heals and sleeps in the middle again. A blow from outside the hall counts for nothing. Its
  wounds alone are saved (`GardenBoss.Wounds`, a share of its health, or one a heart): `GardenHalls` raises it again, to wake
  with them, and sends it away (`LetGo`) when everybody has left.
- **Three classes share the job**, as for the Magma Elemental. `GardenBoss` is the body, the same on both sides: clips
  counted with the attacks, its state packed for the wire, its live marks. `GardenFight` (`BloomFight`, `AntlerFight`) is
  the authoritative side: who is in the hall, what each mark strikes, what the body does next. `GardenBossEffects` is the
  show, played from struck marks and clip cues (`GardenBossCue`), so a client needs no wire of its own for it.
- **Ground marks** (`GardenMark`): every blow is one, laid when it is announced, at least `MinAnnounceSeconds` ahead (the
  Old Bloom's whip `WhipMinAnnounceSeconds`), never moved. A mark strikes at its end, or does its work through its `Run` (a
  wave, a vine's arm, a charge, standing thorns).
  What comes out of the floor or off the ceiling is posed from the marks too: roots, thorns, boulders, seeds and the vines'
  links are parts of the boss's own rig (`GardenProps`, groups `Root_1`, `Root_2`...), so a boulder can only land in its disc.
- **Damage** (`GardenBlows`): armor takes its points off each blow flat, so a blow must stand well over the magmasteel set's
  58 to be felt; every blow stays between a tenth and a half of that kit's pool (one prick of standing
  thorns may be less; the Old Bloom's whip, quick and small, takes 58%, so two in a row kill). Of several marks that catch a
  fighter in one frame only the hardest lands (`GardenFight.Land`).
- **The boulder fall** (`BoulderFall`), shared: a shockwave runs out over the floor (jump it), dust trickles over marked discs
  and boulders drop on them, under the fighters first; they shatter and leave nothing. `BoulderFall.Shed` drops rocks alone.
- **The shockwave**: the ground trembles where it will start (`GroundHeave.Tremble`), and in the last `ShockwaveWarnSeconds` a
  red ring runs over the floor from the wave's middle out to its whole reach (`GardenMark.WarningRadius`), only a warning, it
  strikes nobody. The wave itself has no decal: the floor's own blocks
  rise in a ring whose crest is the mark's `WaveRadius`, the radius it strikes at (`GroundWave`, driven each frame by
  `GardenBossEffects` from the mark, so a client's is the server's). It spreads from block to block, round pillars but not
  through walls. Copies are drawn; no cell changes. A wave has its mark's sector (`Yaw`, `HalfAngle`) and starts at its
  `Inner` radius: a whole ring from the middle for a crash, a quake or a landing, the back alone for the Antlered One's kick;
  strike, tremble, warning ring, raised blocks and chips all keep to it.
- **Called mobs** (`GardenAdds`, `GardenCall`): a fight says when, which and where; `GardenBossManager.SpawnAdd`, wired by
  `MobDirector` to `GardenMobManager.Summon`, brings them in past the rooms' own cap. The boss keeps count of exactly the
  mobs it called. One that has been outside the hall for `AddStraySeconds`, or lived `AddLifeSeconds`, withers without loot,
  so none can hold a fight up; all of them do when the boss dies or sleeps. They are not saved.
- **Old Bloom** (`old_bloom.json`, hp 3600): rooted in the middle, never turns. Its health is three hearts of a third each,
  a third of a turn apart; the boss bar has one bar for each living heart ("The boss bar" in `tower-and-bosses.md`). Covered, nothing hurts it: of its six covering leaves (`BloomLeaves`, `Guard_n` and `Sepal_n`) the
  one the blow fell on sways, with its own dull sound (`bloom_shrug`), and it does not bleed (`Mob.Bleeds`). A turn is every
  attack its phase knows, the quake last, then its
  petals peel slowly open (`Open`) and it rests `BloomRestSeconds`; a blow then lands on the living heart that looks toward
  the striker and never spills past it. As they open, drift spores burst out to every side (`DriftSpore.Throw`) and a
  smaller number of spitter blooms come up round the stalk. **It never opens while more than a few of those live**
  (`BloomFight.AddsToOpenWith`: `OpenWithAdds`, a little more with more players): at the turn's end it plays another turn
  instead (`BloomFight.NextAttack`).
- **The barrage** (`BloomBarrage`) answers whoever wears it down from afar: while it stands covered or attacks, every
  `BarrageSeconds`, roots come up at up to `BarrageFighters` fighters more than `BarrageFar` blocks from the stalk, the first
  where one stands as it is announced, then three or four round that spot one after another (kind `RootBarrage`). It runs
  beside the ordinary attacks and holds none up, except the lines of roots, which need every root of the rig.
- **A dead heart** covers the others at once. While the Bloom cowers (`Recovering`, the `recover` loop) rocks come loose for
  `RockFallSeconds`, a wave every `RockWaveSeconds`, and it does nothing else; then the next phase starts. Thorn seeds
  join from the second phase, lines of roots from the third, and warnings, wind-ups and pauses all get shorter, no
  warning under `MinAnnounceSeconds`. **The sweep** has an arm per dead heart and one more (`BloomFight.ArmOf`), evenly
  spread, each its own mark, of `SweepLinks` links: 8.8, 12.4 and 16 blocks long. `SweepPassSeconds` is the time between
  two arms at any spot, always more than a jump; after a hit a fighter is spared `SweepSpareSeconds`. The quake's boulders
  grow in number as its health falls (`BloomFight.BouldersAt`). The boss bar shows a bar per heart (`Mob.BossBarParts`).
- **Antlered One** (`antlered_one.json`, hp 4200): a blow's share goes by the side it comes from (`ShareFrom`: front, side,
  back), for arrows and spells by where they come from. It stalks one fighter after another round the pillars and charges
  the farthest down a marked lane it never turns out of; one that ends at a pillar or a wall sticks it there for
  `StuckSeconds`, its back open, while the boulder fall runs. Close by it sweeps its antlers or stomps up a line of roots;
  **the kick** answers whoever stays behind it (`AntlerFight.WatchItsBack`): somebody, its focus or not, within
  `BehindBlocks` and the back's angle for `KickPatienceSeconds` in all makes it its next move, before any other attack and
  without waiting for marks left by the last one, but never in the middle of a move. Being out of there for less than
  `KickGraceSeconds` holds the count, longer runs it down; time stuck in the stone and the kick's own clip do not count, so
  another attack fits between two kicks, and after one it turns to a fighter who is not behind it. As the hooves land a shockwave runs `KickWaveReach` blocks out behind it over the
  kick's sector, with no boulders. One attack in `LeapEvery` is **a
  leap** at a fighter picked at random: it crouches facing them, and as it springs its landing disc (kind `Leap`) is marked
  where they stand then, with the wave and boulders that start as it lands. It leaps only where no pillar stands in the way
  and the ceiling leaves its antlers room (`LeapHeadroom`). Its place in the air is read out of the mark
  (`GardenMark.LeapPoint`), so a mirror lands where and when the server does. Under half its health it rages:
  faster, its stomp fans into three lines. All through the fight it rears and bellows for a batch of moss boars (which harry)
  and drift spores (`AntlerFight.BatchOf`), every `BatchSeconds` whether the last ones live or not, up to `BatchCap`; a due
  batch waits for room rather than being dropped. One comes with its rage.
- **Their ends** (`Config/GardenDeathConfig`, every time in seconds since the killing blow). Loot, `Defeated`, the gates and
  the boss bar all come at the killing blow; what follows is only a look, so a save or a late joiner meets no corpse. Clips
  end at 5 s and 4 s; the body stays (`DeathSeconds`) for the scene after, a function of `Mob.DeathAge` alone, so a mirror
  plays the same with nothing on the wire. The **Old Bloom** (`BloomDecay`, 10 s) withers from its tips inward, saturation
  first and then to dry straw, its three hearts flare up once more and go out one after another, and it crumbles from the top
  down, roots and fallen leaves last, into dust of its own faded colors (`RigSurface` picks points of the posed skin at the
  rim of the dissolve) on a slow swirl. The **Antlered One** (`StagDecay`, `StagAfterlife`, 10.8 s) turns to stone where it
  fell, moss closes over it from the floor up, plants open on it (`SprigBed`: the game's own grass, ferns and flowers) and
  light gathers in its antlers; its **spirit**, its own rig in flakes of light, gets up by the death clip run backward, turns
  its head to the eye that watches (each player sees it look at them), and bounds away along the way with the most room,
  coming apart, while the body falls to leaves and petals. `GardenBossDeaths` is the show. The decay itself is any mob's to
  use: "A decaying body" in `meshing-and-chunks.md`. DevStudio shows the clips and the pose, not the decay.
- **Models**: `tools/generate-garden-boss-models.py [old_bloom] [antlered_one]` over `tools/garden_boss_kit.py`; both
  deterministic, with their glow masks. Sounds: `old_bloom_*`, `bloom_*`, `antlered_*` and `root_burst`; the wind-ups (`bloom_rear` from the stalk, `bloom_stir`
  under the floor, `antlered_snort`) are the entity files' `voice`, the stag's hooves `antlered_step`, by the ground it
  covers (`GardenBossEffects.Tread`), since its fight places it and it walks no stride of its own. The leap's clip moves
  only the limbs while the fight carries the body. The stag's mask follows `Head`, its chin and beard follow
  `Jaw`, and both crowns and their lanterns belong to `AntlerR` and `AntlerL` for `StagDecay`. A rounded growth
  of glowing sap between split bark marks the vulnerable rear and stays on `Body` when the tail swings.
- **Plumbing**: `World.Populations.GardenBosses`, `World.Populations.GardenBossManager`, the `spawn` op, DevStudio's ENTITIES tab, the entity kinds
  `OldBloom`, `AntleredOne` and `GardenMark` (see "The garden bosses' fights" in `multiplayer.md`).
- Tests: `BodyDecayTests`, `BloomFightTests`, `GardenMarkTests`, `GardenBossManagerTests`, `NetGardenMarkTests`, and cases in
  `NetworkEntitySyncTests`, `GameServerTests`. `visual-examples/garden-bosses.json`
  (`VOXEL_TIME=147`) films both in halls of plain blocks, `garden-boss-moves.json` the leaf sway, the barrage, the wave's
  warning ring, the leap and the kick with its wave, `garden-boss-deaths.json` both ends.

### Dinosaurs

Three kinds of the underground jungle and their miniboss, `Entities/Dinosaurs/` on the wild animals' base (`Animal`, rows of `WildlifeSpecies`; budgets,
saves, mirrors and taming as in "Wildlife" in `entities.md`), home tier 2, tuning in `RaptorConfig`, `PterodactylConfig`,
`TriceratopsConfig` and `TRexConfig`. Which kinds are dinosaurs is data: the entity file's `"dinosaur": true` (`EntityType.IsDinosaur`). All drop
`raw_dinosaur_meat` (a campfire makes `cooked_dinosaur_meat`, a drying rack dried meat) and `hide`. Each is hit in parts:
`Animal.BodyBoxes`, a list of `BodyPart` boxes turned with the body, which the aim, the hits and the shoves read instead of the
one collision box.

`tools/generate-dinosaur-models.py` builds all four meshes and their embedded pixel skins. It reads the existing
`trex.bbmodel` to keep its group hierarchy, pivots and hand-authored clips. The other three use `tools/dinosaur_clips.py`.
Keep the triceratops' two saddle groups and chests aligned with the mount definition. The sound patches in
`tools/sfx-patches/make_patches.py` use `jungle_raptor_*` for the pack hunter (`raptor_*` belongs to the galeraptor),
`pterodactyl_*`, `triceratops_*` and `trex_*`.

- **Raptor** (`Raptor`, hp 120, hostile, two blocks tall, faster than a player): hunts in packs of 3 to 5.
  `Simulation/Dinosaurs/RaptorPacks` is the pack: every `BriefSeconds` it gathers the raptors within `PackRangeBlocks` of one
  another, picks the prey and hands every member a `PackOrder`. They creep up (`stalk`, the posture byte's bit 1) until one is
  within `OpenRangeBlocks`, one is hurt or `StalkSeconds` pass, then ring the prey: some **hold** its eyes and call (the others
  answer), some wait at its **flanks**, and one at a time, from behind where the prey looks, crouches (the tell) and **leaps**
  (`IsRamming`, the shared `WildlifeManager.Ram`), then falls back. Any of them bites whoever comes within reach. One with no
  packmate in range is a pack of one: always hostile, it hunts and leaps by itself. The pack keeps no state but what its raptors carry.
- **Pterodactyl** (`Pterodactyl`, hp 90, hostile, a `FlyingAnimal` with a span of five): glides circles under the ceiling. Its
  collision box is the trunk alone, so **`WingRoom` keeps the wings out of the rock**: a circle is flown only when every point of
  it and the way there have room, the arc ahead is looked at again as it flies, and with no room for any it hovers. It rests on
  ledges, pillars and tree tops (`PerchSearch.Ledge`); with none near it stays up (`FlyingAnimal.StayUp`) and never sits on the
  floor. **The dive** starts only when the whole way down and out again is clear for the span (`HasRoomToDive`: a player beside a
  wall or under a tree is left alone), with a shriek; anything in the way turns it into the pull-up. Posture bits 4 (diving) and
  8 (circling) beside the flyer's two.
- **Triceratops** (`Triceratops`, hp 420, neutral, three blocks tall and six long, in twos and threes): grazes and minds nobody
  until it is hurt or somebody stands within `CrowdRangeBlocks` for `CrowdSeconds` (a sneaking one may come twice as near). Then it
  paws the ground (`windup`, whose `release` fixes the direction) and **charges** in a line nothing turns; near by it gores. A
  charge into rock, metal or a trunk at its full thickness (`ChargeWall`, shared with the T-rex: as high as its head, so not a ledge or a thin tree)
  **dazes** it (hits count `DazedDamageFactor`), and after `WearMin..Max` crashes it is **worn out** for `WornOutSeconds`
  (posture bit 1): only then it takes food (`tame.onlyWornOut`, see "Taming and mounts" in `entities.md`). Unfed, one more crash
  wears it out again. Its footfalls play `triceratops_step` over the ground's own sound (`Mob.FootfallSfx`).

**T-rex** (`TRex`, hp 950, `"miniboss": true`, six blocks tall and twelve long over a 2.6 x 4.2 collision box, hit in the parts of
`TRexBody`; loot always meat, hide, one `trex_tooth` and one `trex_windpipe` (the bloomery's part), rarely the `tooth_necklace`).
- **When**: any dinosaur spawn can be one instead (`WildlifeManager.TurnsTRex`, the shared miniboss counter `MinibossOdds`, see
  "Minibosses" in `entities.md`), on the first floor near the cell that is open enough (`DinosaurSpawns.PlaceTRex`). The others
  keep away from it (`DinosaurDread`: a stroll within `DreadRangeBlocks` of one leads off).
- **Asleep** (`TRexSlumber`): it lies there and snores. A gauge fills by who is near (sneaking hardly, walking near, running from
  afar) and at once by noises (`World.Populations.MakeNoise`, which `Animal.Hear` takes: a block broken, a blow struck, a blast), and empties
  in quiet. Half full an eye opens (`stir`), full it gets up with a roar; a hit wakes it at once. Its health bar shows only then.
- **The fight** (`TRex.Decide`, `TryBlow`): `bite`, `grab`, `stomp` at its feet (a ring a jump clears), `tail` behind it, `roar`
  (no wound; a shove and `slowness` for a moment), and after `windup` the **charge**, a straight line toward where a runner will
  be, that rock ends in a `daze` (hits count `DazedDamageFactor`). It outruns a sprint but swings round slowly
  (`NoseTurnRate`) and holds its jaws a little ahead of a walker (`BiteLeadSeconds`): whoever sprints round it or turns back
  is mostly missed, whoever only walks round it is not. Each clip tells its blow once
  (`TryTakeBlow`) and `Simulation/Dinosaurs/TRexAttacks` bills it; none but the roar passes a wall.
- **The hold** (`TRexGrip`): a landed grab (a shield, a dodge or a side step avoids it) shakes that player for up to `GripSeconds`
  and throws them. They are only ever pulled by ordinary knockback toward the jaws, so their own collision keeps them out of
  walls. Hurt for `GripBreakShare` of its health it lets go dazed; a dodge or anything that keeps the body from the jaws ends it.
- **Out of reach**: getting no nearer for `BaffledSeconds` it rams the rock (`ram`): whoever stands by it is jolted toward it and
  stones come off the ceiling over everybody near (`cave_boulder`, `WildlifeManager.Rocks`). After `RamLimit` of those it leaves,
  mending `HealShare` a second, and sleeps again where it lay. Angry it hunts one body, seen or not (`Quarry`).
- **Its way**: `TRexTrample` breaks leaves and tree wood up to `TrampleMaxDiameterPx` before it through `BlockEditor.RemoveBlock`
  (every hook runs, nothing drops); rock, thick trunks and what a player placed stay.
- **Rage** under `RageShare` of its health: faster, harder, shorter waits. **Death**: a slow fall, `DeathSeconds`.
- **Wire and save**: up, charging and raging ride the posture byte, the rest are counted actions. `Particles/TRexEffects` shows and
  sounds it on every side from what the body reports (`TakeShows`); the growl before a blow, the wind-up of a charge and the shaking
  are the entity file's `voice`. A save keeps up and raging (`SavedHabit`).

**Voices** go out from the side that simulates (`Animal.Voice`, taken by `WildlifeManager`), so every client hears them:
`jungle_raptor_call`, `pterodactyl_call`, `pterodactyl_dive`, `triceratops_roar`; only the triceratops' `triceratops_ambient` is each
client's own (`WildlifeCallSet`). They are synthesized in `tools/sfx-patches`: the triceratops' cry, hurt and death are its roar's
voice (a cattle low with grunts in it), the T-rex is a crocodile and never holds a note (`croc`, `torn` in `make_patches.py`).

**Spawns** (`Simulation/Dinosaurs/DinosaurSpawns`, `DinosaurSpawnConfig`): a share of the underground wildlife turns looks for open,
level, dry floor out of everybody's sight (`SpawnTries` columns of the land itself, whose floor `UnderJungleLand.ColumnAt` knows, each
judged whole), **`Choose` decides which dinosaur comes**, a T-rex may take its place, else
its group is set down: never a second group of a kind within `CrowdRadiusBlocks`, never more than
`MaxNearby` of them all. They live in the underground jungle: the player stands in it (`UnderJungleLand.Contains`), and every
one is set on its open ground, off the water, tar and mud (`DinosaurSpawns.IsJungleBelowFloor`, over `UnderJungleLand.IsOpenGround`),
and away from the jungle shrines' lower buildings (`DinosaurSpawnConfig.ShrineClearBlocks`).
Their turn comes before the insects' (`InsectSpawns`). They are the land's main life: no rats live there (`CaveSpawnRules.RatMask`) or come to a player who
stands in it, spiders are rare (`SpiderConfig.UnderJungleSpawnChance`, and no cave mob comes to such a player out of the caves beside it), and the hostile dinosaurs do not fade when idle as other hostile kinds do
(`WildlifeManager.DespawnsWhenIdle`), only out of everybody's play.

**Roaming** (`Simulation/Dinosaurs/DinosaurRoam`): every `RoamSeconds` each group on foot moves its `WanderAnchor` to other open ground of
the land, together. No dinosaur has the animals' sleep by the hour (`Animal`, `IsDinosaur`): it is always night down there. Only the
T-rex starts asleep, by its own `TRexSlumber`; a tamed triceratops still lies down where it is told to stay.

Tests: `DinosaurTests` (one core rule each), `MinibossOddsTests` (one T-rex at a time, a reload included), `TamingTests` (the chests of a mount). `visual-examples/dinosaurs.json`
(`VOXEL_TIME=147`, flat test world) films all three, a pack hunt, dives, a charge into a wall and a ride; `trex.json` (the same
way) the T-rex asleep, waking, fighting, raging and dying, and its jaw blade and necklace. The model is hand-made in Blockbench.

### Mob guards

Any rigged mob whose entity file names a `guard` (CB-7, CB-11, CB-12) raises one: `EntityLoader.ParseGuard` maps
the name to a `MobConfig.GuardTunings` entry (`shield` the skeleton warrior's, `arms` the golem-like brutes': the
hellbrute, the cloud golem, the magmaborn and the cinder knight; `chieftain` the goblin chieftain's) and refuses an unknown
one or a model without the `guard` and `guard_break` clips. `RiggedMob` builds the `MobGuard` and runs it in `TickGuard`
every frame (a realm mob from `RealmMob.React`, the goblin chieftain from `Goblin.Update`): a target within the tuning's reach and facing the mob threatens it, the mob's own attack clip (`GuardBusy`; the
hellbrute adds its charge) never raises it, the guard clip follows its state (`ShowGuard`, mirrored through
`Mob.MirrorGuard` from `NetEntity.Guard`), reacting, up or staggered holds it still (`GuardHolds`: no `Decide`), and a block's
counter-swing is the kind's `Counter` (the warrior's dagger, the chieftain's swing; the brutes' tuning sets no counter). The brutes' `guard`
clip raises both arms before the chest and face (`guard_clips()` in `tools/generate-hell-mob-models.py`, appended to
the hellbrute's, the cloud golem's and the magmaborn's clips, which the cinder knight wears too).
The hellbrute’s spiked shoulder, cloud golem’s billows and cinder knight’s pauldrons move with the arms.
The four brutes and the shardling use `sculpt` to turn selected boxes into tapered meshes. Each shape
specifies bottom and top scale, roll, pitch and pivot height fraction. A zero scale makes a pointed end.
They share the fixed-palette painter in `generate-hell-mob-models.py`. Each material
uses four adjacent shades, with overlapping ranges for related materials. Regenerate the matching skins with their realm scripts and refresh the masks with `tools/generate-emissive-masks.py`.
