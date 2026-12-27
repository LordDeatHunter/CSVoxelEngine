# Arcana: the new magic's core

The arcana is the base of the new magic: aspects as data, what every thing carries, a player's study, the spell circle
and its compile, staff limits and orbs. It is pure and GL-free, and it is additive: the old spell system (spell parts,
`Content/Spells`, `StaffComponent`) keeps working beside it. Content and its
loaders live in `src/Content/Arcana/`, the rules in `src/Magic/Arcana/`, tuning in `Config/ArcanaConfig.cs`, data in
`assets/data/arcana/`. Nothing here is on the wire yet (see "Multiplayer").

## Aspects

An aspect is one file in `assets/data/arcana/aspects/<id>.json`; the file name is its id. There are 17 base aspects in
four groups (everyday, force, oddity, worldly), and 10 fusions in `fusions/<id>.json`.

```jsonc
{
  "name": "Fire", "adjective": "Burning",          // adjective names a spell whose ring holds it ("Burning Bolt")
  "description": "Burns what it touches.",
  "color": "#FF6A1F",                              // sRGB; the orb, its gas and its glyph
  "group": "everyday",                             // everyday | force | oddity | worldly
  "opposite": "frost",                             // optional; must be mutual
  "studies": 4,                                    // different carriers to scan to learn it
  "pay": "health",                                 // optional: a spell with this aspect active costs health, not mana
  "heart": { "form": "spray", "noun": "Spray", "text": "a spray of flame", "held": true,
             "cost": 5, "power": 2, "reach": 6, "size": 1, "duration": 0,     // the spell's form as a heart
             "says": [] },                         // optional: trait ids its text already says (echo's pulse: phase)
  "ring": { "burn": 1 },                           // traits it adds from a ring place (and as a heart), by strength
  "greater": { "studies": 2, "adds": { "linger": 1 }, "text": "leaves burning ground" }
}
```

A fusion file has `name`, `adjective`, `description`, `color`, `parents: [a, b]`, `ring` and `greater` (no group,
studies or heart: it is known when both parents are, and in the heart it takes its first parent's form with its own
effect).

`ArcanaLoader` refuses, naming the file: an unknown group, trait or id; a bad color; an id with a reserved character
(`:`, `,`, `+`, or the bare `_`); an opposite that is not a base aspect or does not name this one back; a fusion of two
opposites, of a fusion, of an unknown aspect, or a second fusion of the same pair.

| Aspect | Group | Opposite | Color | Studies (greater) | Heart | Ring | Greater adds |
|---|---|---|---|---|---|---|---|
| `air` Air | everyday | earth | `#DDF3E4` | 4 (2) | Gust | push 1 | lift 1 |
| `earth` Earth | everyday | air | `#A8743F` | 4 (2) | Boulder | heavy 1 | split 1 |
| `fire` Fire | everyday | frost | `#FF6A1F` | 4 (2) | Spray (held) | burn 1 | linger 1 |
| `frost` Frost | everyday | fire | `#8FD8FF` | 4 (2) | Spikes | chill 1 | encase 1 |
| `growth` Growth | everyday | hunger | `#5FBF3A` | 4 (2) | Vines | root 1 | linger 1 |
| `water` Water | everyday | none | `#2F7BE6` | 4 (2) | Jet (held) | soak 1 | cloud 1 |
| `blood` Blood | force | none | `#B3122E` | 6 (3) | Lance | leech 1 | wither 1 |
| `light` Light | force | void | `#FFF3B8` | 6 (3) | Beam (held) | glow 1 | blind 1 |
| `storm` Storm | force | none | `#F5E14A` | 6 (3) | Bolt | chain 1 | skyfall 1 |
| `void` Void | force | light | `#5B2A8C` | 6 (3) | Singularity | pull 1 | phase 1 |
| `gravity` Gravity | oddity | none | `#7A6CFF` | 6 (3) | Slam | lift 1 | pull 1 |
| `hunger` Hunger | oddity | growth | `#7E8F1E` | 6 (3) | Maw | devour 1 | leech 1 |
| `mirror` Mirror | oddity | none | `#C7D3DE` | 6 (3) | Pane | bounce 1 | split 1 |
| `time` Time | oddity | echo | `#C9A24B` | 6 (3) | Bubble | repeat 1 | cloud 1 |
| `echo` Echo | worldly | time | `#3FD0B8` | 5 (2) | Pulse | phase 1 | blind 1 |
| `metal` Metal | worldly | soul | `#7F8A96` | 5 (2) | Volley | stick 1 | split 1 |
| `soul` Soul | worldly | metal | `#E58AD8` | 5 (2) | Spirit | seek 1 | leech 1 |

Blood pays with health (`HealthPerMana` health per point of cost). The colors are the main colors of the glyphs
and orbs (`tools/arcana_art_common.py`), so gas, orbs and chips match; a test keeps every pair apart.

| Fusion | Parents | Color | Ring | Greater adds |
|---|---|---|---|---|
| `steam` Steam | fire + water | `#D9DEE3` | burn 1, soak 1, cloud 1 | linger 1 |
| `magma` Magma | fire + earth | `#E0401A` | burn 2, heavy 1 | cloud 1 |
| `mud` Mud | water + earth | `#6B5136` | soak 1, heavy 1, root 1 | cloud 1 |
| `blizzard` Blizzard | frost + air | `#BFE3F5` | chill 2, push 1 | cloud 1 |
| `plasma` Plasma | fire + storm | `#FF4FA0` | burn 2, chain 1 | cloud 1 |
| `tempest` Tempest | storm + air | `#6FA6C9` | chain 1, push 1, lift 1 | cloud 1 |
| `crystal` Crystal | earth + light | `#A6F0E8` | heavy 1, glow 1, split 1 | cloud 1 |
| `rot` Rot | blood + growth | `#6E5A24` | wither 2, leech 1 | cloud 1 |
| `eclipse` Eclipse | blood + void | `#2A1220` | leech 1, pull 1, blind 1 | cloud 1 |
| `prism` Prism | light + mirror | `#F2B8FF` | glow 1, bounce 1, split 1 | cloud 1 |

## Traits

`assets/data/arcana/traits.json` maps a trait id to `name`, `verb` (for the description), `description` (what it does
cast outward), `self` (what it does on a self-cast, the shape every self-targeted spell form reads) and its per-strength
shares of `cost` (added) and `power`, `reach`, `size`, `duration` (fractions added to 1 and multiplied into the form's
number). This is the vocabulary the spell forms implement. The "Cast outward" column is built (see "Casting a circle" for
how each trait is done and limited), and so is the self-cast column (see "Casting on yourself"). A bold rule in the
outward text is how the shipped class reads it.

