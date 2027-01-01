# Entities

The mob base, shared mob rules, the slime and the goblin.

## Entities

Entities (mobs) are data-driven like blocks: `assets/data/entities/<name>.json` gives a display
`name`, a `description` and an optional `lore` for its page in the Field Guide and the Codex Arcana (every kind a player
can hit needs a description), an `hp` pool (optional: an entity with none has no health pool, `EntityType.MaxHealth` 0,
and the `Mob` constructor refuses it), an optional `loot` table rolled on death, an optional `fireProof`
(`EntityType.FireProof`: fire of any kind does nothing to it, see "Fire and water" below; it implies `burning` in `immune` and `lavaProof`; every creature of hell or made of fire sets it), an optional `lavaProof`
(`EntityType.LavaProof`: lava alone never burns it; the training dummy), an optional `thornProof` (`EntityType.ThornProof`: a block whose `contactDamage` has `hurtsMobs`, i.e. thorns, neither hurts it nor gives it its effect; every Lost Garden mob and boss sets it), an optional `mireProof` (`EntityType.MireProof`: quicksand and deep mud are solid ground to it, see "Fire and water"; the natives of the desert, the swamp and the jungle and whatever is rooted; ambient critters and fixtures are proof without it, and flyers, crawlers, slimes and the sandworm never sink), an optional `weakTo` list of status effects that bite it `MobConfig.WeaknessDamageFactor` times as hard (`EntityType.WeakTo`, read by `Mob`'s effect tick; names checked against the loaded effects like `immune`; the mummy's and the pharaoh's `burning`; the magmaborn's `soaked`, which makes water itself hurt it), an optional `toolDamage` map of item tag to factor on every blow dealt with such an item (`EntityType.ToolFactor`, applied in `MobStrikes.StrikeMob`; tags checked against the loaded tags; with `toolSfx`, the sound of a favored blow; the forest ent's `axe` 3.5), an optional `foliage` (`EntityType.Foliage`, `FoliagePaint`: `paint`, the sRGB green its skin's leaves are painted in, and `parts`, the model groups that are all leaves, drawn in the foliage tint of the column the mob stands in; refused on `variants`; the forest ent's), an optional `arrowProof` (`EntityType.ArrowProof`: a bow's plain arrow glances off unhurt, `ThrowAction.GlancesOff`) and `effectProof` (`EntityType.EffectProof`: a spell led by an effect in `immune` does no damage either, `Mob.ShrugsOff`; both the woken statue's), an optional `ambient` (`EntityType.Ambient`, `Mob.IsAmbient`: pure ambience, see "Critters"; refused with a `loot` table), an optional `fixture` (`EntityType.Fixture`, `Mob.IsFixture`: a thing players set up that only counts as a mob to be hit, see "Training dummy"), an optional `miniboss` (`EntityType.IsMiniboss`, see "Minibosses" below), an optional `platform`
(`EntityType.IsPlatform`, `Mob.IsPlatform` while it lives: a player stands on top of its body box and lands there softly, see "Sky jellyfish"), an optional `emissive`
strength (`EntityType.Emissive`: the skin glows where its required mask `assets/textures/entities_emissive/<model file
name>.png`, the skin's size, says - molten veins, eyes, crystals; `EntityLoader.ParseEmissive`, refused on `variants`;
`RigMeshes.Build` registers the skin with `EmissiveTextures`, see "Emissive textures"), an optional `attitude`
(`"hostile"`, the default, or `"neutral"` for a kind that leaves a player alone until provoked or flees: the deer, boar
and crab; `EntityType.Attitude`, `EntityLoader.ParseAttitude` refuses anything else; it colors the kind's map pin, see
"Map and minimap"), and an optional
`model` Blockbench project (default `assets/models/entity/<name>.bbmodel`), or instead of `model`
a non-empty `variants` list of projects, one per size class or look (`EntityType.Variants` /
`VariantPaths`, whose first entry is always `Model`), and an optional `held` item every spawn
holds: `{ "item", "part", "display" }`, a pure item drawn from its own extruded sprite at the hand of that group
(`RigSkeleton.HandAnchor`, the bottom of its lowest cube, so it swings with the limb), posed by the item file's
`display` shape and parser (`ItemLoader.ParseDisplay`, `Item.ComposeDisplay`), plus an optional `offhand` item of the
same shape in another hand. The loader checks each item and that every variant has the group; `EntityType.Held` lists
them as `EntityHeldItem`s (held first), whose `Matrix` is the one world matrix the entity pass
(`MobPasses.GatherRigParts`), the shadow casters (`ShadowPass.AddRigCasters`) and DevStudio's entity preview draw each
with (the skeleton warrior's copper dagger; the goblin chieftain's obsidian dagger and wooden shield). An optional
`scale` (above 0, default 1; `EntityType.Scale`) grows the body it draws and collides with (`Mob.BodyScale`, a champion
growing on top of it), and an optional `damage` (above 0, default 1; `EntityType.DamageFactor`) scales every blow the
kind deals through `Mob.DangerDamage`, and an optional `homeTier` (0..`RegionDanger.MaxTier`, default 0;
`EntityType.HomeTier`) names the regional danger tier the kind's own numbers are made for (see "The regional danger
ladder"). `ContentRegistry.Load` parses them into
`EntityType`s published on `EntityRegistry` (`Require`/`TryGet`), and parses each entity's
`.bbmodel` once, GL-free, into `EntityType.Model` (a `BbmodelData`: parts, skin pixels and animation
clips). The entity, the renderer and DevStudio all share that one parse. A broken entity model
therefore fails content load, and with it every test through `TestContent`. Entity models reuse
`BbmodelLoader`, which takes an optional required-group list: the player rig passes `RequiredParts`,
entities pass none. Each element belongs to a named group. Cubes use absolute corners and rectangular UVs.
Mesh vertex positions are relative to the mesh origin. Triangles and quads carry UVs keyed by vertex ID,
in project pixels. The importer skips loose edges and faces with cleared textures. `PlayerRig.Bake` builds
the same triangles for posed rigs, static entities and held models. Bounds remain axis-aligned in the rest pose.
The slime draws through `EntityModel`, which bakes the whole project into one mesh
plus its skin. The goblin draws per part: `PlayerRig.FromBbmodel(type.Model)` +
`PlayerRig.BuildMeshes`, one mesh per group, each placed by its `EntityAnimator`.
The main, mirror and shadow passes use `MobPasses.RigOf` to select the rig by entity type,
including when a goblin and a chieftain share the same draw list.

Every hostile derives from the abstract **`Mob`** (`Mob.cs`). It exposes `Type`, `Position` (the body
center), `Health`/`IsDead`, `Facing` (yaw, the model faces -Z at 0), `HitFlash`, and the body box as
`BodyHalfExtent`/`BodyHalfHeight`. `HeadAboveCenter` is where the healthbar sits. It also has
`TakeDamage` and `Shove`. A boss (`IsBoss`: the sandworm, the Skeleton King) is shown by the HUD's boss bar instead
(`BossSelection.Nearest`: the nearest living boss within its `Mob.BossBarRange`, unlimited by default). `World`'s `MobDirector` rebuilds one `_mobs` list each frame (`MobDirector.RefreshMobs`), after every mob
manager has run and before `ThrowAction.UpdateThrown`, so a mob killed or despawned this frame is never hit or given
a healthbar. The punch, the slice, the player's thrown items (`ThrownProjectile.Update`, an AABB overlap
against each mob's body box, so a tall goblin is hit through its head and shins) and the healthbars
(`EntityHealthbarRenderer`, one draw whose row buffer is sized by `MobConfig.MobsMaxAlive`, the hard cap
below) all read that one list. The render passes keep one list per kind, because the meshes differ; `ReflectionEntities`
carries the slimes, the goblins and every clip-animated kind's list (`Rigged`: realm, cave and tower mobs, the Skeleton
King, wildlife; `WorldRenderer.RiggedKinds`), which the water mirror draws through `MobPasses.DrawMirrorMobs` like the entity pass (`RenderMobs`). Ring spawning on dry, loaded forest surface goes through `Simulation/MobSpawner.cs`
(`TryFindSurfaceSpawn`), and each manager wraps it with its own radii and body-center offset.
**Two global caps** bound every kind together (`MobCaps`, owned by `World` and handed to each manager,
which registers itself as an `IMobPopulation`; a manager built alone caps itself): the ring spawners
stop at the **natural cap** (`MobCaps.NaturalCap`: `MobNaturalCap` for each player in play, up to
`MobNaturalCapMaxPlayers` of them; `MobDirector.Update` sets `MobCaps.Players` each frame), and a **forced** spawn — a manager's public `Spawn`
(a slime splitting, a scenario, a save restore, a client mirroring its server) — may pass it but
returns null at the **hard cap** (`MobHardCap`, `MobHardCapFactor` times the natural one, which is
`MobsMaxAlive`). Both count living mobs only (`LivingCount`, dying excluded), so a new kind needs no
cap of its own: it registers with the world's `MobCaps`. A **local crowd cap** sits under the natural one: every
hostile ring spawn (slime, goblin, cave, spider, scorpion, hell and sky, each member of a pack too) asks
`MobCaps.AllowsNaturalSpawnAt(spot)`, which refuses once `MobLocalCap` living hostile mobs of any kind stand within
`MobLocalCapRadiusBlocks` (3D) of it (`IMobPopulation.LivingWithin` over `MobCaps.CountLivingWithin`; of the wildlife
only the hostile kinds count, `WildlifeSpecies.FillsHostileCap`), so one cave or island never soaks up the whole cap (`MobCapTests`). No natural spawn of
any kind, animals and critters included, lands in a Lost Garden (`MobCaps.IsClosedToNature`; a new spawner must ask it for each body). `MobCaps.NaturalSpawns` (on by default; `World.Populations.Caps.NaturalSpawns`) shuts every natural spawner off while
forced spawns still land: a perf-lab test world turns it off so its scenario's crowd is exact.
**Spawn boosts** (`Simulation/SpawnBoosts/`, `SpawnBoostConfig`) make some kinds far more common where a player
stands: `SpawnBoostTable.Rules` is one row per boost (the places it holds in, its kinds, its interval, headroom, ring
and group), today fish at a shore (lakes and rivers too) or at sea, crabs and the King Crab on a sandy shore, and
spiders inside a spider den, pandas in and near a bamboo forest; another boost is one more row. `SpawnPlaces.Judge` reads a player's `SpawnPlace` flags
from a fixed handful of worldgen columns and cells (the surface water ring of `MobSpawner.IsNearSurfaceWater`, the
player's own column for the ocean, 16 ring samples of `MobSpawner.IsBeach` for a sandy shore, `SpiderDenSites` for a
den, `BambooGroves.Near` for a bamboo forest), and a `SpawnBoostClock` per manager rejudges each player every `JudgeIntervalSeconds` and runs a timer per row
and player, so several players are each boosted by their own place; an immune player, or `NaturalSpawns` off, gets
none. A turn is due once its row's kinds living within its radius of the player (`RealmMobManager.LivingOfRuleWithin`)
leave headroom; `WildlifeBoosts` (beside `WildlifeManager`) places a school in the ring's water or a group on ground
the species' own land rules give it (so a crab only on a beach, a King Crab only where `AllowsMiniboss` agrees), and
`CaveMobManager.UpdateBoosts` places spiders on a den's floor through the forced `Spawn` (past the local crowd cap,
never past the hard cap). Every boosted mob is marked `RealmMob.IsBoosted` and is left out of the natural and
wildlife budgets (`IMobPopulation.LivingBoosted`, subtracted in `MobCaps.LivingOf`), so a full beach neither takes the
other animals' room nor is starved by it; the hard cap still counts it. The mark is authoritative only: a restored or
mirrored mob is never boosted, and a restored crowd counts toward the budget until it despawns. The numbers came from `SpawnBoostCensus` (opt-in, `VOXEL_SPAWN_CENSUS=1`: the default seed's real
beach, lake shore, ocean and den, crowds and refill times with the boosts off and on); `visual-examples/shore-life.json`
films the crab beach, the lake's fish and the King Crab.
**Minibosses** (an entity file's `miniboss`, `EntityType.IsMiniboss`: the dire boar, the goblin chieftain, the
King Crab, the broodmother, the T-rex) spawn naturally only when `MobCaps.AllowsMiniboss` agrees: the lighting clock (`MobCaps.WorldTime`, set
by `MobDirector.Update`) is past `MobConfig.MinibossGraceSeconds` (the first 36 game hours: day 1, night 1, day 2) and
no living miniboss of any kind stands within `MinibossSpacingBlocks` (`IMobPopulation.HasMinibossWithin`,
`MobCaps.AnyMinibossWithin`). The wildlife picker skips a refused dire boar, a refused chieftain roam spawns a plain
pack, and a refused natural camp pitches without its chieftain; forced spawns (scenarios, saves) never ask.
**The dire boar's counter** (`Simulation/MinibossOdds`, kept by `WildlifeManager.DireBoars` on the authoritative side alone,
one for the whole world): every regular boar a player kills (`Mob.KillerQuests` is set, so by hand, arrow, spell or felled
tree; not a buffalo, nor a moss boar, which is a class and a fight of its own) adds one, and every boar the ring spawner places turns into a
dire boar with the chance `DireBoarOddsCap * kills / (kills + DireBoarOddsHalfKills)` (`WildlifeManager.TurnsDire`), on top of the
dire boar's own small `DireBoarSpawnWeight`. A turn still asks `AllowsMiniboss`: refused, the boar stays plain and the count
stands. A dire boar's death, whoever dealt it, sets the count to 0 (`RealmMobManager.OnDeath`); one that despawns leaves it.
Saved as `EntitySaveData.BoarKills`. **The T-rex's** is the same class (`WildlifeManager.TRexes`, `TRexConfig.OddsCap` and
`OddsHalfKills`): it counts every dinosaur a player kills (`"dinosaur": true`, no miniboss), turns any dinosaur spawn
(`TurnsTRex`), and starts over once a T-rex has **come**. Saved as `EntitySaveData.DinosaurKills`. `MinibossOddsTests`.
**Spawn pacing** keeps a moving player in company. Every ring spawner's timer runs
faster the emptier the world is (`MobCaps.SpawnHaste`: 1 at the natural cap, up to 1 + `MobSpawnRefillHaste`
with nothing alive). A ring search starts from a `SpawnOrigin` (a target's eye and velocity,
`SpawnOrigin.Of`; a plain position converts to one at rest), and around a target moving at
`MobSpawnAheadMinSpeed` or faster `MobSpawner.RingColumn` puts `MobSpawnAheadShare` of its columns inside
`MobSpawnAheadHalfAngleDegrees` of the heading, so mobs appear where the player is going. A mob stops
counting as in play (`MobTargets.OutOfPlay`, the one despawn test of the slime, goblin and realm managers)
once every target is past its despawn radius or has left it behind: the target runs, and the mob is more
than `MobLeftBehindBlocks` away in the rear third of the circle around its heading. `IMobTarget.Velocity`
feeds both: the camera reports its physics velocity, a `ServerPlayer` an estimate from its accepted
positions (`MotionEstimate`, fed by `MobDirector.Update`).
The managers never read the camera: they take a list of `IMobTarget`s (the camera in
singleplayer, every connected player on a server), chase the nearest non-immune one, spawn rings
round-robin over them under the global caps and despawn by the distance to the nearest (see "Mobs
follow real players" under "Multiple players and chat"); the `Update(..., Camera)` overloads wrap
the camera as a one-target list.

**Bodies of many parts** (the sandworm's segments, the centipede's joints) override virtual hooks of `Mob` that all default to the
one box: `OverlapsBox` (projectiles and spell bolts), `RayMeetsBody` (what the crosshair rests on), `AimPointFrom` (the point a
line of sight from the striker runs to, null while there is nothing to hit), `AimPoints` (every point a left click may land on, the one the
player most likely means first; `Combat.GatherTargets` picks the first in reach and sight and hands it on as a `SwingTarget`),
`ScaleBlow` (what a blow at that very point is worth; `ScaleDamage` when the point does not matter), and `PartAt`, `StruckPart` and
`FootingAt` (where the blood, the sound, the number and the bar of the part struck go).

**The regional danger ladder** (`Entities/RegionDanger.cs`, `ChampionTrait`, `MobConfig.Region*`/`Champion*`,
PR-12) makes the surface's goblins, slimes and wild animals tougher where a player goes later. A
natural spawn (`WildlifeManager.Place`, the goblins' surface and cave packs, the slimes' ring spawn) calls
`Mob.ApplyRegionDanger`, which takes `RegionDanger.TierFor(position, homeTier)` of its body: the place's tier less the
kind's `homeTier` (never below 0), so a native of a dangerous biome (the jungle's stalkers, centipedes, spitters and blooms
at 2, the charred land's scorchbacks, salamanders and wisps at 3), whose own numbers are already made for it, is not raised
twice at home. The place's tier (`RegionDanger.TierAt`) is a pure 0..3, the highest of the distance
from the origin (0 inside `RegionStarterRadiusBlocks`, 1, 2 past `RegionMidRadiusBlocks`, 3 past
`RegionFarRadiusBlocks`), the biome (`RegionDanger.BiomeTier`, following the progression ladder in
`recipes-and-metalworks.md`, "Progression pacing": the desert and the taiga 1, the jungle 2, the frozen and charred lands
3, every other 0) and the depth (any cave 1, from cave difficulty tier
`RegionDeepCaveTier` 2, within `RegionBarrierMarginBlocks` of the barrier 3; read through `CaveDifficulty.TierAt`, so the
caves keep one scale); the insects' home is `WaspConfig.HomeDangerTier` whatever its depth. The tier scales `Mob.MaxHealth` and every blow the managers bill (`Mob.DangerDamage`) by
`RegionDanger.Multiplier`. Cave, hell, sky, tower and boss mobs keep their own scaling.

**Champions** (CB-6; they replace the elites). Any hostile kind but a boss may spawn a champion (a kind whose `attitude` is not hostile, every neutral animal
and critter, never rolls one: `RegionDanger.MayBeChampion` inside `Mob`'s roll): a surface
spawn in `ApplyRegionDanger` at `RegionDanger.ChampionChance(tier)` (`ChampionChanceBase` plus `ChampionChancePerTier`
a tier), a natural cave, hell, sky or tower spawn (the cave and hell `SpawnOnFloor`, the sky `SpawnOnIsland`, a skeleton
pile's `TrySpawn`) through `Mob.RollChampion` at `ChampionRealmChance`; a forced or scenario spawn never rolls
(`RegionDanger.RollChampion` is the pure roll). A champion (`Mob.IsChampion`) is `ChampionScale` bigger
(`Mob.BodyScale`: `RiggedMob.BodyHeight`/`BodyHalfWidth` are its kind's `BaseBodyHeight`/`BaseBodyHalfWidth` times it, so
the hitbox, the physics and the reach grow; `RiggedMob.BodyEffect` scales the rig about the feet over the kind's own
`ShapeEffect`; a slime's `DrawScale`; a fresh champion is lifted so its feet stay on the ground, `OnBodyScaleChanged`),
has `ChampionHealthFactor` more health (`Mob.MaxHealth` wraps the kind's `BaseMaxHealth`) and deals
`ChampionDamageFactor` more (`Mob.DangerDamage`, which the surface managers bill and the realm managers' `Strike` and
missile launches apply), with "Champion" before its name (`Mob.LabelName`, the death messages). `ChampionTraitChance` of
champions also roll one `ChampionTrait`. Every champion wears an aura in its trait's color (`StatusEffectConfig.Champion*Tint`,
gold with no trait, `ChampionPlainTint`): `MobPasses.ChampionAuraOf` sets the world shader's `uChampionAura`, an emissive rim
glow on the faces the eye grazes plus a faint band sweeping up the body, which leaves the body's own colors alone (a status
effect's tint still recolors it):
**armored** takes `ChampionArmoredShare` of a blow (`Mob.ScaleDamage`), **swift** moves `ChampionSwiftFactor` faster
(`Mob.MoveFactor`), **fireproof** ignores burning and lava, and **venomous**, **searing** and **chilling** hits envenom,
burn and slow (`RegionDanger.OnHit`). The tier, the champion flag and the trait are saved (`MobData.Danger`) and sent
as one packed byte (`NetEntity.Danger`, `RegionDanger.Pack`: tier bits 0-1, trait 2-4, champion 5; an old elite's byte,
a trait with no flag, reads as a champion), set before the health on a restore or a mirror (`RegionDangerTests`;
`visual-examples/champions.json`, the scenario `champion` op). A champion's **loot** (CB-10,
`MobLoot.ChampionExtra`, called by the realm, goblin and slime managers' drop after the kind's own roll): its table rolled
once more, then `ChampionLootTiers` (`data/loot/champion/tiers.json`, a folder the table loader skips, checked at load
after the quests): `chance` of one roll from the table of the highest age tier its killer reached (the strike that killed
it records the killer's quest log, `Mob.KillerQuests`; no killer, or none of the tier quests, is the first tier), and for
each boss quest the killer completed its bonus table at its own chance. The tables are `loot/champion_t*.json` and
`loot/champion_bonus_*.json`.

**Mob sounds** are data: an entity file's `hitSfx` and `deathSfx` name the groups a landed hit and a killing one
play (`EntityType.HitSfx`/`DeathSfx`, read through `Mob.HitSoundGroup`/`DeathSoundGroup` by
`MobStrikes.ShowLandedHit`, which sends them to the players near on a server). Unset they are `mob_hit` and
`mob_death`, the fleshy default every beast uses; `none` is silence (the wind seed); an unknown group
warns and uses the default (`EntityLoader.ResolveSfx`). The shared families: `squish` (bugs, crabs, snails, spiders,
the scorpion), `small_hit`/`small_death` (small animals, birds, frogs, lizards), `fish_hit` (fish, jellyfish, the
shark), `wasp_hit`/`wasp_death` (the giant wasp), `rock_mob_hit`/`rock_mob_death` (the shardling, magmaborn and cloud golem), `fire_mob_hit`/`fire_mob_death`
(the fire wisp, the magma elemental), `hit_metal`/`break_metal` (the cinder knight), the Skeleton King's own `skeleton_king_hit` (he dies with the skeletons' `skeleton_death`), the Lost Garden's own (`statue_*`, `thornling_*`, `spitter_*`, `moss_boar_*`, `spore_*`) and `hit_plant`/`break_plant` (the
corpse bloom, the sporeling); the tumbleweed snaps like dry sticks (`brush_hit`/`brush_death`); the goblin, slime, skeleton, boar, dire boar, crow, duck (`duck_hit`/`duck_death`, quacks) and camel
(`camel_hit`/`camel_death`, gurgling groans), cow, buffalo, moose, ostrich (`cow_*`, `buffalo_*`, `moose_*`, `ostrich_*`), the two bears (`bear_*`) and the dinosaurs (`jungle_raptor_*`, `pterodactyl_*`, `triceratops_*`) keep their own clips. A new mob
needs no C# for its sounds. A platform mob's optional `landedOnSfx` (`EntityType.LandedOnSfx`) is the group a body
landing on it plays in place of a block's landing sound, already under a hop (`LandingSfx.PlatformVolume`,
`AudioConfig.LandPlatformMinDropBlocks`): the sky jellyfish's `jelly_bounce`. A mob's own landing from a height plays
the landed-on block's `landSfx` (`Mob.TryTakeDryLanding`, `Mob.LandsAudibly`; see `landSfx` in
`content-blocks-items.md`).

