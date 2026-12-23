# Spell parts and status effects

The spell part schema, what a cast does, and the status effect schema and rules.

### Spell part schema (`assets/data/spell/<kind>/<name>.json`)

The folder is the part's kind (`element`, `shape`, `modifier`, `trigger`, `reagent`; `SpellPartKind`, folder name
`SpellPart.FolderOf`), never a field. Parts are keyed `<kind>/<name>` (`SpellPart.Key`), so an element
and a modifier may share a file name, and they take no content ids. A missing `spell/` folder or kind folder
is no parts (no trigger ships); an unknown kind folder or a `.json` lying directly in `spell/` is an error
naming it, and every part error names its file. `SpellPartLoader` (`Content/Spells/`) runs in
`ContentRegistry.Load` right after the status effects (which follow the tree species) and publishes `SpellPartRegistry` (`TryGet`,
`TryGetByKey`, `Require`, `All`), which `ContentRegistry.Reset` clears. Tests read temp folders through the pure
`SpellPartLoader.ReadParts`/`Compile`, never by replacing the published registry.

| field | default | meaning |
|---|---|---|
| `name` | file name | display name |
| `costShare` | required | the share of `ManaConfig.StartMax` the part adds to a spell's cost, in 0..1, exclusive of 0 (a reagent may leave it out: 0) |
| `complexity` | required | 0 or more; summed over a recipe it feeds the fizzle chance (a reagent may leave it out: 0) |
| `tags` | required | at least one non-blank, distinct, lowercase tag (compared ordinally): what a staff tier allows (MG-3). Their own namespace, unrelated to the item tool tags in `data/tags`. A reagent must list none: the staff's sockets gate it |
| `damageFactor` | 1 | modifier, shape or reagent, finite and > 0: multiplies the stage's damage |
| `rangeFactor` | 1 | modifier, shape or reagent, finite and > 0: multiplies the stage's range (bolt flight, beam reach) |
| `radiusFactor` | 1 | modifier, shape or reagent, finite and > 0: multiplies the stage's radius (an aura's, a burst's and a chain's reach, `SpellImpactRules.RadiusFor`) |
| `speedFactor` | 1 | modifier, shape or reagent, finite and > 0: multiplies a bolt's flight speed (`orb` is a slow, heavy bolt by data alone) |
| `effectFactor` | 1 | modifier, shape or reagent, finite and > 0: multiplies how long the element's status effect lasts (the `durationScale` of `StatusEffects.Apply`) |
| `costFactor` | 1 | modifier or reagent, finite and > 0: multiplies the stage's mana cost |
| `extraTargets` | 0 | modifier or reagent, 0 or more: how many more mobs a chain trigger jumps to |
| `item` | required on a reagent | reagent only: the item or block the reagent is (`SpellPart.ItemId`), spent when its spell is bound; an unknown name, or an `item` on another kind, is refused naming the file |
| `count` | 1 | reagent only, 1 or more: how many of `item` one bind spends (`SpellPart.ItemCount`) |
| `radius` | none | the reach in blocks of an `aura` shape and of a `burst` or `chain` trigger: required and > 0 on those, refused on every other part |
| `channel` | false | shape only: true makes the shape **channeled**, held rather than cast (`SpellPart.Channeled`, `SpellStats.Channeled`). While the cast button is held it is delivered every `SpellConfig.ChannelTickSeconds`, the spell's `Cost` is mana **per second** (`SpellStats.TickCost` is what one delivery spends), and one delivery deals `ChannelDamageShare` of a cast's damage. `beam` is channeled, so its `costShare` is small |
| `onHit` | required on a trigger | trigger only (`SpellPart.OnHit`, a `SpellOnHit`): what happens where the stage lands. `burst` hits every other mob within `radius` and converts the cells around; `chain` jumps to the nearest `targets` other mobs within `radius`; `payload` casts the design's next stage from the landing. Anything else, a missing one on a trigger or one on another kind is refused naming the file |
| `targets` | none | a `chain` trigger only, required, 1 or more: how many other mobs the hit jumps to |
| `effect` | none | element only: the status effect the element applies on hit (`SpellPart.Effect`, read by `SpellEffects`), the name of a loaded `assets/data/effects` file; an unknown or blank name, or an `effect` on any other kind, is refused naming the file. `fire` -> `burning`, `frost` -> `frostburn`, `nature` none |
| `impact` | none | element only: the list of things the element does to the cell it lands on (`SpellPart.Impact`, a `SpellImpact` flag set): `ignite` burns `flammable` blocks to air, `freeze` sets fluid sources at or below the impact to their `freezesTo`, `thaw` melts `meltsTo` blocks to a source (these three within `SpellConfig.ImpactReachBlocks` and, for a self cast, around the caster's feet), `prime` primes a dry primable block (TNT), `light` lights a fueled kiln or a full, unlit branch-pile campfire, `grow` grows the aimed tree or plants `plant`. An unknown or repeated name, or an `impact` on any other kind, is refused naming the file. `fire` ignite, thaw, prime, light; `frost` freeze; `nature` grow |
| `glow` | 0 | element only, 0..1: how much its beam's laser blooms (`SpellPart.Glow`, the share of the laser written to the glow buffer). `fire` 1, `frost` 0.6, `nature` none (a plain laser); out of range, or a `glow` on any other kind, is refused naming the file |
| `plant` | none | element only, and only with `grow`: the tree species (a `data/trees` file name) a `grow` impact plants where it lands on ground holding no tree; an unknown or blank species is refused. `nature` -> `oak` |
| `delivery` | `projectile` | shape only: how the shape delivers its element (`SpellPart.Delivery`), `projectile` (a straight bolt, `SpellProjectile`), `beam` (the same bolt flown to its end at once), `aura` (every mob within the shape's `radius`) or `self` (the caster); anything else, or a `delivery` on another kind, is refused naming the file |

`SpellRecipe` (a flat list of parts) compiles through `Compile(allowedTags)` to a `SpellStats`, GL-free
and pure (no roll, no registry read). The verdict (`SpellVerdict`) checks, in order: exactly one
element, exactly one shape, at most one trigger, no modifier twice, no reagent twice, at most
`reagentSockets` reagents (the staff's), and, when a tag set is given (the staff's), every part but a
reagent allowed by it — a part passes when **any** of its tags is in the set. `Cost` is
`ManaConfig.StartMax` times the summed `costShare` times the parts' `costFactor`s (the unit
`PlayerMana.TrySpend` takes), so every added part with a share raises it; `FizzleChance` is `SpellRecipe.FizzleChanceFor` of the summed complexity: 0 up to
`SpellConfig.FizzleFreeComplexity`, then `FizzleChancePerComplexity` a unit, capped at
`FizzleMaxChance` — a chance only, the roll belongs to the cast (`SpellCaster`, rules in `Magic/CastRisk`: a fizzle fires no effect and backfires on the caster). `DamageFactor` and
`RangeFactor` are the products of the parts' factors. Every number is computed even for an invalid
recipe, so the spell builder shows it live; a cast must check `IsValid` before spending. A new part
is a JSON file, never a `switch` on its name. Shipped: the elements `fire`, `frost` and `nature`, the
shapes `projectile`, `orb`, `beam`, `aura` and `self`, the modifiers `power` (raises damage and cost),
`range` (lengthens flight and raises cost) and `expanse` (widens radii), and the triggers `burst`, `arc`
(a chain of 1), `fork` (a chain of 3, `advanced`) and `conduit` (the payload, `advanced`); everything else
is tagged `basic`. An element, a shape and at most one modifier cost 20-40% of the starting pool (the
`ManaConfig` design rule). `SpellRecipeTests`, `SpellPartLoaderTests`.

**Designs and stages.** What a staff slot holds is a `SpellDesign`: one or more stages, each a
`SpellRecipe`. The first stage is what the cast delivers; every later one is the payload the stage before
it casts where it lands, so a stage that another follows must carry a `payload` trigger
(`StageWithoutPayload`) and the last must not (`MissingPayloadStage`). A slot stores the design as flat
part keys with the reserved key `>` (`SpellDesign.StageSeparator`) between stages (`Keys`, `TryParse`),
so a one-stage design is exactly a recipe's key list and the save and wire shape of a staff did not
change. `SpellDesign.Compile(allowedTags, maxStages)` gives the first broken stage verdict, else the
first broken link, else `TooManyStages` past the staff's `stages` (`StaffItem.MaxStages`, capped by
`SpellConfig.MaxStages`); the cost sums the stages, each deeper one multiplied once more by
`StageCostFactor`, and the complexity sums them plus `StageComplexity` per payload stage, so nesting never
makes a spell cheaper or safer. The factors it returns are the first stage's. `SpellDesignTests`.