| Trait | Name | Cast outward | Self-cast | Per strength |
|---|---|---|---|---|
| `burn` | Burn | Sets mobs on fire, burns plants and melts ice and snow it touches. | You catch fire briefly; a held burn dries you and thaws you out. | cost 1.5, power .15, duration .1 |
| `chill` | Chill | Slows mobs; at strength 2 or more it freezes them a moment and freezes still water it touches into short-lived ice. | Puts out fire on you and around you, and sets lava you stand in to a crust of stone. | cost 1.5, power .05, duration .15 |
| `soak` | Soak | Wets mobs (storm jumps further through wet ones), puts out fires and pushes a little. | Wets you: puts out fire and lets storm reach you. | cost 1, size .1 |
| `heavy` | Heavy | More impact: extra damage and knockback, and a falling form drops harder. | You sink: no knockback and faster falls for a while. | cost 2, power .25, reach -.1, size .05 |
| `push` | Push | Knocks mobs, drops and arrows away from the spell's path or point. | A burst of wind throws you backward, away from where you look. | cost 1, reach .15, size .1 |
| `root` | Root | Holds mobs in place for a moment; grows crops and saplings it touches by a stage. | Plants your feet: no knockback while it lasts. | cost 1.5, duration .2 |
| `chain` | Chain | Jumps to the next mob within reach after a hit, further through water, wet mobs and metal; cast standing in water, it shocks the caster too. | A static crackle: the next mob that hits you is shocked. | cost 2, power .1, reach .1 |
| `pull` | Pull | Draws mobs, drops and arrows toward the spell's point, then lets go. | Draws nearby drops to you. | cost 1.5, reach .1, size .15, duration .1 |
| `glow` | Glow | Leaves glowing motes that light the area, blinds briefly and hurts the undead double. **Motes are point lights (no block light), one per 2.5 blocks per caster; a held form leaves them only where it touches a cell.** | You shine: a light around you for its duration. | cost 1, power .05, reach .1, duration .2 |
| `leech` | Leech | Part of the damage dealt heals the caster. | Turns a little mana back into health. | cost 2, power .1 |
| `repeat` | Echo | The spell repeats by itself from the same spot a moment later, once per strength. | The self effect fires again a moment later. | cost 3, power -.1 |
| `lift` | Lift | Mobs float up, then drop; a falling form flips upward before it falls. | You become light: slow falls and higher jumps for a while. | cost 1.5, size .05, duration .15 |
| `bounce` | Bounce | Traveling forms bounce off blocks instead of stopping (once per strength); a point form reflects arrows and enemy spells; **a held form returns those that reach the tip, a pane takes one more crack per strength; a lance, shard or chain glances off the wall's face, a ground run turns off the wall; a gust turns the arrows and enemy spells in its cone back.** | A pane in front of you returns arrows and enemy spells. | cost 1.5, reach .2, duration .1 |
| `devour` | Devour | Grows stronger with every mob or plant it passes through; if it eats nothing it turns back on the caster. **A plant is grazed, never removed; a held form only grows.** | Grazes on a plant at your feet, which feeds you a little. | cost 1.5, power .2, size .1 |
| `phase` | Phase | Passes through blocks to reach what is behind them, and shatters glass and ice on the way. **Only glass and ice the world generated (`shatters`, never a player-placed cell). A ground run carries on past a wall up to `PhaseRunWallBlocks` thick per strength; a dome or slam is set on the first mob along the look behind the wall; a pulse already passes walls, so phase adds nothing to it and its text says so.** | A ping that outlines ores and mobs behind stone for a moment. | cost 2, power -.1, reach .25 |
| `stick` | Stick | Shards stick in the target: it bleeds a little, and storm and gravity spells are drawn to it. | A short-lived armor of metal on you. | cost 1.5, power .1, duration .1 |
| `seek` | Seek | Bolts curve to the nearest mob, boulders roll after enemies, walls walk. **A held form leans onto the nearest mob near its aim; a field settles on one; a lance and its shards turn toward one per block flown (`Forces/Steering`); a ground run forks toward one each `SeekRunLookBlocks` (`Forces/RunWill`); a gust leans its cone onto one; a chain that meets no mob aims at the nearest in reach.** | A small helper spirit follows you and strikes what hits you. | cost 2, reach .15, duration .1 |
| `cloud` | Cloud | Leaves a lingering cloud of the spell's element where it lands (steam scalds, frost chills). | A cloud of the element around you, which keeps mobs back. | cost 1.5, power -.05, size .2, duration .3 |
| `linger` | Linger | Leaves a short-lived patch of the element on the ground: burning ground, ice, vines, magma. | The patch forms around your feet and does not touch you. | cost 2, size .1, duration .3 |
| `split` | Split | On hit the spell splits into smaller copies that scatter (one more per strength). | Copies of the self effect reach your nearest ally too. | cost 2.5, power -.15 |
| `blind` | Blind | Mobs it reaches lose their target for a moment. | Hides you: mobs lose track of you briefly. | cost 1.5, size .1, duration .1 |
| `wither` | Wither | Damage over time that also wilts wild plants (never a player's crops). | Burns away a harmful effect on you at a small cost of health. | cost 1.5, power .05, duration .2 |
| `encase` | Encase | Freezes a mob solid in short-lived ice for a moment. | Encases you in ice: no damage, no movement, for a moment. | cost 3, duration .2 |
| `skyfall` | Skyfall | Where the spell lands a bolt strikes from the sky (outside only). | A bolt strikes the nearest mob around you. | cost 3, power .3 |

## What carries which aspects

`ArcanaSources.For(id)` (block or item id, the same for a block and its item form), `ForMob(name)`,
`ForMoment(id)` and `ForThing(key)` return a cached `IReadOnlyList<AspectAmount>` (strongest first, at most
`MaxAspectsPerThing`). `ArcanaThings.Of(id)`, `Mob(name)` and `Moment(id)` give the scan key a study records
(`block/stone`, `item/coal`, `mob/goblin`, `moment/aurora`). `OriginOf(id)` says where a thing's value came from.

A thing's value is decided in this order:

1. **Listed** in `sources/terrain.json`, `plants.json`, `items.json` (raw things: `"things": { "coal": { "fire": 16,
   "earth": 4 } }`, a key with `+` is the greater tier) or `mobs.json` (every mob by `mob/<entity file name>`).
   Moments carry their own `aspects` in `moments.json` (`name`, `description`, `aspects`). A name that resolves to
   nothing, or a thing listed twice, is refused naming the file.
2. **Derived from recipes** (`RecipeAspects`): every recipe kind (crafting, cooking, baking, crushing, quenching,
   sawing, washing, working, melting, casting, alloying) is one making of inputs to outputs; molten materials are
   nodes valued per milliliter. A making offers each output its inputs (a tag input counts its cheapest member) times
   `RecipeKeep`, shared by output count and floored to whole amounts. The recipe graph is taken one strongly connected
   group at a time, inputs first; a thing takes the smallest offer of its recipes. Inside a loop (an ingot melted and
   cast) values spread in layers and are never revised, so no loop gains. Deterministic: maps are walked in sorted
   order.
3. **Family rules** in `families.json`, first match wins: `tag`, `sfx` (sound group), `prefix`, `suffix`, `contains`
   or `kind` (block, item, fluid, light, flammable, tool, gear), with `aspects`. A family value also seeds the
   derivation, so things made from a family member derive from it. A multiblock part takes its anchor's value.

Bosses and rare mobs, and moments like the full moon, carry greater aspects. `ArcanaCoverageReport` (test helper,
printed by `ArcanaSourceTests.CoverageReport`) lists every obtainable thing's origin, the things without aspects, and
each aspect's normal and greater carriers next to what learning needs.

## Study

`Inventory.Arcana` is the player's `ArcanaStudy`, saved top-level in `player.json` as `Arcana` (`ArcanaSaveData`:
`Scanned`, `Learned`, `Spells` of `{Key, Name}`).

- **Rule:** each new thing counts once toward every aspect it carries (a greater carrier counts toward the normal
  aspect too). An aspect is learned at `Studies` different carriers; its greater version once the normal one is
  learned and `Greater.Studies` greater carriers are scanned. A fusion is known at a tier when both parents are.
  Learned aspects are sticky: a content change never unlearns one.
- `Scan(key)` returns a `ScanOutcome` (`Verdict`: `New`, `AlreadyScanned`, `CarriesNothing`; `Learned`: the orbs it
  taught, base aspects in catalog order, normal before greater, then fusions) and raises `Learned` per orb.
  `Judge(key)` is the same answer without changing anything (a client's prediction).
- `Discover(reading)` records a cast spell by its canonical key (raises `SpellDiscovered`); `Rename(key, name)`
  gives it the player's name (`RenameVerdict`: `Renamed`, `Cleared` for a blank name, `NotDiscovered`, `Invalid` past
  `MaxSpellNameLength` or with control characters); `NameOf(key)`.
- `Export()`/`Import(save)`: import drops unknown things, aspects and keys and recomputes progress.
- `Version` bumps on every change, for a UI to redraw.

```csharp
var outcome = inventory.Arcana.Scan(ArcanaThings.Of(blockId)!);
foreach (var orb in outcome.Learned) Toast($"You learned {orb.Aspect.Name}{(orb.IsGreater ? " (greater)" : "")}");
```

## The spell circle

`SpellCircle` is a heart and `RingPlaces` (4) ring places, each an `ArcanaOrb` (an aspect at tier 1 or 2) or empty;
places 0..3 go around the heart, so 0 and 2 face each other. A ring with orbs in fewer places is a smaller ring. Text
form: `heart:r0,r1,r2,r3`, `_` for an empty place, `+` for greater (`fire+:water,_,earth,_`).

**The ring rule, in one sentence: every orb next to its opposite is cancelled; of the rest, two neighbors fuse unless
either of them could also fuse with its other neighbor.** The heart never reacts. A fusion's tier is the weaker
parent's. Opposites facing across the heart do not cancel. The rule reads only neighbor pairs, so it is unchanged by
turning or mirroring the circle; `RingReactions.Resolve` returns each place's `PlaceState` (`Empty`, `Active`,
`Cancelled`, `Fused`), the reactions (pairs that cancel or fuse, for drawing) and the active orbs.

`CircleKey.Of(circle)` is the canonical key: the smallest ordinal text among the 4 rotations and their mirrors. Every
turned or mirrored copy of a circle shares the key, and a key parses back with `SpellCircle.TryParse`.

`CircleCompiler.TryCompile(circle, out reading, out verdict)` never throws; it fails only with `NoHeart`. Every
contributor (the heart, each active ring orb, each fusion) adds its ring traits times its tier, plus its greater adds
when greater; doubles sum. The heart's form gives the base numbers; each stat scales by 1 plus the traits'
per-strength shares (never below `MinStatScale`); a greater heart multiplies cost and power
(`GreaterHeartCostFactor`, `GreaterHeartPowerFactor`). The cost is the form's plus each trait's cost times strength,
so a stronger circle never costs less. `SpellReading` has `Form`, `Traits` (strongest first), `StrengthOf`, `Cost`,
`PaysWithHealth`, `ManaCost`/`HealthCost`, `Held` (the form is channeled) or `Chargeable`, `Power`, `Reach`, `Size`,
`Duration`, plus `Places`, `Reactions`, `Active` and `Key`.