**Mob voices** are data too: an entity file's optional `voice` object (`VoiceDefinition`, compiled by `Content/VoiceParser`
into `EntityType.Voice`, an `EntityVoice`), every part optional:
`"idle": {"sfx", "every": [shortest, longest], "range", "volume"}` is called now and then from the nearest waking one within
`range` blocks; `"hum": {"sfx", "range", "volume"}` is a loop held round each (its group's clip must be a seamless loop);
`"wings": {"sfx", "chaseSfx", "range", "volume", "chaseVolume", "pitch": [hovering, dashing]}` is the loop of a flyer's wings
(`Entities/Voices/WingBeats`: the giant wasp's buzz, the dragonfly's flutter), held while it flies and silent while it sits, sleeps or
dies, at pitch 1 at its cruise speed, and softer and steadier for the player riding it (`AudioConfig.WingRidden*`); a kind's
loops share one voice, so a swarm is as loud as its nearest; and
`"clips": {"<clip>": {"sfx", "event", "at", "volume", "pitch"}}` plays a group when that action clip passes `at` seconds, counted from
its start or from its timeline `event` (negative is before it); an array of such objects plays several (a bow drawn, then let go).
`pitch` (0.5 to 2, below 1 for a bigger kind) lets one group serve a family, and `attack` (a variant of `RealmMob.CurrentVariant`)
keeps a sound to one of the attacks that share a clip (a spider's bite 0 and web 1, the Skeleton King's invoke). Mobs that make the same clip sound within a moment of each
other get quieter one after another, and a big enough pack adds none (`Entities/Voices/VoiceCrowd`, `AudioConfig.VoiceCrowd*`). A clip or event the model lacks refuses the file, a group
without clips warns and stays silent. `Entities/Voices/MobVoices` plays them from the clips the bodies on this side run
(`EntityAnimator.Action`/`ActionSeconds`/`ActionCount`, never consuming an event), so a client hears its mirrors with nothing
sent and a server builds none. Voices so far: giant wasp (its sting), moose, ostrich, yeti, the bears, frost stalker, frost wisp, vulture, giant scarab, galeraptor, mummy, sky
jellyfish, jellyfish (its sting), scorchback, fire salamander, fire wisp, and the bosses'
warnings and swings (Skeleton King, forest ent, Magma Elemental, pharaoh, Old Bloom, Antlered One, T-rex, goblin chieftain, broodmother, King Crab):
a boss's wind-ups each have a sound a player learns to move by, and what a blow does where it lands is played by its effect class
at the struck mark.
Every other common mob that hurts a player has at least its attack clips voiced, by family: `rodent_bite` (rats), `fang_hiss` and `fang_bite`
(spiders, centipede, dragonfly), `claw_pinch` and `tail_sting` (crabs, scorpion), `jaw_snap` (raptor, salamander, shark), `tusk_threat` and `boar_gore`
(boars, buffalo, moose), `beak_peck` and `wing_rush` (birds and flyers), `bone_swing` and `bow_draw` (skeletons), `brute_grunt`, `heavy_swing`,
`guard_raise` and `guard_break` (the brutes), `goblin_effort`, `shard_throw`, `fire_gather`, `venom_gurgle` and `venom_spit`: a new mob takes its family's group at a
pitch of its own before it gets a new one. The Lost Garden's mobs, the triceratops and the pterodactyl's dive sound from code instead. The older calls (`WildlifeCallSet`, `SkeletonRattle`) are still wired in code; `Audio/WorldVoices` ticks them all.

**Boss music.** An entity file's `music` names a track of `assets/sfx/music` (`EntityType.Music`; an unknown one warns and is
none). `Audio/BossMusic` plays the track of the nearest boss that fights within its `BossBarRange`
(`BossSelection.MusicNear`), from its start, and fades it out once that boss is dead, asleep or far; the Music slider sets its
loudness. While music plays (`BossMusic.IsPlaying`; from a track's start until no boss fights and it fades out) the day and night clips and
the rain fade to silence and none starts, then they fade back in (`MusicDuck`, `AudioConfig.MusicDuckOutSeconds`/`InSeconds`; only their
volume moves, so a clip runs on unheard): another source of music joins the signal in
`WorldAmbience.UpdateMusic`. The glider's wind stays. Every client picks it from the bosses it mirrors, so nothing goes over the wire. The six bosses each have their own
track, named after their entity file: `old_bloom` (a sour waltz), `antlered_one` (a hunt in six-eight), `skeleton_king` (organ
and Dies irae, then a dance of bones), `pharaoh` (a procession in D hijaz), `magma_elemental` (low brass grinding three and
three and two) and `sandworm` (seven eighths). They are scores for recorded CC0 instruments, written by
`tools/sfx-patches/make_music.py`. A track is an .mp3 that runs on past
its loop's end, with the loop's exact length in `tracks.json` (`MusicLibrary`): `MusicLoop` jumps back by that length, which
hides the silence an encoder puts first. Both files come from `tools/sfx-patches/music/<track>.json` through `render.py`
(README.md there). It is decoded in the background as soon as its boss is there, asleep, seated or still out of range (`MusicNear` then names it as not fighting), and kept.

**Shared mob rules** live once in `Mob` (or a GL-free helper beside it), so each manager applies them
with one call, and they run only in the authoritative simulation (singleplayer and the server; a
client's mirrors are advanced by `Mob.AnimateMirror` alone). **Fall damage**: every landing a mob's
physics reports (`Mob.NoteLanding`, which also feeds the landing dust) bills `MobFallDamage.Damage`
over the drop its impact speed implies: free up to `Mob.SafeFallBlocks` (`MobSafeFallBlocks`; a slime
adds its own hop's apex, so its hops never hurt it), then `MobFallDamagePerBlockShare` of the mob's
full health (at least 1) per whole block past it, and nothing when the feet were in water. **Lava**: each manager calls `Mob.UpdateHazards` right after the mob's own
update; a body box touching a burning fluid (`MobLava.BodyInLava`, sharing the cell test
`BurningFluid.AnyInBox` with `PlayerBodyProbe.InLava`) takes `MobLava.DamagePerTick` (`MobLavaDamageShare` of its full health, at
least 1) every `MobLavaTickSeconds` with the hit flash, leaving it clears the partial tick, and a
death it causes rolls the loot as usual. **Fire and water**: what of the world hurts a mob is one answer,
`Mob.Harm` (`MobHarm`: lava, fire, water, thorns), read by the hazards that bill it (`MobHazards`, one per mob in
`src/Entities/Hazards/`) and by the ground it keeps out of. `Mob.IsFireProof` (the kind's `fireProof`, or a champion's
fireproof trait) is the one question every source of fire asks: lava, block fires and campfires through `Harm`, the
`burning` effect whoever applies it (a blade's or a glove's `onHit`, a gear passive, a trait) through
`StatusEffectSet.ImmunityCheck`, and a spell or a returned missile made of fire (an item's `missileEffect`) through
`Mob.ShrugsOff`, which glances off with the block spark and sound (`MobStrikes.Glance`; a held spell rings once per
`JuiceConfig.HeldGlanceGapSeconds`). A burning blade's cut still counts. Fireproof: the magmaborn, hellbrute, cinderwitch, cinder
knight, ashcaller, Magma Elemental, scorchback, fire salamander, fire wisp, and the critters of hell and the Charred
(ember fly, ember moth, ash moth, cinder beetle, skull crab). A new source of fire asks the same question, never a
kind. A kind whose `weakTo` names `soaked` (`MobHarm.Water`; the magmaborn) is hurt by water (`MobWater`): a body box in
any water, standing or flowing, loses `MobWaterDamageShare` every `MobWaterTickSeconds`; a spell with a trait that `Wets`
(soak) hits it `WeaknessDamageFactor` times as hard and leaves it `soaked`, which costs `MobSoakedDamageShare` every
`MobSoakedTickSeconds` until it dries. Rain does nothing. The steam and the hiss (`WaterScaldEffects`) are read off the mob's place and
its effects on every side that draws, so nothing of them is on the wire
(`visual-examples/magmaborn-water.json`). **Suffocation**: the same call takes
`MobSuffocationDamageShare` of its health every `MobSuffocationTickSeconds` off a mob whose head (`Mob.BreathPoint`; the
middle of a crawler) is stuck in a block (`BodyCollision.HeadStuck`); ambient critters and bodies that move through the
ground (`Mob.Suffocates`: the sandworm, the Magma Elemental, the garden bosses) are exempt (`SuffocationTests`). `visual-examples/mob-hazards.json`
(`VOXEL_TIME=147`) films the falls and the lava bath. **Body collision**: after the managers run,
`MobSeparation.Separate` (called by `World.Update` over the rebuilt `World.Mobs`) pushes every two
living mobs whose body boxes overlap apart along the shallower horizontal axis, each taking half unless
a wall blocks it; a pushed body slides through `BoxSweep` (`Mob.Nudge`), so no pack can stack in one
silhouette and no push enters a solid cell. A pair is left with only a hair of overlap
(`MobSeparation.TouchOverlap`), so `SlimeMerge` still sees two slimes as touching. A dying mob and a
boss are left alone, and a pair that only meets at different heights is not pushed. Pairs resolve in index order; the pair test reads flat copies of the bodies
(centers re-read after each push), so the O(n^2) scan touches no virtual property. **Despawn fade**: a mob past every target's
despawn radius is not removed outright; the manager calls `Mob.BeginDying` without rolling any loot,
so it plays its death pose and is dropped once that has run, and like any dying mob it leaves
`LivingCount`, the saves and the server's broadcast at once (`SlimeTests`, `GoblinManagerTests`,
`MobTargetTests`). **Loot toss**: every item a killed mob drops (its table's rolls, a goblin's carried
flint) is spawned with `DropManager.SpawnAt`'s toss set to `MobLoot.RandomToss()`, a random outward
heading at `MobLootTossMinSpeed..MaxSpeed` plus `MobLootTossLift` on top of the drop's own pop, so
the loot arcs out of the body. **Notice range**: `MobTargets.Nearest` only picks a
target within its `MobTargets.NoticeRadius`, the kind's `Mob.NoticeRadiusBlocks` (`MobNoticeRadiusBlocks` unless a
kind overrides it: the galeraptor's is shorter) horizontally, times
`MobSneakNoticeFactor` while the target sneaks (`IMobTarget.IsSneaking`: the camera's own crouch, a
`ServerPlayer`'s cosmetic `NetPlayerFlags.Sneaking`, untrusted but only ever helping the one who
claims it); a target past it is neither chased nor faced, though despawning still measures every
target. **Interest**: each manager picks the chased target through
`Mob.PickTarget`, which runs the mob's `MobInterest`: every `MobSightCheckSeconds` it takes the nearest noticed
target whose eye it sees from `Mob.SightOrigin` (`MobTargets.NearestSeen`, `BlockRaycaster.SegmentHitsBlock`), so a
player behind a wall is never taken up and a farther one in sight goes first. A held target that hides is chased for
`MobLoseInterestSeconds` more, then forgotten until it is seen again. A mob chasing nobody (none seen, or
interest lost) **wanders**: `Mob.WanderGoal` picks a point `MobWanderMin..MaxRadiusBlocks` away, anew
every `MobWanderRepickSeconds` or on arrival, which a slime hops toward at its usual cadence and a
goblin strolls to at `MobWanderSpeedFactor` of its walk (`Goblin.Update`'s `wander`); with nobody in
play at all it stands still as before. Idle for `MobIdleDespawnSeconds` and farther than
`MobIdleDespawnMinDistanceBlocks` from every target in 3D (so a cave's mobs leave once the player is well above), it despawns through the same fade
(`Mob.ShouldIdleDespawn`; `MobInterestTests`). **Torch-safe ground**: the ring spawn search refuses a
column whose standing cell holds `MobSpawnBlockLightLimit` or more **man-made** light
(`MobSpawner.IsLitByManMadeLight`), so torches, lamps, fueled lanterns and lit campfires, kilns and
bloomeries keep a base clear of new mobs, while natural light (a block whose JSON sets `light.natural`:
glowing plants and mushrooms, crystals, magma, lava) never does, however bright. It does not read the
published light snapshot (which merges both): it floods out from the cell through light-passing cells to
the depth man-made light could still reach it, one level lost per step exactly as block light spreads (so
a wall still shields the ground behind it, an unloaded cell stops the flood), and refuses the cell on
finding a block whose `BlockType.ManMadeEmission` (its emission, 0 when natural) minus the steps reaches
the limit, or one of the world's burning stations (`ChunkManager.ManMadePointLights`, the point lights
that are not voxel light: `StationPointLights` over the campfires, kilns and bloomeries, set
by `World`; null on a test world) treated as a torch (`MobSpawner.StationLightEmission`). The cave,
sky and hell searches use the same rule. The surface search and `TryScanFloor` also refuse a
floor that would hurt an ordinary mob: lava, fire, a lit campfire, thorns on it or quicksand and deep mud (`HarmProbe.IsHarmfulGround`). A mob
that is out and about keeps off such ground and off long drops by itself (see "Keeping out of harm").

The first entity is the **slime** (`Slime` + `Simulation/SlimeManager.cs`), owned by `World`. It hops
toward the player, damages on contact only while airborne (a slime merely bobbing in water is
harmless), is shoved (harmlessly) by the player when grounded, floats half sunk in water like every land
mob (`FloatDepth`, see "Wildlife") (its water hops keep a land hop's total speed but halve the vertical and move it into the
horizontal, so it skims forward as a low jumping slide), and rolls its `loot` table on death. Natural
spawns appear on dry forest surface in a 20-40 block ring around the player; `SlimeManager` holds the
cadence, damage and shove numbers via `MobConfig.Slime*`. Slimes come in **sizes**
(`Slime.Size`, `SlimeSize.Min`..`Max`, fixed for life): every scaled stat is the size-1 value times
`1 + (size - 1) * step`, one `SlimeSize*Step` per stat — the body scale (`SizeScale`: the drawn model
in `MobPasses.SlimeTransform`, multiplied over the squash spring, the collision box
`BodyHalfExtent`/`BodyHalfHeight`, the healthbar height), the health pool (`Mob.MaxHealth`, virtual,
over the JSON `hp`; the save and net clamps read it), the contact damage and the loot rolls (the table
rolled `LootRolls` times). The size is saved (`EntitySaveData.MobData.Size`, absent = 1) and sent (a
slime entry's `NetEntity.Ammo`). A ring spawn rolls its size (`SlimeSize.Roll`, a pure function of the
night, an underground flag and one uniform roll): size 2 is reached with the large-size
chance, which eases from `SlimeLargeChanceDay` to `SlimeLargeChanceNight` with
`DayCycle.NightFactor(World.Clock.LightingTime)` — the same sun `FrameLighting.SetLighting` lights the world
by — and is the night value for ground at least `SlimeUndergroundDepthBlocks` under its column's
surface (`SlimeSize.IsUnderground`; the surface-only ring never finds such a spot today). Sizes past 2 are reached only in the dark, so by day a ring spawn is size 1 or rarely size 2, and the ring's timer waits `SlimeSpawnIntervalDaySeconds` in full day instead of `SlimeSpawnIntervalSeconds` (eased by the same night factor). A rolled body
that would overlap a block beside the cleared column steps down a size until it fits. A slime larger
than the smallest **splits** on the transition, never on being low (`SlimeSize.SplitsOnHit`): a hit that
takes it from above half its health to at or below half while it survives marks it in
`Slime.TakeDamage`, and `SlimeManager.Update` then spawns `SlimeSplitChildren` of the next smaller size
inside its body, shoved outward with a small hop, as forced spawns (only as many as the hard cap has
room for). The parent lives on, so a killing blow, a second hit below half and the smallest slime never
split. Only the authoritative simulation deals damage, so a client's mirror never splits.
`visual-examples/slime-split.json` (`VOXEL_TIME=147`) hits a large slime across its half line and films
the children and their own split. The player fights back with
the left-click punch (`LeftClickAction.UpdatePunch` + `Combat`): a mob inside the forward 6-block (`Combat.PunchReach`),
30°-half-angle cone with line of sight takes the held item's `entityDamage` and a knockback shove, and while the click
goes to one mining stands down (attack-first), unless the held button is already mining: a hold belongs to what it met first
(`LeftClickAction._holdFights`), so a mob running past the aim never stops a break and takes a fresh press to hit.
**The crosshair decides whom a click goes to**: `Combat.GatherTargets` is the one rule for the punch (any tool in hand),
the slices, the sword's chain and heavy blow and the scythe, in singleplayer, in a client's prediction (hit-stop, sparks)
and on the server, which casts the ray the `Attack` intent carries (the selection's own head ray,
`Camera.LastAimDirection`, so the third-person crosshair counts too). `SwingAim` casts that ray: a block it meets nearer
(along the ray) than the mob's aim point takes the click, however much of the mob shows past the block's edge, and a tool
mines it. The forgiving cone or hemisphere stands when the ray rests on any mob (its body grown by the label's
`HudConfig.LookLabelMobMargin`), meets no block within `World.InteractionReach`, or meets one behind the mob (the floor
or wall behind it); and for a mob whose feet the ray only just misses: it came down on the top of the floor the mob
stands on (at most `CombatConfig.AimFloorStep` over its feet, anything higher is cover) within
`CombatConfig.AimFloorMargin` of its body. A mob right under the crosshair is struck even when its aim point is hidden
or outside the cone (`Mob.RayMeetsBody`). A sweep that goes to one mob takes every other one it reaches along; a cone
takes only those the crosshair leaves it. Blocks that do not block sight (plants) and fluids never shield a mob
(`visual-examples/aim-behind-rock.json`).
`Mining.EntityDamage` is the bare-hand baseline (1) an item
overrides with its `entityDamage` (primitive tools 2, copper tools 5, obsidian dagger 7). The obsidian
blade (`attack: "slice"`) instead swings a two-phase sweep (`BladeAttack.UpdateSlice` + `SliceCombo`): each
swing hits the nearest two mobs in a forward hemisphere of the same reach with line of sight, the
buffered return swing is at half power, and the damage lands at the swing's impact frame rather than on
the click, with the arm and blade carried across the front by `PlayerModel`. The iron sword
(`attack: "sword"`) is the long blade: `BladeAttack.UpdateSword` runs `SwordCombo`, a chain of
three swings (`SwordSwing`: the cut, the back cut, the chop). *A combo goes on only on a release in time* (every blade):
`HeavyCharge` calls a press let go within `CombatConfig.HeavyTapSeconds` a click, and only a click continues a chain,
buffered when let go while a swing plays and still good within `SwordCombo.ChainWindowSeconds` of the last swing's end; a
later one starts over at the cut. A press held longer never adds a combo swing, so holding a dagger's button swings it
once (its first swing starts on the press, since it has nothing to charge). A scythe has no combo: holding it sweeps on. Each swing has its own rules in `SwordSwings`: the cut and the back cut
sweep the forward hemisphere for the nearest `SweepTargets` mobs (the back cut at reduced power), the
chop takes only the one mob in the punch cone at the highest power (`Combat.SwordDamage`) with a
double shove and the heaviest hit-stop, and each has its own length and impact frame
(`PlayerModel.SwordDuration`/`SwordImpactProgress`), so the chain paces itself. All three blade
paths land through one `LeftClickAction.StrikeNearest` (nearest first, `Combat.GatherTargets`) and
`MobStrikes.StrikeMob`, whose shove speed a chop doubles. A sword with a `heavy` block (`Item.Heavy`, a `HeavyProfile`:
charge seconds, damage factor, stamina cost; every sword has one, the two-handed cinder sword the slowest and biggest)
charges on such a hold, at once when idle and as soon as the swing still playing is over otherwise (the charge counts
from there): the blade goes up overhead
(`PlayerModel.StartSwordCharge`, which holds the `SwordSwing.Heavy` swing at the top of its wind-up,
`SwordMotion.ChargeHoldProgress`) while the stamina could pay the blow, slowing the walk to
`HeavyChargeMoveFactor` (`Camera.ChargingHeavy`), and a release while it is up always brings it down
(`BladeAttack.BringDown`, `SwordCombo.BeginHeavy`, `ReleaseSwordCharge`) on up to `SwordSwings.HeavyTargets` mobs in the
punch cone. *The blow is as strong as its charge*: the share of `chargeSeconds` it was held (`HeavyCharge.Share`, 0..1)
raises its damage evenly from `CombatConfig.HeavyUnchargedDamageFactor` (an ordinary cut's worth) to the blade's
`damageFactor` (`HeavyProfile.DamageFactorAt`, through `Combat.SwordDamage`), its shove and hit-stop from a cut's to the
biggest of all (`SwordSwings`), and its stamina from nothing to `staminaCost`; a pool that ran low while charging weakens
the blow to the share it can still pay. Only a full charge breaks a mob's guard (`LeftClickAction.BlowOf`). A blade let go
before it reached the top finishes rising first, so nothing pops and the blow lands no sooner than its wind-up allows. A
switched item or a raised guard lowers it unstruck. A hold let go before the blade went up starts the chain over at the
cut, or does nothing while a swing still plays. The chain starts over at the cut after a heavy blow too
(`visual-examples/sword-early-release.json`). On the server `BladeCharge` caps the share a client
claims (see "Attack" in `multiplayer.md`). A sword's `swingSeconds` (the two-handed jaw blade) is the length of its first cut and stretches
its whole chain and heavy blow alike (`Combat.SwordPace`). A slice blade's `swingSeconds` sets its own swing
length (`Combat.SliceSeconds`; the daggers swing quicker than the shared `PlayerModel.SliceDuration`), which the
animation, the server's pacing and `WeaponPace` all read (`HeavyAttackTests`; DevStudio's `heavy` mode). A mob mid-attack (`Mob.IsMidAttack`: a rigged mob's attack or throw clip is playing) takes the damage but no shove, so a hit never knocks it out of reach of its own swing.

**Whips** (an item's `whip`, `"attack": "whip"`, `Whips/WhipProfile`, tuning in `WhipConfig`): the click is held. Up to
`windupSeconds` (1) the whip is wound up, and letting go in it cancels, with no blow and nothing spent. From there on letting
go sends the lash, for `WhipConfig.EarlyDamageShare` (35 %) of the damage at once rising evenly to all of it at `fullSeconds`
(2), where it goes by itself. The lash takes `LashSeconds` (0.16) to reach its end and the blow lands there, aimed anew at
that moment; after `RestSeconds` (0.24) a button still held winds up again, so a full cycle is 2.4 s (`WhipCharge`, the
hold; `WhipAttack`, its driver, a component of `LeftClickAction`). A switched item or a raised guard drops it, a lash in
flight keeps the hotbar on the whip, and winding up walks at a charging blade's pace. A whip mines nothing and cuts no plants.
- **One target** (`WhipAim`, one rule for the blow, the prediction, the server and what watchers see): the nearest mob the
  aim meets within the whip's range, up to `AimMargin` beside its body, with nothing between the eye and it. A block on the
  aim ends the lash. The local player's aim is the way from the eye to what the crosshair rests on (`WhipAim.WayTo`): a
  shoulder camera's own way, sent from the head, would pass beside the mob under the crosshair. `WhipEnd.Tip`, where the lash
  is drawn to, is on the struck body's skin (with nothing met,
  `MissSink` under the aim: on the crosshair it would seem to touch what stands out of range), and the tip's model ends there (`WhipProfile.TipLength`), so nothing of a lash is
  drawn past the range. The blow is an ordinary melee one (`World.LeftClick.Whip.StrikeFor` through `StrikeMob`: guards, armor, parts, `onHit`) with
  `ShoveShare` of a punch's shove.
- **The look**: `WhipPose` is the body's clock (carried, raised, lashing, returning), read by `PlayerModel` as a
  `BladeSwingFrame` like any swing. `WhipGuide` gives the lash's curve for it: loops hung from the fist (in first
  person, where the fist is out of view, smaller ones from the handle's upper end: `WhipHold.FirstPerson`), a trail that follows
  the handle round behind, a bend that rolls from the handle to the tip and lies on the lash's end at the crack, then a sag
  gathered back in. `WhipChain` leads one point per segment end along it on springs, stiff at the handle and slack at the
  tip, over the ground and clear of the holder's head. `WhipShape` lays the item's segment, knot and tip models along the
  points, thinner toward the tip, and `WhipPass` draws them (the local one's shadow too). `WhipLashes` holds every player's
  lash with its creak, swish, crack or thud, pitched by `soundPitch`.
- DevStudio's `whip` and `whip cancel` modes, `visual-examples/whips.json` and `whip-reach.json` (a dummy inside and one outside the
  range), `WhipServerTests`, `WhipReachTests`.

**A blade that slays** (an item's `slays`, the creative-only `death_scythe`): `StrikeMob` calls `Mob.Slay` (what `/killmobs`
runs) in place of `TakeDamage`, so no guard, armor, ward, sleep, phase threshold or second pool counts, no slime splits, and the
mob's manager runs its death as for any kill (loot, quest credit, a boss's defeat). It takes tamed animals too, and the ambient
critters no other blow finds, which come last in a sweep (`Combat.CanStrike`, `GatherTargets`). Spared: a tamed companion
(`Animal.IsUndying`), a ridden mount, whatever no swing reaches (a worm under the sand), and a training dummy, which takes
plain damage. A forest ent slain asleep wakes and dies a moment later (`ForestEnt.Slay`).

A larger slime is pushed less: every shove (a punch, a slice, a grounded player walking into it) is
divided by its body scale (`SlimeSize.ShoveSpeed`, applied in `Slime.Shove`), while a split child's
launch (`Slime.Pop`) is not. A larger slime also hops higher and farther after
a longer crouch: the hop's vertical and horizontal launch speeds and the crouch time are the size-1
ones times the body scale to `SlimeHopLiftExponent`, `SlimeHopReachExponent` and
`SlimeHopWindupExponent` (`SlimeSize.HopLift`/`HopReach`/`WindupScale`, read by `Slime.HopVelocity`
and the squash spring's windup). The largest size (`SlimeMaxSize`, 4) is the rare
**giant**: `SlimeSize.Roll` takes the last step into it with only `SlimeMaxSizeChanceFactor` of the
usual threshold, so it is rarer than the size below it in every light, and it
splits into that size like any other; `visual-examples/slime-sizes.json` stands it beside the other
three. **Slime sounds**: a hop plays `slime_jump` (a random clip of `slime_jump_1`/`_2`) through `SlimeManager.PlaySound` at the slime (set where the slimes are simulated: singleplayer plays it, a server sends it to the players near it, and a client's mirrors never sound, see "World sounds"); a landing plays `slime_land` and the body that hurts a player `slime_slap`; a landed hit plays `slime_hit` and a killing one `slime_death`, through the slime's `HitSoundGroup`/`DeathSoundGroup`. **Cave slimes**: slimes also spawn on dark cave floors in the same ring
(`MobSpawner.TryFindCaveSpawn`, any biome): each try scans a column down from a random height within
`SlimeCaveSearchHalfHeight` of the player's feet for at most `SlimeCaveScanDepth` cells and takes the
first solid floor under two clear, dry cells, if it lies at least `SlimeUndergroundDepthBlocks` under
its column's surface, its standing cell has at most `SlimeCaveMaxSkyLight` sky light (a cell without a
published light snapshot reads as full sun) and it is not torch-lit. `SlimeManager.TryFindSpawn`
searches caves first for a player standing underground and the surface first otherwise, each falling
back to the other, and the size roll treats a cave spawn as underground (night chance); this makes the
"surface-only ring never finds such a spot" note above out of date. **Slime
merge**, the split's inverse: after its main loop `SlimeManager.Update` merges every pair of living,
same-sized slimes below the largest whose bodies touch and which have both lived
`SlimeMergeCooldownSeconds` (`SlimeMerge.CanMerge` over `Mob.AgeSeconds`, so a split's children never
merge straight back): both vanish without loot and one slime of the next size pops in midway on the
lower feet (only where its body fits), a forced spawn the hard cap always has room for since the pair
leaves first, carrying the pair's share of their pools (`SlimeMerge.MergedHealth`). Each slime merges
at most once an update; only the authoritative simulation merges, and a client sees the pair leave
its snapshot (playing their death pop) and the merged slime arrive.

The second entity is the **goblin** (`Goblin` + `Simulation/GoblinManager.cs`, owned by `World`), a short
forest raider that throws the flint it carries and then closes for a club swing. It spawns like the
slime: dry forest surface, a 20-40 block ring, under the shared natural mob cap and despawn beyond
`GoblinDespawnRadiusBlocks`. It has no light or time keying. Its **ammo** is a count of the ordinary
`flint` item, rolled at spawn (`GoblinStoneMin..Max`). The stones still carried drop as flint on death,
on top of the goblin's own loot table. A stone that misses **shatters**: it leaves no drop, so thrown
stones never pile up as pickups. The rules:
- **Stance.** With ammo, the goblin walks in beyond `GoblinThrowMaxRange`, backpedals inside
  `GoblinThrowMinRange` and holds position inside the band.
- **When it throws.** Only while grounded, so the auto-jump can never lift the throw origin over a
  wall, and only when the throw cooldown has run out. A fresh goblin waits an unjittered
  `GoblinFirstThrowDelaySeconds`, so it visibly notices the player first; later throws use the
  jittered cooldown.
- **Line of sight.** A throw needs a clear segment from `ThrowOrigin` to the player's chest
  (`BlockRaycaster.SegmentHitsBlock`). A blocked check is retried only every `GoblinLosRetrySeconds`, and
  while the line stays blocked the goblin keeps walking at the player.
- **The throw.** It aims at the chest seen when the throw starts, plays the `throw` clip, and spawns
  the stone only at that clip's `release` event (`Goblin.TryTakeThrowRelease`, one stone per release).
- **Stones.** A stone is a plain `ThrownProjectile` owned by the manager (`GoblinManager.Stones`).
  `ThrowAction.RefreshProjectiles` merges the stones with the player's throws into one projectile list,
  so they render and mirror with no
  new plumbing. A stone deals `GoblinStoneDamage` when it touches the player's body.
- **Melee.** Out of ammo, the goblin closes to `GoblinStandoffBlocks` and plays the `melee` clip when
  in reach and off `GoblinMeleeCooldownSeconds`. The damage and knockback land at that clip's `impact`
  event, and only if the player is still in reach (`TryTakeMeleeImpact` + `Goblin.Reaches`).
- **Immunity.** A creative or flying player takes no damage from stones or swings, which is what lets
  `visual-examples/goblins.json` film them from a hovering camera.
- **Movement.** Goblins auto-jump a one-block step they walked into, float in water to the chest (`FloatDepth`) and paddle, and are shoved away when they overlap the player on the ground.
  `BoxSweep` collides a solid cell whole, except an openable block's (`BlockType.OpenableById`: a door, a trapdoor), which is only its current panel boxes (`TreeWoodShape.OverlapsShape`), so mobs, drops, projectiles and debris pass an open door and stop at a shut one, and tree wood's and a `collidesByHitbox` block's, which are their drawn shape as for the player's body (a thin branch's node and tubes, a mold's slab), so a body can stand on the limb itself (how a perched bird keeps its feet on one: "Footholds and wires" below); a falling cube sweeps with `wholeCells` (it turns back into a block where it rests). The cell probes (`LedgeProbe`, the crawler pathfinder, the spawner) still read a door cell as solid, so nothing plans a path through a door; a body only walks through one that is in its way and open.
  Every ground mob (`RiggedMob.SweepBody`, `Slime`) moves through `BoxSweep.MoveBody`: while rising it sweeps Y
  first and keeps its sideways speed through a wall hit (`RiggedMob.Walk` also keeps driving the move while
  rising), so a mob flush against a one-block step climbs it instead of bouncing in place (`StepUpTests`).
The launch velocity comes from **`GoblinAim.TryLaunchVelocity`**, the low arc of the exact ballistic
solve under `ThrownProjectile.Gravity`. Always pass that constant, never a second gravity. It is an alias of `BodyMotion.Gravity`, the one gravity every loose body (drops, primed blocks, lit sticks, falling blocks, debris, goblins, slimes) falls under. The level
range of a stone is `v²/g` (`GoblinStoneSpeed` 20 against gravity 28 gives about 14.3 blocks). The
throw band must stay inside it, with margin for a chest-height target and the semi-implicit Euler drop. An out-of-range target still gets a 45-degree maximum-range toss toward it. Every
goblin number lives under `MobConfig.Goblin*`.

**Leading a moving target.** Every ranged mob (goblin, skeleton archer, cinderwitch, shardling) owns an
**`AimTracker`**: `Lock(target, chunks)` when the attack clip starts, `Track` every frame of the wind-up
(from `TickCooldowns`, or the goblin's `Update`), `Solve` at the release event. The shot is therefore aimed
from where the target is and how it moves *at the release*, never from the wind-up's first frame. The
horizontal velocity is averaged over `RangedAimSmoothingSeconds`, so a steady runner is led in full and a
player jiggling left and right is shot where they stand. `GoblinAim.TryLeadVelocity` iterates flight time
against aim point (the flight is measured to the led point), and an airborne target (a jump, a fall) follows
the player's parabola down to the ground the tracker probed under it (`LedgeProbe.GroundBelow`, at most
`RangedAimFloorScanBlocks` down); a flyer's vertical speed is not led. The Skeleton King's volley is not led.

A goblin's life has more rules than its AI. **Flee**: below `GoblinFleeHealthShare` (a quarter) of
its pool it turns and runs from the player at `GoblinFleeSpeedFactor` of its walk, never throwing or
swinging (`Goblin.IsFleeing`). **Scavenge**: a live goblin with ammo room joins
the world's drop pass as a `DropCollector` that takes only flint (`GoblinManager.AppendCollectors`,
`AwardScavenged`, capped at `GoblinStoneMax`; a flint that no longer fits after a batch is returned
to the world, and a client's mirrors never scavenge). **Dodge**: a charged throw (at least `GoblinDodgeChargeThreshold`) aimed at
a goblin inside `GoblinDodgeConeDegrees` and within `GoblinDodgeRangeBlocks` makes it sidestep out of
the line while the aim holds, its side fixed at spawn (`GoblinManager.IsAimedAt`, `Goblin.Decide`). **Pack alert**: a goblin that notices a player alerts every other goblin within
`GoblinPackAlertRadiusBlocks`, which skip their first-throw delay so the pack throws together
(`Goblin.TakeJustNoticed`/`AlertPack`, `GoblinManager.AlertPackAround`). **Pack
spawning**: a ring spawn rolls one to `GoblinPackMaxSize` goblins, the rest landing within
`GoblinPackSpawnRadiusBlocks` of the found cell, each re-checked against the shared natural cap
(`GoblinManager.TryFindPackMate`). **Torches**: a spawn may carry up to
`GoblinTorchMaxCount` torches (a roll whose chance is small by day, larger at night and highest
underground), equips one while it is dark (drawn at the off hand's `ArmL` anchor through
`BodyEffect`, its flame point joining `World.FireCells` for light and embers), and drops the carried
torches on death with the flint; the count is saved (`MobData.Torches`) and sent (the mob
`NetEntity.ItemId` field) (`GoblinTorches`). **A notice pip**: a "!" billboard
pops over a goblin's head the moment it first spots a player.

**Goblin camps** (`Simulation/Camps/GoblinCamps.cs`, owned by `MobDirector`, ticked after the goblins on authoritative
worlds only; tuning `MobConfig.GoblinCamp*`): once the night is dark enough (`GoblinCampNightFactor` of
`DayCycle.NightFactor`), every `GoblinCampCheckSeconds` a roll of `GoblinCampChancePerCheck` may pitch the night's one camp
(the day clears it), far from a random player (`GoblinCampMinDistanceBlocks..MaxDistanceBlocks`, inside the despawn
radius) on the dry surface the ring spawns take and with bare air over its ground, so a player exploring at night
stumbles on it. A camp is its fire first: a full `branch_pile` placed through `BlockPlacer.PlaceBlockAtFace` (every
placement hook runs, the cell journals to clients) and lit with a first branch that burns `GoblinCampFireSeconds`
(`CampfireManager.Ignite(x, y, z, firstBranchSeconds)`, then it burns down like any campfire); no fire, no goblins. Then
`GoblinCampMinGoblins..MaxGoblins` goblins rise on dry spots `GoblinCampRingMinBlocks..RingMaxBlocks` round it (forced
spawns, never past the hard cap; the ring search lets the fire's own light through, `shunLight: false`, since it lights
every spot round it), each carrying a torch, lit at night, led by the camp's **goblin chieftain** (below), and wandering
about the fire (`Mob.WanderAnchor`:
its wander goals are picked round the fire instead of where it stands) until one notices a player and the pack joins in.
The anchor is not saved and the camp keeps no record: after a reload, or once the goblins despawn, the fire is just a
campfire. The `goblincamp` scenario op pitches one at once (`MobDirector.PitchGoblinCamp`);
`visual-examples/goblin-camp.json` (`VOXEL_TIME=1494`).

**Goblin chieftain** (CB-12; `assets/data/entities/goblin_chieftain.json`, `Goblin.IsChieftain`): a
miniboss using the same `Goblin` class. Its `goblin_chieftain.bbmodel` has a red crest and bone pauldrons.
`tools/generate-goblin-clips.py` generates both rigs and adds `guard` and `guard_break` to the chieftain.
Its entity file sets a larger `scale`, about four goblins' health, harder blows via `damage`, an obsidian dagger
(`held`), a wooden shield (`offhand`) and its own loot table. It carries no stones or torches and never flees.
It raises the shared mob guard (`guard: "chieftain"`, `MobConfig.ChieftainGuard`, see "Mob guards" in
`realm-mobs.md`): `RiggedMob.TickGuard` runs in `Goblin.Update`, which holds still while `GuardHolds`, and a block
can answer with a counter-swing (`Goblin.Counter`). Its melee reach grows with its body (`Goblin.Reaches`). Every camp
pitches one first, on a ring spot by the fire (`GoblinCamps.PitchChieftain`, `GoblinManager.SpawnChieftain` /
`ChieftainCenter`); a night surface pack spawn is led by one instead, with `GoblinChieftainEscortMin..Max` goblins, at
`GoblinChieftainRoamChance` while none lives and its `GoblinChieftainRoamCooldownSeconds` is out
(`GoblinManager.RollsChieftainRoam`). It shows the goblin healthbar, may roll a champion, is saved by its kind name and
travels as `NetEntityKind.GoblinChieftain` (protocol 91).

**Sleepers** (a goblin hideout's goblins and chieftains, see "Buried dungeons" in `layers-and-structures.md`). A
`RiggedMob` whose model authors a `sleep` clip (`RiggedMob.SleepClip`; both goblin rigs, from
`tools/generate-goblin-clips.py`: flat on its back, breathing) can lie **dormant** (`Doze`): it lies in that clip, its
manager hands it no target and no wander goal, it never idle-despawns (only the out-of-play radius takes it) and it is never
saved. `Rouse` gets it up into its idle and walk (`TakeRoused` reports it once); a blow on a dormant mob is an **ambush**:
`RiggedMob.TakeDamage` multiplies it by `MobConfig.SleeperAmbushFactor` (2) and rouses it. `Simulation/Dungeons/DungeonSleepers`
(owned by `MobDirector` on authoritative worlds, ticked after the mobs) lays them down and wakes them: every
`SleeperScanSeconds` it reads the sleeper beds (`WorldGen/Structures/Dungeons/SleeperCells`, the layout cells whose block
names a `sleeper`, `BlockType.SleeperEntity`) within `SleeperSpawnRadiusBlocks` of a player and spawns the named kind
(`MobDirector.SpawnMob`, which also spawns a chieftain by name) dormant on each loaded bed still occupied
(`SleeperBed`: state bit 0 clear) that holds no sleeper yet, asleep or woken, facing a way hashed from the cell. A sleeper wakes when a non-immune player comes within
`SleeperWakeRadiusBlocks` (`SleeperSneakWakeFactor` of it while sneaking), when struck, or by an alarm: each waking wakes the
sleepers within `SleeperAlarmRadiusBlocks` of it in a cascade, and opening a chest inside a dungeon wakes every sleeper in it
(`World.Landmarks.OnChestOpened`, the one hook the singleplayer chest input and the server's chest session call, which also alarms a
tower's piles and may begin its ritual). A woken sleeper stays bound to its bed, which lays no second one down while it lives; only its death vacates the
bed, through `BlockInteractions.WriteCellState` (the edit hooks, so the bit is saved and sent), and it never lays another. One
that leaves play alive, asleep or awake (it despawns once every player is far off, a dead player's respawn included), leaves
its bed occupied, which lays it down again; so a sleeper is never saved, woken or not (`RiggedMob.IsSleeper`, set by `Doze`). On the wire a goblin's item field carries `Goblin.DormantNetBit` over its torch count
(`Goblin.NetItemField`, protocol 134), which a client mirrors (`RiggedMob.MirrorDormant`). DevStudio's `sleep` mode lays any
such model down as a mirror would. `DungeonSleepersTests`, `NetworkEntitySyncTests`;
`visual-examples/goblin-hideout.json` films the stash's chieftains asleep and waking.

Every mob shares three more hazards. **Fall damage**: `Mob.NoteLanding` bills `MobFallDamage.Damage`
over the drop its impact speed implies — free up to `Mob.SafeFallBlocks` (plus a slime's own hop
peak), then `MobFallDamagePerBlockShare` of the pool per whole block, nothing when the feet were in
water. **Lava**: `Mob.UpdateHazards` with `MobLava.BodyInLava` deals a pool
share every `MobLavaTickSeconds` with the hit flash, a death it causes rolling loot as usual. **Drops and harm ahead**: the next section.

### Keeping out of harm

A mob that moves by itself treats what would hurt **it** as closed ground (`src/Entities/Hazards/`, tuning `HazardConfig`):
lava, a block fire, a lit campfire, thorns that prick mobs, water for a mob weak to it, and a drop of more than
`MobLedgeMaxDropBlocks` unless its target stands below (with no lava at the bottom). `Mob.Harm` (`MobHarm`) is the one
answer both the hazards that bill it and the steering ask, so an immune mob walks straight through. All of it reads the
live cells (dug pits and caves count, an unloaded cell is a bottomless drop) and runs on the authoritative side only;
clients mirror the bodies. Other water closes nothing: mobs float and do not drown.
- **The look ahead** (`HarmProbe.IsClosed`, also `Mob.IsLedgeAhead`), every step: one column `MobLedgeProbeBlocks` past the
  body, a little farther at speed, and the body's box there. Lava that does nothing to a mob is open only flush with the
  ground, so it can climb out on the far side. A body
  sunk in a fluid is judged from that fluid's top cell, where it climbs ashore (`HazardBody.LevelIn`); a plant standing in
  water counts as the water.
- **The way round** (`HazardSteering` in `RiggedMob.Walk`): only a closed way pays for a `HazardSearch`, A* over the columns
  within `SearchRadiusBlocks`, at most `SearchMaxCells` of them, to the first good ground past the harm. All mobs of a
  world share `SearchesPerTick` (`ChunkManager.HazardSearches`, refilled by `MobDirector.Update`). A found way is walked
  to its end (the mob faces it, unless an attack plays); a failed search is not repeated for `RetrySeconds` and longer.
  With no way round the mob stands at the edge facing its target, still striking and shooting. A stroll picks another goal,
  and a mob in flight turns aside along the edge.
- **In harm already** (shoved, or the ground caught fire): it makes for the nearest good ground, through harm where it must,
  whatever else it wanted, and keeps to that ground until it stands there: a leap out does not turn back in the air.
  Knockback itself is not softened.
- **Quicksand and deep mud** (`MobHarm.Mire`, `Mob.SinksInMire`): a walking mob that is not `mireProof` goes round it like any harm, and
  one shoved in sinks by the player's own rule (`MireRules`, "Quicksand and deep mud" in `player-systems.md`), slowed, and works its
  way up the bank as it makes for good ground; with its head under it suffocates.
- **Rushes** (`RiggedMob.IsCommitted`: the scarab's and the moss boar's charge) stop at the edge but do not bend; a leap or
  a pounce in the air is not steered.
- **Other movers**: a slime asks where its next hop may land (`HazardSteering.Landing`) and sits it out when nowhere; a
  flyer or a swimmer drops the part of its velocity that leads into harm and climbs (`HarmProbe.AvoidInFlight`); a
  crawler's path skips harmful footholds (see "Getting unstuck" in `realm-mobs.md`). A ridden mount goes where its
  rider steers.

Tests: `HazardAvoidanceTests`; scenario
`visual-examples/hazard-avoidance.json`.

### Modeled, not wired

Some entities have an entity file, a Blockbench model and clips but **no class, spawn rule, loot or wire kind**: they
load and show in DevStudio's ENTITIES tab, and nothing in the game raises them (none right now: the crab, the Magma
Elemental, the corpse bloom, the centipede and the sea life have since been wired; their models are still described
here). The first three were built in
Blockbench through its MCP plugin (no generator, the skin embedded; `USER_TODO.md`), face -Z, stand on y = 0 and have
no rest rotations, so parts the clips fold lie flat along an axis.
- **Crab** (`Crab`, `crab.json`, hp 14; see "Wildlife"): the beach's neutral mob, about one block across. `Body`
  holds `EyeL/R` and the claws `ArmL/R` > `ClawL/R` > `PincerL/R` (the pincer is the upper, moving finger). The legs
  follow the crawlers' contract (see "Spiders" in `realm-mobs.md`): top-level `LegR1..4` (+X) and `LegL1..4` (-X)
  along X with a `...Lower` child, so they can be clip-driven or solved. Clips: `idle`, `walk` (forward), `scuttle`
  (sideways toward +X; play it backwards to go the other way), `pinch` with `impact`, `threaten` (a loop: claws up,
  the body reared), `hurt` and `death`. Only `idle`, `walk`, `scuttle` and `death` key the legs. The game plays
  `idle`, `walk`, `threaten` (once, as an action), `pinch` and `death`; `scuttle` is unused (`plans/TODO.md` `P-61`).
- **Forest Ent** (`ForestEnt`): the forest's hidden boss (see "Forest ent" in `tower-and-bosses.md`): an oak on the block grid
  asleep, a face, two arms and four root legs awake.
- **Old Bloom** and **Antlered One** (`OldBloom`, `AntleredOne`): the Lost Garden's bosses (see "Lost Garden bosses" in
  `realm-mobs.md`). The Bloom is about 5 blocks tall and 10 wide with its roots: a stalk with three hearts under guard
  petals (`Guard_n`), a crown of seven petals (`Petal_n`) and lantern tendrils; a dead heart's part gives way to its dark
  twin (`HeartDead_n`). The stag stands about 9 blocks to the tops of the trees it has for antlers (`AntlerR/L`), its front
  bark and stone, its rump an open glowing wound: the weak side. Both rigs also hold the things their attacks raise.
- **Magma Elemental** (`MagmaElemental`, `magma_elemental.json`, hp 4300, `fireProof`, weak to frost): the volcano
  dungeon's living-magma boss (see "Volcano dungeon mobs" in `realm-mobs.md`), about 6 blocks tall on a 3-block foot of melt (`foot_1..3`, three more tiers of the skirt, each wider and a little turned, the last widest where the lava cuts it, their sides cut from the skirt's own plates; and `waist_core`, which closes the joint of waist and skirt in a lean; both built by `tools/build-magma-elemental-foot.py`; the rig is drawn `StandRise` over
  the lava, so the foot reaches down into it), legless: a molten column on a flared, stepped foot, a plated chest with a glowing core, a basalt-framed head and long clawed arms.
  y = 0 is the lava surface and the model has no puddle of its own: it stands in the real lava, its base reaching 8 px
  under it, and the lava shows where it is (the lava stirs, see "Volcano dungeon mobs"). Top-level `Body` rises and
  sinks as a whole; under it `Base` > `Waist` > `Chest` > (`Crest`, `Head` > `Jaw`, `DripL/R`, `ArmL/R` >
  `ArmLowerL/R` > `HandL/R`), the arms lying flat along X. `idle` and `hurt` were authored in Blockbench; every other clip is written by `tools/generate-magma-elemental-clips.py` (poses as arm
  triples, left-handed twins mirrored, re-runnable): `under` (the loop while down: the whole body far under the surface, nothing shows), `entrance`
  (one fist, then the other, hauls it out; events `surface`, `roar`), `emerge` (`surface`) and `submerge` (`sink` as
  the lava closes over it; it ends on the pose `under` loops on, so dive, glide and rise chain without a pop), `slam_r`/`slam_l`, `crush` (a feint before the fall), `sweep_r`/`sweep_l`, `smash`, `surge` (fists
  plunged in, then thrown wide) and `erupt` (arms raised, torn down), each with one `impact` event that is the moment
  its ground marks strike, `lance` (a fist cocked, then thrust out) and `geyser` (fists raised, then held in the lava)
  likewise, `barrage` (five quick heaves, `release` to `release5`), `spit` (three heaves: `release`, `release2`, `release3`), `slump` into the `spent` loop
  (propped on its fists), `enrage` (`roar`) and `death` (swells, bursts at `burst`, stands rigid, cools and sinks; `sink`,
  `gone`). `MagmaElemental.ValidateContent` requires every one. There is no `walk`.
- **Corpse Bloom** (`CorpseBloom`, `corpse_bloom.json`, hp 96): the jungle's rooted poison plant, a wildlife species that never
  moves. Shut on its `closed` loop until a player is within `BloomWakeRangeBlocks` (it opens to `idle`, and shuts again
  `BloomCloseDelaySeconds` after the last one left; the open bit rides `Animal.Posture` so a mirror matches); with a clear
  line within `BloomTriggerRadiusBlocks` and off its cooldown it plays `spew`, and at `impact` a burst hits every target in
  `BloomBurstRadiusBlocks` for `BloomBurstDamage` and the `poison` effect and leaves a **cloud** (`CloudActive`) in
  which `WildlifeManager.PoisonInCloud` re-poisons, every `BloomCloudPulseSeconds` for `BloomCloudSeconds`, every
  player (`CloudReaches`) and every mob of the world (`CloudHolds`, over `World.Mobs`), authoritative only. Immunity is
  data: an immune player is never billed, and a kind whose entity file lists `poison` under `immune` (the bloom itself,
  the dragonfly) refuses it in its effect set. The cloud is drawn as purple `FireParticleKind.Miasma` puffs
  (`AmbientEffects.UpdateBloomClouds`, never on a server) shed across its reach at `ParticleConfig.MiasmaPerSecond`
  times `CloudStrength` (1 at the burst, falling to 0), so it thins as it fades; the poison keeps its full reach until
  the cloud ends, and the cloud ends with a dying bloom. `Posture` carries the open bit and, above it, the strength
  in 7 steps, so a client's mirror sheds the same cloud. Framed in `visual-examples/corpse-bloom-cloud.json`. Model: `Base` > `Bulb` >
  `Spadix` > `SpadixTip`, and under `Bulb` the petals `PetalN/S/E/W`, each with a `...Tip`, lying flat outward. Each petal has a green outer face and a spotted red inner face.
  Clips: `idle` (open), `closed` (a loop: the bud shut, the ambush pose), `spew` with `impact` (the petals gulp
  shut, the bulb swells, the burst is the `impact`), `hurt` and `death`. The bulb's swelling is a scale track.
- **Giant Centipede** (`Centipede`, `centipede.json`, hp 120): a wildlife species that runs a player within
  `CentipedeNoticeRangeBlocks` down on `walk` and bites, with their chest within `CentipedeBiteReach` of its head
  (from any side), at the `bite` clip's `impact` for `CentipedeBiteDamage` and `venom`. It always leaves 1-3
  `centipede_hide` (`loot/centipede.json`, a champion more), tanned into the centipede set (see "Leatherworking" in
  `recipes-and-metalworks.md`). **The one simulated body is
  its head**, a cube of `CentipedeBodySize` that **crawls like the spiders** through the shared `CrawlDrive` (see
  "Spiders" in `realm-mobs.md`): it climbs what it walks into instead of jumping, rounds ledges, walks walls and
  ceilings, leaps and plans a path when the chase stalls, is knocked off a wall by a blow and never takes fall
  damage. At full speed the head turns no tighter than `CentipedeTurnRadiusBlocks` (`SurfaceCrawler.MaxTurnSpeed`).
  **The body trails the head's path**: `CentipedeSpine` remembers where the head has been and the up it had there
  (a sample every `CentipedeTrailSpacingBlocks`) and stands each joint (`CentipedeRig`: `Head`, every `Segment<n>`,
  `Tail`, read from the model) its link distance further back along that trail, so the body bends through a turn and
  drapes over a ledge and up a wall segment by segment; `Centipede.PoseParts` poses every part on its joint's root,
  and a straight body is exactly the rigid pose. The chain follows on the simulation (`Locomote`) and on a client's
  mirror (`AnimateMirror`) alike, each from its own head, so nothing about it is saved; a head that jumps farther
  than the body is long lays it out straight again. The segments do not collide with blocks, but **a blow lands on
  any of them** (`OverlapsBox`, `RayMeetsBody`, `AimPointFrom` test every joint), on the one health pool. On the wire its posture
  byte is the face the head holds (`CrawlDrive.SurfaceIndex`) and its yaw the heading's angle on that face
  (protocol 67). DevStudio shows the clips on the straight body. Legs are clip-driven; solved legs are `P-63`.
  Tests: `JungleWildlifeTests`. `visual-examples/centipede-turn.json` films the body through
  a turn, `centipede-climb.json` a climb up a pillar (both `VOXEL_TIME=147`). Model: `Head` (with `MandibleL/R`, `AntennaL/R` > `...Tip`),
  `Segment1..10` front to back and `Tail` (with `TailProngL/R`), all top-level, each group's origin on the body's
  axis at the part's joint or center, 6 units apart, so the chain places every part by its origin. Each segment
  owns one leg pair as children, `LegR<n>` and `LegL<n>` with a `...Lower`, shaped like a crawler leg (along X,
  the knee straight out from the hip) for `LegIk`; a clip-driven centipede plays `walk`, a traveling wave whose
  pairs step 0.14 of a cycle apart. Clips: `idle`, `walk`, `bite` with `impact`, `hurt` and `death`.
- **The jungle at zone 4 (PR-11, after the pyramid since 2026-12-27).** The jungle is made for bronze with good trinkets, up
  to silver (see "Progression pacing" in `recipes-and-metalworks.md`): its natives carry `homeTier` 2, the centipede
  (hp 120, bite 41) and the corpse bloom (hp 96, burst 36, a 12 s cloud) sit there, and two predators join the jungle's spawn table (`WildlifeSpawnRules`):
  - **Jungle Stalker** (`JungleStalker`, `jungle_stalker.json`, hp 102, `WildlifeConfig.Stalker*`): a big cat that hunts
    whoever comes within its notice range. It creeps up with no health bar (`ShowsHealthbar` waits for `IsRevealed`:
    hurt, or after its first pounce); within `StalkerPounceMinBlocks..StalkerPounceRangeBlocks` with a clear line it plays
    `crouch` for `StalkerCrouchSeconds` (the tell), then leaps (`StalkerPounceSpeed`, `StalkerPounceLift`) on `pounce`
    and the manager bills `StalkerPounceDamage` at its `impact` to whoever is in reach; then it runs off for
    `StalkerRetreatSeconds` before it stalks again. Drops hides.
  - **Venom Spitter** (`VenomSpitter`, `venom_spitter.json`, hp 72, immune to venom and poison, `WildlifeConfig.Spitter*`):
    a poison toad that hops away inside `SpitterKeepAwayBlocks`, in past `SpitterSpitRangeBlocks`, and between them
    spits (`spit`, at `release`) a venom glob (`WildlifeManager.Globs`, mob missiles drawn and mirrored like the rest)
    that deals `SpitterGlobDamage` and venom on a hit; one that splats on the ground (`MobMissiles.Landings`) leaves a
    puddle (`WildlifeManager.Puddles`, authoritative only) that envenoms whoever stands in it every pulse while it lasts,
    and breathes the bloom's miasma (`AmbientEffects.UpdateBloomClouds`).
  The spitter inflates its throat sac on the jaw track before release. Both rigs and the cat skin come from
  `tools/generate-jungle-mob-models.py`. The spitter keeps its hand-painted skin. Network
  kinds 31 and 32 (protocol 81). `visual-examples/jungle-predators.json` (`VOXEL_TIME=147`).

### Wildlife

The stag and both stalkers use 256×256 skins beside their models. The other mammals embed their skins.
For mob textures, use the sandworm's plates as a contrast reference. Keep neighboring shades close on fur,
scales and shells, with stronger accents for eyes and distinctive markings. Check the result in DevStudio
and daylight. The checked-in PNGs include palette and pattern edits beyond the original generators, so
compare new exports with the live skins before replacing them. Both boars
carry their curved tusks on the animated jaw. The bats use cutout membranes on the arm bones.

The animals of the wild are `Animal`s (`Entities/Wildlife/`): `RealmMob`s that are not hostile by nature, run by one
`WildlifeManager` (a `RealmMobManager<Animal>`). `WildlifeSpecies` is the one table of them: a `WildlifeSpeciesInfo`
row per `WildlifeKind` in the kinds' order (entity name, factory, content contract, body size, flies or swims, and for
a critter its hours and group), so the manager, the spawners, the saves, the client mirror, the renderer and DevStudio
take a new species from it instead of naming it; adding one means a class (or a new kind of a shared one: `Fish`,
`Moth`, `Beetle`, `Firefly`), a `WildlifeKind` and its row, a spawn rule (`WildlifeSpawnRules`, or
`CritterSpawnRules` under the surface), a `NetEntityKind` after the last one and its numbers in
`Config/WildlifeConfig` (`WildlifeSpeciesTests` holds the table to the kinds, the bodies and the wire).

- **In the water.** A floating walker sits **in** the water, not on it: its feet rest `MobFloatDepthShare` of its height
  under the surface (`Entities/FloatDepth`, `RiggedMob.RestingDepth`), belly under and head out, and where the water is
  shallower than that it stands on the bottom and wades. Every walking `RiggedMob` (goblins and the realms' mobs too),
  the slimes, the crawlers off a wall and a ridden ground mount share the one share. `RestingDepth` is 0, on top of the
  water, for a flyer that came down (the duck), a dead swimmer and the water strider. Pressed against a bank it jumps
  out. A client mirrors the server's height. `visual-examples/mob-float.json` (`VOXEL_TIME=147`).
- **Budget.** Animals fill their own cap beside the hostile one (`IMobPopulation.IsWildlife`, `MobCaps.WildlifeCap`:
  `WildlifeConfig.WildlifeCap` per player, scaled like the natural cap, with its own `WildlifeSpawnHaste`), so a herd
  never takes an enemy's place nor the other way round; both still count toward the one hard cap. The critters among
  them fill a third budget (`IMobPopulation.LivingCritters`, `MobCaps.CritterCap`: `WildlifeConfig.CritterCap` per
  player, `CritterSpawnHaste`) and are left out of the animals' count, so a swarm never takes a herd's place either.
  The hostile kinds (rats, the giant scarab: `HostileCap` in their table row, `WildlifeSpecies.FillsHostileCap`) are
  animals for their wiring only: they fill the hostile natural cap (`IMobPopulation.LivingUnderHostileCap`) and the
  local crowd cap, spawn through `WildlifeManager.PlaceHostile` and despawn when idle like any enemy (`MobCapTests`).
- **Spawning.** Each spawn turn searches a dry surface column in the `SpawnMin..MaxRadiusBlocks` ring around a target
  on the surface (`MobSpawner.TryFindSurfaceSpawn`, leaning toward its heading like every ring), picks the species
  for the column's biome and whether surface water is near (`WildlifeSpawnRules.Pick` over
  `MobSpawner.SurfaceBiomeAt` and `IsNearSurfaceWater`: deer in forest, taiga and steppe; boars in forest, taiga and
  savanna; the rare dire boar in forest and taiga; the brown bear in the forest and the polar bear on the frozen wasteland and, fewer, in the taiga (two rules of one species); cows in forest and steppe and buffaloes on the tundra, both in small
  herds; ostriches in the savanna, in flocks of `OstrichGroupMin..Max`; moose in the taiga, alone or in twos; mountain goats on every mountain and, fewer, on the taiga's ordinary ground (two rules of one species); camels in the desert, sparsely on dry sand and far more often by its
  water, two rules of one species whose weights add up beside water (there is no oasis tag: an oasis is a desert column with
  surface water near); the scorchback and the fire salamander on Charred land only; crows on any land; dragonflies only at the waterside; crabs only on a beach, a rule's `Beach` flag: `MobSpawner.IsBeach`, sand or gravel in the `TerrainGenerator.IsBeachHeight` band with surface water near; the panda only in a bamboo forest, a rule's `Grove` flag: `MobSpawner.IsBambooForest`). A **mountain column** (`WildlifeSpawnRules.IsHighland`: ground at
  or above `TerrainGenerator.MountainRockHeight`, where the biome's cover gives way to bare rock and snow) hosts only
  the rules marked `Highland` (deer, crows), so a peak whose dithered biome still reads jungle never spawns a centipede;
  the surface scorpion keeps off mountain columns the same way. It then places
  that one animal (never a group), its body only where it fits (`BoxSweep.IsColliding` at
  `MobSpawner.StandingCenterY`, a flyer `AirSpawnLiftMin..MaxBlocks` up in the open air). An animal fades out only when no
  target keeps it in play (`MobTargets.OutOfPlay`); it never despawns for idling, the hostile kinds apart
  (`RealmMobManager.DespawnsWhenIdle`). The fire wisp has no biome rule: `WispSpawnChance` of the turns search for
  open lava instead, before the underground check, so a cave pool raises one too (see **Fire wisp**).
- **Reacting.** The manager hands an animal a target only when it heeds the players near it (`Animal.Heeds`, judged
  against the nearest non-immune one, so a creative or flying player concerns nobody); otherwise it wanders and its
  idle habit plays (`Animal.IdleTick`). `RealmMob.FacesTarget` (false while fleeing: it faces the way it runs) and
  `RealmMob.ActsThroughAction` (an idle clip does not hold it still) are the two hooks this needs.
- **Gaits.** A walker with a run clip switches its locomotion pair by its speed with hysteresis
  (`Animal.ChooseGait` over `EntityAnimator.SetGait`, which fades between pairs), on the server and on a mirror
  alike since only the velocity is read; breaking into the run cuts an idle clip short (`EntityAnimator.CutAction`).
  Its other clips are counted actions (`RealmMob.StartAttack(variant)`), so the attack count replays them on clients.
- **Sleep.** A species whose model authors a looping `sleep` clip (`Animal.SleepClip`: the deer, both boars, the
  crow, the dragonfly, the scorchback, the fire salamander; the sea's animals, the corpse bloom, the centipede and the fire wisp have none) sleeps at
  night; the clip is the opt-in, no code names the species. `MobDirector` hands the manager
  `DayCycle.NightFactor`, and `WildlifeManager.PickTarget` ticks each animal's `AnimalSleep` (`Animal.TickSleep`)
  before asking whom it heeds. Each animal rolls its own bedtime in `SleepNightFactorMin..Max`, so a herd lies down
  one by one through the dusk, and gets up once the night has thinned `SleepWakeHysteresis` below it. Drowsy
  (`IsDrowsy`) with nobody to mind, a walker stops its stroll and its habits; standing still, grounded and calm
  (`RestsEasy`: no clip running, a deer not fleeing, a boar, bear, crow, scorchback or salamander not angry, a scorchback not a
  ball) it lies down: the `sleep` clip becomes its whole locomotion pair, eased in over `SleepSettleSeconds`
  (`EntityAnimator.SetGait`'s blend time), and it is back on its feet in `SleepRiseSeconds`. A drowsy flyer's
  air time is up at once: it flies to its perch, lands, sleeps sitting and does not take off until morning.
  Asleep it is handed no target (a sleeping dire boar or dragonfly lets a passer-by be), plays no habit and makes
  no call (`WildlifeCalls`). It wakes with the day, to any blow (and then reacts as its species does), when its
  ease ends (a flock call angers a crow), or when a target a hit could hurt comes within `SleepWakeRangeBlocks`
  of it (a sneaking one only within `SleepSneakWakeFactor` of that); startled awake it stays up
  `SleepRestlessSeconds`. A **nap** (`Animal.Nap`, `AnimalSleep.Nap`) is the same rest by day: for its seconds the
  animal wants to lie down as if drowsy, on the same rules (at ease, undisturbed, roused by a blow or a step near,
  which also ends the nap), and gets up when it is over; a grazer whose `GrazerTuning.RestShare` is above 0 (the camel)
  naps for `GrazerRestMin..MaxSeconds` in that share of its idle habits instead of grazing. A mirror needs nothing new:
  a nap rides the same asleep bit. `visual-examples/wildlife-sleep.json` (`VOXEL_TIME=840`, dusk).
- **Shut eyes.** Whatever sleeps shuts its eyes: groups `LidR` and `LidL` under the head, made by `tools/eyelids.py`
  (`close`) for the generators, or by hand in a model without one. A lid is modeled at half size inside the eyeball, so it
  is out of sight in every clip that does not key it, and the clip it sleeps in (`sleep`, the bats' `hang`, the Antlered
  One's `dormant`) scales it to 2, a little larger than the eye. It comes out of the eye only near the end of the blend into
  sleep and is gone in the first moments of the blend out of it, so a blow opens the eyes at once. The panda, the moose and the dinosaurs
  have lids of their own that also blink. Without any: the dragonfly (an insect), the thornling (it sleeps underground) and the
  garden statue (its lids are carved shut, and its lit eyes go out).
- **Strikes.** Every attack lands through one shape: `Animal.TryTakeStrike` (the clip's `impact` event) and
  `StrikeReaches`, which the manager bills to each non-immune target with the species' `StrikeDamage` and
  knockback.
- **Flyers that perch** (`FlyingAnimal`): in the air it steers like any flyer (`FlyToward`); left alone for
  `FlyerAirMin..MaxSeconds` over solid ground within `FlyerLandDropBlocks` it lands (its `land` clip) and is then a
  walker standing still under gravity, playing its ground clips for `FlyerPerchMin..MaxSeconds`; it takes off (its
  `takeoff` clip, with a kick upward) when the rest is over, when hurt, or when it heeds somebody it will not sit
  still for (`StaysPerchedNear`). The locomotion pair follows the state through `SetGait`, and since a mirror
  cannot tell a hovering body from a sitting one, the state rides `Animal.Posture` in the entry's item byte.
- **Footholds and wires** (`src/Entities/Wildlife/Perching/`). A body's collision box is up to 0.9 wide and catches a limb
  anywhere, so a bird held up by it alone hangs in the air beside the thin wood. A sitting flyer is therefore held at a
  `Foothold`, the exact point its feet rest on (`RiggedMob.HoldAt`, no gravity; `MobSeparation` leaves it alone, `Mob.HoldsOn`):
  a `BlockFoothold` (a branch's drawn top on its center line, a whole block's top a little in from the edge) or a
  `WireFoothold` (the top of the sagging `WireCurve`, facing across it). A species that `LikesTrees` picks one with
  `PerchSearch.Tree` and comes in over it, then down onto it; one that came down by itself with its box on a limb or an edge
  moves onto what is under it (`BlockFoothold.Beside`); on plain ground there is none, and nothing changes. Only birds use
  them: how every other body collides with wood is untouched. It flies off when the foothold is gone (block broken, wire taken
  down, chunk unloaded: `Foothold.Holds`), when it is shoved, and when the ground under it goes.
  A species that `LikesWires` (crow, owl, parrot, seagull, a vulture with no meal; not the duck or the pterodactyl) would rather sit on a wire than
  anywhere: once a rest `PerchFinder.Wire` looks at the wires near it (`WireGraph.Near`) for a seat with room, clear of the
  ends and of every other bird's place (`FlyingAnimal.RestingPoint`), rather beside another bird, and it stays there
  `WireRestFactor` times as long. It cannot tell a live wire. A shock (`Mob.OnShocked`, see "Danger" in `electricity.md`) wakes it, makes it squawk and flee for
  `WireFrightSeconds` with no grudge against anybody, and teaches that one bird for good (`FearsWires`, saved as the mob's
  `Habit`; no other bird learns it): it never picks a wire again, rubber or not, and rests no nearer than `WireShyBlocks` to one
  while there is other ground. A bird told to stay comes down where it is and looks for no wire. A mirror needs nothing of its own: the server's position is exactly
  on the line and its velocity 0. `visual-examples/bird-wires.json`.
- **Crow** (`Crow`): a thief in flocks. Its 192×192 skin sits beside the rig from `tools/generate-critter-models.py`,
  which includes separate wing tips, an articulated bill and the `flap` and `sleep` clips. It never attacks until hurt; for `CrowAngerSeconds` after a blow, a player
  within `CrowNoticeRangeBlocks` draws it: it circles overhead and swoops (its `swoop` clip flown at the chest),
  raking whoever is within `CrowStrikeReach` at the impact; a hurt crow, or any crow going after a player, also calls its flock
  (`WildlifeManager.RallyFlocks`, so a calm crow that wanders into earshot joins too): every calm, unprovoked crow within `CrowFlockCallRangeBlocks` gets the same anger
  (`Crow.JoinFlock`) and so heeds the nearest player like the victim does (crows already angry are left alone); on the ground it pecks an ankle within `CrowPeckReach`.
  Calm, it flies down to the nearest loose item within `CrowThiefRangeBlocks` (`WildlifeManager.SendThieves`) and takes
  it within `CrowThiefReach` (`TakeLoot`), then rests `CrowThiefCooldownSeconds`. Calm in the air (to a wander
  point, a perch or nowhere) it never holds a height: on its `glide` pose it falls under `CrowGlideGravity` until it
  sinks at `CrowGlideSinkSpeed` (`RiggedMob.Fly`'s `glide`), and nearing a wander point it already picks the next
  (`Mob.ForgetWanderGoal`), so it never stalls over one. While below the height `Fly` aims for (`RiggedMob.FlightAimHeight`: the goal under the
  hover-band floor rule) it flaps (`Crow.TickFlaps`). One flap is one play of the `flap` clip, and only its downstroke's
  `beat` event lifts it (climb set to `CrowFlapBoostSpeed`): every `CrowFlapMinSeconds`..`Max`, back to back while more
  than `CrowFlapClimbBlocks` below its aim, never above it. Its rests prefer a wire, then a tree top
  ("Footholds and wires" above: within `FlyerPerchSearchRadiusBlocks`, given up after `FlyerPerchSeekSeconds`). It soars on its `glide` clip and pecks the dirt or caws while resting.
  Its hits and kills play `crow_hit` and `crow_death` clips (its file's `hitSfx`/`deathSfx`, see "Mob sounds"). Separately, `WildlifeCalls`
  (`src/Entities/Wildlife/`, built by `WildlifeCallSet`, ticked by `World`) plays a random `crow_caw` clip every `CrowCawMinSeconds`..`Max` (`AudioConfig`)
  from the nearest live crow within `CrowCawRangeBlocks` of the camera, positionally.
- **Dragonfly** (`Dragonfly`): the man-sized hunter of the waterside, immune to `poison` (its entity file's `immune`),
  so it flies through a corpse bloom's cloud unharmed. A player within `DragonflyNoticeRangeBlocks` is
  prey: it holds itself over their head and darts in its `bite` clip, biting whoever is within `DragonflyBiteReach`
  at the impact. On the ground it plays `perch`. Its four swept wings have cutout cells on a 256×256 skin. Riding one is a later task (`plans/TODO.md`).
- **Giant Wasp** (`GiantWasp`, `giant_wasp.json`, hp 34, `homeTier` 2, tuning in `WaspConfig`, net kind 200 since protocol
  261): a neutral flyer the size of the dragonfly that never lands. It drifts about its paper nest (`Home`) and minds nobody
  until it or its nest is hurt (`Provoke`, for `AngerSeconds`). Angry, it circles its quarry at a radius and height of its own,
  turns round when a wall holds it up, dives at the chest once its cooldown is over and the line is clear, starts `sting` within
  `StingStartBlocks` and stings whoever is within `StingReach` at `impact` (`StingDamage` and the `poison` effect for
  `StingPoisonScale` of its time, `Animal.StrikeEffectScale`), then backs off for `BackOffSeconds`. It lets go of one who is
  dead or `LeashBlocks` from its nest and flies home; one that cannot get home within `LostSeconds` fades, and its nest lets it
  out again. Its buzz is its voice's `wings` ("Mob voices"): `wasp_buzz` about its
  nest, the harsher, louder `wasp_buzz_angry` from one after somebody, its pitch rising with its speed. Each side holds its own, the anger read off the mirrored posture (`FlyingAnimal.IsChasing`). Drops wings and stingers, both for flint arrows.
  **Paper nests** (`Simulation/Nests/WaspNests`, authoritative worlds only). A nest is its heart, the block with the opening,
  whose `waspNest` flag says how many wasps live in it (`wasp_nest` 2, the one-block nest; `wasp_nest_mouth` 5, in the
  `nest` structures two and three blocks across); every other part is `waspNest` 0. Every `NestCheckSeconds` it finds the hearts
  in the loaded chunks within `NestWakeBlocks` of a player (the palette sweep index, `BlockType.SweptById`) and lets half their
  wasps out while the wildlife budget has room. All of them come out, past the budget, after whoever lands a blow on any part
  (`WaspNests.Hit`, called by `LeftClickAction` in singleplayer, `SharedBreaks.Landed` on a server, `ThrowAction` for a throw or
  an arrow, `BlockEditor.RemoveBlock` for a break), after somebody who stays within `LingerBlocks` for `LingerSeconds`, and when a
  wasp within `AlarmRangeBlocks` is struck. A lit campfire or a burning block up to `SmokeReachBlocks` under the heart keeps them
  calm. **Saves:** a nest's own wasps are never saved as mobs (`WorldPersistence`); `stations.json` keeps only how many a nest
  has lost and since when (`WaspNests`), one coming back every `NestRefillSeconds`, so a save neither loses nor doubles
  one. The wasps of a broken nest have no home and are saved like any animal. Tests: `WaspNestsTests`.
  `visual-examples/giant-wasps.json` (`VOXEL_TIME=147`, a flat test world) films all of it.
- **The insects' home** (`WorldGen/InsectHome.Contains`): the one predicate for "is this cell in the underground jungle".
  It asks the land itself (`UnderJungleLand.Contains`). Where it is true, most
  underground wildlife turns are a centipede's or a dragonfly's (`InsectSpawns`), a cave mob is of at least
  cave tier `HomeCaveTier` (`CaveMobManager.UpdateSpawning`; spiders are rare and rats absent, see "Dinosaurs" in `realm-mobs.md`), nests hang from ceilings and crowns
  (`WaspNestPlacement`, a pure function of the chunk that never leaves it), and the danger tier is `HomeDangerTier`, beside the
  sandworm. On the surface the centipede is a rare find (`CentipedeSpawnWeight`).
- **Deer** (`Deer`): watches a player inside `DeerAlertRangeBlocks` (its `alert` clip once), bolts from one inside
  `DeerFleeRangeBlocks` or one that hurts it for `DeerFleeSeconds` at `DeerRunSpeed`, veering so a herd scatters;
  grazes when left alone. It never attacks.
- **Brown bear and polar bear** (`Bear`, `brown_bear.json`, `polar_bear.json`, each with a `BearTuning` in `BearConfig`):
  neutral until a player comes within the tuning's `NoticeRangeBlocks` or hurts one, then hostile. Coming near earns one
  roar as it turns (the `warn` clip: it rears up); a blow turns it at once, on whoever dealt it (`Grudge`, shared with
  the boars). It runs its target down, swipes in `SwipeReach` and now and then rears up and slams both forepaws into the
  ground `SlamForwardBlocks` ahead (`Bear.InSlam`: a step aside or a jump clears it; it does not turn during the
  wind-up). Its anger lasts `AngerSeconds` past its last sight of the target within `GiveUpBlocks`. An immune player is
  only watched. Left alone it forages (`forage`) and sleeps at night. The polar bear notices from further off, is quicker
  and hits harder, and with `homeTier` 2 the frozen wasteland raises its health and damage a tier. The brown bear has more
  health than the dire boar, but neither bear is a miniboss: they spawn by plain weight. Drops: `raw_bear_meat` (cooks, dries), hides,
  sometimes a bone. The attack count replays every clip on a mirror, and `Particles/BearEffects` shows the slam (ground
  chips, a shake) from the clip's `impact` on either side; sounds are the files' `voice`. Models:
  `tools/generate-bear-models.py`. `BearTests`; `visual-examples/bears.json`, `bears-fight.json` (both `VOXEL_TIME=147`)
  and `bears-sleep.json` (`VOXEL_TIME=1000`).
- **Boar, dire boar, buffalo and moose** (`Boar`, each with a `ChargerTuning`): ignores everyone, however close, until hurt, then plays `threat` once and charges in its run, goring at the `gore`
  clip's `impact` whoever is in `InGoreReach` (billed by the manager, never an immune target). Its anger lasts
  `BoarAngerSeconds` past its last sight of the target. The dire boar is the same class oversized and is provoked
  by anyone it notices within `DireBoarNoticeRangeBlocks`. All of them go for whoever hurt them (`Boar.Quarry`, taken from
  `Animal.Resent` ahead of the nearest player). The **buffalo** (`buffalo.json`, `WildlifeConfig.BuffaloTuning`) is the
  tundra's big shaggy grazer: hit, or milked while wild, it charges, and since its tuning holds no grudge
  (`HoldsGrudge: false`) it calms down when its anger seconds are out however near its culprit stands. It drops
  `raw_buffalo_meat` and hides, can be tamed and gives the most milk. `buffalo_ambient` is its grumble.
  `tools/generate-livestock-models.py` builds its stepped hump and winter coat on `Torso` and its hooked horns
  on `Head` for the snow sweep and gore. The udder stays at the entity file's `milk.udder`.
  The **moose** (`moose.json`, hp 65, `WildlifeConfig.MooseTuning`, net kind 207 since protocol 273) is the taiga's giant, 2.2 blocks at the
  hump with the antlers near three: hurt, it charges like the buffalo and calms down the same way; it also minds being crowded.
  Anyone a hit could hurt within `MooseCrowdRangeBlocks` gets its `threat` clip as a warning (`ChargerTuning.WarnsFirst`): out of that
  range when the clip ends they are let be, else (or after a blow meanwhile) it charges. A branch or bark in hand calls off the
  warning and the charge at somebody who only crowded it, never at who hurt it; it can be tamed and ridden ("Taming and mounts"),
  and a tamed one never warns, charges or gores. It drops `raw_venison` and hides. Its
  calls (`moose_ambient`, and `moose_threat` on the warning) are its file's `voice`. `tools/generate-moose-model.py` builds it,
  the neck, dewlap and palmate antlers on `Head`; the eyelids (`Lids`, shown by the clips that shut or blink
  them) too, the `saddle` on the withers; `visual-examples/moose.json` films it wild, `moose-mount.json` calmed, tamed and ridden (both
  `VOXEL_TIME=147`).
  Hits and kills play `boar_hit`/`boar_death` (`dire_boar_*` for the dire one), and `WildlifeCalls` grunts
  `boar_ambient`/`dire_boar_ambient` every `BoarGruntMinSeconds`..`Max` from the nearest one within `BoarGruntRangeBlocks`.
- **Crab** (`Crab`, `WildlifeConfig.Crab*`): the beach's scuttler, neutral like an ordinary boar: it ignores everyone
  until hurt, then plays `threaten` once (claws up, standing still) and scuttles after its attacker on its `walk` at
  `CrabChaseSpeedFactor`, pinching at the `pinch` clip's `impact` whoever is within `CrabPinchReach`. Its anger lasts
  `CrabAngerSeconds` past its last sight of the target. Its legs are clip-driven. It drops a `crab_claw` (a second one
  now and then) that a campfire cooks into a healing `cooked_crab_claw`. No sounds or sleep clip yet. `WildlifeTests`;
  `visual-examples/crab.json` (`VOXEL_TIME=147`).
- **King Crab** (`KingCrab`, `king_crab.json`, a miniboss, hp 160, `KingCrabConfig`): the crab's rig three times over,
  about three blocks across (`Height`, `HalfExtent`), rare on sandy beaches (`SpawnWeight`, the crab boost's row too, always under
  `MobCaps.AllowsMiniboss`). It notices anyone within `NoticeRangeBlocks` and first plays `threaten`; then it chases at
  `ChaseSpeedFactor` and, between blows, raises its claws (`guard`, held up for `GuardHoldSeconds`, the posture's
  `GuardBit` on the wire) so a blow from within `GuardHalfAngleDegrees` of its front deals only `GuardFrontShare`
  (`ScaleDamage`; flanking pays). Up close it pinches (`PinchReach`, `PinchDamage`); within `SlamTriggerReach` it
  slams: the `slam` clip's wind-up plays 1.4 times as long, the point is fixed `SlamForwardBlocks` ahead when it starts
  and the crab stops turning, and at `impact` everyone whose feet are within `SlamRadiusBlocks` and `SlamHeightBlocks`
  of that point takes `SlamDamage` and a hard shove (`MobTargets.InShockwave`), so backing off or jumping clears it.
  The attack count's variant (pinch, threaten, slam) drives a mirror's clips. It drops 2-4 `crab_claw` and one
  `sharp_crab_claw`, its drop alone: a knife (`tags/knife.json`) that slices a hair harder than the obsidian dagger
  and well softer than the copper one. `visual-examples/shore-life.json`.
- **Scorchback** (`Scorchback`): the Charred province's plated beast, neutral until hurt, `fireProof`. Its embedded 384x384 skin follows the hinged basalt plates. The horn and ears retract with `Horns`
  when the body curls. Calm it wanders and basks (its `bask` clip). Any blow makes it angry for `ScorchbackAngerSeconds`
  (renewed while it sees its target) and it curls up, seen or not: the `curl` clip, then the `ball` clip as its
  locomotion pair (`EntityAnimator.SetGait`), spun about its center by the ground it covers (`BodyEffect`). Its
  `Stance` (standing, curled, winding, launched) rides `Animal.Posture`, so a mirror curls, spins and stands up
  with it. A ball takes `ScorchbackCurledDamageFactor` of a blow (`ScaleDamage`), never falls hurt, and moves
  through `RiggedMob.Tumble`, the third locomotion beside `Walk` and `Fly`: driven on the ground, hopping a step
  it rolled into, and bouncing off whatever stops it (`BodyMotion.Rebound`) instead of standing still. Curled it
  sits, rolls into `ScorchbackLaunchRangeBlocks`, or at `ScorchbackFleeHealthFraction` of its health rolls away;
  none of that hurts anyone. In range with a clear line it plays `launch` and at its `release` event throws
  itself at the target on one arc, bouncing on until its bounces, time or speed run out. **Only that lunge
  deals damage**: while `Animal.IsRamming`, `WildlifeManager.Ram` bills `StrikeDamage` and the knockback to every
  non-immune player its body touches and every other mob of the world it overlaps (the `bystanders` list the
  corpse bloom uses), each once per lunge (`TryClaimRamHit`) and never another scorchback.
  `visual-examples/scorchback.json` (`VOXEL_TIME=147`). It sounds with the default `mob_hit`/`mob_death`; its roll, lunge and bask have no sound yet (`plans/TODO.md`).
- **Fire salamander** (`FireSalamander`, `fire_salamander.json`, `WildlifeConfig.Salamander*`): the Charred
  province's low, sprawling lizard, black with molten blotches (`emissive`), neutral, `fireProof`. Calm it strolls and basks (its `bask` clip) and heeds nobody, however close (`Heeds` is its anger
  alone). A blow makes it angry for `SalamanderAngerSeconds` past its last sight of its target: it rears and hisses
  once (`threat`), then runs its attacker down in its `run` gait (`SalamanderRunSpeed`) and bites at the `bite`
  clip's `impact` whoever is in `InBiteReach`, setting them `burning` (`Animal.StrikeEffect`). The tapered tail and articulated legs use a custom
  embedded skin with a mask from `tools/generate-emissive-masks.py`. `visual-examples/fire-mobs.json`
  (`VOXEL_TIME=147`). Its hits and death are the small animals' groups; its hiss has no sound yet (`plans/TODO.md`).
- **Fire wisp** (`FireWisp`, `fire_wisp.json`, `WildlifeConfig.Wisp*`): a flame spirit that keeps to the lava it
  rose from, hostile on its own ground only, `fireProof`, glowing whole (`emissive`). A
  flyer that never perches (an `Animal` with a `FlightTuning`, not a `FlyingAnimal`).
  - **Home.** Where it spawned is its `Home`. It drifts between points within `WispRoamRadiusBlocks` of it (its
    own roam goals, never `Mob.WanderGoal`), `WispHoverMin..MaxBlocks` over whatever lies under it (`Fly` with
    `chasing: false`, so the hover band holds over lava and ground alike), and never flies farther from it than
    `WispLeashRadiusBlocks` (`FireWisp.Leash`), whoever it is after. A save restore and a mirror take the spot
    they are built at as home.
  - **Guarding.** A player a hit could hurt within `WispGuardRangeBlocks` of its home trespasses (`Minds`): it
    floats toward them, stopping `WispKeepAwayBlocks` short and at its leash, and within `WispBoltRangeBlocks`
    with a clear line plays `cast`; at the clip's `release` the manager launches a **firebolt**
    (`WildlifeManager.Firebolts`, a `MobMissiles` list like the globs: the `firebolt` item, aimed at the chest as
    it leaves, nearly straight, spent after `WispBoltLifeSeconds`). A hit deals `WispBoltDamage` and
    `WispBoltBurnScale` of `burning`. The guard range reaches only a little past the leash, so a few steps back
    end it.
  - **The bolt's looks** are data: the item's `flightTrail` (`Item.FlightTrail`, see the item schema) names the
    particles `ProjectileTrails` (`Particles/`, ticked by `AmbientEffects.UpdateProjectileTrails`) sheds
    along its path and bursts into where it ends, from the world's projectile list, so a client's mirrored bolt
    trails too; the sprite glows (`emissive`).
  - **Friends.** `IMobTarget.IsWispFriend` (`Camera.IsWispFriend` from `LocalPlayer.ApplyGear`, a
    `ServerPlayer`'s worn gear: `GearAbility.WispFriend`, the crafted **wisp charm**) makes `Minds` false, and
    `Animal.Ignores` (asked by `WildlifeManager.PickTarget` of the target the notice rule picked) hands the wisp
    nobody. A wisp that was hurt forgets the truce for `WispAngerSeconds` and minds anybody within
    `WispAngerRangeBlocks` of itself.
  - **Spawning.** `WildlifeManager.TrySpawnWisp`: `MobSpawner.TryFindLavaSpawn` scans ring columns
    (`WispSpawnMin..MaxRadiusBlocks`) within `WispSpawnSearchHalfHeight` of the target's feet for a burning fluid
    cell with air over it (live cells only: a lake, a cave pool, poured lava; never in hell) and raises one
    `WispSpawnLiftBlocks` over it, unless `WispMaxPerPool` already keep homes within `WispCrowdRadiusBlocks`.
  - The wisp has a custom embedded skin. Regenerate its glow mask with `tools/generate-emissive-masks.py`.
  -
    `visual-examples/fire-mobs.json`. Known gaps: no sounds (`plans/TODO.md`); with a
    friend standing nearer than a trespasser the wisp minds neither (it is handed the nearest target only).
- **Frost mobs** (the Frozen wasteland's alone, one `Frozen` rule each, `Highland: true`; the Taiga is walked in leather and
  has none but the yeti of a lived-in igloo; all three are made for zone 5, `homeTier` 3). Their ranged and
  area attacks are `FrostAttacks`, a `WildlifeManager` component that reads the animals' clip events, flies two
  `MobMissiles` lists (`Boulders`, `FrostBolts`, drawn and mirrored through `ThrowAction` like every mob missile) and
  chills through `IMobTarget.Chill` (the local player's `ClimateExposure`, a `ServerPlayer`'s own gauge), so the
  cold reaches a client in its `PlayerStatus`. The cosmetics (`Particles/FrostMobEffects`, `YetiShockRing`) are
  derived on each side from the mirrored attack count and clip, never sent.
  - **Yeti** (`Yeti`, `yeti.json`, `YetiConfig`): three blocks tall, alone or in pairs, day and night; it minds its
    own until someone it can hurt comes inside `NoticeRangeBlocks` or hurts it (`AngerSeconds`), and stands down the
    moment its quarry is immune. Four attacks, each a clip with a tell, counted in `AttackCount` and named by the
    action (`SwipeAction`..`RoarAction`) so a mirror plays the same clip: the **swipe** (`swipe`, `SwipeDamage` at
    `impact`); the **slam** (`melee`: both fists up, aimed at `SlamPoint`, then `SlamDamage` to
    whoever stands on the ground inside `SlamRadiusBlocks`, a jump over `SlamHeightBlocks` or a step out clears it,
    and a frost ring runs out for `SlamRingSeconds`); the **boulder** (`throw`: a `frost_boulder` released at
    `release` on a lob timed by distance, `LobVelocity`, for a player between `ThrowMinBlocks` and `ThrowMaxBlocks`,
    `BoulderDamage` on touch); the **roar** (`roar`: no damage, `RoarChill` on the cold gauge of everyone inside
    `RoarRadiusBlocks`). Drops `yeti_fur` and `yeti_claw`. Its eyes glow (`entities_emissive/yeti.png`). Model:
    `tools/generate-yeti-model.py`. A lived-in igloo keeps one (see "Igloos").
  - **Frost Stalker** (`JungleStalker` on `StalkerTuning.Frost`, `frost_stalker.json`, `FrostMobConfig.Stalker*`):
    the jungle stalker's rig and crouch-pounce-retreat loop with its own numbers (`StalkerTuning`, one record per
    kind, replaces the per-id reads): never hidden (`Hidden: false`, so the health bar shows), a pack of
    `StalkerGroupMin..Max`, back for the next pounce sooner, and its bite leaves `frostburn` (`Animal.StrikeEffect`).
    Drops hides and sometimes bones.
  - **Frost Wisp** (`FrostWisp`, `frost_wisp.json`, `FrostMobConfig.Wisp*`, immune to frostburn): the fire wisp's rig
    with the opposite habit: no leash and no truce, it floats after whoever comes inside `WispNoticeRangeBlocks` to a
    post `WispKeepAwayBlocks` off, casts a `frost_bolt` (`cast`/`release`, `WispBoltDamage` plus `WispBoltChill` on
    the gauge) inside `WispBoltRangeBlocks`, and every living wisp within `WispDrainRadiusBlocks` drains
    `WispDrainPerSecond` of warmth from a target it could hurt (`FrostAttacks.Drain`, health untouched, several
    wisps add up). Drops frostburn shards.
  - Both stalker models and coats come from `tools/generate-jungle-mob-models.py`. They share pivots and clips.
    The frost cat has a thicker tail, deeper ruff and larger paws. Its slate rosettes and blue eyes are painted directly.
  - The wisp's embedded skin and glow mask and the bolt sprite are repaints by
    `tools/generate-frost-lands-art.py` (`USER_TODO.md`). The wisp uses a narrower range of blues than the bolt.
  - `visual-examples/yeti-scale.json`, `yeti-ranged.json`, `yeti-melee.json`,
    `frost-mobs.json`, `frost-mobs-hunt.json`. Their sounds are their files' `voice` and
    `yeti_roar`, `yeti_slam` and `frost_boulder_burst`, which `FrostMobEffects` plays with the shows.
- **Drops.** Each species has a loot table of its own name (`WildlifeDropTests`): raw venison and hide from the
  deer; raw boar meat, hide and sometimes a tusk from the boar; a pile of all three plus its trophy `dire_tusk`
  from the dire boar; feathers from the crow; a native 32×32 wing from the dragonfly; a wing or two and sometimes a stinger from the giant wasp; ember shards and sometimes a hide from the fire salamander; a `wisp_ember` more often than not from the fire wisp (three make the wisp charm). The meats cook on a campfire into food
  that heals (`heals`), a hide is scraped, salted and tanned into the leather that cuts the leather set (see
  "Leatherworking"),
  a feather fletches six arrows where a bone makes four, and a tusk splits into bone.
- **Health bars.** An animal shows its bar only once hurt (`Animal.ShowsHealthbar`); a provoked boar and the dire
  boar always do.
- **Network and saves.** One `NetEntityKind` per species from `Deer` on (`NetEntity.KindOf` / `TryGetWildlife`,
  protocol 36; since protocol 142 the run starts at 128, clear of every other kind, after it had grown over the
  crawlers', the volcano mobs' and the projectile's numbers; `WildlifeSpeciesTests` refuses a shared number; the flyers and the posture byte 37, the scorchback and its stance byte 70, the fire salamander and the fire wisp 83); a mirror is spawned by its species name and removed like any
  realm mob. The byte on the wire is `Animal.NetPosture`: the species' `Posture`, and for a species that sleeps its
  top bit (`Animal.AsleepBit`, protocol 75) says it is asleep, for one that can be tamed the bit under it
  (`Animal.PleadingBit`, protocol 239) that it pleads for food, which `MirrorNetPosture` takes back apart. Saves
  capture them like the
  sky mobs and restore them settled (awake: at night they lie down again by themselves). `WildlifeTests` drives the rules headless and
  `visual-examples/wildlife.json` (`VOXEL_TIME=147`) films a herd calm, then reacting to a player on foot, and
  `visual-examples/wildlife-flyers.json` the crows aloft and resting and a dragonfly coming in.

**The deer's kin** (`Deer` runs eight species, each with a `GrazerTuning` in `WildlifeConfig` or, the panda, `PandaConfig`: size, walk, run, jump,
shove, alert and flee ranges; Blockbench models on the deer's clip contract `idle`/`walk`/`run`/`graze`/`alert`,
with `sleep`). All keep the deer's habits: watch from the alert range, bolt inside the flee range, graze between.
The **mountain goat** (hp 16, `raw_goat` and a hide) lives on mountain columns in every land (a
`HighlandOnly` spawn rule) and on ordinary ground in the taiga (a second rule of a lower weight), and jumps like a climber;
the **cow** (`cow.json`, `WildlifeConfig.CowTuning`) grazes the forest and the steppe in small herds, lets anybody walk up
(no flee range), bolts only when hurt or milked while wild, and often lies down by day. It drops `raw_beef` and hides.
The cow's blocky pied coat, split hooves and square muzzle are generated by `tools/generate-livestock-models.py`.
Keep the udder aligned with `milk.udder` in `cow.json`. The **panda** (hp 26, `panda.json`, `PandaConfig`) lives in the
bamboo forests alone (`biomes.md` "Bamboo forests"), in ones and twos, a few to a forest. It heeds nobody (both ranges 0),
so a player walks right up to it, and runs only when hurt; it cannot be tamed. Its `graze` is a meal of eleven seconds: it
sits down, eats a stalk of bamboo and gets up again (the stalk is the `Bamboo` group, its shut eyes the `Lids` group, both
scaled away while they do not show), and it naps by day. A stroll that would leave the forest leads back to its middle
(`WildlifeManager.KeptToBamboo`). Drops bamboo and often a hide. `tools/generate-panda-model.py`;
`visual-examples/pandas.json`. The **snow hare** (hp 8, `raw_hare`, drawn at scale 0.6) lives in the
taiga and the tundra; the **penguin** (hp 10, feathers, scale 0.85) on the tundra's shores (`NearWater`), its `run`
clip a belly slide with both tapered flippers extended. The **camel** (hp 30, `camel.json`, `WildlifeConfig.CamelTuning`)
is the desert's: a dromedary 2.1 blocks to the hump, calm (it watches only from 7 blocks and bolts from 3.5, or when hurt),
hard to shove, spawned in strings of `CamelGroupMin..Max` (see "Spawning"), and the one kin that rests by day (its
`RestShare`, see the nap under "Sleep"): its `sleep` clip kneels on legs folded at both joints (each leg group has a
`...Low` shin child), head up. It drops `raw_camel` (a campfire roasts it into `cooked_camel`) and one or two hides.
Its hits and death play `camel_hit`/`camel_death` and `WildlifeCalls` groans `camel_ambient` every
`CamelGroanMinSeconds`..`Max` from the nearest one within `CamelGroanRangeBlocks` (`AudioConfig`);
`visual-examples/camel.json` (`VOXEL_TIME=960`) films a string standing in the low sun and lying down at dusk. The **ostrich** (hp 28, `ostrich.json`,
`WildlifeConfig.OstrichTuning`, net kind 209 since protocol 275) is the savanna's: 2.7 blocks to the crown over a body box that
ends at its back, faster than a deer and watching and bolting from further off. It bolts still inside
`TamingConfig.LureRangeBlocks`, so seeds in a sneaking player's hand are seen before it runs. Its wings are the rig's arms, and every
step is solved from where the foot goes, the ankle bending back (`stride` in `tools/generate-ostrich-model.py`). It drops
`raw_ostrich` (cooks into `cooked_ostrich`), feathers, now and then a hide, and every other time an `ostrich_egg`: a big item with a
`heldModel`, baked on a campfire into one of the most filling foods. `tools/generate-ostrich-model.py` builds the stepped
shell in hand and on the ground. `tools/generate-ostrich-item-art.py` draws the matching raw and baked icons. Nothing lays or hatches eggs. It booms, hisses and barks
(`ostrich_*`); `visual-examples/ostrich.json` (`VOXEL_TIME=147`) films it all, ridden too. `raw_hare` and `raw_goat` cook on a campfire like venison. The **feather** is one shared item
(`feather`, the former `crow_feather`: `SaveNames` resolves the old name in older saves). `WildlifeTests`,
`WildlifeDropTests`; `visual-examples/deer-kin.json`.

**Steps.** The small animals (rats, skittish critters, squirrel, crab, fire salamander, venom spitter, frogs) jump a
one-block step at the shared `MobConfig.StepJumpSpeed`.

**Rats** (`Rat`, two hostile species; `cave_rat.json` hp 12, `plague_rat.json` hp 24 and larger; `WildlifeConfig.Rat*`).
A rat **harries**: it notices whoever a hit could hurt within `RatNoticeRangeBlocks`, runs in at `RatRunSpeed`, bites
in `RatBiteReach` (the blow at its `bite` clip's `impact` event, `RatBiteDamageMin..Max` rolled per bite, twice that
for the plague rat) and then backs off for `RatRetreatSeconds` before it comes again. The plague rat's bite leaves the
**plague** (`effects/plague.json`: 20 s, a tick every 0.5 s of 0.6%, so less a tick than poison but more often, longer
and more in all; the eighth effect, `StatusEffect.MaxKinds`). They are wildlife species for their wiring (table row,
wire kind, saves, mirror) but spawn like hostiles: `RatSpawnChance` of the wildlife turns round a target standing
underground search a dark, torch-safe cave floor of any cave biome (`WildlifeManager.TrySpawnRats`) for a pack of
`RatPackMin..Max`, each rat only while the hostile caps have room at its spot; from cave depth tier `PlagueRatMinTier` down,
`PlagueRatChance` of the packs are led by a plague rat or are one alone (`Simulation/RatPack`). Living rats fill the
hostile caps, not the animals' budget (**Budget** above), and an idle one far from everybody fades out. `visual-examples/rats.json`.

**The shy birds** (`Bird`, one class over four species, each with a `BirdTuning` in `WildlifeConfig`; Blockbench
models with embedded skins). Their wings sweep back along the sides at rest. The same pose starts takeoff and
ends landing. The owl mask covers just the amber irises. The **owl** (taiga, hp 8, glowing eyes), the **seagull** (beach columns, hp 8), the
**parrot** (jungle, hp 6, in pairs: a wildlife turn that picks a species whose `WildlifeSpecies.GroupOf` is above 1
places the rest of the group within `CompanySpreadBlocks`) and the **duck** (waterside, hp 6, rafts of 2-4, loot
`duck`: raw duck, which a campfire roasts, and feathers; `WildlifeCalls` quacks `duck_ambient` every `DuckQuackMinSeconds`..`Max` from the nearest one within `DuckQuackRangeBlocks`). Proper animals of the wildlife budget, loot table `bird`
(1-2 feathers), that never fight. Each is a `FlyingAnimal` (airborne, then down to rest, on a wire when its tuning says
`WirePerch`, in a crown when it says `TreePerch`: "Footholds and wires" above, shared with the crow). The duck is a **floater** (a `PaddleSpeed` above
0): its perch is open water (`PerchSearch.Water`, `FlyingAnimal.LandsOnWater`: never a burning fluid), where it
floats like any body and paddles toward its wander point (`FlyingAnimal.PerchedSpeed`; ashore it waddles). One **heeds** whoever a hit could hurt within its
flee range (within `BirdAlarmRangeBlocks` for `BirdAlarmSeconds` after a blow), takes off and flies to
`Bird.FleeGoal`: `BirdFleeLeadBlocks` straight away, above their head, at `BirdFleeSpeedFactor`. **Item thieves** are
one rule now (`IItemThief`, `PrizeErrand`): the manager's `SendThieves`/`TakeLoot` serve the crow and any bird whose
tuning has a thief range (the seagull) alike; a hurt thief drops its errand. The owl keeps no hours (it is about by
day too) and its head does not follow the player. `visual-examples/birds.json`.

**The vulture** (`Vulture`, a `FlyingAnimal` of the desert's days, neutral; `vulture.json` hp 16, `VultureConfig`,
in ones to threes). It is a scavenger with three interests, briefed every tick by `Simulation/Scavenging` (owned by
`WildlifeManager`, authoritative side only). **Carrion**: every mob that dies a real death (not an ambient animal, a
critter or a vulture) leaves a carrion point for `CarrionSeconds` with `CarrionBites` on it, nearby kills merging;
a vulture within `CarrionRange` wheels over it (`Wheel`: a circle of `CircleRadius` at its hover band, glided with a
`flap` clip now and then, posture bit `Circling`), then comes down to its own seat in the ring round the meat
(`ChoosePerchSpot`), and feeds: the `feed` clip with wings half open, a bite off the carrion at each `tear` event,
hops between. A player within `ShyRange` of a feeding bird crowds it off (`Brief` cuts the clip, `LeavePerch`).
**The dying**: a player under `WatchHealthFraction` of their health (`IMobTarget.HealthFraction`: the local player's
and a `ServerPlayer`'s real health) is circled the same way; under `DiveHealthFraction` they are prey: the bird
stoops from within `DiveRange` (posture bit `Diving`, the `dive` clip, `DiveSpeedFactor`) and rakes at the `rake`
clip's `impact` (`RakeDamage`), pecks on the ground (`PeckDamage`), each on its `Strike*Seconds` clock. A healthy
player is left alone. **Hit**, it fights back at whoever hit it for `AngerSeconds`, healthy or not. It drops feathers
and sometimes a bone. It croaks now and then and screeches with the rake (its `voice`). A mirror reads the perch, the circle and the
dive from the posture byte and plays the counted actions (rake, peck, feed, takeoff, land, flap) from the attack
count, like every animal.

**The giant scarab** (`GiantScarab`, hostile; `giant_scarab.json` hp 34, home tier 1, `GiantScarabConfig`; about
1.2 blocks wide and 0.8 high, so knee to waist; the small `scarab` critter is untouched). It lives in the **desert
caves**: a cave spawn turn in range of `DesertEcho` becomes a scarab with `CaveSpawnChance`
(`Simulation/GiantScarabSpawns`, on the rats' ring and under the shared caps), and on the **desert surface by night**
through `WildlifeSpawnRules` (a rule's `Hours`), where at most `SurfaceMaxNearby` stand within `SurfaceCrowdRadius`.
By morning (`Animal.FeelHour`, the night factor under `LeaveNightFactor`) one under the open sky (`OpenSkyLight`)
that nobody has hurt for `HurtMemorySeconds` plays `burrow` (action 3) and is gone when the clip ends (`HasStrayed`,
no loot). **The fight**: it walks at its target, and between `ChargeMin..MaxRange` with its cooldown up it stops and
plays the `windup` tell (head down, scraping); the clip's `release` event locks the direction and starts the
**charge** (`ChargeSpeed` for `ChargeSeconds`, a ram like the tumbleweed's through `WildlifeManager.Ram`: the first
body it touches takes `ChargeDamage` and is thrown back `ChargeKnockback` and up `ChargeLift`). A charge that touches
nobody, runs out or stalls on a wall leaves it **winded** (`daze`, hits count `WindedDamageFactor`). In reach it
**snaps** (`snap` clip's `impact`, `SnapDamage`, `SnapCooldownSeconds`). **The shell**: a hit from within
`ShellHalfAngleDegrees` of its facing counts only `ShellFrontShare` (`ShellCovers`, `ScaleDamage`); from behind or the
side, from below its feet or while it is winded it takes the hit in full. One a sandworm called (`IsSummoned`,
`WildlifeManager.SummonScarab`) hunts by day too, drops nothing, is never saved and digs in again (`Dismiss`) with its worm. It drops bones (no shell item: no recipe has a
place for one yet). A mirror shows the tell,
the charge's run and the burrow from the counted actions and its moving body.

**Small flyers** (critters that never land: `FlyingAnimal.Perches` false; Blockbench models, `USER_TODO.md`).
The **bats** (`Bat`, two species): the **bat** of the surface nights (every biome but the frozen and charred ones)
and the **cave bat** (any cave biome, clusters of `CaveBatGroupMin..Max`). Both jink (a new point within
`BatJinkBlocks` every `BatJinkMin..MaxSeconds`). The cave bat **roosts**: its flight over, `Bat.FindRoost` looks
straight up for a ceiling whose air is dark (`Bat.IsDark`, block light under `BatWakeBlockLight`), it flies under it
(aiming exactly, `chasing`, so no hover band holds it down) and hangs in its `hang` clip, drawing itself up to the
ceiling by position (a flyer keeps clear of one). Whoever a hit could hurt within `BatWakeRangeBlocks` (a hanging
bat is the only one that heeds anybody), a light or a blow bursts it into flight (`Wake`). Hanging is bit 2 of its
posture, so a mirror hangs with it. The surface bat does not come out of cave mouths: it just spawns by night. The
**hummingbird** (`Hummingbird`, jungle days) has a ruby throat and forked tail, and is drawn about half a block long, far over
life size, so it can be seen (`scale` and `Hummingbird*` in `WildlifeConfig` go together). It flies the round of a `NectarVisit`: it holds a point for
`NectarDwell*`, then darts over the next flower in bloom, a block whose file says `nectar` (`BlockType.Nectar`:
flower, desert flower, cactus flower, ember bloom), never the one it just left when there is another, or with none
about to some point near it. The **wind seed** (`WindSeed`, the sky's Meadow islands, groups) only drifts. Its four tuft groups carry radiating filaments and down.
`visual-examples/small-flyers.json`.

**The water strider** (`WaterStrider`, a critter of fresh water: forest, taiga, steppe, savanna and jungle ponds,
lakes and rivers, never the sea) stands on the water (a tiny floating walker) and skates in jerks: a stroke of
`StriderStrokeSeconds`, then a glide, and no stroke where the water does not reach `StriderProbeBlocks` ahead
(`WaterStrider.WaterAhead`), so it never leaves it. It has no land rule (`WildlifeSpecies.LivesOnWater`):
`WaterTurnChance` of the surface critter turns look for a water column near the target
(`MobSpawner.TryFindWaterSpawn`) and place a group of `CritterSpawnRules.WaterSurface`'s species on water tops.
No scenario films these two yet (no open water at the known coordinates).

**The earthworm** (`Earthworm`, a critter no spawn turn picks): mining a block whose file says `worms`
(`BlockType.Worms`: dirt, grass) turns one up in the hole for `EarthwormChance` of them, when solid ground lies
under it (`BlockEditor.RemoveBlock` -> `World.Director.TurnUpWorm` -> `MobDirector` -> `WildlifeManager.TurnUpWorm`,
authoritative side only; the worm reaches a client as a mob). It wriggles about and, more than
`EarthwormLeashBlocks` from where it surfaced, has strayed (`Animal.HasStrayed`), which the manager treats like a
critter out of its hours: it fades, without a drop. Killed, its loot table drops the `worm` item (the best fishing bait, see "Fishing" in
`player-systems.md`). A worm loaded from a save takes where it lies for its patch.

**The tumbleweed** (`Tumbleweed`, steppe and desert; it lives by the critters' rules, hp 1, no blood) is rolled by
the **wind**: each frame the manager tells every animal the wind (`Animal.FeelWind`; `WildlifeManager.SetWind`, set
by `MobDirector` from `Wind.Direction(LightingTime)` and whether the weather's `Storm` part reaches
`WindyStormLevel`), and the weed tumbles downwind (`RiggedMob.Tumble`: bounces, hops a step) at
`TumbleweedRollSpeed`, or `TumbleweedStormSpeed` in a storm. Only then, rolling at `TumbleweedRamMinSpeed` or
faster, it is a blow (`IsRamming`, the scorchback's rule): the first player or mob it touches takes
`TumbleweedDamageMin..Max` and the weed breaks on it. Broken, by that or by a hand, it drops 1-2 `branch` items; a
hand's blow plays its `brush_death` snap (see "Mob sounds"), and so does breaking on a body it rams (`Animal.BreaksOnRam`:
the ram is not a strike, so `WildlifeManager` plays it through its `PlaySound` hook, which a server sends on).
`visual-examples/earth-and-wind.json`.

**The squirrel** (`Squirrel`, forest and taiga days, a critter drawn at scale 0.8) is the **trunk climber**
(`TrunkClimb`, the reusable rules). Whoever a hit could hurt within `SquirrelSpookRangeBlocks` spooks it for
`SquirrelSpookSeconds`: it runs at `SquirrelDartFactor` for the foot of the nearest trunk
(`TrunkClimb.FindTrunk`: a column of `TrunkMinHeightBlocks` of tree wood within `TrunkSearchBlocks`; with none it
bolts straight away), and within reach of the bark it leaves the physics: it is moved up the trunk's side at
`SquirrelClimbSpeed` (`ClingPoint`, flat against the bark at the cell's real width, `BarkHalfWidth`), at most
`SquirrelClimbBlocks` and never through a solid cell (`CanRise`), in its looping `climb` clip, facing the trunk. It
clings while the fright lasts and `SquirrelClingMin..MaxSeconds` after, then comes down (`AtFoot`). A trunk that
goes from behind it (`Holds`) drops it. On the trunk is bit 0 of its posture, so a mirror plays the climb. A fresh
fright rolls `SquirrelAcornChance` for an acorn, at most once per `SquirrelAcornCooldownSeconds`
(`Squirrel.TakeAcorn`; `WildlifeManager.DropAcorns` drops the item, `SquirrelSuspiciousShare` of them a suspicious acorn,
which grows a forest ent). It does not sit on branches, and it climbs
anything drawn as tree wood. `visual-examples/squirrel.json` (the squirrels on the ground and
bolting; the climb is unfilmed).

### Taming and mounts

**Taming is data** (`Entities/Taming/`, `TamingConfig`). An entity file's `tame` object names the food and the odds,
`{ "items": "item/date" | "#raw_meat" | [...], "chance": 0..1, "companion"?, "eatsOffGround"?, "onlyWornOut"? }` (`TamingParser.ParseTame` into `EntityType.Tame`, a
`TameSpec`; a `#name` entry is an item tag), and its `mount` object makes it a mount, `{ "kind": "ground" | "flying",
"seat": [x, y, z] (model units, the seat top, unanimated) or "seats": [[x, y, z], ...] (front first, up to
`MountSpec.MaxSeats`, one saddle for them all), "speed" (a ground mount's run), "walk" (its pace without Shift, default `speed`),
"jump", "stepUp", "swim" (0..1), for a flyer "climb" and "ceiling", and "stamina": { "max", "sprint" (per second of a
run), "jump" (per jump), "climb" (per second of a flyer's climb), "regen" (per second standing or walking), "airRegen"
(per second moving otherwise, default regen / 3) } }` (`ParseMount` into `EntityType.Mount`, a `MountSpec` with a
`MountStaminaSpec`). A flyer may add "turn" (degrees a second: it **glides**, `MountSpec.Glides`: it goes only where its nose
points and never lands) and "openSky" (its ceiling ends at `TamingConfig.OpenSkyY`, over the clouds; under them the soft
cloud blocks are no ground to it, so it still lifts nobody from the surface to the sky); any mount "pose" (`astride`,
`leaning` or `flat`, a `RiderPose`) and "view" (how much further back and up the shoulder camera stands). The camel, the
triceratops and the sky manta have two seats, the dragonfly, the ostrich and the moose one. The ostrich (cotton, wheat, barley or millet
seeds) is the fastest on the ground and the shortest of breath. The moose (branches or bark) is slower than the camel, long of breath,
the best swimmer of the walkers and the one that steps over a block with a slab or snow on it (`stepUp` 1.55). A looping clip named `ridden` (`Animal.RiddenClip`), where a model has
one, takes the place of its idle clip under a rider: the ostrich holds its long neck low, the moose its antlers, out of its rider's view. The front rider is drawn straight over the mount's
feet whatever the seat's z, so a model's saddle belongs at z 0. The camel takes dates (`item/date`), the dragonfly
any land animal's raw meat (`tags/raw_meat.json`, no fish) and the sky manta `item/jellyfish_gel`, which the sky jellyfish in
the same air drop. Nothing in the code names a species.

**A right-click on an animal** runs first in the right-click chain (`TamingInteraction.TryUse`, the animal under the
crosshair within `TamingConfig.MountReachBlocks`, `EntityLookLabel.Pick`), and `Taming.Decide` says what it does:
its food feeds a wild animal (one item spent; each feeding tames it with the spec's `chance`, `Taming.Feed`, a pink
ring of `SpellFx` on success and a small gray puff otherwise, the `eat` sound either way) or mends a hurt tamed one;
a saddle goes on a tamed mount of the clicker's that wears none (refused with a toast on a wild one or
somebody else's); a plain click with an empty hand (or with another saddle) gets on a saddled mount
(`Taming.SeatFor`), and the owner's empty-hand click on an unsaddled pet, crouched or not, tells it to stay or follow. **A crouched click
on a saddled mount takes the saddle off whatever is in hand**, ahead of every other use of that click (a rod, a book, a
placement, a feeding; `TamingInteraction.ClaimsSaddleClick`, which `GameplayInput` asks before the rod and the book):
the owner's only (a toast for anybody else), never while somebody sits on it (`RefuseRidden`);
it goes into the pack or drops at the player's feet when the pack is full. The held button spends the click
(`RightClickAction.IsHoldSpent`), so the repeat never puts the saddle straight back on. A client predicts only the
spend and its own refusals and toasts, judging ownership with its mirror key (`TameBond.MirrorKey`); the server's
replay of the `Use` intent rolls, tames, saddles and unsaddles. A ridden mount has no aim point (no blow lands on it),
but the taming pick still finds it, so a seat behind can be taken.

**Only once it is worn out** (`tame.onlyWornOut`, the triceratops, see "Dinosaurs" in `realm-mobs.md`): such an animal has no
`FoodTrust`, comes for nobody's food and refuses it with a toast (`MobUseKind.RefuseFierce`) unless `Animal.IsWornOut`.

**Chests on a mount** (`mount.chests`, `{ "item", "slots", "at": [x, y, z], "size": [x, y, z] }`, a `MountChestSpec`; the
triceratops). The owner's click with that item puts the pair on a tamed one (`MobUseKind.Pack`; the model's `chests` group shows
only then), a click on the chests themselves (`MountChestSpec.AimedAt`, both flanks) opens them in the chest screen for whoever may
steer it, and a crouched click on them takes them off, refused while anything is in them. The contents are a `ChestState` on the
bond (`TameBond.Chests`) and nowhere else, so they go where the animal goes: into its save entry (`TameData.Chests`), into and out
of a parked one, and out onto the ground once, with the chest, when it dies (`WildlifeManager.DropWorn`). An open screen names them
by `TameBond.ChestId` (a new number each time they are put on; `ChestTarget.OfMount`, `MountChests`), so a screen left open on
chests that are gone closes and moves nothing.

**The ram** (`Animal.CanRam`, `TryRam`; the triceratops). The front rider's attack button makes the mount ram and never swings what
is in hand, even while it gathers its breath: a rush at full speed for `TamingConfig.RamSeconds` (`MountMotion.Rush`, paid like a
run), every `RamCooldownSeconds`. Whoever stands before its head (`Animal.RamFront`) is thrown aside once, struck in the rider's name
(`Rides.StrikeForRider`), but never a player nor anybody's tamed animal. A client moves its own mount and asks for the blows
(`NetIntentKind.MountRam`).

**Seats.** One saddle opens every seat, one rider each (`TameBond.Seat`, `SeatOf`, `RiderAt`); only seat 0, the front, steers
(`Animal.IsDriven`). The owner and everybody in the owner's player group, online or not (`TamingInteraction.MaySteer`; the
server asks `PlayerGroups.AreTogether`, a client its own `GroupStateData.Includes` with the bond's `OwnerName`), take the
front when it is free, otherwise the first free seat behind; the group only rides, everything else (the saddle, staying)
stays the owner's. Anybody else may take a free seat behind only while somebody sits in front, so a stranger can
never ride off with somebody's mount. A rider behind sits at `MountMotion.SeatEye` (the front eye plus its seat's
offset, turned with the mount), looks around freely, can use items and fight as a rider can, and gets off alone. When
the front rider gets off, the rear one stays put without control and the mount stands still (`WildlifeManager`
gives a ridden mount no wander goal); it moves up by getting off and on again.

**Stamina** (`MountStamina` over the shared `Player/StaminaPool`, `Animal.Stamina`): running drains `sprint` per second,
a jump costs `jump`, a flyer's climb `climb` per second; it comes back at `regen` standing or walking and `airRegen`
otherwise, after `TamingConfig.StaminaRegenPauseSeconds`. Empty, the mount is exhausted until it has
`StaminaRecoverShare` back: a walker drops to its walk and cannot run or jump, a flyer cannot rise and sinks at
`ExhaustedSinkSpeed` until it lands (a glider until it has only its wings' room left under it), never dropping its rider
(`MountMotion.Step`). Whoever simulates the ride decides
it, like the player's own stamina: singleplayer, or the front rider's client, which reports it at the end of its
`PlayerState` (`Rides.ReportStamina`, ignored from anybody but the front rider); the server sends it in the bond and
every other client mirrors it. Unridden, the authoritative side rests it (`Animal.TickBond`).

**A mount that never lands** (the sky manta). It is reached where it hovers, and its riders get off onto ground beside or up to
`GlideDismountDropBlocks` under it (`Rides.FindSpot`); with none there the dismount is refused with a toast. Since that can
leave riders over the void when the game ends, a ride remembers where it began (`Animal.RideStart`, until somebody got off
onto ground): a rider saved or disconnecting out there stands where they got on (`Rides.StandingEye`), the mount is saved
where it was then (`Rides.SavedCenter`), and one left out there with nobody steering, a rider behind included, flies back to
that place by itself.

**The bond** (`TameBond`, `Animal.Bond`): its owner's key (a connected player's name; empty in singleplayer, which any
player may treat as theirs), whether it is saddled, staying and the rider of each seat. A tamed animal heeds no player (`Heeds` false, never a
target, never flees), shrugs off every player's blow with a flinch (`MobStrikes.StrikeMob`: a misclick from the saddle
or a stranger's spite never hurts it, and it never strikes back), and stays where it is (`TameBond.Staying`, set when it is
tamed; a staying flyer comes down and sits, `FlyingAnimal.HoldsPerch`) until its owner tells it to follow (`PetFollow`:
off past `FollowStartBlocks`, stops within `FollowStopBlocks`, at a run past `FollowRunBlocks`). It never teleports by itself (a
companion does, below): `/tamed summon` (operators,
`TamedSummon`) brings every animal of the player's, those in play and those set aside (`WorldPersistence.RecallParked`),
onto free ground (`StandingSpot`; `Animal.PlaceBeside`, a glider into free air) around it, but for one somebody rides. It is kept
(`Mob.IsKept`): never faded or despawned, and left out of the natural caps (`IMobPopulation.LivingKept`, still counted
by the hard cap). Out of every player's play, or over a chunk that unloaded, it is set aside whole
(`WildlifeManager.ParkTamed` -> `WorldPersistence.Park`, a pending save entry that is never discarded) and comes back
once its chunk is loaded and a player is within `ParkedReturnBlocks`. Every saddle drops when its wearer dies
(`WildlifeManager.DropWorn`). The saddle's part at seat n is the model's `saddle` (n = 0), `saddle2`, ... group under the
torso (`Animal.SaddlePartOf`), all shrunk to nothing by `Animal.PosePartsAt` unless it is saddled, so they hide in the
world, the shadow pass and DevStudio alike. A save keeps a count (`TameData.Saddles`; an older file's `Saddled`
reads as one, `TameData.SaddleCount`): a camel saved with two, from when each seat took its own, gives both back.

**Settling where it stays** (`Animal.TickStay`, `TameBond.Settled`). A tamed animal told to stay goes into its kind's resting
pose as soon as it stands still on the ground, by day too and saddled or not: the model's looping `stay` clip where it has
one (`Animal.StayClip`: the mouse sits up on its hind legs and begs), else its `sleep` clip (camel, cow, goat, buffalo),
else none; a flyer keeps to its perch (`Animal.StayPose`). It is not asleep: nobody close by gets it up. It rises when told to
follow, when somebody gets on or milks it, and when something moves it faster than `TamingConfig.StayRiseSpeed` (a hard shove, a
step out of a fire), and settles again afterwards. The pose is the whole gait pair like the sleep's (`Animal.ApplyRest`), is not
saved, and reaches clients as `TameBond.SettledBit` in the bond (protocol 231). DevStudio's `stay` mode shows it;
`TamingTests`, `MountServerTests`; `visual-examples/pets-stay.json` (`VOXEL_TIME=147`).

**Trust in a hand with food** (`FoodTrust`, `FoodMood`, ticked by `Animal.TickFood` for every kind with a `tame` object;
authoritative side, not saved). A wild animal that sees its food in a player's hand, a creative player's included, within its
`Animal.LureRange` (`TamingConfig.LureRangeBlocks`; the dragonfly's is as far as it hunts) and with no block between them goes
through stages, and the species only ask `Animal.FoodMood`:
- *Wary* for `WarySeconds`: any attack or flight is off, it stops, faces the holder and watches (the deer's kin lift their head,
  `alert`). The holder, or anybody else a hit could hurt, closing in faster than `SpookClosingSpeed` (over a sneak, under a walk)
  within `SpookRangeBlocks` for `SpookReactSeconds` spooks it.
- *Spooked*: a gray puff (`WildlifeManager.ShowEffect`) and it runs, `Animal.IsBolting` (a grazer and a mouse veer off, a buffalo
  runs in its charge gait, a dragonfly darts up and away), until they are `SpookSafeBlocks` off; `SpookCalmSeconds` of that, or
  `SpookMostSeconds` in all for one in a pen, and it is plainly wild and may start over.
- *Hungry*: it comes up to the holder and stops an arm's length short (`HeedFood`, `LureMove`), past being scared, and pleads
  (`FoodTrust.IsPleading`): the model's `stay` clip where it has one (the mouse), else `Animal.Plead` every few seconds (the
  deer's kin look up, the buffalo noses the ground), while a dragonfly dips before the food.
A charger angry only at being crowded (the moose) lets that go the moment it sees the food (`Boar.OnFoodMood`); a hurt one is soured
and sees none. The food put away or out of range is forgotten after `FoodGraceSeconds`. One fed within `FedCalmSeconds` counts as hungry. The
animal minds its holder however near somebody else stands (`Animal.FoodTargetIn`). Clients see the motion and the counted clips;
only the begging pose needs a bit, `Animal.PleadingBit` of the posture byte (protocol 239). `LivestockTests`;
`visual-examples/food-trust.json` (`VOXEL_TIME=147`).

**Wronged** (`Animal.Resent`: a blow, `MobStrikes.StrikeMob`, or
hands on a wild one's udder) an animal is soured for `ProvokedSeconds`, deaf to food, and answers in its own way (`OnWronged`: a
grazer bolts, a buffalo charges). Foods: the cow takes
wheat or barley, the buffalo the tundra's dry branches or either grain, the goat bark, an apple or barley, the mouse cheese or a soft cheese slice.

**Milking** (`Entities/Milking/`, `Simulation/Milking/`, `MilkingConfig`). An entity file's `milk` object, `{ "liquid": a molten
material, "capacityMl", "refillSeconds", "flowMlPerSecond", "udder": [x, y, z] (model units) }` (`MilkParser` into
`EntityType.Milk`), gives the kind a `MilkStore` (`Animal.Milk`: starts full, refills by itself, dry under `DryBelowMl`). A
right-click with a vessel that takes the liquid (`LiquidVessels.Judge`; buckets do through their `liquidForms`) on such an
animal (`MilkInteraction`, ahead of the taming click) starts a milking on a tamed one of the player's own or their group's,
and wrongs a wild one, which gives nothing; a dry animal, a full vessel and somebody else's animal refuse with a toast. It is
held like a tap: `MilkingManager` runs milk into the vessel at the kind's rate while the button is down, the same vessel in the
same hand and the aim on the animal, holds while the aim is off it, and ends with the button, a full vessel or an empty
animal, which stands still meanwhile (`Animal.IsBeingMilked`). A crouched click never milks (it sets the bucket down). The arm
reaches for the udder like a tapper's, `MilkStream` runs a thin jet at each pull (`MilkJet`, drawn by `MilkJetPass`) and plays `milk_squirt`, and the look label of a tamed
animal shows its milk as a bar. The milk left is saved (`MobData.Milk`) and rides the bond to every client; no code names a
species. `MilkingManagerTests`, `visual-examples/milking.json`.

**Companions** (`TameSpec.Companion`, the entity file's `tame.companion`; the pet **mouse**, tamed with either cheese). Livestock and
mounts walk at heel; a companion lives round its owner:
- *Nothing hurts it.* `Animal.IsUndying` makes it ambient (`Mob.IsAmbient`), so no blow, missile, spell, trap, blast or falling
  block finds it, no hazard bites, effects never stay (`Mob.ShedsEffects`) and `Slay` does nothing. The crosshair still names it
  (`Mob.IsLabeledUnharmed`), without a health bar.
- *It roams* (`PetRoam`, in place of `PetFollow`): strolls round its owner, and runs back when further off than
  `CompanionConfig.RoamBlocks`. An empty hand tells it to stay or follow like any pet (it stays until first told to follow).
- *It fetches* (`PetFetching`, `FetchErrand` on its bond): it runs to the nearest drop within `FetchRangeBlocks` of its owner, takes
  the whole `ItemDrop` in its mouth (`ItemDrop.CarryBy`, `DropStick.Carried`: it rides the pet, nobody can take it, it never
  ages out or merges) and lays it at the owner's feet, where they collect it as always. `PetFetching.IsWanted` leaves what is
  still falling, fresh, in the owner's own reach or near another player, and everything `ItemDrop.LaidDown`: what a player threw
  out of their pack, what a full pack left over, and what a pet has laid down once, so a full pack makes no loop. The flag
  survives a merge and a save. A drop it cannot get to within `FetchPatienceSeconds` it leaves alone for a while.
- *What it carries is never lost*: the drop stays an entry of the `DropManager`. Told to stay, its owner gone, or itself set
  aside (`DropManager.ReleaseOrphans`), it falls where it is; a save writes it as a loose drop.
- *It is never left behind* (`CompanionCatchUp`): told to follow and further off than `CatchUpBlocks`, or out of its range for
  `StrandedSeconds`, it turns up on free ground by its owner; one set aside with its chunk is called back the same way
  (`WorldPersistence.RecallParked`, companions only).
- *A wild one's bait* (`tame.eatsOffGround`, `GroundBait`): it comes for its food lying on the ground, eats one and is calm for
  `FedCalmSeconds`, long enough to walk up and feed it by hand, which alone can tame it.
`CompanionTests`, `visual-examples/pet-mouse.json`.

**The dragonfly's lure.** A wild dragonfly hungry for the food held out to it, or fed within `FedCalmSeconds`, hovers
`LureHoldBlocks` in front of the holder's eye (`Dragonfly.LureSpot`) and never bites, nor in any other stage of its trust, so it can
be fed until it is tame. A blow sours it for `ProvokedSeconds` (`Animal.IsSoured`), and meat no longer holds it off.

### Critters

The small life of the wild (`FlyingCritter`, `Critter`; `Firefly`, `Butterfly`, `Beetle`, `Frog`, `Moth`; tuning `WildlifeConfig`
`Critter*`/`Firefly*`/`Butterfly*`/`Beetle*`/`Frog*`/`Moth*`): wildlife species like any other (`WildlifeSpecies`, `NetEntityKind`
36-39 and 41-58, protocols 108 and 119-122), with three rules of their own. The tiny ones that drop nothing are **`ambient`** (every critter file but the mouse, lizard, squirrel, bats, earthworm and tumbleweed): they keep their visuals, movement and idle sounds but take no damage (`Mob.TakeDamage` and `MobStrikes.StrikeMob` refuse), show no healthbar (`BillboardPasses`), and every aim test skips them (`Mob.AimPointFrom` is null, so the punch, the sweep and the look label pass through; `ThrownProjectile.FindMobHit`, which thrown items and spell projectiles share, and `SpellTargeting.Within`), so a swing hits what is behind. The flag is read from the entity file on both sides, so nothing rides the wire. A step still squashes one (`Mob.Slay`). Their `hp` 1 stays only because a `Mob` needs a pool. They have **one hit point** and are **harmless**: by default `Heeds` is
false and `Ignores` true for everybody, so they only wander (a flyer between wander points low over the ground at its
`FlightTuning`, a walker on the ground), and a natural spawn never rolls them a champion (`WildlifeSpecies.IsCritter`).
They keep **their hours** (`WildlifeSpecies.HoursOf`, `CritterHours`, `CritterHoursRule.Admits` against the night factor):
fireflies by night, butterflies and beetles by day, frogs at any hour; a spawn rule only picks a species in its hours
(`WildlifeSpawnRule.LivesIn`'s `night`) and `WildlifeManager.IsOutOfHours` (the `RealmMobManager` hook beside the despawn
radius) fades one out, dropping nothing, once its hours end. In the underground jungle it is always night (`CritterSpawnRules.NightIn`), so fireflies are out there at any hour. A spawn turn that picks a critter places a **group**
(`WildlifeSpecies.GroupOf`, within `CritterGroupSpreadBlocks`). Fireflies drift over forest, taiga, jungle, savanna,
steppe, swamp and mangrove; butterflies over forest, steppe, savanna and jungle; beetles on desert, savanna and forest
ground; frogs at the waterside (anywhere in the jungle, the swamp and the mangrove). They drop nothing (no loot table) and squish when hit. Their models are authored four
times too big and drawn at the entity file's `scale`; the config sizes are the drawn body's and the bases divide the scale
out (`DrawnHeight`), so the species table's size is the true one. The firefly's lantern glows (`emissive` and its mask).
The insect and frog skins use three texels per model unit in `tools/generate-small-critter-models.py`. `CritterTests`; `visual-examples/critters.json`
(`VOXEL_TIME=147`: a firefly swarm at midnight, then butterflies, a beetle and a frog at noon, the fireflies gone).

**Their own spawner** (`Simulation/CritterSpawner`, built and ticked by `WildlifeManager`; `CritterSpawnRules`,
`SpawnTurnTimer`, `WeightedPick`). The wildlife turn never picks a critter (`WildlifeSpecies.IsCritter`); the critters
come on a clock (`CritterSpawnIntervalSeconds`) and under a budget (`MobCaps.CritterCap`) of their own, nearer than an
animal since they are too small to see from far (`CritterSpawnMin..MaxRadiusBlocks`). Each turn searches the realm its
target stands in: on the **surface** a dry column whose species the animals' own rule table rolls
(`WildlifeSpawnRules.Pick` among the critters); **underground** any cave floor, lit or dark
(`MobSpawner.TryFindCaveSpawn` with a search that refuses no light), the species by cave biome
(`CritterSpawnRules.Cave`); in **hell** a hell floor, the species by hell biome (`CritterSpawnRules.Hell`); in the
**sky band** an island top (`MobSpawner.TryFindSkySpawn`), the species by sky biome (`CritterSpawnRules.Sky`: the
wind seed over the meadows). A realm rule is a `RealmCritterRule<TBiome>` (kind, weight, biomes), and the hours hold there
too. The group stands on floors found by `MobSpawner.TryScanFloor` around the first, and a flyer appears
`CritterAirLiftMin..MaxBlocks` over its floor, low enough for a cave. By night `LampTurnChance` of the surface turns
are **lamp turns** first: a column `LampSpawnMin..MaxRadiusBlocks` from the target whose air holds block light of
`LampMinBlockLight` or more takes a group of a light-drawn species of its biome (`WildlifeSpecies.IsLightDrawn`),
unless `LampMaxNearby` of it already fly within `LampCrowdRadiusBlocks`, so a lit base draws its moths without
filling the cap with them.

**Beetles and glowing flies** (`Beetle` and `Firefly`, each one class over its species like `Fish`; Blockbench
models with separate glow masks). Beside the beetle: the **scarab** of the desert days and the DesertEcho caves (gold flecks
that glint: `emissive` and its mask), the **cinder beetle** of the Charred land and the MagmaDeep caves at any hour
(the big one, its cracks glowing), the **dung beetle** of the savanna days (it rolls its ball ahead of it walking
backward, which is its model's doing alone: the body is authored facing the `Ball` group its `walk` clip spins) and
the tiny **ladybug** of the forest and jungle days. Beside the firefly: the **ember fly** of hell's MagmaCaverns, at
any hour, in bigger swarms that rise high (`EmberFly*`). **A step squashes the tiny ones**
(`WildlifeSpecies.IsSquashable`: a critter of the ground no taller than `CritterSquashMaxHeight`, so the beetles but
the cinder beetle and the snails, never a shell crab, a frog or a flyer; `MobTargets.StepsOn`, `WildlifeManager.SquashUnderfoot`): the feet of a
player moving at `CritterSquashMinSpeed` or faster, or coming down that fast, over its center. Sneaking, flying or
standing still spares it. It runs on the authoritative side, so a client sees the death like any other.
`CritterTests`; `visual-examples/beetle-kin.json`.

**Shell critters** (`ShellCritter`, one class over four species with embedded skins): the **snail**
of the damp ground (the waterside of forest, taiga and steppe, the whole jungle), the **crystal snail** of the
Crystal caves (its shell a cluster of glowing prisms), the **hermit crab** of the beaches (a `Beach` rule like the crab's; both
weigh several times more on a wide beach, `Biome.Beach` in `WildlifeSpawnRules`, where the King Crab keeps its rule) and
the **skull crab** of hell's Ashlands. The first critters with a habit: one **heeds** whoever a hit could hurt
within `ShellWithdrawRangeBlocks` (never a creative or flying player), stops and holds the looping `hide` pose (set
as its gait, so no action clip is involved), and comes out `ShellHideSeconds` after the last frame anybody was that
near. Withdrawn is bit 0 of its `Posture`, so a client's mirror hides with it. The snails and the hermit crab have one
hit point; the snails are small enough to squash, the two crabs are about the mouse's size (`ShellCrab*`) and are not.
The crabs are not `ambient`, unlike the snails: a blow, an arrow or a spell lands on them.
The **skull crab** takes a few blows, and hurt it turns on whoever did it for `SkullCrabAngerSeconds`
(`SkullCrab*`): it chases them, up single blocks too, and pinches at the `impact` event of its `pinch` clip for a
little damage and a short `poison`, then goes back to hiding. `CritterTests`; `visual-examples/shell-critters.json`.

**Skittish critters** (`SkittishCritter`, one class over four species, each with a `SkittishTuning` in
`WildlifeConfig`; Blockbench models, `USER_TODO.md`): the **mouse** (forest, taiga, steppe, savanna, any hour; cheese calls its flight off, wins it over in stages and tames it, see "Taming and mounts"), the
**lizard** (desert and savanna days), the **grasshopper** (steppe, savanna and forest days) and the **jerboa**
(desert nights). The mouse and the lizard are the size of a small mob (too big to squash), still of one hit point. The last two are
**hoppers** (`SkittishTuning.HopSpeed` above 0, `SkittishCritter.Hops`): one never walks, it stands still on the
ground and covers ground only in leaps (`Locomote`: a take-off at the hop speed up and the walk or dart speed along,
never off a ledge, the jump speed after a leap a step stopped; it stops dead where it lands and rests
`SkittishHopRest*` before the next), and its `walk` clip is one leap, restarted at each take-off
(`EntityAnimator.RestartMove`) and timed to the air time, on a client's mirror from the velocity alone. Like the deer, one
heeds whoever a hit could hurt inside its range and bolts straight away from them, veering up to
`SkittishVeerDegrees`, at its dart factor for `SkittishFleeSeconds`, again and again while they keep near; a client
reads the dash from the mirrored velocity. `CritterTests`; `visual-examples/skittish-critters.json`.

**The dart frog** (`Frog`'s second species, jungle only) carries a **touch effect** (`Animal.TouchEffect`, venom for
`DartFrogVenomScale` of its time), the reusable rule for any skin that harms: `WildlifeManager.TouchBarefoot` puts it
on a player whose body touches the animal unless `IMobTarget.FeetCovered` (boots in `GearSlot.Feet`:
`Equipment.Wears`, set on the `Camera` by `LocalPlayer.ApplyGear` and computed by `ServerPlayer`), and
`MobStrikes.StrikeMob` puts it on the striker of a melee blow without a blade unless gloves are worn
(`GearSlot.Gloves`). Both run on the authoritative side.

**Moths** (`Moth`, one class over four species on one rig, like `Fish`; `moth.json`, `ember_moth.json`,
`frost_moth.json`, `ash_moth.json`; swept forewings and hindwings, embedded 96×96 skins). The
**moth** flies the surface nights everywhere but the tundra and the Charred land; the **ember moth** the Charred
nights (its wing marks glow: `emissive` and its mask); the **frost moth** the FrozenEcho caves at any hour (glowing
too); the **ash moth** hell's Ashlands at any hour, slower and in bigger groups. What draws them is the reusable
**light lure** (`Entities/Wildlife/LightLure`, `LightDraw`, `WildlifeConfig.LightLure*`): every
`LightLureScanSeconds` it finds the nearest block emitting `LightLureMinEmission` or more within
`LightLureRangeBlocks` that nothing solid hides (a straight-line check), or a burning station or lantern
(`ChunkManager.ManMadePointLights`), and hands out a point circling it, which `FlyingCritter.Lure` flies to at full
speed instead of the wander point. `Moth.DrawOf` says what counts: only man-made light for the moth
(`BlockType.ManMadeEmission`: a torch, a lamp), any glow for the ember and frost moths (`BlockType.Emission`: lava
and fire too), none for the ash moth. Authoritative side only; a client sees the flight in the mirrored positions.
`CritterTests` (the budget, the realm rules, the lure's kinds and line of sight, a moth gathering at a torch);
`visual-examples/moths.json` (`VOXEL_TIME=147`: a torch at midnight, the moths the lamp turns bring to it, then the
four species side by side).

### Sea life

The sea's animals (`plans/TODO.md` `F-19`) are `AquaticAnimal`s (`Entities/Wildlife/`), wildlife species like the rest
(`WildlifeKind.Cod..Jellyfish`, wire kinds 25..29, the same `WildlifeManager`, budget and saves). Built in Blockbench
through its MCP plugin, facing -Z, the lowest fin or tentacle on y = 0, no rest rotations; the pectoral fins lie flat
along X and every locomotion clip keys their droop and sweep. A body wave is a yaw (rotation y) that travels down the
chain with a phase lag per joint.

- **Swimming.** A swimmer is a flyer whose medium is water (`Mob.Swims`; `RiggedMob.Fly` is the one steering): the
  seabed is its floor (`FlightSteering.GroundBelow` with `fluidIsFloor` off, so the kind's hover band is the height it
  keeps over the bed), the goal height and the velocity both stay under the surface (`FlightSteering.SwimCeiling`,
  `MobSwimSurfaceMarginBlocks`; `HoldUnderCeiling` caps the wall probe's climb, which once lifted a fish over a shore
  step into the air), a horizontal step into a cell with no fluid, or into water shallower than the body needs and
  shallower than where it is, is dropped (`FlightSteering.AvoidDry` with `RiggedMob.MinSwimDepth`, so it presses along
  the shore and the edge of the shallows), and its wander goals lie in fluid cells (`Mob.FlyingWanderGoal`). Its
  locomotion clip is `swim` (`RiggedMob.MoveClip`).
- **Shallows** (`Entities/SwimDepth`, `WildlifeConfig.SwimDepthMarginBlocks`, `ShallowsEscape*`): a column's depth runs
  from its bed to its surface (`WaterDepth`); a body needs its height plus the margin (`Needed`, so a cod or salmon
  shuns one-deep water and a tuna two-deep). A swimmer whose own column is too shallow swims first to the nearest column
  deep enough (`NearestDeep`, re-searched every `ShallowsEscapeRepathSeconds`), before its threat, lure or wander.
- **Beached.** Only when neither the cell of its center nor that of its belly holds fluid (`SwimDepth.InWater`; one
  bobbing at the surface with its back out still swims, where a center-cell rule once left a fish floating beached
  until it died). Beached it is a walker under gravity that plays its `flop` (a fish hops toward the nearest water
  within `FlopWaterSearchBlocks` at `FlopTowardWaterSpeed`, `SwimDepth.NearestWater`, at random with none near; `Flop*`
  in `WildlifeConfig`) and loses `BeachedDamage` every `BeachedDamageIntervalSeconds`; a dying swimmer is a walker too,
  so it floats belly-up. `Animal.Posture` carries a darting bit and a beached bit (`SeaLifeTests`).
  All of this runs in the authoritative tick; a client mirrors the position and the posture bits. `visual-examples/fish-shallows.json`
  (`VOXEL_TIME=147`) films cod on a lake's one-deep shelf and one on its shore swimming out to the deeper water.
- **Spawning.** `WildlifeManager.UpdateSpawning` rolls `SeaSpawnChance` of its turns for the sea first when surface water
  lies within `SeaSpawnNearBlocks` of the target: `MobSpawner.TryFindWaterSpawn` takes a ring column (never one whose top fluid burns: a Charred lake's lava is no sea) whose terrain lies under
  its water level, `WildlifeSpawnRules.PickSea` picks by the column's water depth and biome (`SeaSpawnRule.LivesIn`:
  cod and tuna, the shark and the jellyfish only in the ocean, each from its `...MinWaterDepthBlocks`, the salmon in any
  water; a row's `FreshBiomes` keeps a fresh-water fish out of the ocean and in its own lands: the trout in forest,
  taiga, frozen and steppe water, the catfish in forest, steppe, savanna, jungle, swamp and mangrove water), and
  `PlaceInWater` puts the body at a random height between the bed and the surface, never in water shallower than
  it needs (`SwimDepth.Needed`: a school mate's column on a shelf is skipped). A fish arrives with a school of
  `Fish.SchoolSizeOf` (the trout in schools, the catfish alone), the rest following the first (`Fish.Follow`). Sea
  animals count in the wildlife budget; the shore and ocean boost (see "Spawn boosts") adds its own schools besides.
- **Fish** (`Fish`, one class over `Cod`/`Salmon`/`Tuna`/`Trout`/`Catfish`, per-kind numbers in `WildlifeConfig` and
  `FreshwaterFishConfig`; the trout quick, the catfish large, slow and low over the bed): neutral. A threat within
  `FishDartRangeBlocks` (`FishAlarmFactor` times that for `FishAlarmSeconds` after a blow) sends it fleeing straight away on its
  `dart` clip at `FishDartSpeedFactor` of its cruise; a player in the water (`IMobTarget.IsInWater`) splashes, alarming it
  from `FishSwimmerAlertFactor` times as far; calm, it wanders, or swims to its place beside its school leader. A floating
  fishing lure draws it (`Fish.DrawTo`, it leaves its hover band over the bed and noses up `LureNoseDepthBlocks` under it); a threat scares it off the lure (it
  shuns lures `FishScaredOffLureSeconds`); hooked (`Hook`), it ignores threats and thrashes in a loop about the lure; a lost
  fight spooks it (`Spook`: it flees the angler and shuns lures), a catch removes it at once (`Land`). See "Fishing" in
  `player-systems.md`.
- **Shark** (`Shark`, hostile): a player within `SharkNoticeRangeBlocks` is charged on `charge` at `SharkChargeSpeedFactor`; within
  `SharkBiteReach` of their chest in 3D and off its cooldown it plays `bite`, lunging, and at the `impact` event lands
  `SharkBiteDamage`. It never leaves the water, so a player ashore is only bitten at the water's edge.
- **Jellyfish** (`Jellyfish`, neutral): never chases, it drifts at `JellyfishDriftSpeed`; a player within `JellyfishStingReach`
  of its bell makes it play `sting`, and at `impact` everyone still in reach takes `JellyfishStingDamage` and `venom`.
- **Loot.** Fish drop their raw item (`raw_cod`, `raw_salmon`, `raw_tuna`, `raw_trout`, `raw_catfish`, cooked on a campfire into `cooked_*` that heal) and
  now and then a bone; the shark drops `shark_tooth`, the jellyfish `jellyfish_gel` (trophies for now). `visual-examples/sea-life.json` films them.

The sea models embed their skins. The shark and fish have tapered bodies, swept fins and separate
tail groups. The two jellyfish share a segmented bell and banded tentacles, with a separate emissive
mask for the sea species.

The model contracts:
- **Shark** (`shark.json`, hostile, hp 70), about 3.5 blocks long. `Body` > `Head` > `Jaw`; under `Body` also
  `DorsalFin`, `PectoralFinL/R` and `Tail1` > `Tail2` > `TailFin`, with `PelvicFinL/R` under `Tail1`. Clips: `idle`
  (a slow hover), `swim`, `charge` (a fast, wide wave with the jaw open), `bite` with `impact` (a lunge, the snap and
  a head shake), `hurt`, `death` (it rolls belly-up) and `spawn` (a scale pop on `Body`).
- **Cod, Salmon, Tuna, Trout, Catfish** (`cod.json`, `salmon.json`, `trout.json` hp 4, `tuna.json`, `catfish.json`
  hp 10, all neutral): five models with their own
  proportions and skins over **one fish contract**, so one class can drive them all. `Body` > `Head` > `Jaw`; under
  `Body` also `DorsalFin`, `FinL/R` and `Tail` > `TailFin`. Clips: `idle`, `swim`, `dart` (the flee burst, a short
  loop), `flop` (a loop: on its side out of water, `Body` rolled 90 degrees and dropped onto its flank), `hurt` and
  `death` (belly-up).
- **Jellyfish** (`jellyfish.json`, neutral, hp 6): `Bell` > `BellRim`; under `Bell` the four oral arms `Arm1..4` and
  the eight tentacles `Tentacle1..8` (clockwise from the front), each with a `...Lower` child, all hanging straight
  down. Clips: `idle` (a drift), `swim` (the bell pulse, a scale track on `Bell` and `BellRim`, the tentacles trailing
  in and flaring out), `sting` with `impact` (the tentacles whip outward), `hurt` and `death` (the bell deflates and
  tips over). Its skin is opaque: translucency is a wiring decision.

### Sky jellyfish

A wildlife species of the sky islands (`SkyJellyfish`, `WildlifeKind.SkyJellyfish`, wire kind 35, `sky_jellyfish.json`:
neutral, hp 200, loot `jellyfish_gel` and sometimes `cloud_shard`): the sea jellyfish's rig three times the size
(3.75 blocks tall, about twice a player), cloud-white with blue tentacles. It is a flyer, not a swimmer, heeds
nobody (`Heeds` is false) and hurts nobody. Numbers: `SkyJelly*` in `WildlifeConfig`.

- **Movement.** It never holds a height (`SkyJellyfish.Locomote` over `RiggedMob.Fly`'s `glide`): it sinks at
  `SkyJellySinkSpeed` while it drifts at `SkyJellyDriftSpeed` toward its wander point (leashed to
  `SkyJellyRoamRadiusBlocks` of `Home`, where it spawned). Below its pulse line (`SkyJellyfish.PulseLine`: the
  height it is headed for, clamped to `SkyJellyRoamDropBlocks` under and `SkyJellyRoamRiseBlocks` over home) or
  after `SkyJellyGlideMin..MaxSeconds` of gliding it plays `pulse` (a counted action, so a mirror plays it too);
  the clip's `thrust` event sets its upward speed to `SkyJellyThrustSpeed`, the only push it ever gives itself,
  which `SkyJellyThrustDrag` wears down into a float up at `SkyJellyRiseSpeed` for `SkyJellyFloatMin..MaxSeconds`
  (`IsRising`). Over its band it only glides. A blow makes a gliding one pulse at once. Over ground it keeps the
  flight tuning's hover band. It stays level (`RiggedMob.LeansIntoFlight` false) and its `swim` clip follows its
  horizontal drift only.
- **Standing on it** (`Player/MobPlatforms.cs`, the entity file's `platform`): the top of a platform mob's body box
  is a one-way platform. `PlayerPhysics.RidePlatform` asks `MobPlatforms.Catch` after the body's own move: a body
  whose footprint is over the top, that is not moving up faster than the mob, whose feet began the frame at most
  `PlayerConfig.PlatformCatchBlocks` under the top and have reached it (or are within `PlatformStickBlocks` above
  it for the mob already ridden) is put on the top, carried by the mob's velocity through the collision sweep, and
  is grounded (it walks and jumps there); from the side and from below it passes through as with any mob.
  `Camera.IsOnPlatform` cushions the landing (`LocalPlayer.UpdateHealth`, no fall damage). `World` hands
  `Camera.Update` its live mob list, on a client too (its mirrors). The server never simulates a body, so
  `MobPlatforms.Supports` (wide: `NetPlatformReachBlocks`, `NetPlatformSlackBlocks`) counts as ground in
  `MovementRules.Judge` (no hover or rise-budget rejection while the mob lifts the body) and as ground and a
  cushion in `ServerPlayer.ObserveAcceptedState`.
- **Bell wobble** (for show only): the frame `RidePlatform` catches a body it calls `Mob.LandedOn(impactSpeed)`
  (nothing by default; a client's mirror gets it too, from its own player). `SkyJellyfish.LandedOn` kicks a
  `Spring` (`SkyJellyBounce*`: the kick grows with the speed up to `SkyJellyBounceFullSpeed`, never under
  `SkyJellyBounceMinShare`), stepped in `AnimateCosmetics`. Its value (`BellSquash`) is laid over the animator's
  pose in `SkyJellyfish.PosePartsAt` through `Posing/SquashPose`: `Bell` is pressed flat, bulged and dipped on
  top of whatever its clips give it, `BellRim` with it, and every other child of `Bell` is scaled back by the
  inverse, so the arms and tentacles ride the bell at their own size and go on playing their clips. The body box
  a rider stands on does not move. `RiggedMob.PosePartsAt(skeleton, root, parts)` is the pose on any root (what
  `PoseParts` and DevStudio call). DevStudio offers a platform kind the `landing` mode
  (`EntityPreviewState.LandingMode`: one landing every `LandingPeriod`).
- **Spawning.** A turn of the sky (see "The sky islands' animals") that nothing else took:
  `MobSpawner.TryFindSkySpawn` finds an island top in a zone like a sky mob's, and one jellyfish appears
  `SkyJellySpawnLiftMin..MaxBlocks` over it, unless `SkyJellyMaxNearby` already drift within
  `SkyJellyCrowdRadiusBlocks` of that player. No regional danger is rolled for it.
- **Model** (`sky_jellyfish.bbmodel`, 192x192 embedded skin): the jellyfish contract (`Bell` > `BellRim`, `Arm1..4`,
  `Tentacle1..8`, each with a `...Lower`), plus tapered cloud puffs and crown panels on the bell. Clips: `idle`,
  `swim`, `pulse` with `thrust`, `hurt`, `death`.
- `SkyJellyfishTests`; `visual-examples/sky-jellyfish.json` (`VOXEL_TIME=147`) films the glide, a pulse and a
  survival drop onto the bell (`land_a..d` follow the landing and the bell's wobble). Each pulse is heard (its `voice`). Known gaps: landing
  on it does not dip its body (the wobble is drawn only), and only the viewer's own landing wobbles it (another
  player's is never told to a client; mobs do not stand on platforms); its hurt health bar is drawn at the top of
  the bell, where a rider stands.

### The sky islands' animals

`Entities/Wildlife/Sky/`: the sky manta, the cloud sheep and the shrine fox, three wildlife species (kinds 67-69, wire
195-197) that never hurt anybody. Numbers: `SkyMantaConfig`, `CloudSheepConfig`, `ShrineFoxConfig`. Models and their
glow layers: `tools/generate-sky-fauna-models.py`.

- **Spawning** (`Simulation/SkyFauna/SkyFaunaSpawner`, owned by `WildlifeManager`). A wildlife spawn turn for a player in
  the sky band (`MobSpawner.InSkyBand`) is the sky's alone, and goes to the first that has something to do: a group of
  mantas while fewer than `FewNearby` are within `CrowdRadiusBlocks` of the player; a shrine fox when its own clock is up
  (counted in sky turns, `FirstMin..MaxSeconds`, then `NextMin..MaxSeconds`), at a bell pavilion or gate of the sky people
  within `SkyHomeConfig.FoxDrawRadius` before anywhere else (`FoxPlace.TryAtShrine`); a herd of sheep with `HerdChance`; else a
  sky jellyfish. Most island ground is near an edge, so a herd and a fox look at several spots a turn (`SpotsPerTurn`)
  for one with room, or one a trail starts from. Every one is placed through the wildlife budget and the crowd cap (`WildlifeManager.SpawnNaturally`),
  and island ground is only ever found through `MobSpawner.TryFindSkySpawn` and `TryScanFloor`.
- **Sky manta** (`SkyManta`, a flyer that never lands, hp 320, about 10 blocks across the wings; only the body between
  them is solid to a hit). Two or three share a `MantaCircle`: each mate flies its own, wider, higher and
  `MateLagRadians` further back, all at the same turns a second, so the group keeps its shape. It steers for the spot
  `CircleLeadRadians` further round. **Nose first**: only its heading is steered (`SkyManta.FlyAlongNose`: at most
  `MaxTurnRate`, eased in and out) and its velocity is always along that heading, instead of the shared `RiggedMob.Fly`,
  whose nose and velocity turn each on its own; and it never `Wanders`, since the shared stroll turns the nose to a random
  point (`RiggedMob.WanderMove`) whatever the kind's own `Locomote` flies to; it looks `LookBlocks` ahead and turns round what is solid, slows and stops rather
  than slides against it, and no shove or nudge moves it. The spawner takes a circle only where its whole ring is loaded and empty
  (`SkyMantaSpawns.IsOpenRing`), counting only wild ones as company. Hurt, it drifts off and up from the nearest player for `AwaySeconds`
  and then circles where that brought it. Long wingbeats (`fly`) take turns with a glide (`glide`, posture bit 0), and
  now and then it turns over once (`roll`, its one counted action). The bank and the pitch along its climb are drawn only
  (`AnimateCosmetics`), read from how its facing and height change, so a mirror banks by itself. The circle is not saved:
  a restored one takes a fresh circle beside it (`MantaCircle.Beside`). **Lured:** its food held out within `LureNoticeBlocks`
  calls it off its circle (`Heeds` picks the holder itself, a creative one too). `HoldWary` glides to a place
  `WaryHoldBlocks` off and hangs there, its nose weaving about the holder; `ComeHungry` comes in and hovers low beside them
  (`MantaHover.Find`: in sight and in reach, past an island's edge or over the ground, room for the wings first), mates
  `MateHoverRadians` apart. Which one runs is its `FoodMood`, wary or hungry; rushed while wary, it is off for
  `SpookAwaySeconds` as from a blow. The food gone, it takes a fresh circle
  higher up. **Tamed** (`Keep`): it stays by hovering in place, `HoverRiseBlocks` over ground within `StayGroundBlocks`; it
  follows by circling over its owner, faster the further they are, and comes down beside one who crouches or holds its food or
  a saddle; it waits `WaitSeconds` after a ride. **Ridden** its wings and bank go by its motion on every side
  (`TickWings`), whatever the posture byte says.
- **Cloud sheep** (`CloudSheep`, hp 18, herds of `HerdMin..Max` on a sky meadow with room round it,
  `CloudSheepHerds.HasRoom`). It lets a player walk up to it. `CloudSheepHerds.Update` tells each sheep the middle of the
  others (`Mob.WanderAnchor`), lifts its head at a galeraptor within `RaptorAlertBlocks` and sends it running from one within
  `RaptorFleeBlocks`, asleep or not; a scare, a blow's too, takes the sheep within `PanicBlocks` along, once. Running it
  bounds (`hop`), but only with ground ahead along the way it really runs, and the shared ledge caution keeps it on its island. In the air it never
  falls faster than `FallSpeed` and paddles (`float`, posture bit 0), so no fall hurts it.
  **Wool** is built in `tools/generate-sky-fauna-models.py`. The stepped banks of wool and their wind curls belong to
  `Fleece`, with the tuft on its child `Tail`. The forelock on `HeadWool` stays on the shorn sheep.
  A right-click with any item of the `knife` tag (the flint knife, every dagger)
  shears a whole fleece (`Interaction/ShearInteraction`, `CloudSheep.TryShear`): `WoolMin..Max` `cloud_wool` fall beside it,
  and the sheep holds no grudge. Bare at first, it is whole again after `RegrowSeconds`;
  posture bits 1-4 carry how much is missing (`WoolScale` draws it) and the seconds left are saved
  (`MobData.Habit`, `Animal.SavedHabit`). Killed, it drops `raw_mutton` from its loot table, and wool only while its fleece
  is whole (`WildlifeManager.DropWorn`). Cloud wool makes bandages (`bandage_from_wool.json`) and halves the shards of the
  cloud boots (`cloud_boots_from_wool.json`).
- **Shrine fox** (`ShrineFox`, hp 40, no loot, `FoxMood`). `tools/generate-sky-fauna-models.py` builds the
  slender white fox with a stepped muzzle, vermilion markings, a bell and folded papers on its collar, and three segmented tails
  with emissive tips. It sits facing whoever is within `WatchRangeBlocks`. Somebody
  within `ApproachBlocks` (less for one who sneaks), a creative player too, sends it off along its trail:
  `FoxTrail.Find` walks out over the ground it can step on, so the trail stays on its island, and ends
  `TrailMin..MaxSteps` away (nearer on small ground) beside a cell of natural earth nobody placed, the most sheltered of
  those drawn. The trail keeps clear of whoever sent the fox off (`TrailClearBlocks`): through them it would only be
  shoved back. It trots `StageMin..MaxSteps` cells, looks back (`look_back`), sits until its follower is within
  `FollowBlocks` and goes on; left alone for `GiveUpSeconds` it only watches again and goes on from there. A trot swings
  wide of the trail's corners, so it goes on from the nearest of the next `TrailLookAhead` steps on its own level and
  never turns back for a missed one; it slows to `CornerPace` where the trail bends, climbs or drops. Held up for
  `StuckSeconds` (somebody in its way, a new wall) it looks for another trail from there, `MaxDetours` times a stage
  before it slips away. At the end it digs (`dig`), sits by the cache for `GuardSeconds`, trots off and vanishes
  (`vanish`, then `HasStrayed`). With nothing to lead to it just slips away. Hurt, it bolts for `BoltSeconds` and is
  gone. A saved fox remembers only that its cache is dug (`Habit` 1).
  **The cache**: the `unearth` event hands the cell to `FoxCaches` (ticked by `MobDirector` on the authoritative side), which
  puts a `ruin_chest_sky` there through `RandomTickCells.Replace` (the full edit path, journaled to clients), marks it player
  placed so it is never sealed as worldgen's, and fills it at once from `loot/fox_cache.json` (`ChestManager.Fill`).
  **Placing one elsewhere**: `FoxPlace(origin, minRadius, maxRadius).TrySpawn(wildlife, chunks)` is the whole spawn rule;
  the sky's turn points it at the player (`FoxPlace.Around`). It searches with `TryFindSkySpawn`, so a place off the
  sky islands needs its own ground search there.
- **Walkers** go nose first too: the sheep and the fox turn at a limited rate, walk the way they point (`Animal.NoseFirst`)
  and keep their facing while they are in the air.
- A mirror gets every counted clip from the attack count and the sit, the float, the wool and the glide from the
  posture byte. `CloudSheepTests`, `ShrineFoxTests` (on `Support/SkyIsle`), `ShearServerTests`;
  `visual-examples/sky-fauna.json` (`VOXEL_TIME=147`) films all three, `manta-riding.json` the manta lured and ridden. Known gap: no sounds of their own (they borrow
  the shared hit and death sounds; the shearing plays `equip`, the digging `hit_grass`).

### Training dummy

`TrainingDummy` (`Entities/Dummies/`, `training_dummy.json`, a `fixture`; numbers in `DummyConfig`) is straw on a post with a
sign on its chest. It is a mob so that every blow, throw, spell and effect tick finds it, and nothing else of one.
`Simulation/Dummies/TrainingDummies` (`World.Dummies`) owns them: no `MobCaps` population, no spawner, no despawn.

- **It never dies and never moves.** `TakeDamage` counts the hit and fills its pool again, so `LastHitDamage` is what an
  unarmored mob would take. `Nudge` does nothing, `Shove` only rocks it on its post (two springs, `ShapeEffect` leans the whole
  rig from the foot), and it falls only when loaded ground under it goes. `/killmobs` skips it, lava and burial do not hurt it.
- **The number** (`DamageMeter`): the bout's damage over its time, each blow counting the wait to the next, never over less
  than `MinBoutSeconds` (a first blow reads as itself). Hits within `SameBlowSeconds` are one blow. It moves only with a hit
  and is held when they stop; a hit after `BoutGapSeconds` of quiet starts a new bout. Everybody's hits add up.
- **The sign** (`Rendering/Overlays/DummySignRenderer`, over `WorldTextBatch.AddFlat`) writes the number and "DPS" on the front
  of the rig's `Sign` part through that part's own matrix, so it leans and swings with the board.
- **Damage numbers** come from `TakeUnshownHits` (status ticks too), not from `MobStrikes.ShowLandedHit`.
- **Hits farm nothing.** It has no loot and never dies, so no kill credit; a blow does not start combat (regeneration runs on)
  and the leech trait heals nothing. What sticks in a mob falls at its foot instead.
- **Placing and taking.** `use.action: "place_entity"` sets it up facing the player where its body fits, up to `MaxPlaced`. A
  sneaking right-click (`Interaction/DummyInteraction`, first in the right-click chain, anybody's) gives the item back.
- **Saves and the wire.** `entities.json` keeps its number as `Dps`, and it is restored at once, even over ground that is not
  loaded. A client's is a mirror (`NetEntityKind.TrainingDummy`, see `NetEntity` for its fields): it floats the difference in
  total damage between two snapshots and rocks with the push it was sent.

Tests: `TrainingDummyTests`. `visual-examples/training-dummy.json`
(`VOXEL_TIME=147`) films it placed, struck, rocking and holding its number.
