# MAGIC: the spell builder

> Guide: plans/README.md

## Status

Tracks the magic system of Arc A (`TODO.md` `P-14`, which points here). The mana pool, staffs, the Codex Arcana, spell
circles with their forms and traits, orbs and the arcana works have shipped; how they work is in `docs/agents/arcana.md`
(mana in `player-systems.md`, status effects and the older rune cast path in `spells-and-effects.md`). The rune system is
superseded and still to be removed (`MG-18`). The magic numbers (mana, costs, cooldowns) are first guesses, not
play-tested. Last updated 2026-12-31.

## In progress

Nothing.

## Open

### Later

- [ ] **`MG-18` Remove the rune system** — P2, M. No UI binds rune spells anymore. Remove the parts data
  (`assets/data/spell/`), `SpellDesign`, the rune cast path and `BindStaffSlot`, keeping what circles share (pacing, mana,
  beams, `SpellFx`); decide what an old save's bound rune spell becomes. **Hook:** `docs/agents/spells-and-effects.md`
  "The spell table".
- [ ] **`MG-11` Utility spells that edit blocks** — P2, L.
  Mining, bridging and building spells; combat spells never edit blocks. Needs a reach and hardness
  rule, protected blocks and the full edit-path hook set. **Hook:** `BlockEditor`, `BlockPlacer`.
- [ ] **`MG-13` Remaining circle forms** — P3, M. No spell circle delivers by touch or leaves a trap rune, and none fires a
  payload on a timer or on death. Add them as forms or traits if still wanted. **Hook:** `Magic/Arcana/Casting/Forms`,
  `Casting/Traits`.
- [ ] **`MG-14` Gear that bypasses side effects** — P3, M. Armor or trinkets that cut what a spell circle costs its
  own caster (health paid by blood spells, the chain shock while wading, the maw's bite, a heavy singularity's pull).
  Pairs with armor and `P-18`.
- [ ] **`MG-15` Spell selection UX** — P3, M. Slots are cycled with Left Ctrl + wheel; choose whether a radial wheel
  (`U-13`) or a separate spell hotbar should replace it.

## Reference

- **Shared road** (was "Dual identity", changed 2026-12-23). Magic belongs to the adventure arc, which now
  shares one road with automation: either may gate the other (plans/TODO.md, "The shared-road contract"). A
  crossover (`P-47` shared reagent, `P-49` mana as power, `P-48` automated enchanting) may be required and needs
  no manual fallback.
- **Decided.** Mana pool with slow regen, grown by learned aspects, restored by items. Spells are built at a spell circle
  and bound to a staff slot; casting is one click, not a combo queue. The staff's tier limits what it holds. Orbs are spent
  when a spell is bound, never per cast. Creative knows everything.
- **Not wanted for now.** Element-vs-element rules, a live Magicka-style combo queue.
- **Open questions.** Which blocks a utility spell may touch (`MG-11`); what the `P-47` shared reagent is.
