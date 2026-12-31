# Casting visuals and status effects

What a cast shows (aim, tip, beams, the wire's spell effects, held channels) and the status effect schema and rules. What a
staff holds and what a cast does is a spell circle: see `arcana.md`.

### What a cast shows

**Beams and flares.** A beam that is delivered once (an echo's) is a **flash**: `SpellFeedback.Beams` (`SpellBeams`) keeps it
from where it left to the landing, held for `SpellConfig.BeamHoldSeconds` and then faded. A held channel's beam is not a
flash but one continuous beam per caster (see "A held channel and its beam" below). `SpellBeamRenderer` draws both
additively with the slice trails (`spell-beam-fragment.glsl` over the shared `world-ribbon-vertex.glsl`, on a grid of
`BeamTexelsPerBlock` texels: a white-hot core, the spell's body and an outer layer of stepped tongues streaming away from
the staff), writing its `glow` share to the bloom's glow buffer, and the **flares** (`SpellFlare`, a camera-facing quad
drawn by `spell-flare-fragment.glsl`: `Tip`, a small dot, plus and ring cycle; `Contact`, a hot heart with flickering
rays). `SpellBeamRibbon` and `SpellFlare.Build` narrow an end right at the camera to `SpellConfig.NearSizeShare` of its
distance, so the staff in the first-person hand never fills the view. `visual-examples/staff-beam-sweep.json`
(`VOXEL_TIME=147`) films a held beam swept across the view in first person and from the shoulder camera.

**The staff's tip and the aim rule.** A staff's model names the point its magic leaves: a Blockbench locator called
`tip` (`HeldModel.Tip`, see `heldModel` in `content-blocks-items.md`; without one, the model's highest point, and for a
staff with no model the grip). `Magic/Tip/StaffTip` carries it into the world through the very matrix the staff is drawn
with (`HeldItemPose.SpriteMatrix`), so an effect placed there sits on the drawn head in first person, from the shoulder
camera and on a remote player: `StaffTips.Local()` for the local player, `StaffTips.Of(RemotePlayer)` for a remote one.
The authoritative side has no drawn hand, so `StaffTip.Rest` poses a settled twin of the body (per hand, resting or
holding a channel) from the caster's eye and look; it is close to the drawn tip, not equal, and
`StaffTips.Of(PlayerContext, staff)` picks the drawn tip for the local camera and the twin for everyone else. The cast
carries the tip as `CircleCast.Tip`.

`SpellAim.Resolve` is the one aim rule, used by the real delivery (`CircleCaster`) and every drawn beam: the **target** is
where a spell flown from the eye along the look stops (a `SpellProjectile`: a cell, a mob, else the end of its range), and
the spell leaves the **tip toward that target**, so it lands under the crosshair with no kink. It leaves from just ahead of
the eye along the look instead (`SpellAim.FromTip` false) when there is no tip, when the way from the eye to the tip is shut
(the tip pokes into a wall, so nothing is cast through it), or when the way from the tip stops more than
`SpellConfig.AimLandingSlackBlocks` short of the target (a corner the crosshair clears). A cast's burst of sparks starts at
the caster's drawn tip (`SpellFx.CasterId`, which the receiver resolves through `StaffTips.OfRemote`).

**The tip glow.** A staff whose selected slot holds a circle it can cast shows a small `Tip` flare in the spell's color at its
tip (`Magic/Tip/TipGlows`: `SpellConfig.TipReadyRadiusBlocks` and `TipReadyAlpha`, growing to `TipCastRadiusBlocks` with
the cast gesture's weight), for the local player and for every remote one (the color travels in the player list, see
`StaffLook` below). A held channel replaces it with the beam's own tip flare.

**Spell visuals in multiplayer.** Everything a spell shows in a moment is plain data, a `SpellFx` (`Magic/`: `Line` a
chain jump; `Beam` a flashed beam's laser, its size the glow; `Ring`; `Impact` a landing, with its sprite; `Cast` a cast
leaving the staff, which a server emits from `CircleCaster` once per new cast so the others see the burst in the spell's
color and hear it; `Wrap` a self cast's strip around the body; `Ping` an echo ping; each with its sRGB color), handed to
`World.SpellFx` (`WorldSpellFx`, the spell twin of `WorldSounds`). A world that draws frames plays it at once through
`SpellFeedback.Play` (singleplayer). A server queues it (at most `NetSpellFxPerBroadcast` between pumps) and
`ServerBroadcasts.BroadcastSpellFx` sends each player, as one `SpellFx` frame (message 91, `SpellFxCodec`), the effects
that start (or, for a line or a beam, end) within `NetSpellFxRangeBlocks` of it. The `Cast` burst carries the caster as
`ExceptPlayerId` and is not sent back to them: their client predicted it at the click (`SpellFeedback.OnCircleCast`), so a
cast still answers at once. The things a spell sets flying are the bodies on the `SpellBodyBoard` (see `arcana.md`). The
reader refuses a non-finite or oversized field. `SpellFxCodecTests`, `GameServerTests`.

**Channeled spells.** A held form (`SpellReading.Held`) is held, not cast. `CircleCastRules` paces it by
`IntervalSeconds` (`ChannelPaceShare` of `ChannelTickSeconds` rather than the cast cooldown; a held right button already
repeats its use on that tick) and bills a tick's share of its cost, which is per second, so it stops, with `NoMana`, when
the pool cannot pay a tick. `CastPacing.Continued` tells a further delivery of a held channel (the last one was channeled
too, within `ChannelLapseSeconds`) from a new cast: only a new cast plays the cast sound and gesture and tells other
clients (`CircleCast.Continuing`). Impact sounds are at least `ImpactSoundGapSeconds` apart.

**A held channel and its beam.** What a caster is holding is state, not an effect: `PlayerContext.Channel`, a
`Magic/Channels/HeldChannel` whose `ChannelLook` says what it is drawn as (`ChannelForm`: a beam, a stream or a jet; the
color, the glow and the range). `ISpellForm.Channel` gives it, so a new held form is a new `ChannelForm` and its own
drawer, with the channel itself unchanged. `CircleCaster` holds it on every accepted delivery and stops it on any refusal
but `Cooldown`; `HeldChannel.Tick` also ends it when the
caster dies, when the staff or its selected slot changes, and when no delivery came for `ChannelLapseSeconds` (a lost
release); letting go of the button stops it at once (`RightClickAction.SetUseHeld`, which sends `UseRelease`, and the
server's `IntentReplay`). Damage, mana and the traits stay on the channel's tick as above.

`Magic/Channels/ChannelBeams` (in `SpellFeedback`, so never on a headless server) draws one beam per caster holding a
`Beam` channel, the local player and each remote one: every frame it re-aims with `SpellAim.Resolve` from that caster's
eye, look and drawn tip and flies a cosmetic `SpellProjectile` to find the far end, which closes on the aim by
`ChannelBeams.FollowShare` (`ChannelFollowSeconds`, frame-rate independent, a slight lag), rises over
`ChannelRiseSeconds` and, once the channel ends, thins out over `ChannelTailSeconds` and goes; the start is re-read at
draw time (`ChannelBeams.Anchored`) so it sits on the tip of the pose being drawn. The beam carries a `Tip` flare at the
staff and a `Contact` flare plus sparks every `ChannelContactSparkSeconds` where it lands on a cell or a mob. A held
beam therefore emits no flashed `Beam`, in singleplayer or on a server.

For other players the server sends no per-tick beam: each `PlayerList` entry ends with a `StaffLook`
(`StaffLookCodec`, protocol 151: the ready spell's color if any, then the held channel's form, color, glow and range),
which `RemotePlayer.Staff` keeps, and their client draws the beam from the interpolated eye and look every frame. So a
channel starts with the first list that shows it, a player who joins mid-channel sees it from their first list, and it
ends when the list stops showing it or stops listing the caster. `StaffLookCodecTests`, and the loopback cases in `GameServerTests` (start, follow and stop; a mid-channel join and a
disconnecting caster; a lapse and a slot change).

### Status effect schema (`assets/data/effects/<name>.json`)

One file per effect; the file name is its name (`StatusEffectRegistry.Require(name)`), and an effect's
byte id is its index in file-name order (`StatusEffect.Bit` = `1u << Id`). At most
`StatusEffect.MaxKinds` (32) may exist, because every wire form is a four-byte mask (`PlayerStatus`, the player
list, `NetEntity`, mapped by name through `WireIds`; protocol 169); one file more is refused naming the folder. `StatusEffectLoader` (`Content/StatusEffects/`) runs in
`ContentRegistry.Load` after the tree species, and every error names its file. Tests compile in-memory effects through the pure
`StatusEffectLoader.Compile`/`ReadEffects`.

| field | default | meaning |
|---|---|---|
| `name` | file name | display name |
| `durationSeconds` | required | finite and > 0: how long one application lasts (times the caller's scale, clamped to 0..`StatusEffectConfig.MaxDurationScale`) |
| `tickSeconds` | none | finite and > 0, required exactly when the effect deals damage or has a block flag, refused otherwise: the pulse interval |
| `tickSfx` | none | sound group heard as the effect pulses (`burning`'s `effect_burn`), at most once per `AudioConfig.EffectTickMinSeconds`; a harmful effect without one plays `effect_tick`. Gaining and losing an effect plays `effect_boon` or `effect_harm`, then `effect_end` (`BodyStateSounds`) |
| `damageShare` | none | in (0, 1]: damage per pulse as a share of the target's max health, at least 1 (`StatusEffectSet.DamagePerTick`) |
| `maxTickDamage` | none | whole, 1 or more, beside a `damageShare`: the most points a pulse deals, so a wound (`bleeding`) does not fell a boss by itself |
| `moveFactor` | 1 | in (0, 1]: scales the walk and swim speed (the player's `PlayerPhysics`, a goblin's walk, a slime's hop clock) |
| `attackFactor` | 1 | in (0, 1]: slows the local player's hit gap (`Mining.HitGapSeconds(held, factor)` for the punch cadence, `Mining.BlockHitGapSeconds(held, factor)` for mining hits and the axe chop), a goblin's throw and melee cooldowns and a slime's contact cooldown |
| `blocks.ignite` / `blocks.freeze` / `blocks.thaw` | false | what each pulse does to the cells around the body (`StatusEffectBlockAction`): set the kindling there on fire (a tame block fire, see "Block fires"; a freeze also puts out the fires in its reach), freeze a fluid source under the feet into its `freezesTo`, thaw a block into its `meltsTo` fluid source |
| `fallImmune` | false | a landing while the effect is active (or one whose fall began under it) bills no fall damage (`StatusEffectSet.FallImmune`, read by `FallTracker`) |
| `tint` | none | sRGB `[r, g, b]`, 0..255 each: the body tint of a mob or player (`uStatusTint`, decoded to linear; `StatusEffectSet.TintLook`): an effect that harms (`StatusEffect.Harms`: damage or slowing, and no ward) mixes at `MobTintStrength` and wins over a boon, which mixes only at `BoonTintStrength` |
| `particle` | none | a `FireParticleKind` name (`ember`, `smoke`, `steam`, `miasma`, ...) or a sprite particle of `data/particles` (`metal_glint`, `static_arc`; see "Sprite particles" in `rendering.md`), matched case-insensitively: what an affected mob sheds |
| `icon` | none | a `.png` path under `assets/`: the player's HUD icon |
| `deathMessage` | none | the phrase after the player's name in a death line ("burned to death") |
| `ward` | none | what the effect does to a player's body beyond damage and slowing (`StatusEffectWard`, a self cast's lasting half, see "Casting on yourself" in `arcana.md`): `damageFactor` (0..1, blows from mobs, falls, lava and cactus), `knockbackFactor` (0..1), `jumpFactor` (0..2), `gravityFactor` (0.05..3), `speedFactor` (1..2), `noticeFactor` (0..1, the mobs' notice range), `light` and `shocksAttacker` (true/false), `healStillSeconds` and `healSeconds` (0..60, 0 for none: seconds per point of health, standing still or whatever the body does, wasp honey's `honeyed`); a ward with every field neutral is refused. The active wards combine per body (`StatusEffectSet.Ward`: the lowest damage, knockback and notice, the product of jump and gravity, the highest speed, the shortest heal pace) |
| `marker` | false | the effect does nothing by itself but mark the body for a rule that reads it (`soaked` lets storm reach its wearer, stops a burn and hurts a mob whose `weakTo` names it; `spirit_bond` and `mirror_ward` keep a self cast's spirit and pane) |

An effect must do something: damage, a factor below 1, a block flag, `fallImmune`, a ward or `marker`. These ship: `venom` (the spiders' bite and
the scorpions' sting and spit, see "Spiders"), `slowness` (a spider's web; 3 s, 0.45 speed, no damage, no icon) and `burning` (fire; 6 s,
5% a second, ignite and thaw, orange, rising flames), `frostburn` (frost; 8 s, 2% every 2 s, half speed, 0.6
attack, freeze, pale blue, steam) and `spore` (the sporeling's burst, see "Cave mobs"; 6 s, 3% every 1.5 s, 0.75
speed, 0.85 attack, fungal green, smoke, no icon) and `featherfall` (a collapsing battle tower's boon, see "Battle tower";
60 s, `fallImmune` only, placeholder icon), first guesses. A self cast's effects ship too (see "Casting on yourself" in
`arcana.md`; placeholder icons): `stone_skin`, `iron_skin`, `weightless`, `sinking`, `anchored`, `static_charge`,
`radiant`, `verdant`, `quickened`, `soaked`, `hidden`, `ice_shell`, `spirit_bond` and `mirror_ward`.

**Rules.** A target's effects are one `StatusEffectSet` (`Status/`, GL-free, allocation-free after the
first apply): re-applying an active effect refreshes its remaining time to the larger of the two and
never stacks its damage; damage lands once per `tickSeconds` and never after the duration; the movement
and attack factors are the **lowest** among the active effects. Effects tick **only in the
authoritative simulation** (singleplayer and the server): a mob's in `Mob.UpdateHazards` (cleared once it
is dying), the player's as under "Status effects" above; a client's sets are mirrors
(`SetMirrorMask`, unknown bits dropped) that never tick. **The one API** MG-5 calls is
`StatusEffects.Apply(target, effectName, durationScale)`, with overloads for a `Mob` (refused while
dying or dead), an `IMobTarget` (its default `Effects` member is null, and an immune, dead or effect-less
target refuses) and a `PlayerHealth` (refused while immune or dead); never call it on a client. The
visual-scenario `effect` op (`visual-examples/status-effects.json`, `VOXEL_TIME=147`) applies one to every
mob or to the player.

**Block interaction.** Each pulse ORs the effect's block flags into the set's pending actions, which
`MobDirector` drains after the mob managers run (mobs at their feet, targets at the eye less
`Camera.EyeHeight`) into `StatusEffectBlockWriter`, built only when not a client. The writer scans the
cells within `StatusEffectConfig.BlockReachBlocks` horizontally of the feet, from the cell under them to
the one above, asks the pure `StatusEffectBlockRule` (freeze only a fluid source whose top is at or below
the feet, so a body never freezes itself in), skips an unloaded cell, a cell that holds a
support-fragile neighbor up (`HoldsSomethingUp`, so it never needs a pop path) and a fluid cell a
falling cube overlaps, and stops at `MaxBlockWritesPerPulse` per body and `MaxBlockWritesPerFrame` in
all. Each write is `Chunk.SetBlockRaw` (saved, journaled to clients on a server) followed by every
edit-path hook: `UnmarkPlayerPlaced`, an asynchronous `MarkLightDirty`, `FluidManager.ScheduleAround`,
`LeafDecayManager.ScheduleAround`, `FallingBlockManager.TryTopple` above (the far LOD re-reads the chunk through `Chunk.MarkModified`). No loot, no
`World.Intents.BlockEdited`.

**Visuals.** An affected mob is tinted by `uStatusTint` (a `vec4` in `test-fragment.glsl` mixed into
the albedo before the hit flash at `StatusEffectConfig.MobTintStrength`, zero by default and reset every
frame on the plain program, so everything else is byte-identical; a mob's draws carry it in their instance record
instead, see "Chunk drawing"; `MobPasses` sets it from
`StatusEffectSet.TryGetTint`, the lowest-id tinted effect, or a champion's trait tint when none tints it) and sheds its effects' particles through the
campfire `FireParticleSystem.Puff` (`AmbientEffects.UpdateStatusParticles`, nearest first, at most
`MaxParticleEmitters` mobs, `ParticlesPerSecond` each, never on a server). The HUD icons are committed 16x16 art.

Known gaps: effects are not saved (`player.json`, `entities.json`); other players' effects are not shown
(the `PlayerList` carries none); the player's slowdown is client-trusted (the server rubberband only
caps speed from above); sword and slice swing durations are not scaled by the attack factor; a blast
does not consult effects; a slime's split children do not inherit its effects.

### Arcana art (the new magic system's sprites and effect sheets)

Art only: the files below exist for the sessions that build the new circle, forms and research on them; nothing
loads them yet unless a line here says so. The 27 names are the 17 aspects (`fire`, `frost`, `water`, `earth`, `air`,
`growth`, `storm`, `void`, `light`, `blood`, `time`, `gravity`, `mirror`, `hunger`, `echo`, `metal`, `soul`) and the 10
fused ones (`steam`, `magma`, `mud`, `blizzard`, `plasma`, `tempest`, `crystal`, `rot`, `eclipse`, `prism`); the main
color of each is the table in `tools/arcana_art_common.py` (`ASPECTS`, `FUSED`, sRGB hex), the same table the code
uses, and every sprite's ramp is five fixed swatches around it (`ramp`).

**Aspect icons.** `assets/textures/arcana/aspects/<name>.png`, 32x32 RGBA with hard alpha, one per name, written by
`tools/generate-arcana-aspect-icons.py` with the brush of `tools/arcana_emblem_brush.py`. Each is a small object or scene
(a breaking wave, a rotten apple, a weight that split the ground) kept to one plain idea and shaded like the item sprites
(ingots, copper tools, coal, plank: a few muted swatches in broad matte patches), a body of about 28x28 texels with a
fixed palette of its own around the aspect's main color, lit from the top left. The contour is a dark tone of that color
and a lighter one where the light meets it, never black, so an icon reads on the book's paper and on the dark panels
alike, and each has its own silhouette. They are not tinted: the color is in the file.
Every page draws them with `AspectIconTextures.Draw(aspect, center, room)`, never by a size of its own: `AspectIconLayout`
takes the largest whole number of window pixels per texel the room holds, on whole pixels, or the half-size picture
(filtered on load, 16 px) where not one fits, so no texel is dropped or doubled at any GUI scale. The held book draws them in the world at three icon texels to a page texel (`BookPagePass`).

**Orb sprites.** `assets/textures/items/orbs/orb_empty.png`, `orb_<name>.png` for all 27 names, `greater_orb_empty.png` and
`greater_orb_<name>.png` for the 17 aspects, 32x32 each. Every orb is the
same glass shell (a 22-texel disc in the ink contour, a rim lit from the top left, a stepped glint) around a 20x20
interior that is a hand-placed map per aspect, not a recolor: flames, a dial with a hand, a hole inside a ring of
light. A greater orb sits two texels higher in a brass setting that holds the glass by its rim (a cradle arm, four
short claws, a cap and a stepped foot; nothing crosses the middle) and has a second, fuller interior map of its own. Each filled orb has an emissive mask of the same name under `items_emissive/` (white on
the interior's main, light and glint swatches, black on the ground, the glass and the brass), ready for an item
JSON that sets `emissive`; the empty orbs have none. The orb items load them (`assets/data/items/orbs/orb_*.json` and
`greater_orb_*.json`, see `arcana.md`). The older `items/orbs/orb.png` is not part of the set.

**Orb fill sheet.** `assets/textures/arcana/orb_fill.png`: 5 frames of 32x32 side by side (160x32), frame `i` the gas
at `(i + 1) / 5` of the interior's height, in four flat grays with hard alpha. It registers on `orb_empty.png`: draw
the empty orb, then the frame over it multiplied by the aspect's color; the glint texels are left clear so the glass
still shines through. It does not register on the greater orb, whose glass sits two texels higher: offset it by
that much there.

**Effect strips.** `assets/textures/arcana/fx/<name>.png` with `<name>.json` beside it, written by
`tools/generate-arcana-fx.py` (the bodies in `arcana_fx_bodies.py`, the impacts in `arcana_fx_impacts.py` with what they
throw off in `arcana_fx_debris.py`, the shaded forms both use in `arcana_fx_forms.py`, the grid, noise and cleanup in
`arcana_fx_kit.py`, the strip writer in `arcana_fx_strips.py`); `--check` compares without writing. They are drawn on
the texel grid in the aspect icon's colors (`PALETTES`, at most twelve a strip), lit from the upper left, with a dark
edge of the aspect's own hue round every shape so it holds against a bright sky and grass alike. Motion is whole turns
and periodic noise, variation an integer hash. The rolling detail of flame, smoke, foam, dust and vapor is cut from two
gray noise fields made in Pixel Composer and committed under `tools/arcana-fx-src/` (`vapor.png`, `flame.png`, 32 frames
of 64x64 each; `build-fields.py` builds `fields.pxc` and exports, `pack-fields.py` packs the strips), so a re-run needs
no Pixel Composer and is byte-identical. A strip is equal square frames side by side, frame 0 on the left, hard alpha
(0 or 255). The JSON is `{"frameSize", "frames", "secondsPerFrame", "loop", "blend"}`: `loop` true wraps (frame `frames`
would equal frame 0), false plays once and its last frame is empty. `blend` is `alpha` (a solid thing), `glow` (solid,
and it lights the glow buffer with its own color: the fire, storm, light, echo and time strips and `shape_arc`) or
`additive` (light only, which washes out to white against a bright sky; only `tip_glow`). The files:

- `<aspect>_body` for the 17 aspects, 32x32 frames, a loop: a ball of fire, a snowflake, a ball of water, a rough rock, a
  whirlwind, a sprout, ball lightning, a singularity, a ray, a dripping arrow, an hourglass that turns over, falling
  chevrons over a ring, the icon's mirror, a toothed mouth, a ringing bell, a steel dart, a little spirit. A body is
  only ever drawn as an upright billboard, large in flight and small in a cloud, patch, bubble or self cast, so each is
  a whole object inside its frame and nothing tiles (what runs along an axis is a shape strip). The mirror's glass stays
  open, so a pane cast close never walls off the view.
- `<aspect>_impact` for the 17, 64x64 frames, 14 to 18 frames of 0.05 s, a one-shot, each its own event: a ring of
  flames, a burst of crystals, a crown splash, slabs out of the ground, a tornado, vines round a flower, branching
  lightning, an implosion, a pillar of light, a splat that runs, a clock that shatters, the icon's weight slamming
  down, a mirror that cracks and falls apart, a bite, a bell's toll, sparks and splinters, a spirit coming apart.
  `water`, `earth` and `gravity` stand on a ground line near the bottom of the frame; the rest are centered. A jet
  replays the water impact on `ChannelJets.CrownSeconds`, so that strip keeps its length.
- `gas`: 64x64, 16 frames, four close grays, opaque, seamless in x and y and in time: the alembic's gas in lying
  layers, multiplied by the aspect color.
- `gas_top`: the same tile with alpha, cut to a rolling surface with a lit rim and wisps above it; seamless in x,
  and its bottom row is the gas tile's, so it sits on top of a `gas` tile as the surface of a layer.
- `tip_glow`: 32x32, 8 frames, grays, additive, multiplied by the color of the bound spell.
- `scan`: 48x48, 14 frames, a one-shot: brackets stroke in, a glowing teal line sweeps down and leaves lines of
  writing, the marks break up. Two sepia inks, each stroke with a one-texel pale edge, so it reads on the book's
  page and on a dark block alike.

A fused aspect has no strips of its own: it uses its first parent's form, so draw the parent's strip (recolor it
through the fused aspect's ramp if it should differ; the swatch order of both ramps is the same).

**Drawing them.** `SpellStripSet` reads the aspects' pairs and the shape strips with their JSON into the layers of one
texture array, and `SpellSpriteRenderer` draws the frame's sprites from it in two calls: the `alpha` and `glow` strips
back to front with alpha blending (a glowing one writes `SpellStrip.Glows` into its vertices' sun value, by which
`spell-sprite-fragment.glsl` writes its color to the glow buffer), then the `additive` ones. The art is drawn at the block
density, 32 texels a block. `tip_glow` and `scan` are not loaded by anything yet.