**Reagents.** A reagent (`assets/data/spell/reagent/<name>.json`) is a part that is an item: it sits in a
stage's recipe like a modifier and multiplies that stage's numbers, but it is never learned
(`KnownSpellParts.Knows` passes every reagent) and no tag gates it; a staff's `reagents` field
(`StaffItem.ReagentSockets`, 0..`SpellConfig.MaxReagentSockets`: wooden 1, crystal 3) says how many each
stage takes. It is paid for **once, when it enters a slot**: `HeldStaff.TryBind` (the table's prediction
and the server's rule alike) works out `ReagentCost.Owed`, every reagent of the new design not matched one
for one by a reagent of the slot's bound spell, refuses the bind when the inventory does not hold the
items, and spends them on success. A rebind that keeps a reagent pays nothing more, clearing a slot
refunds nothing, and creative pays nothing. Shipped: `feather` (speed, range), `slimeball` (radius),
`crystal` (damage), `spider_silk` (+1 chain target), `ember_shard` (effect duration), `jellyfish_gel`
(cost), `cloud_shard` (range). `ReagentCostTests`, `SpellRecipeTests`.

**What a cast does (MG-5).** `Magic/SpellEffects` (owned by `World`, built only where the world is
authoritative, so never on a client) is the `World.SpellEffect` hook: it starts a `SpellRun` (the caster,
the design, each stage's own stats and the cast's hit budget) and hands stage 0 to `SpellStages.Deliver`,
which reads the stage's shape. A `projectile` shape launches a
`SpellProjectile` from the staff's tip toward what the crosshair points at (see "The staff's tip and the aim rule" below): straight at `SpellConfig.ProjectileSpeed` with no gravity,
sub-stepped (`ProjectileMaxStepBlocks`), stopped by a solid cell through `BoxSweep`, by the first non-air
cell its center enters (water, lava, leaves, a plant) or by a mob (`ThrownProjectile.FindMobHit`), and
spent after `SpellImpactRules.RangeFor` (`ProjectileRangeBlocks` times the `RangeFactor`). Bolts tick in
`World.Update` right after the thrown items and never hit players. A mob hit deals
`SpellImpactRules.DamageFor` (`BaseDamage` times the `DamageFactor`, at least 1) through
`MobStrikes.StrikeMob` and applies the element's `effect`; a cell hit runs `SpellBlockImpact` (the
`impact` table above). A `beam` is that same bolt flown to its end in the cast's own call
(`SpellProjectile.Resolve`), so it shares the bolt's stop rules and range; it is channeled (see below). An `aura` deals the direct hit
to every living mob within its radius (`SpellTargeting.Within`, nearest first) around the caster's body,
or, as a payload, around the landing, and converts the cells around its center
(`SpellBlockImpact.ApplyAround`, at most `AreaImpactReachBlocks` out). A `self` shape applies the effect to
the caster (the camera or the server's player, so a creative or flying caster is immune) and the element's
ignite/freeze/thaw around its feet; prime, light and grow are aimed only.

Every landing (a bolt's or beam's mob or cell, each mob an aura hits, the caster of a self cast) then runs
the stage's trigger (`SpellStages.OnHit`): `burst` and `chain` hit the other mobs around it for
`SpellImpactRules.SecondaryDamageFor` (`SecondaryDamageShare` of the direct damage, at least 1) plus the
element's effect; `payload` delivers the next stage from the landing, lifted `PayloadLiftBlocks` off the
face it hit, aimed at the nearest other mob within `PayloadSeekBlocks` (else onward, reflected off a
cell), and its bolt passes through the mob it was cast from (`SpellProjectile.Ignore`). Each mob hit
draws on the run's budget (`SpellConfig.MaxHitsPerCast`) and stages only go deeper, so no design runs
away. A non-server world shows a bolt as sparks of its effect's tint, a chain jump as a spark line and an aura and
a burst as a spark ring (`SpellSparks`), and a beam as a laser (`Magic/Beams`). A beam that is delivered once (a payload
stage's, or a test cast's) is a **flash**: `SpellFeedback.Beams` (`SpellBeams`) keeps it from where it left to the landing,
held for `SpellConfig.BeamHoldSeconds` and then faded. A held channel's beam is not a flash but one continuous beam per
caster (see "Channeled spells" below). `SpellBeamRenderer` draws both additively with the slice trails
(`spell-beam-fragment.glsl` over the shared `world-ribbon-vertex.glsl`, on a grid of `BeamTexelsPerBlock` texels: a
white-hot core, the element's body and an outer layer of stepped tongues streaming away from the staff), writing the
element's `glow` share to the bloom's glow buffer, and the **flares** (`SpellFlare`, a camera-facing quad drawn by
`spell-flare-fragment.glsl`: `Tip`, a small dot, plus and ring cycle; `Contact`, a hot heart with flickering rays).
`SpellBeamRibbon` and `SpellFlare.Build` narrow an end right at the camera to `SpellConfig.NearSizeShare` of its distance,
so the staff in the first-person hand never fills the view. `visual-examples/spell-beams.json` (`VOXEL_TIME=147`) films a
fire, a frost and a nature beam, `visual-examples/staff-beam-sweep.json` a held beam swept across the view in first
person and from the shoulder camera. `SpellBeamsTests`. Known gaps: bolts are not saved, and a
frostburned body over lava crusts it. `SpellImpactRulesTests`, `SpellProjectileTests`, `SpellEffectsTests`,
`SpellStagesTests`.

**The staff's tip and the aim rule.** A staff's model names the point its magic leaves: a Blockbench locator called
`tip` (`HeldModel.Tip`, see `heldModel` in `content-blocks-items.md`; without one, the model's highest point, and for a
staff with no model the grip). `Magic/Tip/StaffTip` carries it into the world through the very matrix the staff is drawn
with (`HeldItemPose.SpriteMatrix`), so an effect placed there sits on the drawn head in first person, from the shoulder
camera and on a remote player: `StaffTips.Local()` for the local player, `StaffTips.Of(RemotePlayer)` for a remote one.
The authoritative side has no drawn hand, so `StaffTip.Rest` poses a settled twin of the body (per hand, resting or
holding a channel) from the caster's eye and look; it is close to the drawn tip, not equal (`StaffTipTests` holds it
within the arm's own gesture), and `StaffTips.Of(PlayerContext, staff)` picks the drawn tip for the local camera and the
twin for everyone else. The cast carries the tip as `SpellCast.Tip`.

`SpellAim.Resolve` is the one aim rule, used by the real delivery (`SpellEffects.Fire`), a client's preview and every
drawn beam: the **target** is where a spell flown from the eye along the look stops (a cell, a mob, else the end of its
range), and the spell leaves the **tip toward that target**, so it lands under the crosshair with no kink. It leaves from
just ahead of the eye along the look instead (`SpellAim.FromTip` false) when there is no tip, when the way from the eye
to the tip is shut (the tip pokes into a wall, so nothing is cast through it), or when the way from the tip stops more
than `SpellConfig.AimLandingSlackBlocks` short of the target (a corner the crosshair clears). `SpellAimTests`. A cast's
burst of sparks, an announced bolt and a preview bolt start at the caster's drawn tip (`SpellFx.CasterId`, which the
receiver resolves through `StaffTips.OfRemote`); an aura's ring stays round the caster's body.

**The tip glow.** A staff whose selected slot holds a valid spell shows a small `Tip` flare in the spell's color at its
tip (`Magic/Tip/TipGlows`: `SpellConfig.TipReadyRadiusBlocks` and `TipReadyAlpha`, growing to `TipCastRadiusBlocks` with
the cast gesture's weight), for the local player and for every remote one (the color travels in the player list, see
`StaffLook` below). A held channel replaces it with the beam's own tip flare.

**Spell visuals in multiplayer.** Everything a stage shows is plain data, a `SpellFx` (`Magic/`: `Bolt`
origin, direction, speed and range; `Line` a chain jump; `Beam` a beam's laser, its size the element's glow (protocol 106); `Ring` an aura or a burst; `Impact` a
landing; `Cast` a cast leaving the staff, its size 1 on a fizzle, which a server emits from `SpellCaster.CastFor`
once per new cast so the others see the burst in the element's color and hear the cast or fizzle; each with its
sRGB color), which `SpellStages` hands to `World.SpellFx` (`WorldSpellFx`, the spell
twin of `WorldSounds`). A world that draws frames plays it at once through `SpellFeedback.Play`
(singleplayer; a real bolt there is trailed by `SpellEffects` itself, so `Bolt` is emitted only on a
server). A server queues it (at most `NetSpellFxPerBroadcast` between pumps) and
`ServerBroadcasts.BroadcastSpellFx` sends each player, as one `SpellFx` frame (message 91,
`SpellFxCodec`), the effects that start (or, for a line, end) within `NetSpellFxRangeBlocks` of it. The
client draws them with its own sparks; an announced bolt is flown as a cosmetic copy by the same flight
rules (`SpellBoltPreview`) and only stops, since the landing arrives as its own `Impact`. What the
**first stage delivers** (its bolt launch and landing, its beam line, its aura ring) carries the caster as
`ExceptPlayerId` and is not sent back to them (a held channel's laser is never a `Beam` effect at all, see below): their client predicted it at the click
(`SpellFeedback.OnCast`), so a cast still answers at once. Everything the cast sets off (bursts, chain
lines, every payload stage) goes to everyone, the caster included. The reader refuses a non-finite or
oversized field. `SpellFxCodecTests`, `SpellStagesTests`, `GameServerTests`.

**Channeled spells.** A design whose first stage has a `channel` shape is held, not cast. `CastRules.TryCast`
paces it by `SpellStats.IntervalSeconds` (`ChannelPaceShare` of the tick rather than the cast cooldown; a
held right button already repeats its use on that tick) and bills `TickCost`, so holding it drains `Cost`
a second and it stops, with `NoMana`, when the pool cannot pay a tick. `CastPacing.Continued` tells a
further delivery of a held channel (the last one was channeled too, within `ChannelLapseSeconds`) from a new
cast: only a new cast rolls the fizzle, plays the cast sound and gesture and tells other clients
(`SpellCast.Continuing`). Each delivery is a full run of the design, so a channeled first stage still runs
its trigger and payload every tick, and its damage is `SpellImpactRules.DamageFor` with the channel share;
only stage 0 is ever channeled (`SpellRun`), a payload beam is delivered once per landing at full damage.
Impact sounds are at least `ImpactSoundGapSeconds` apart. The workbench shows a channeled spell's mana as
`n/s`. `ChannelTests`.

**A held channel and its beam.** What a caster is holding is state, not an effect: `PlayerContext.Channel`, a
`Magic/Channels/HeldChannel` whose `ChannelLook` says what it is drawn as (`ChannelForm`, today only `Beam`; the color,
the glow and the range). `ChannelLook.Of(SpellCast)` reads it from the design's first stage, so a later form (a spray, a
jet) is a new `ChannelForm` and its own drawer, with the channel itself unchanged. `SpellCaster` holds it on every
accepted delivery and stops it on any refusal but `Cooldown` and on a fizzle; `HeldChannel.Tick` also ends it when the
caster dies, when the staff or its selected slot changes, and when no delivery came for `ChannelLapseSeconds` (a lost
release); letting go of the button stops it at once (`RightClickAction.SetUseHeld`, which sends `UseRelease`, and the
server's `IntentReplay`). Damage, mana and the trigger stay on the channel's tick as above.

`Magic/Channels/ChannelBeams` (in `SpellFeedback`, so never on a headless server) draws one beam per caster holding a
`Beam` channel, the local player and each remote one: every frame it re-aims with `SpellAim.Resolve` from that caster's
eye, look and drawn tip and flies a cosmetic `SpellProjectile` to find the far end, which closes on the aim by
`ChannelBeams.FollowShare` (`ChannelFollowSeconds`, frame-rate independent, a slight lag), rises over
`ChannelRiseSeconds` and, once the channel ends, thins out over `ChannelTailSeconds` and goes; the start is re-read at
draw time (`ChannelBeams.Anchored`) so it sits on the tip of the pose being drawn. The beam carries a `Tip` flare at the
staff and a `Contact` flare plus sparks every `ChannelContactSparkSeconds` where it lands on a cell or a mob. A held
stage 0 therefore emits no flashed `Beam` (`SpellStages`), in singleplayer or on a server.

For other players the server sends no per-tick beam: each `PlayerList` entry ends with a `StaffLook`
(`StaffLookCodec`, protocol 151: the ready spell's color if any, then the held channel's form, color, glow and range),
which `RemotePlayer.Staff` keeps, and their client draws the beam from the interpolated eye and look every frame. So a
channel starts with the first list that shows it, a player who joins mid-channel sees it from their first list, and it
ends when the list stops showing it or stops listing the caster. `HeldChannelTests`, `StaffLookCodecTests`,
`ChannelBeamsTests`, and the loopback cases in `GameServerTests` (start, follow and stop; a mid-channel join and a
disconnecting caster; a lapse and a slot change).

### The spell workbench

The screen a spell table opens (state `UI/SpellBuilder/SpellBuilderView`, geometry `SpellBuilderLayout`,
drawing `SpellBuilderRenderer`, input `App/ArcanaInput`). Nothing on it is consumed except reagents, and
those only by BIND.

- **Rune shelves** on the left, one per kind (`SpellBuilderCatalog.Shelves`: element, form, on hit,
  modifier): a tile per rune the player knows (`KnownSpellParts`: what the codex taught, creative always
  all), tinted by kind (an element by its effect's tint), red when the held staff's tags forbid it, plus a
  `?` tile for every rune of that kind still undiscovered. A shelf shows `TilesPerShelf` tiles, two a row; one
  that holds more scrolls a row a wheel notch (`SpellBuilderView.ScrollShelf`, clamped to its tiles, back at the top on
  `Reset`) and wears a thin scrollbar while it does.
- **The spell circle** in the middle shows one stage (`SpellBuilderStage`): the element in the center, the
  form on top of the inner ring, the on-hit rune at its bottom, up to `ModifierSockets` modifiers at its
  sides, and the staff's reagent sockets on the outer ring. A rune is socketed by dragging it from its
  shelf onto the circle (`PointerDrag`; any drop within `DropMargin` of the outer ring lands in the socket
  of its kind, replacing the one there) or by a click on its tile, which toggles it; it leaves by a
  right-click, a second click on its tile, or by dragging it out of its socket off the circle.
- **Stages.** Socketing a `payload` rune opens a stage behind it (while the staff's `stages` allows) and
  stage chips `I II III` appear over the circle; removing the rune drops every stage behind it
  (`SpellBuilderView.Changed`). Each stage has its own sockets and reagents.
- **Reagents** under the circle: the reagents the player holds enough of (`SpellBuilderCatalog.HeldReagents`;
  every one in creative), dragged or clicked into the outer sockets like runes.
- **The side** has the staff's slot buttons (a bound one gold; picking a bound slot loads its spell back
  onto the circle), the spell read out as a sentence (`SpellBuilderText.Describe`), the whole spell's mana
  and fizzle chance with the shown stage's factors, the verdict (`SpellDesign.Compile` against the staff's
  tags, stage limit and sockets), what a bind will spend (`ReagentCost.Owed`, red when the inventory cannot
  pay) and CLEAR and BIND. Hovering any rune or reagent explains it out of its data
  (`SpellBuilderText.Explain`).

BIND and CLEAR go through the `BindStaffSlot` / `ClearStaffSlot` inventory actions, which the client
predicts (`HeldStaff.TryBind`, the same rule the server runs) and the server's `InventoryState` keeps or
reverts. E or Escape closes the screen, and so do the pause menu, the death screen and a change of the
held staff. `SpellBuilderViewTests`, `SpellBuilderLayoutTests`.

### Aspects and the Codex Arcana (`assets/data/aspects/<name>.json`)

Spell parts are **discovered by study**, never found: the Codex Arcana (`codex_arcana`, crafted;
`use.action: "open_codex"`) is fed items, and enough different items of one aspect teach that aspect's
runes. An aspect file (`AspectDefinition`, compiled by `Content/Aspects/AspectLoader` right after the spell
parts into `AspectRegistry`: `All`, `TryGet`, `ForItem`) holds:

| field | default | meaning |
|---|---|---|
| `name` | file name | display name |
| `description` | none | one line the codex shows |
| `color` | a pale violet | sRGB, three components in 0..1 |
| `items` | required | `{ "<item>": count }`: the stackable items or blocks that carry the aspect and how many one study spends (1 or more); `item/` and `block/` prefixes as everywhere, a tool or gear instance is refused (`ContentFiles.ResolveStackable`) |
| `stages` | required | `[{ "studies": n, "teaches": ["<kind>/<name>", ..] }]`: the parts taught once `n` different items of the aspect were studied. `studies` rises strictly and never exceeds the item count; a stage teaches at least one known, non-reagent part. Any number of stages: nothing is fixed at three |

The loader refuses, naming the file, anything outside that (`AspectLoaderTests`, which also proves every
shipped non-reagent part is taught by some aspect). Shipped: `ignis` (fire), `gelum` (frost), `herba`
(nature), `motus` (projectile, range, orb, beam), `tutela` (self, aura), `potentia` (power, burst,
expanse), `vinculum` (arc, fork) and `nexus` (conduit).

A player's whole codex state is `Inventory.StudiedItems`, the set of items studied (saved as `Studied` in
`player.json` by save name, carried by the inventory snapshot, restored through `ReplaceStudied`, which
raises no event); an aspect's progress is derived, `Aspect.Studies` = how many of its items are in the
set, and `IsMastered` once that reaches its last stage. The one rule is `Magic/CodexStudy` (GL-free;
`CodexStudyTests`): `Judge` gives `NoCodex` (no item whose use is `open_codex` in the inventory),
`NoAspect`, `AlreadyStudied`, `NotEnough` or `Study`; `TryStudy` spends `CountNeeded` of the item (the
most any of its aspects asks; nothing in creative), records it (`Inventory.MarkStudied`, which raises
`Inventory.Studied`) and, for **every** aspect the item carries, teaches each stage reached through
`KnownSpellParts.Learn`, so the mana pool follows. A client predicts it with no mana and sends the
`StudyItem` inventory action; the server applies `InventoryIntentRules.ApplyStudy` against the player's
own inventory and pool. Parts known from an older save (the removed teaching scrolls) stay known.

**The codex screen.** A right-click with the codex in hand is `RightClickOutcome.Codex` (local player only;
a server's Use replay claims nothing) and `GameplayInput` opens the screen through `ArcanaInput.SetCodexOpen`
(the same component drives the spell builder; only one of the two is open, and both close on E, Escape,
the pause menu and the death screen; the codex also closes when the book leaves the inventory). State is
`UI/Codex/CodexView`, geometry `CodexLayout`, drawing `CodexRenderer`. The left page lists the aspects: one
is named and tinted once one of its items was studied (`CodexText.IsMet`), otherwise `???`, with its
`studied/items` count. The right page shows the chosen aspect's stage track (a reached stage names what it
taught) and one tile per item, a studied one showing its icon. Under both runs the study strip
(`CodexView.Rows`): the held, unstudied items that carry any aspect, the ones with enough for a study first
(a creative player sees every unstudied one, since it studies for free). An item is studied by a click on
its tile or by dragging it anywhere onto the book (`PointerDrag`); `ArcanaInput.RequestStudy` predicts it
through `WorldItemUse.StudyItem`, sends the intent, toasts what was revealed and turns the page to the
item's aspect. `CodexLayoutTests`, `CodexViewTests`, `PointerDragTests`.

### Status effect schema (`assets/data/effects/<name>.json`)

One file per effect; the file name is its name (`StatusEffectRegistry.Require(name)`), and an effect's
byte id is its index in file-name order (`StatusEffect.Bit` = `1 << Id`). At most
`StatusEffect.MaxKinds` (8) may exist, because every wire form is a one-byte mask; a ninth file is
refused naming the folder. `StatusEffectLoader` (`Content/StatusEffects/`) runs in
`ContentRegistry.Load` right **before** the spell parts, so an element's `effect` validates against it,
and every error names its file. Tests compile in-memory effects through the pure
`StatusEffectLoader.Compile`/`ReadEffects`.

| field | default | meaning |
|---|---|---|
| `name` | file name | display name |
| `durationSeconds` | required | finite and > 0: how long one application lasts (times the caller's scale, clamped to 0..`StatusEffectConfig.MaxDurationScale`) |
| `tickSeconds` | none | finite and > 0, required exactly when the effect deals damage or has a block flag, refused otherwise: the pulse interval |
| `damageShare` | none | in (0, 1]: damage per pulse as a share of the target's max health, at least 1 (`StatusEffectSet.DamagePerTick`) |
| `moveFactor` | 1 | in (0, 1]: scales the walk and swim speed (the player's `PlayerPhysics`, a goblin's walk, a slime's hop clock) |
| `attackFactor` | 1 | in (0, 1]: slows the local player's hit gap (`Mining.HitGapSeconds(held, factor)` for the punch cadence, `Mining.BlockHitGapSeconds(held, factor)` for mining hits and the axe chop), a goblin's throw and melee cooldowns and a slime's contact cooldown |
| `blocks.ignite` / `blocks.freeze` / `blocks.thaw` | false | what each pulse does to the cells around the body (`StatusEffectBlockAction`): burn `flammable` blocks to air, freeze a fluid source under the feet into its `freezesTo`, thaw a block into its `meltsTo` fluid source |
| `fallImmune` | false | a landing while the effect is active (or one whose fall began under it) bills no fall damage (`StatusEffectSet.FallImmune`, read by `FallTracker`) |
| `tint` | none | sRGB `[r, g, b]`, 0..255 each: the mob tint (`uStatusTint`, decoded to linear) |
| `particle` | none | a `FireParticleKind` name (`ember`, `smoke`, `steam`, `miasma`, ...), matched case-insensitively: what an affected mob sheds |
| `icon` | none | a `.png` path under `assets/`: the player's HUD icon |
| `deathMessage` | none | the phrase after the player's name in a death line ("burned to death") |

An effect must do something: damage, a factor below 1, a block flag or `fallImmune`. These ship: `venom` (the spiders' bite and
the scorpions' sting and spit, see "Spiders"), `slowness` (a spider's web; 3 s, 0.45 speed, no damage, no icon) and `burning` (fire; 6 s,
5% a second, ignite and thaw, orange, rising flames), `frostburn` (frost; 8 s, 2% every 2 s, half speed, 0.6
attack, freeze, pale blue, steam) and `spore` (the sporeling's burst, see "Cave mobs"; 6 s, 3% every 1.5 s, 0.75
speed, 0.85 attack, fungal green, smoke, no icon) and `featherfall` (a collapsing battle tower's boon, see "Battle tower";
60 s, `fallImmune` only, placeholder icon), first guesses.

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
`World.BlockEdited`. `StatusEffectBlockTests`.

**Visuals.** An affected mob is tinted by `uStatusTint` (a `vec4` in `test-fragment.glsl` mixed into
the albedo before the hit flash at `StatusEffectConfig.MobTintStrength`, zero by default and reset every
frame on the plain program, so everything else is byte-identical; a mob's draws carry it in their instance record
instead, see "Chunk drawing"; `MobPasses` sets it from
`StatusEffectSet.TryGetTint`, the lowest-id tinted effect, or a champion's trait tint when none tints it) and sheds its effects' particles through the
campfire `FireParticleSystem.Puff` (`AmbientEffects.UpdateStatusParticles`, nearest first, at most
`MaxParticleEmitters` mobs, `ParticlesPerSecond` each, never on a server). The HUD icons are committed 16x16 art. Tests: `StatusEffectLoaderTests`, `StatusBlockFlagTests`,
`StatusEffectSetTests`, `StatusEffectApplyTests`, `StatusEffectFactorTests`, `StatusEffectBlockTests`.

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

**Aspect glyphs.** `assets/textures/arcana/aspects/<name>.png`, 16x16 RGBA with hard alpha, one per name, written by
`tools/generate-arcana-aspect-icons.py` from hand-placed pixel maps. One family: a body of at most 14x14 texels lit
from the top left, inside a one-texel contour of one shared ink (`arcana_art_common.INK`), so a glyph reads on a dark
panel, on parchment and over the world; each has its own silhouette and they stay apart in gray. Draw them like
the status effect icons (the ui program, `Nearest`), at a whole multiple of 16 where the layout allows: 32 px is
the intended HUD and circle size, 16 px still reads, and a fractional size (the effect icons' 28 px) drops texel
columns unevenly. They are not tinted: the color is in the file.

**Orb sprites.** `assets/textures/items/orb_empty.png`, `orb_<name>.png` for all 27 names, `greater_orb_empty.png` and
`greater_orb_<name>.png` for the 17 aspects, 32x32 each, written by `tools/generate-arcana-orbs.py`. Every orb is the
same glass shell (a 22-texel disc in the ink contour, a rim lit from the top left, a stepped glint) around a 20x20
interior that is a hand-placed map per aspect, not a recolor: flames, a dial with a hand, a hole inside a ring of
light. A greater orb sits two texels higher in a brass setting that holds the glass by its rim (a cradle arm, four
short claws, a cap and a stepped foot; nothing crosses the middle) and has a second, fuller interior map of its own. Each filled orb has an emissive mask of the same name under `items_emissive/` (white on
the interior's main, light and glint swatches, black on the ground, the glass and the brass), ready for an item
JSON that sets `emissive`; the empty orbs have none. The orb items load them (`assets/data/items/orb_*.json` and
`greater_orb_*.json`, see `arcana.md`). The older `items/orb.png` is not part of the set.

**Orb fill sheet.** `assets/textures/arcana/orb_fill.png`: 5 frames of 32x32 side by side (160x32), frame `i` the gas
at `(i + 1) / 5` of the interior's height, in four flat grays with hard alpha. It registers on `orb_empty.png`: draw
the empty orb, then the frame over it multiplied by the aspect's color; the glint texels are left clear so the glass
still shines through. It does not register on the greater orb, whose glass sits two texels higher: offset it by
that much there.

**Effect strips.** `assets/textures/arcana/fx/<name>.png` with `<name>.json` beside it, written by
`tools/generate-arcana-fx.py` (the bodies in `arcana_fx_bodies.py`, the impacts in `arcana_fx_impacts.py`, the
shared drawing kit in `arcana_fx_kit.py`): shapes on the texel grid in the aspect's five swatches, ink and at most
two extras (smoke, dust, bone), with whole turns and periodic noise for motion and an integer hash for variation.
The rolling detail of flame, smoke, foam, dust and vapor is cut from two gray noise fields made in Pixel Composer
and committed under `tools/arcana-fx-src/` (`vapor.png`, `flame.png`, 32 frames of 64x64 each; `build-fields.py`
builds `fields.pxc` and exports, `pack-fields.py` packs the strips), so a re-run needs no Pixel Composer and is
byte-identical. A strip is equal square frames side by side, frame 0 on the left, hard alpha (0 or 255), at most
eight colors. The JSON is `{"frameSize", "frames", "secondsPerFrame", "loop", "blend"}`: `loop` true wraps (frame
`frames` would equal frame 0), false plays once and its last frame is empty; `blend` is `additive` (light: the
fire, storm, light, echo, time and gravity bodies, the storm, light, echo and time impacts, the tip glow) or
`alpha` (solid things, and every hit that has smoke, dust or a dark dent in it). The files:

- `<aspect>_body` for the 17 aspects, 32x32 frames, a loop: the flying or held body of the aspect's form (flame
  tongues that break off, ice spikes with a passing glint, a jet segment with foam, a rolling boulder, gust bands
  that curl over, a vine, a forked bolt segment, a singularity, a beam with a core, streaks and an edge, a barbed
  lance trailing threads, a dial bubble, falling chevrons over a ring, a pane, a ragged maw from the front that
  gapes and snaps, rings, a spinning shard, a wisp). `water_body`, `light_body`, `air_body`, `growth_body` and
  `storm_body` run left to right and tile along x, so a jet, beam or chain is the frame repeated along its length;
  the generator refuses to write one that does not (it draws each frame again half a frame over and compares).
- `<aspect>_impact` for the 17, 64x64 frames, 12 to 16 frames, a one-shot, each its own event: flame balls that
  smoke out, a rime star and splinters, a crown splash, chunks over a dust skirt, an unwinding vortex, tendrils
  that curl and wither, branching forks, an implosion, a flare, a splatter that drips, a dial strike, a slam with
  a dent and lifted pebbles, spinning panes, a bite, struck rings, a fan of shards that rings, a spirit coming
  apart. `water`, `earth` and `gravity` stand on a ground line near the bottom of the frame; the rest are centered.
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

**What a reader of the strips needs (not built).** Nothing loads `arcana/fx/` yet. A loader reads the JSON, crops
the PNG into `frames` cells with `TextureLoader.CropFrame(rgba, width, height, cols: frames, rows: 1, frame)` and
uploads them with `TextureLoader.UploadArray(..., sampleMips: false, srgb: true)` (one array layer per frame,
`Nearest` both ways, like the bubble sprite), `srgb: false` only if it is drawn by the ui program. The frame at
age `a` seconds is `floor(a / secondsPerFrame)`, wrapped by `frames` when `loop`, and the effect is over at
`frames * secondsPerFrame` when not. The bubble billboard path (`BubbleParticleRenderer`,
`bubble-particle-fragment.glsl`: a `sampler2DArray`, a per-vertex layer and tint, alpha discard) already draws
exactly this with alpha blending; `additive` strips need the same quad drawn with `BlendFunc(One, One)` and depth
writes off, as the fire particles' additive pass does, and the tint multiplied in before the add. World size: the
art is drawn at the block density, 32 texels a block, so a 32x32 frame is one block across and a 48x48 one a block
and a half. The wire needs nothing new for the strips themselves: which strip and when follow from the spell's
aspect and the cast and hit events the server already sends.