`SpellText` generates from data: `Name` (the one or two strongest ring aspects' adjectives and the heart's noun,
"Scalding Spray", or the heart's name and noun with an empty ring, "Fire Spray"; when the heart would fuse with the
leading ring aspect the fusion's name stands in for its adjective, "Steam Spray"; "Greater " leads for a greater heart),
`Description` (one sentence from the heart text and the trait verbs: a verb the heart's `says` lists is left out, a
form's `ISpellForm.Verbs` stands in for a trait's own verb on it, each verb is said once, a text that already has a
clause takes "; it also ..." instead of a second "that", and a trait in the form's `AddsNothing` that a ring orb brings
is told: "Phase adds nothing to a pulse."), `Hint` (shown until first cast: the form, how many
ring orbs, and whether something cancels or fuses, without saying what) and `Verdict` (a refusal's text).

```csharp
var circle = SpellCircle.Of(ArcanaRegistry.Require("fire"))
    .With(0, new ArcanaOrb(ArcanaRegistry.Require("water")))
    .With(1, new ArcanaOrb(ArcanaRegistry.Require("earth"), 2));
if (CircleCompiler.TryCompile(circle, out var reading, out var verdict))
    Show(SpellText.Name(reading), SpellText.Description(reading), reading.ManaCost);
else
    Show(SpellText.Verdict(verdict));
```

## Staffs

A staff item's `staff` object may carry `arcana` beside the old fields:

```jsonc
"arcana": { "spells": 4, "ring": 4, "groups": ["everyday", "force", "oddity", "worldly"], "tier": 2 }
```

`StaffItem.Arcana` is the parsed `StaffArcanaLimits` (null when absent: not an arcana staff). `Check(circle)` gives
`NoHeart`, `RingTooLarge` (more ring orbs than `ring`), `GroupNotAllowed` (a fusion needs both parents' groups),
`TierNotAllowed` or `Ok`. The wooden staff holds one spell with one everyday ring orb; the crystal staff four spells
with a full ring of any group and greater orbs, the living staff (a Lost Garden boss's, never crafted) five.

A special staff may add `"favorite": "growth"`: a base aspect it channels (`StaffArcanaParser.ValidateFavorites` refuses
any other at load). A spell with that aspect in the heart or active in the ring, by itself or as a fusion's half, is cast
at `ArcanaConfig.FavoriteCostFactor` of its cost and `FavoritePowerFactor` of its power (`StaffArcanaLimits.Favor`). The one
place that applies it is `CircleCastRules.Prepare`, which every cast, charge and prediction goes through on both sides, so
a charge multiplies the favored numbers; `CircleNotes` shows the same numbers beside the circle and the tooltip names the
aspect. The Codex Arcana lists a spell without any staff's favor.

A staff stack's circles are `StaffCirclesComponent` (one circle or none per slot), beside today's `StaffComponent`,
saved as `StaffData.Circles` (canonical text per slot, omitted when none). A load drops a circle the staff can no
longer hold.

## Orbs

The orb items ship as plain items in `assets/data/items/`: `orb_empty`, `orb_<aspect>` for all 27 aspects (base and
fused), `greater_orb_empty` and `greater_orb_<aspect>` for the 17 base aspects (no greater fused orb exists: a circle
that needs one is refused for missing orbs, outside creative). The filled ones glow (`emissive`) through their masks in
`textures/items_emissive/`, which the loader finds by sprite name. The art comes from `tools/generate-arcana-orbs.py`
(see "Arcana art" in `spells-and-effects.md`). `OrbItem` names them and gives the capacity (`OrbCapacity`,
`GreaterOrbCapacity`).

**Storage decision:** a full orb is its own stackable item id per kind (about 56 ids out of 65,535), so full and empty
orbs stack by count in the misc pool, show in the inventory with no new UI, cost nothing per stack, and a bind is plain
count arithmetic. A partly filled orb is a tool instance (`orb_partial`) carrying `OrbFillComponent` (aspect and
amount, saved as `ToolData.Orb`), because only instances carry stack components; when a pour fills it (`OrbPour.Full`)
the caller swaps it for the full item. `OrbFilling.Pour(fill, tier, gas, amount)` takes only its own aspect at its own
tier, never past capacity, and returns what it took.

**Partly filled orbs:** `orb_partial` and `greater_orb_partial` are tool instances (`"single": true`) carrying
`OrbFillComponent`; their icon is the empty orb with the gas drawn over it: `OrbFillFrames.FrameOf(amount, tier)` picks
the frame of `textures/arcana/orb_fill.png` (5 gray levels of 32x32, `ceil(Amount * 5 / Capacity) - 1`, none when
empty), tinted with the aspect's `ColorSrgb`, two texels higher on the greater orb (`OrbFillIconRenderer`, in the hotbar
and the inventory rows; the orb table draws the same frame). `OrbFillFrames.PartialTierOf(id)` names the tier of a
partial item. A crouched right-click with one in hand lets the gas out and leaves an empty orb of its tier.

**The bind:** `CircleBinding.TryBind(staff, current, slot, circle, study, ledger, creative, out result)` checks, in
order, the staff (`NotAnArcanaStaff`, `NoSuchSlot`, its limits), that every orb is learned (`NotLearned`), that the
ledger holds one filled orb per placed orb (`MissingOrbs`) and has room for the empties given back (`NoRoom`), then
spends the filled orbs and gives back one empty orb of the same tier for each. Creative skips the study and the orbs.
A refused bind changes nothing. `IOrbLedger` is what holds the orbs; `InventoryOrbLedger` is the inventory's, mapping
orb items to ids through `ContentRegistry` (an orb with no item is simply missing). The bind takes before it gives,
so a full misc pool still binds: the empties land in the room the filled orbs free.

## The Codex Arcana

The book of the new magic (`items/codex_arcana.json`, `use.action: "codex"`, crafted by hand from a Field Guide, 2 leather, 2 bark
and a feather; quest `quests/codex_arcana.json`). Flat it is the hand-drawn Codex Arcana sprite (`textures/items/codex_arcana.png`,
final art), dropped included (`modelOnlyInHand`); in the hand it is the same book open in 3D (`heldModel`, painted in the
sprite's colors by `tools/generate-codex-arcana-art.py`). Everything about it lives in `Magic/Book/` (GL-free rules),
`UI/Book/` (the menu's state and layout), `Player/Posing/BookPose` and the renderers named below; tuning is `BookConfig`.
It replaced the older codex, which ate items to teach spell runes, and took its id and name: an item or a quest saved under
a former id (`arcanum`, `arcana_codex`) loads as this one (`SaveNames.RenamedItems`, `RenamedQuest`).

**Mana.** Every learned aspect grows the reader's mana pool, its greater tier counting again
(`ArcanaStudy.LearnedCount`, `PlayerMana.SetLearnedAspects`, `ManaConfig.MaxPerLearnedAspect` up to `MaxCap`):
`BookScans.SizeMana` after a scan that taught something, on the authoritative side only (a client's pool comes with its
`PlayerStatus`), and `SavedPlayerPools` on a restore. `BookScanServerTests`.

**In the hand** (`HeldBook.IsHeld`, `PlayerModel.Book`, a `BookPose`): it lies open on the right hand (the left one from the offhand slot, where it is only shown: it scans from the main hand) in front of the chest
(`BookPose.Frame` is the book's frame from the eye, yaw and pitch; `PalmPoint` the spot behind the middle of the spine
`BodyPartMatrices.BookArm` solves the right arm to, while the left arm keeps its usual pose; `MeshMatrix` places the model, whose space is texels with the spine at the origin). `Held` eases in
and out, `Raise` lifts it toward the eyes while `Scanning`, `Turn` is a page turning, `Burst` the learned flourish, and
`Page` (`BookPage`) is what the left page shows. `BookPagePass` (`PlayerPasses.BookPages`, fed `BookHolder`s for the
local player and every remote one) draws the ink over the model: the scanned thing's picture (`BookSketches` captures
the thing's own icon through `IconCapture`, `InkSketch` turns it into ink tones and the order they are laid down),
the aspects rising as their icons, the turning page, the idle corner lift and the burst (dot, plus, ring, in the
learned aspect's color). A remote player's page shows the pose, the turn and the burst only.

**Scanning** (`BookHold`, the local player's per-frame hold, run from `LocalPlayer.UpdatePlayerModel` so a scenario
drives it too): the candidate is the block or plant under the crosshair within `World.InteractionReach`, else the mob
on the ray within `BookConfig.MobReach` with nothing solid in between (`BookScanRules.Aimed`), and when that is
nothing new, a moment that is there (below). Holding right-click fills for `BookConfig.ScanSeconds`
(`BookPage.InkAt` then `RiseAt`: the picture first, then the aspects); letting go or aiming elsewhere drains it
`UndoFactor` times faster. A thing already studied or carrying nothing says so at once (`BookPrompt`) and never
fills. A release under `ShortClickSeconds`, or a press on nothing, opens the menu instead. While the book is held
it claims right-click: nothing else is used or placed.

- **The shimmer** (`ScanGlowPass`, `scan-glow-*.glsl`, fed by `WorldRenderer.RenderScanGlow`): while the candidate is a block
  the study does not have, the whole object it belongs to (`WholeBlock.OutlineAt`, so every cell of a multiblock) glows: veins
  of violet and teal, a rim and a climbing band laid over the object's bounds, and a turning sigil on each side wide enough,
  on the 32 px texel grid, added onto the block before the water. The hold fills the sigil's ring and brightens it all; it
  goes grain by grain once the scan stands or the look leaves (`BookConfig.GlowInSeconds`, `GlowOutSeconds`). Only the
  reader sees it, since it speaks of their own study.
- **Rule:** `BookScanRules.Judge(player, target, scene, mobs, margin)` is the one judgement both sides run
  (`BookScanVerdict`: `Scanned`, `NoBook`, `NotAimedAt` for a thing out of reach, behind something or not on the
  holder's own ray, `NotCarried`, `NoMoment`, plus `TooFast` from `BookScans.Complete` when the hold begun with `Begin`
  on that same thing did not last, `ScanProgress`).
  An item of the inventory needs no hold and is never used up. A stood scan calls `ArcanaStudy.Scan` and opens the
  thing's page in the guide (`ScanDiscovery`, see "The Field Guide" in `player-systems.md`).
- `ScanTarget` names what is scanned (`ScanTargetKind` `Block` with its cell, `Mob`, `Moment`, `Item`), keyed by its
  `ArcanaThings` thing.

**Moments** (`Moments`, `MomentProbe`, `MomentScene`): each id of `arcana/moments.json` is tied to a GL-free rule over
the weather, the sky and the place. Detected: `lightning_strike` (`Lightning.StruckWithin`), `thunderstorm`,
`first_snow`, `sandstorm`, `aurora`, `full_moon`, `new_moon` (those under an open sky), `deep_hell`, `sky_island`,
`deep_cave`, `deep_ocean`, `waterfall`, `volcano`, `meteor_crater`, `ruin`. Not yet: `boss_kill` (`CanDetect` false;
nothing records a recent boss death). The book offers a present moment with the prompt "A moment: X. Hold right-click
to study it" when the thing aimed at is not new, and as a hint line under the prompt otherwise.

**HUD** (`BookHudRenderer`, drawn by `UiPasses.RenderBook`): the prompt and fill bar above the crosshair, the learned
card (`LearnedToasts`, the aspect's icon and color, sound `QuestComplete`; a new thing plays `Pickup`), and with the
book in hand the look-at label's extra line (`LookAspects.For`, `LookLabelState.Aspects`): the aspects' icons with
amounts for a studied block or mob, a faint "Not studied yet" otherwise. Without the book the label is unchanged.

**The guide's pages.** The codex grows out of the Field Guide and holds all of it as a fourth tab, GUIDE, where a studied
thing's page also shows its aspects and its deeper text; see "The Field Guide" in `player-systems.md`.

**The menu** (`BookMenuView`, `BookMenuLayout.HitAt`, `BookInput`, `BookMenuRenderer`, art
`textures/arcana/book/menu.png` drawn at a whole scale): tabs Aspects (`BookMenuLists.Aspects`, `BookAspectNotes`:
`AspectStage` `Unknown` shows a hint only, `InProgress` its name and x of y studied, `Learned` its text, its opposite
and fusions once the other side is learned too, and the greater version's progress), Study (the carried items in a
grid, filtered by name with the search field over it, `BookMenuView.Search`, the same field in the same place as the guide's; a click or a drag onto the facing page studies one through the same scan, nothing is spent) and Spells (the
study's discovered spells with their circle drawn and a rename field; empty until circles are cast). What every page is
written with (ink, headings, wrapped text, buttons) is `BookPageKit`; a book's cover colors are `BookCovers`.

**Filming:** scenario op `book` (see `dev-tools.md`), `visual-examples/arcana-book.json`, DevStudio mode `BOOK`.

## The arcana works

The machines that make filled orbs (`Simulation/Arcana`, tuning in `ArcanaWorksConfig`), owned by `World.Works`
(`ArcanaWorks`): the alembic smelts things into gas, gas pipes carry it, the orb table fills orbs with it. A block is
an arcana work by data: `"arcanaWork": { "kind": "alembic" | "orb_table", "tier": 1 }` (`ArcanaWorkParser`,
`ArcanaWorkProfile.Of(id)`, which resolves an alembic's glass half to the alembic). Greater gas needs a tier 2 alembic,
which is the same block file with `tier: 2` and is not built yet; a tier 1 alembic releases a greater carrier's
aspects as normal gas (`AlembicManager.ReleaseOf`, the gas tier is the smaller of the source's and the alembic's).

**The alembic** (`alembic.json`, two cells: the bronze cauldron and its glass `alembic_upper`, written by the placement
as any `upperHalf`) works while steam reaches it (`SteamSupply.AtAlembic`, below).
It holds one kind of input (by hand or item pipe, port `Smelt`, up to `InputCap`; `AlembicManager.Smelts(id)`: a
non-instance id that has sources). Each unit smelts `SmeltSeconds` and then releases its `ArcanaSources` amounts as gas
into the glass (`GasColumn`, `GlassCapacity` units in all). A release that does not fit whole waits: the smelt pauses
with its progress kept (`Full`) and nothing is lost. An empty hand stirs, a crouched empty hand takes the input back;
breaking it drops the input (its gas escapes).

**Steam** is one rule, `SteamSupply`: a boiler steams while it is lit and watered; a steam engine must touch one, an
alembic's cauldron touches one or a gas pipe network joins it to one (`SteamPipes`). Steam is not metered (joined means
steamed) and is no gas: it never lies in a glass or reaches a table. A pipe side that draws takes it at any cell of the
boiler, one that delivers brings it to either half of the alembic, an unset side does both. `SteamPipes` keeps each
network's walk and once a tick compares every pipe's arms with it, so a broken or cut pipe counts at once; fire and water
are asked live. How near steam it is (`SteamReach`: no boiler, unlit, dry, steams) rides the alembic's flags byte on the
station snapshot and is what the look-at label names (`PipedSteamWorldTests`).

**Gas layers** (`GasColumn`): gas lies bottom-first in the order it came; a release adds each of its aspects on top,
merging with the top layer only when it is the same gas. Taking draws from the highest layer of that gas down, and
the layers around a layer that empties merge when they hold the same gas.

**Stirring** (`GasColumn.Stir`) reads the layers as an open row through the ring rule (`RingReactions.ResolveRow`,
the circle's `Resolve` is the closed case): opposites destroy each other unit for unit, a fusing pair turns `min`
units of each parent into `min` units of the fusion (at the weaker tier), laid between the two parents' rests, and a
layer between two reactions is torn and stays as it was. The stir count rides the snapshot so every client swirls.

**Gas pipes** (`gas_pipe.json`, `PipeKind.Gas`, `GasPipeManager`) share the item and fluid pipes' network walk, side
roles, wrench and look; the shared sweep clock and gone-pipe cleanup is `PipeSweep`. A gas pipe reaches into either
half of an alembic, into an orb table and into any cell of a boiler (`PipeShape.IsPort`; steam only, above); a side nobody set both draws and delivers. Every
`GasTransferSeconds` each infusing orb table at a delivering end asks for its aspect (`OrbTableManager.Wants`, up to
`GasUnitsPerTransfer` and the orb's room) and takes it from the first alembic at a drawing end that holds it. Units
only move: nothing is made or lost in a pipe.

**The orb table** (`orb_table.json`, `OrbTableManager`) holds empty orbs (hand or item pipe, port `Orbs`) and is set to
one aspect. It takes gas only while it infuses: one press of INFUSE (`ArcanaWorks.TryInfuse`) fills one orb with that gas
(`OrbFilling.Pour`), the one standing on the table first, else one of the empties, and stops when the orb is full, or once
no gas came for `InfuseGraceSeconds`; the orb then stands there with what it has until the next press. There is no automatic
mode: a fully piped table still needs a press per orb. `ArcanaWorks.BlockOf` names what keeps a press from starting
(`InfuseBlock`), the same rule for the server and the screen; a press while it runs starts nothing more. Another aspect
picked ends the infusion and the orb keeps its gas, so `OtherGas` holds until it is taken off or its gas is picked again.
A full orb waits in `Filled` (up to `TableFilledCap`) while an item pipe's side draws from the table (`OrbOutput.HasPipe`,
port `Filled` or auto), also when that pipe is backed up (`StationPorts.PutBack`); with no such pipe every waiting orb pops
out over the first open side (`OrbOutput.ExitOf`), an old save's included. An item pipe's side delivers by default, so the
wrench has to set it to pull. A right-click with an empty or partly filled orb puts it on, any other opens the screen;
breaking the table drops every orb, a partial one keeping its gas. The look-at label is `ArcanaWorksReadout` (an alembic's
shows one bar per gas with its units summed over every layer, the highest lying first).
`OrbTableWorldTests`.

**The orb table's screen** (`UI/OrbTable/`: `OrbTableView`, `OrbTableLayout`; `App/OrbTableInput`,
`OrbTableScreenRenderer`) lists the gases on the left, the ones the pipes deliver now first (`ArcanaWorks.GasAt`), base
before fused, a `?` for one not learned, each in a round well that is marked by a ring and answers in its circle
(`ArcaneScreenKit.Circle`, `OrbTableLayout.IsOnPick`; every other slot is square); a click picks, a click on the picked one or CLEAR clears. On the right are the
cradle with its gauge, INFUSE (while it runs it fills with the gas, and a press stops it), one line that says what is in the
way, and the shelf with the table's orbs (filled ones only while some wait) over the ones carried: a click moves one, Shift
all, Ctrl asks (the amount popup, `OrbTableAmountInput`). E and Escape close it, as do the pause menu, death, the table's
end and leaving its reach. Every press is an `OrbTableMove`, applied by `OrbTableInteraction.Apply` or sent as an `OrbTable`
intent; nothing is predicted, so every viewer shows the server's table. It draws with the circle screen's kit
(`ArcaneScreenKit`, `UI/Widgets/TableArtLayout`); its art (`assets/textures/arcana/orb_table/`) is a placeholder from
`tools/generate-orb-table-screen-art.py`. Filming: scenario op `orbtable`, `visual-examples/arcana-works.json`, `orb-table-gases.json` (the gases' marks).
`OrbTableLayoutTests`, `OrbTableViewTests`, `ArcanaWorksServerTests`.

**The models** (`alembic.json`, `alembic_upper.json`, `orb_table.json`) are the spell table's furniture: oak foot and
posts, `station_brass` trim, slate friezes and dials with teal inlays (tiles: `tools/generate-arcana-works-tiles.py`). Each
side has a port of the pipe's own width reaching the cell edge, where a gas or item pipe's arm ends. The panes stand at
3/16 and 13/16 and the cradle's top at 14.5/16: `GasLayout` and `ArcanaGasQuads.OrbCenter` draw by those numbers.
Compare the three with `visual-examples/arcana-furniture.json`.

**Drawing** (`ArcanaWorksPass` through `ArcanaGasQuads`, which DevStudio's MACHINES section shares, in the entity pass before the blended glass, so the gas shows through it from every
side): each layer is a box inside the panes (`GasLayout`) textured with the `arcana/fx/gas` strip and topped with the
`gas_top` strip's rolling surface, both multiplied by the aspect's color and glowing a little; a stir turns the
texture round the box (`GasLayout.SwirlAngle`). What is drawn eases toward what the glass holds (`GasLayerEase`,
`GasEaseSeconds`): colors blend in linear light, heights slide, a new layer grows from nothing in the color of the
layer under it and a gone one shrinks away, frame-rate independent; a newly seen alembic snaps to its true gas. The
simulation and the wire never ease. On a table the orb stands in its cradle turned to the viewer, its fill frame over
both faces.

**Saves and multiplayer:** `stations.json` holds `ArcanaWorks` (`ArcanaWorksSaveData`: alembics, tables, gas pipe
side roles); the station snapshot carries the same through `ArcanaWorks.WriteNet`/`ReadNet` (protocol 152; each table's
`Infusing` since 203). The authoritative side ticks and judges every click (`ArcanaWorksInteraction`) and every press on an
orb table's screen (`OrbTableInteraction`); a client claims the click and mirrors.

## The circle screen

A right-click on a spell table with a staff in hand opens it (`App/ArcanaInput.OpenFromStation`; it took the rune
builder's place). State is `UI/Circle/CircleScreenView` (the draft circle, the chosen slot, the notice, the pending
question), geometry `CircleScreenLayout` (a 608x344 texel table at the largest whole scale the canvas allows, so it
fits every window size and UI scale; the text grows with it), the words `CircleNotes`, drawing `CircleScreenRenderer`.

- **The pack** on the left lists every aspect, base then fused: an orb with its count when the player carries it, a
  faint glyph when it is learned but not carried, a `?` when not learned. A click lays the orb into the first free
  open place; a drag drops it on a place.
- **The circle** in the middle is the heart and the four ring places. A click on a place takes its orb back, a drag
  moves it (two orbs swap). Places the held staff lacks (`StaffArcanaLimits.RingPlaces`) wear a brass shutter and
  refuse a drop with a notice. It is drawn from the `SpellReading`: light runs down the spoke of every orb that
  counts, two neighbors that fuse are joined by a glowing arc in the fused aspect's color with its glyph on it,
  opposites side by side go dull under a broken gray arc with a red cross, doubles pulse together, and ticks round the
  rim light up when the circle could be bound.
- **The slots** below are the staff's spell slots with what each holds (`StaffSlotText`: a circle's orb and name, an
  old spell as `rune`); the number keys or a click pick one, and picking a bound slot lays its circle back on the table.
  The rail fits every count up to `SpellConfig.StaffMaxSlots`: the more slots, the narrower the plaque
  (`CircleScreenLayout.SlotPlaque`: `slot.png` up to four, `slot_medium.png` for five and six, `slot_narrow.png` beyond).
- **The note** on the right (`CircleNotes.Describe`) is a hint until that circle was cast once: how it would leave the
  staff, its mood (each trait's `mood` word in `traits.json`), its cost as a rough size (`CircleNotes.Cost`, shares of
  a starting mana pool in `CircleCastConfig.Hint*Share`), and a warning in words per reaction and double. It never
  says the spell's name, what a pair fuses into, or a number. Once `ArcanaStudy.KnowsSpell` holds, it shows the name
  (the player's own, if renamed), the description, each trait with its strength and the numbers. Under either,
  `CircleNotes.Missing` names everything a bind still lacks (aspect not learned, no orb of it, staff too weak, no
  such slot); it is empty exactly when `CircleBinding.TryBind` would accept (`CircleNotesTests`).
- **BIND** (Enter) sends `InventoryIntent.BindCircle`; over a slot that already holds a spell it asks once
  (`CircleScreenView.PressBind`, the button reads REPLACE) and any change drops the question. **CLEAR** (Delete)
  unbinds the slot (`ClearStaffSlot`, which now clears a circle too). E, Escape, the pause menu, death and a change of
  the held staff close the screen.

A slot holds an old rune spell or a circle, never both: `HeldCircles.TryBind` unbinds a rune spell there and
`HeldStaff.TryBind` a circle. Slots beyond the staff's `arcana.spells` cannot take a circle. The art
(`assets/textures/arcana/circle/`) is a placeholder written by `tools/generate-circle-screen-art.py`. Filming:
scenario ops `circle`, `learn`, `orb`, `bind` (see `dev-tools.md`), `visual-examples/spell-circle.json`.
`CircleScreenViewTests`, `CircleScreenLayoutTests`, `CircleNotesTests`.

## Casting a circle

`SpellCaster.CastFor` hands a slot that holds a circle (`CircleCastRules.HoldsCircle`) to the world's one
`CircleCaster` (`World.Circles`, `Magic/Arcana/Casting/`), which runs on the authoritative side and, for the cosmetic
half, where frames are drawn. `CircleCastRules.TryCast` compiles the circle to its `SpellReading` and judges it with
the old spells' own `CastPacing`, mana (or health, for a spell paid in blood: `CastVerdict.NoHealth`) and cooldown, so
the slot wheel, the HUD line and the tip's ready glow treat a circle like any spell. There is no fizzle or backfire.
A held button that is refused (no mana, no health to pay with, a staff that cannot cast the circle) or that sweeps onto a
spell table (which opens only on a fresh press) says why on the HUD toast once a hold (`Magic/CastRefusalNotice`, on
`RightClickAction.Refusals`, read by the staff's click and `ChargeCasting.Release`; letting go resets it). The verdict is
the client's own prediction of the server's rule, so a client tells the same.

- **A form** (`ISpellForm`) is how the heart sends the spell out. `SpellForms.Of(reading.Form.Form)` finds it by the
  heart's `form` key; a heart whose form has no class yet casts `PlainBoltForm`, a plain bolt in its color. Shipped:
  `SprayForm` (held: a cone from the tip that hurts and touches what stands in it every tick), `BoulderForm` (thrown:
  a `BoulderBody` that arcs, lands and bursts) and `BeamForm` (held: the old beams' channel and laser,
  `ChannelForm.Beam`); and the seven of `Forms/` each with its own bodies: `SpikesForm` (frost: a `SpikeRunBody`
  walks a `GroundRun` from the caster's feet toward the aim, a step up or down at a time, stopping at a wall or a wide
  gap, and raises a `SpikeBody` per step that pierces what stands on it, stands a moment and shatters), `JetForm`
  (water, held, `ChannelForm.Jet`: a narrow stream along `JetArc.Trace` that hurts, shoves mobs back and washes drops
  along; drawn by `ChannelJets` as one ribbon of the flowing, broken `shape_jet` strip, not the spray's puffs, with
  drops falling off the arc and a crown of the splash strip and spray where it lands, all computed from the clock),
  `GustForm` (air: one wide short blast that
  shoves mobs, drops and arrows, with a `GustBody` crescent sweeping out that tears chips off the plants and the
  ground under its front where frames are drawn, `Shapes/GustSweep`; only bodies push plants aside, so torn grass and
  dust show the gust instead), `VinesForm` (growth: a `VineRunBody` creeps
  along the ground, branches, holds the mobs it reaches and leaves `VineBody` runners that wither), `ChainForm`
  (storm: instant, an `ArcBody` to what the aim meets and on through `ChainJumps`, farther through water, wet mobs and
  mobs with metal in them; cast while wading it shocks the caster), `LanceForm` (blood: a fast, long, thin
  `LanceBody` that pierces every mob on its line and feeds the caster along a `ThreadBody`) and `VolleyForm` (metal:
  `VolleyForm.ShardsOf` shards in a tight fan, each a `ShardBody` that stays stuck in the wall or mob it hit for a
  moment). The flying ones aim with `FormSight` (through plants, which `SpellAim` stops at); the ground ones start at
  the caster's feet with a burst at the tip. So they read at ten blocks, the lance and a flying shard each draw a
  short hard thread behind them (`LanceShape`, `ShardShape`) at a floor width, the maw never draws smaller than
  `MawShape.MinSize`, and their hits are drawn larger than their bodies.
  The field forms (`FieldFormsConfig`): `SingularityForm` (void: a slow dark point that draws mobs, drops
  and enemy missiles in and collapses with a hit; heavy in the ring, `FormTuning.Gravity > 1`, makes it a black hole
  that draws the caster too), `BubbleForm` (time: a dome on the ground at the aim; mobs inside take
  `time_slowed`, arrows and enemy spells crawl; players are never slowed), `SlamForm` (gravity: a ring at the caster's
  feet or the aim whose mobs rise, hang and are thrown down), `PaneForm` (mirror: a pane, drawn clearer the closer
  the viewer's eye is to it (`PaneNearAlpha`, the eye in `ShapeBody`), before the caster facing the
  aim that sends arrows and enemy spells back to where they came from, cracks with each and breaks), `MawForm`
  (hunger: hunts mobs and wild plants, grows with each meal, and with none turns back and bites its caster; a plant is
  `MawBody.IsPlant`: no solid, flammable, not a fluid and swaying, so a dungeon's rope and a cobweb are left alone),
  `PulseForm` (echo: a ring that flies through walls, shoves and hurts each mob once and shatters generated glass and
  ice) and `SpiritForm` (soul: a spirit that picks hostile targets itself, strikes and comes home). Bosses, minibosses
  and bodies taller than `GripMaxBodyHeight` resist being held, lifted, pulled or thrown (`Forces/SpellGrip.Resists`).
  An enemy missile is a `World.Projectiles` entry with no player thrower (`Forces/MissileGrip`); one sent back is
  tracked and hurts the mob it meets. Gravity forms, like storm, prefer a mob with metal in it (`StuckMetal.Has`).
- **A trait** (`ISpellTrait`) is what the ring adds. A form never names one: it reports `FormWorld.Hit` (a mob) and
  `FormWorld.Touch` (a cell) and reads the `FormTuning` the cast's `SpellTraits` shaped, so every trait works on every
  form. Shipped: `burn` (sets mobs on fire, burns plants, thaws), `chill` (slows, freezes water), `soak` (marks a mob
  wet in `WetMobs`, puts fire out), `heavy` (more gravity, a harder landing), `push` (knockback), and the ones below.
  A trait that leaves a status effect on a mob names it in `MobEffect`: a body proof against it (`Mob.ShrugsOff`: the woken
  statue, and fire on anything `fireProof`) takes no damage from a spell whose strongest such trait it is
  (`SpellTraits.LeadingEffect`). A trait that `Wets` (soak) makes the spell hit a mob water hurts harder
  (`FormWorld.DamageFactor`) and soak leaves such a mob `soaked`.
  A trait that must not fire once per mob per tick (a held form hits many times a second) asks the cast's `TraitGate` first.
  - `root`: holds the mob (`rooted` effect) through `HoldResistance.TryHold`, drawn as two crossed vines.
  - `chain`: `ChainJumps` from the mob hit to the next ones in reach, an `ArcBody` per jump.
  - `leech`: a share of the damage heals the caster, drawn as a `ThreadBody` back to the tip.
  - `stick`: marks the mob in `StuckMetal` (the public query `StuckMetal.Has(mob)`, which storm reads) and a
    `StuckBody` rides it, bleeding it until the mark runs out.
  - `linger` and `cloud`: one `ZoneBody` per cast (a patch on the ground, a cloud hovering over it) that hurts what
    comes into it and carries the cast's other traits to it, then goes.
  - `split`: on a hit, strength + 1 `SplinterBody` copies scatter; a splinter never splits.
  - `wither`: the `withering` effect (damage over time) and `FormWorld.Wilt` on wild plants around the hit.
  - `encase`: the `encased` effect through `HoldResistance`, drawn as an `IceBody`; no cell is written.
  - `skyfall`: a `SkyStrikeBody` lands a moment later where the spell did, only where `SkyfallTrait.SkyIsOpen`.
  - From `FieldTraitsConfig`: `pull` (draws a hit mob back; a `PullSwirlBody` where it lands), `lift`, `bounce`, `repeat`
    (an `EchoBody` delivers a `FormCast.Echo` copy once per strength; an echo never echoes, costs nothing and discovers
    nothing, and a held form echoes once per `RepeatHeldGapSeconds`), `devour` (`FormCast.Meals` raise
    `FormWorld.DamageFactor`; a `HungryRemnantBody` bites the caster after a landing with no meal), `phase`
    (`Forces/PhaseRay`), `seek` (`Forces/Seeking`), `glow` (`MoteBody`, lit in `AmbientEffects.LightCells`) and `blind`
    (`Mob.Blind`).
    What resists a grip (`Forces/SpellGrip.Resists`) is never lifted and takes only a share of a pull.
  - **Hooks:** `Tune` (once per cast), `OnMob`, `OnCell`, `OnCast` (after each delivery, echoes included) and `OnLand`
    (a `TraitLand`: the form ended somewhere, reported through `FormWorld.Land`). Every form that is not held lands once
    where it ends: a lance at its last pierce or its reach, the volley once for all its shards (`SharedLanding`, when the
    last shard ends), a ground run at the end of its run (a vine's branches do not), a gust at the far edge of its cone,
    a chain at the mob or its reach, and a split's splinters each where they end. Only the held forms never land.
- **Holding a mob** (`HoldResistance`): a boss and a miniboss (the entity's data flags) are never held, a big body
  only for a share of the time, and a mob just released cannot be held again for `TraitEffectConfig.HoldRestSeconds`.
  Every form or trait that holds, lifts, pulls or throws asks it (`FormTargets.Shove` for a push).
- **Charging** (`Charging/`, `Interaction/ChargeCasting`): a form that is not held is charged by holding the button.
  The cast leaves when the button is let go: under `SpellChargeConfig.TapSeconds` it is the plain cast, past it
  `SpellCharge.LevelOf` fills to 1 and `SpellCharge.Charged` scales the reading (power, size, reach, and the cost by
  more than the power, so a charge is never a bargain; `Affordable` stops the level at what the caster can pay). The
  charge (`HeldCharge`, on `PlayerContext.Charge`) is dropped by another slot or item, a blow of
  `SpellChargeConfig.InterruptDamage` or more, death, an open screen, or `MaxHoldSeconds`. Orbs in the spell's colors
  (`ChargeLook`, `ChargeOrbs`) circle the tip, closer and faster as it fills.
- **Limits:** a caster keeps at most `FormFlightConfig.MaxBodiesPerCaster` bodies and the world
  `CircleCastConfig.MaxBodies`; past either the oldest ends at its next step (`SpellBody.Expire`). No form or trait of
  this set writes a short-lived block: ice, vines, patches and clouds are bodies.
- **Bodies** (`SpellBody`) are what outlives a cast: the caster steps them (`CircleCaster.Update`), posts their views
  on `SpellBodyBoard`, and a client mirrors and extrapolates them (`NetMessage.SpellBodies`). They are drawn as
  animated strips (`Magic/Sprites/`, `assets/textures/arcana/fx/<aspect>_body|impact.png`,
  `spell-sprite-fragment.glsl`); a held stream's puffs are `ChannelStreams`. A body that is not a round sprite names
  a `SpellBodyShape` (the view's last field; `SpellShapes` is the registry), and the `ISpellShape` class of
  that shape in `Shapes/` (found like a form) turns it into quads along its heading, from the gray
  `arcana/fx/shape_<name>.png` strips (`ShapeStrips`) tinted with the spell's color. A standing shape carries its
  heading in the view's velocity (`FormFlightConfig.HeadingScale`) and its half length in the radius. An
  `Anchored` shape is never extrapolated by a client (a pane's facing and cracks ride its velocity), and `Trails` says
  whether a flying one sheds sparks.
- **Everything leaves from the staff's tip** (`StaffTips`, `SpellAim.Resolve`): the caster's own view, third person
  and the other players draw a stream, a beam and a burst from the drawn tip, aimed at what the eye's ray hits.
- **Blocks:** a form touches cells only through the status-effect block flags (`flammable` kindling, `freezesTo`,
  `meltsTo`), which content gives only to what a burn or a frost may safely change; no form breaks a block, except that
  a `shatters` block (glass, glass pane, ice) breaks to air with no drop where the world generated it
  (`StatusEffectBlockAction.Shatter`; `StatusEffectBlockWriter` refuses a cell in `ChunkManager.IsPlayerPlaced`). A burn
  lights kindling through the block fires, and a chill or a soak puts out the fires on the cell it lands on
  (`FormWorld.Douse`). `FormWorld.Wilt` takes rooted plants away with no fire (`StatusEffectBlockAction.Wilt`) and passes
  `wildOnly`, so a plant a player set down is left alone.
- **Discovery:** the first accepted cast of a spell calls `ArcanaStudy.Discover` and raises
  `CircleCaster.Discovered`: singleplayer shows the flourish card (`SpellDiscoveries`, `SpellDiscoveryRenderer`) and
  a server queues `NetMessage.SpellDiscovered` for that player only. The Codex Arcana's spells page then shows the circle,
  the name (`SpellText.Name`, or the player's own through the page's RENAME), the description and the numbers.

Tuning lives in `CircleCastConfig`, `FormFlightConfig` and `FieldFormsConfig` (the forms), `TraitEffectConfig` and
`FieldTraitsConfig` (the traits) and `SpellChargeConfig`. Filming: `channel` with `"circle"` and `"charge"` (see
`dev-tools.md`), `visual-examples/spell-forms.json`, `forms-a.json`, `forms-b.json` (`VOXEL_TIME=147`) and
`forms-b-glow.json` (`VOXEL_TIME=1494`). `SpellFormsTests`, `FormRulesTests`, `TraitRulesTests` (with every trait on
every form), `FieldFormsTests`, `FieldTraitsTests`, `SpellChargeTests`, `SpellCircleServerTests` (the bind on a server, a
refused bind, a held spray that hurts a mob and is listed for a second client, the discovery told to the caster alone),
`FormsALoopbackTests` (a thrown, a ground and a held form on a server with a watching client, and the charge the server
times) and `FieldFormsServerTests` (a thrown singularity, a slam and a held glowing spray hurt a mob and are shown to a
watcher in their shapes; a bubble slows the mob, never its caster; a starved maw bites its caster; a repeat falls once
more, discovered once; a pulse shatters generated glass and leaves placed glass).

**How to add a form.** One file, no shared edits:

1. Add `Magic/Arcana/Casting/Forms/<Name>Form.cs`: an `internal sealed class` implementing `ISpellForm` with a
   parameterless constructor and `Id` equal to the heart's `form` key in `assets/data/arcana/aspects/<aspect>.json`.
   `CastDiscovery` finds it by reflection; there is no list to register it in.
2. In `Cast(FormCast cast)` use only the cast (`cast.Origin`, `cast.Direction`, `cast.Reading` for power, reach and
   size, `cast.Seconds` for a held tick) and `cast.World` (`Mobs`, `Chunks`, `Hit`, `Touch`, `Impact`, `Launch`,
   `ClearWay`). Deal damage through `FormWorld.Hit` and report cells through `FormWorld.Touch`, so the traits apply.
3. A held form returns its look from `Channel(reading)` (`ChannelForm.Stream` or `Beam`); a thrown one that flies
   launches a `SpellBody` subclass kept beside the form.
4. Make every trait do something on it: a flying body reads `FormTuning.Seek`, `Phase` and `Bounces` (`Forces/Steering`,
   `Forces/PhaseRay`, `BoltBody.Reflect`, `BodySweep.Move` with the face normal), a ground run takes a `Forces/RunWill`,
   and it calls `FormWorld.Land` once where it ends. A trait that truly has nothing to do on it goes in
   `ISpellForm.AddsNothing`, which the circle's text then says; a trait that does something else on it than its verb
   says names that in `ISpellForm.Verbs`. `SteeringTraitsTests` and `CircleCompilerTests` hold every form to this.
5. Put its numbers in `CircleCastConfig`, add a row to `SpellFormsTests` if it has a rule of its own, and film it with
   a `channel` step in `visual-examples/spell-forms.json`.

**How to add a trait.** One file and its data row:

1. The trait already has its row in `assets/data/arcana/traits.json` (id, name, description, `mood`).
2. Add `Magic/Arcana/Casting/Traits/<Name>Trait.cs`: an `internal sealed class` implementing `ISpellTrait` with `Id`
   equal to the row's id. Override only what it needs: `Tune` (shape `FormTuning` once per cast), `OnMob` (a mob was
   hit; the damage is already dealt), `MobEffect` (the status effect `OnMob` applies) or `OnCell` (a cell was touched). The strength is in the hit.
3. Change blocks only through `FormWorld.React` and the status-effect block flags, never a block id.
   `SpellFormsTests.EveryTraitClassAnswersToATraitTheContentHas` fails a class with no data row.

## Casting on yourself

**The gesture.** Sneak + right-click with a staff whose selected slot holds a spell circle casts it on the caster
(`RightClickAction`, the staff branch: `onSelf` when `PlayerContext.IsSneaking` and `CircleCastRules.HoldsCircle`).
**The order is the right-click chain's own:** everything above the staff in the chain claims a sneaking click first
(taming, lanterns, track, a crouched click with a block in hand places it, the stump, a side's config, the arcana works
and stations (taking orbs from the orb table), chests, the spell table, waystones, the forge, the altar), so a self cast
happens exactly when nothing usable is aimed at, and a sneaking click on a block that does nothing with a sneak still
self-casts. An old rune spell in the slot keeps its own shapes (no self flag). The pass goes through the one seam:
`World.CastFor(..., onSelf: true)` → `SpellCaster.CastFor` → `CircleCaster.CastFor` → `CircleCastRules.TryCast(...,
onSelf)` (same mana or blood, same pacing, a held heart is one cast at its whole per-second cost on the cast cooldown,
`CircleCast.OnSelf`) → `CircleCaster.CastSelf`: no channel is held, the first self cast discovers the spell like any
cast, the quest book counts it (`QuestLog.OnSelfCast`, requirement type `selfcast`, quest `circle_self`), and
`Self.SelfDelivery.Deliver` runs. A press is one self cast (`IsHoldSpent`): a held button never streams it. A heart that
can be charged charges on yourself too (`HeldCharge.OnSelf`, `ChargeCasting.TryBegin(..., onSelf)`): a charge
multiplies every lasting effect's duration by `1 + SelfCastConfig.ChargeDurationShare * charge`.

**What it does** (`Magic/Arcana/Casting/Self/`). `SelfReading.Of(reading)` reads the circle on yourself: the heart's
strength is its tier plus the tier of every active ring orb of its own aspect (doubles make it stronger), and every
other active ring orb adds its traits (times its tier, greater adds included); the heart's own ring traits are its
effect already and are not added: one that another orb brings (a greater orb's adds) raises the heart's strength
instead of being listed twice. A fused heart takes its first parent's form and so its heart effect. `SelfDelivery`
runs the heart (`ISelfHeart`, one class per form in `Self/Hearts/`, found by `SelfHearts` through `CastDiscovery`),
then each ring trait's `ISpellTrait.OnSelf(SelfCast, strength)`, then shows the wrap. `SelfCast` is what they receive:
the caster, the target (the caster, or the ally a split reached), the readings and the `FormCast` any body belongs to;
`SelfCast.Apply` puts an effect on the target through `StatusEffects.Apply`, so it refreshes, never stacks, lasts
`1 + DurationPerStrength * (strength - 1)` times longer per point of strength, and never reaches a body no hit can reach
(creative, flying, dead: `FormWorld.TargetOf`). The shared rules live in `SelfEffects` (cool, warm, soak, the storm
charge, graze, ping, draw, cleanse, spirit, pane, zone).

| Heart (form) | Class | On yourself |
|---|---|---|
| earth (`boulder`) | `StoneSkinHeart` | `stone_skin`: blows from outside hurt and shove less, the body is slower |
| air (`gust`) | `HighJumpHeart` | a throw up (and a little along the look) plus a short `featherfall` |
| water (`jet`) | `DouseHeart` | ends `burning`, puts out block fires at the feet, `soaked` |
| blood (`lance`) | `BloodTradeHeart` | the health it was paid with comes back as mana |
| gravity (`slam`) | `LightStepHeart` | `weightless`: higher jumps, lighter gravity, no fall damage |
| metal (`volley`) | `IronSkinHeart` | `iron_skin`: a short armor that halves blows |
| storm (`chain`) | `StaticHeart` | `static_charge` (the next mob whose blow lands is shocked, and the charge ends); wading or `soaked`, it shocks its caster |
| light (`beam`) | `RadiantHeart` | `radiant`: the body sheds a point light |
| frost (`spikes`) | `CoolHeart` | ends `burning`, douses the fires at the feet, cools the heat gauge |
| fire (`spray`) | `WarmHeart` | ends `frostburn` and `soaked`, warms the cold gauge, at a little heat and `WarmHealthPrice` health |
| growth (`vines`) | `VerdantHeart` | `verdant`: a point of health per `healStillSeconds` standing still |
| soul (`spirit`) | `SpiritHeart` | `spirit_bond` and a `WardSpiritBody` beside the head that strikes the nearest hostile mob after a blow lands |
| mirror (`pane`) | `PaneHeart` | `mirror_ward` and a `WardPaneBody`, a small pane held low at the offhand side that turns with the look (so it never walls off the first-person view) and returns the missiles that come within `SelfCastConfig.PaneCatchRadius` of it (`MissileGrip.ReturnWithin`) |
| void (`singularity`) | `DrawHeart` | a `DropDrawBody` that draws the drops within `DrawReach` to the feet |
| time (`bubble`) | `QuickenHeart` | `quickened`: faster steps for a breath |
| hunger (`maw`) | `GrazeHeart` | heals per wild plant around (`FormWorld.PlantsNear`, never a placed one, nothing removed); with none, it bites |
| echo (`pulse`) | `PingHeart` | a `SpellFxKind.Ping` for its caster: ores (tag `ore`) and mobs within reach outlined through stone |

The traits follow the table's self column; where a trait and a heart say the same (storm and chain, light and glow,
gravity and lift, metal and stick, mirror and bounce, soul and seek, void and pull, echo and phase, hunger and devour),
both call one rule in `SelfEffects`. Burn sets a dry caster alight (a share of `burning`) but only dries a soaked one, and
a held burn (a fire heart's) only dries and thaws; chill also crusts the lava the caster stands in through
`FormWorld.React(Freeze)` (lava's `freezesTo`, a lasting crust of stone); push throws the caster away from its look;
repeat delivers once more after `RepeatDelaySeconds` (`SelfEchoBody`, which does not repeat); split delivers a copy to
the nearest ally within `SplitReach` (a copy does not split); wither burns away the single worst harmful effect for
`WitherHealthPrice` health (nothing, free, without one); leech turns mana into health; skyfall strikes the nearest
hostile mob within `SkyfallReach` under an open sky; cloud and linger leave a `ZoneBody` around the caster that hurts
mobs and never a player; heavy, root, blind and encase are the `sinking`, `anchored`, `hidden` and `ice_shell` effects.

**Wards.** A self cast's lasting effects are ordinary status effects (`assets/data/effects/`) with a `ward` block
(`StatusEffectWard`: damage, knockback, jump, gravity, speed and notice factors, light, shocks-attacker, heal-still
seconds; see "Status effects" in `player-systems.md`), combined per body by `StatusEffectSet.Ward` and read where they
apply: `PlayerHealth.TakeDamage` (blows from mobs, falls, lava and cactus), `PlayerPhysics` (speed, jump, gravity,
knockback), `MobTargets.NoticeRadius`, the server's `MovementRules.AirRiseBudget` (a lighter jump may rise higher,
`MovementState.NoteJumpApexScale`), and `SelfWards` (`FormWorld.Wards`, once a frame on the authoritative side: the
still healing, a mob blow seen through `PlayerHealth.MobBlows` that discharges the static crackle and wakes the spirit).
No ward is better than armor or food: each is short (2.5 to 20 s), a stone skin slows, an ice shell holds, warming and
a blood trade cost health.

**How it looks.** The gesture (`NetPlayerAction.SelfCast`, `PlayerModel.Cast(onSelf: true)`, `CastMotion` with
`onSelf`; the DevStudio's SELF mode): the staff raised higher, then folded toward the chest with its tip turned back at the body. The wrap
(`SpellFxKind.Wrap`, emitted by `SelfDelivery` on the authoritative side for everyone, the caster's client included):
`SelfWraps` winds the heart's sprite strip up around the body from the feet over `WrapSeconds`, following it, its
and for the viewer's own body in first person only its low turns and, above the chest, the pieces that pass beside the
view under the eye (`SelfWraps.Piece` with the facing `SpellFeedback.Locate` gives; `SelfCastConfig.WrapAimClearCos`,
`WrapSideCos`, `WrapFirstPersonTop`), so a few cross the screen's lower corners and none covers the aim
(`SelfWrapsTests`). The ping (`SpellFxKind.Ping`): a spark ring
for everyone, and for its target alone `EchoPings` marks the ores and mobs within its reach (capped at
`PingScanCap`) for `PingSeconds`, drawn through stone by the depthless sprite pass (`SpellSpriteRenderer.Render(...,
throughWalls)`). Lasting effects show as the other effects do: the HUD icon row, the status particles and the body tint
(the local player's too while the shoulder view shows it, `PlayerPasses.DrawPlayer`, `AmbientEffects`; a boon's tint
is faint and a harm's wins, `StatusEffectSet.TintLook`), and a radiant
body lights the cells around it (`StatusEffectSet.LightLinear`, `AmbientEffects.LightCells`).

**Words.** Each heart has a `self` sentence in its aspect file; `SpellText.SelfDescription` builds the spell's "On
yourself:" line from it and the ring traits' `self` texts, shown on the circle screen (`CircleNotes`) and the spell's
page of the Codex Arcana.

**Tests:** `SelfHeartRulesTests` (each heart's rule; price, pace and discovery; refresh and charge; no effect on a body
no hit reaches; every heart has a self effect and a wrap), `SelfTraitRulesTests` (the traits with rules of their own,
and every heart, base and fused, alone, doubled and with each orb lesser and greater, cast on yourself with no crash and
nothing left behind) and `SelfCastServerTests` (a self cast intent lands on the server, the caster's client mirrors the
ward, a watcher sees the effect, the pose and the wrap; a charge on yourself timed by the server); films:
`visual-examples/self-casts-a.json`, `self-casts-b.json` and `self-cast-echo-cave.json` (see `dev-tools.md`).

**How to add a heart's self effect:** one `Self/Hearts/<Name>Heart.cs` implementing `ISelfHeart` with `Id` equal to the
form's key, a `self` sentence in the aspect file's heart, and a rule in `SelfHeartRulesTests`. **A trait's:** override
`ISpellTrait.OnSelf` in its class; a new lasting effect is a JSON file with a `ward` block and an icon (placeholder art
goes to `USER_TODO.md`).

## Multiplayer

The design is server-judges, client-predicts: the server owns `ArcanaStudy`, `CircleBinding` and orb fills; a client
calls `Judge`, `Check` or `TryBind` against its mirror only to predict. The study rides `player.json` on a server
(`ServerPlayer.Capture`/`Restore`) as in singleplayer; staff circles and orb fills ride the inventory snapshot, whose
wire form is unchanged while they are absent (they are omitted when null). The arcana works ride the station snapshot
(see "The arcana works").

**The Codex Arcana's wire** (protocol 155): a client sends `WorldIntent.Scan(eye, direction, target, complete)`
(`NetIntentKind.ScanStart`, `ScanComplete`) and `ScanCancel`; `BookScanReplay` judges them with `BookScanRules` on the
player's own eye and aim (a mob pick grown by `BookConfig.ServerMobSlack`, the hold forgiven
`ServerSlackSeconds`), so a scan out of reach, out of sight, let go too soon, without the book in hand or of a moment
that is not there changes nothing. The study goes to its owner only, as `NetMessage.ArcanaStudy`
(`ArcanaStudyCodec`) at join, after every completion (accepted or not, which corrects a wrong prediction) and
whenever its `Version` moved (`PlayerSessions.SendChangedStudies`); `NetMessage.ArcanaRename` carries a spell's new
name. The others see the gesture through the player list's action (`NetPlayerAction.BookScan` raises the book,
`BookLower` ends it, `BookPage` turns the page, `BookLearned` turns it with the flourish) and the held item id.
**The circles' wire** (protocol 160): `NetInventoryAction.BindCircle` (the slot and the circle's text) is judged by
`HeldCircles.TryBind` in `InventoryIntentRules`, the rule the client predicts with; a held form's look rides the player
list's `StaffLook` (`ChannelForm.Stream`, with the cone's `Spread` and the `Sprite`); the bodies in flight go to the
players near them as `NetMessage.SpellBodies` (`SpellBodiesCodec`); an impact is a `SpellFx` with a sprite byte; and
`NetMessage.SpellDiscovered` (the spell's key) goes to the caster alone, ahead of the study that holds it. See "The
circle screen" and "Casting a circle".
**Shapes and charging** (protocol 164): each body of `NetMessage.SpellBodies` ends with its `SpellBodyShape` byte; a
jet is `ChannelForm.Jet` in the `StaffLook`, which now ends with the `ChargeLook` (orb count, two colors, level); and
a client sends `WorldIntent.ChargeStart` and `ChargeRelease` (the slot). The server times the hold on its own clock
(`IntentReplay`, forgiven `NetworkConfig.NetCastSlackSeconds`), so a client cannot claim a charge it did not hold.
Protocol 167 adds the field forms' shapes and the `time_slowed` effect.
**Self casts** (protocol 169): `WorldIntent.Cast` and `ChargeStart` carry a self flag after the slot
(`WorldIntent.OnSelf`, the `Material` byte; `ChargeRelease` writes it too and the server reads the charge's own);
`IntentReplay` passes it to `World.CastFor` and notes `NetPlayerAction.SelfCast` for the pose; the wrap and the ping are
`SpellFx` kinds 6 and 7 (the reader's range grew with them); the status effect masks (`PlayerStatus`, the player list,
`NetEntity`, `ClientMirror`, `RemotePlayer`, `WireIds`) are four bytes now, for up to 32 effects. A client predicts only
the gesture and the sound; the effects, the bodies and the wrap come from its server.
