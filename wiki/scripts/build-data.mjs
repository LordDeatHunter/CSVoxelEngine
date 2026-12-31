// Reads OpenGLTest/assets and emits the wiki's data JSON, copied assets and reference pages.
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { parseJsonc } from './jsonc.mjs'
import { resolveModel } from './models.mjs'
import { buildRecipeIndex, recipeInputs, refKey } from './recipes.mjs'
import { lootRows } from './loot.mjs'
import { sizeOf, structureFrom } from './structures.mjs'
import { campfireModel } from './campfire.mjs'

const here = path.dirname(fileURLToPath(import.meta.url))
const wikiRoot = path.resolve(here, '..')
const assets = path.resolve(wikiRoot, '../OpenGLTest/assets')
const outAssets = path.join(wikiRoot, 'public/assets')
const outData = path.join(wikiRoot, 'public/data')

const readJson = (p) => parseJsonc(fs.readFileSync(p, 'utf8'), path.relative(assets, p))
const listJson = (dir) =>
  fs.existsSync(dir)
    ? fs.readdirSync(dir).filter((f) => f.endsWith('.json')).sort().map((f) => ({ id: f.slice(0, -5), file: path.join(dir, f) }))
    : []
// Blocks and items sit in subfolders that only sort them; the file name alone is the id
const listJsonUnder = (dir) =>
  fs.readdirSync(dir, { recursive: true }).filter((f) => f.endsWith('.json'))
    .map((f) => ({ id: path.basename(f, '.json'), file: path.join(dir, f) }))
    .sort((a, b) => (a.id < b.id ? -1 : 1))
const warnings = []
const warn = (m) => warnings.push(m)

const excluded = new Set(
  fs.readFileSync(path.join(wikiRoot, 'exclude.txt'), 'utf8').split(/\r?\n/).map((l) => l.trim()).filter((l) => l && !l.startsWith('#'))
)

// ---- content ----
const modelCache = new Map()
const loadModel = (p) => {
  const name = p.replace(/^block\//, '')
  if (!modelCache.has(name)) {
    const f = path.join(assets, 'models/block', name + '.json')
    if (!fs.existsSync(f)) throw new Error(`missing model ${p}`)
    modelCache.set(name, readJson(f))
  }
  return modelCache.get(name)
}

// An animated item's or block's spritesheet: the grid of frames, how it picks one and how fast a loop plays
const sheetOf = (sh) => sh ? {
  cols: sh.cols, rows: sh.rows, frames: sh.frames ?? sh.cols * sh.rows,
  mode: String(sh.mode ?? 'loop').toLowerCase(), fps: sh.fps ?? 8
} : null

// Whether the .NET exporter (npm run trees) wrote this sheet as the game shows it (the fluids', whose alpha is no opacity; the lava's file holds the
// colors its shader brightens): the page then plays that copy from public/data/sheets
const shownSheet = (sh) => !!sh && fs.existsSync(path.join(outData, 'sheets', sh.texture + '.png'))

const blocks = {}
const structures = {}
// A smeltery's carburizer (blocks/<id>.json kiln.carburize), drawn as a recipe of its station
const carburizers = []
for (const { id, file } of listJsonUnder(path.join(assets, 'data/blocks'))) {
  const d = readJson(file)
  let model = null
  try { model = d.model ? resolveModel(d.model, loadModel) : null } catch (e) { warn(`block ${id}: ${e.message}`) }
  blocks[id] = {
    id, name: d.name ?? id, renderer: d.renderer ?? 'model', hasItem: d.hasItem !== false && !d.fluid,
    hardness: d.hardness ?? 5, requiresTool: !!d.requiresTool, tools: d.tools ?? null, solid: d.solid !== false,
    description: d.description ?? null, lore: d.lore ?? null,
    fluid: !!d.fluid, emission: d.light?.emission ?? 0, facing: d.facing ?? null, loot: d.loot ?? id,
    // A loot chest's contents: one table, or one per tier (the tier written by its worldgen stamp)
    chestLoot: d.chest?.loot ? [d.chest.loot] : d.chest?.tiers ? [...new Set(d.chest.tiers)] : null,
    size: sizeOf(d.multiblock),
    upperHalf: d.upperHalf ? String(d.upperHalf).replace(/^block\//, '') : null,
    biomeTint: d.biomeTint ? Object.values(d.biomeTint.faces ?? {}).map((f) => f.tile ?? f.overlay).filter(Boolean) : null,
    sheet: sheetOf(d.spritesheet), sheetTexture: d.spritesheet?.texture ?? null, sheetShown: shownSheet(d.spritesheet),
    model
  }
  const st = structureFrom(id, d)
  if (st) structures[id] = st
  if (d.kiln?.carburize) carburizers.push({ station: id, ...d.kiln.carburize })
}

// A branch pile is a campfire when it is lit; its baked model is a plain log, so the viewer gets the sticks instead
const pile = blocks.branch_pile
if (pile) {
  const tiles = pile.model?.textures ?? {}
  pile.model = campfireModel(4, { side: tiles.side ?? 'oak_log_side', end: tiles.end ?? 'oak_log_top' })
  pile.name = 'Campfire'
}

// A block two cells tall (a waystone, a door) carries its upper half's model, so a viewer shows the whole block
for (const b of Object.values(blocks)) {
  if (!b.upperHalf) continue
  b.upperModel = blocks[b.upperHalf]?.model ?? null
  if (!b.upperModel) warn(`block ${b.id}: upper half '${b.upperHalf}' has no model`)
}

// A filled bucket's sprite, which the .NET exporter (npm run trees) wrote with its liquid: the file holds the empty one
const shownSprite = (id) => fs.existsSync(path.join(outData, 'sheets/items', id + '.png'))

// Items nobody can hold in survival: what mobs throw, the fuels only the world puts in its own lanterns, and creative tools
const NEVER_HELD = new Set(['cave_boulder', 'cursed_orb', 'death_scythe', 'everfuel', 'firebolt', 'fragile_everfuel',
  'frost_bolt', 'frost_boulder', 'night_vision_goggles', 'sky_boulder', 'venom_gob', 'volcanic_boulder'])
const items = {}

for (const { id, file } of listJsonUnder(path.join(assets, 'data/items'))) {
  if (NEVER_HELD.has(id)) continue
  const d = readJson(file)
  items[id] = {
    id, name: d.name ?? id, description: d.description ?? null, lore: d.lore ?? null, equip: d.equip ?? null,
    bow: d.bow ?? null, shotDamage: d.shotDamage ?? null, texture: shownSprite(id) ? id + '.png' : d.texture ? path.basename(d.texture) : null,
    entityDamage: d.entityDamage ?? null, blockDamage: d.blockDamage ?? null, tool: d.tool ?? null,
    fuelSeconds: d.fuel?.burnSeconds ?? null, attack: d.attack ?? null, staff: d.staff ?? null, use: d.use?.action ?? null,
    sheet: sheetOf(d.spritesheet), summons: d.use?.action === 'summon' ? d.use.entity ?? null : null,
    plants: d.use?.action === 'plant_tree' ? d.use.tree ?? null : null
  }
}
const hasBlock = (n) => n in blocks
const hasItem = (n) => n in items

// Every table flattened to its items, a nested table ({ "table": name }) folded in at its pick chance; a cycle yields
// nothing past its first lap
const lootFiles = Object.fromEntries(listJson(path.join(assets, 'data/loot')).map(({ id, file }) => [id, readJson(file)]))
const loot = {}
const flattening = new Set()
const flatten = (id) => {
  if (loot[id]) return loot[id]
  if (!lootFiles[id] || flattening.has(id)) return null
  flattening.add(id)
  loot[id] = lootRows(lootFiles[id].pools, (n) => refKey(n, hasBlock, hasItem), flatten)
  flattening.delete(id)
  return loot[id]
}
for (const id of Object.keys(lootFiles)) flatten(id)

// Bosses whose file has no "boss" flag: a dungeon keeps each of them, and its fight shows the health bar
const GREAT_BOSSES = new Set(['pharaoh', 'magma_elemental', 'old_bloom', 'antlered_one'])
const entities = {}
for (const { id, file } of listJson(path.join(assets, 'data/entities'))) {
  const d = readJson(file)
  const modelRel = d.model ?? `assets/models/entity/${id}.bbmodel`
  const models = (d.variants ?? [modelRel]).map((m) => path.basename(m))
  const clips = []
  const mf = path.join(assets, 'models/entity', models[0])
  if (fs.existsSync(mf)) for (const a of JSON.parse(fs.readFileSync(mf, 'utf8')).animations ?? []) clips.push(a.name)
  else warn(`entity ${id}: missing model ${models[0]}`)
  entities[id] = { id, name: d.name ?? id, hp: d.hp ?? null, loot: d.loot ?? null, boss: d.boss === true || GREAT_BOSSES.has(id), models, clips, def: d }
}

const trees = Object.fromEntries(listJson(path.join(assets, 'data/trees')).map(({ id, file }) => {
  const d = readJson(file)
  return [id, {
    id, wood: d.wood, leaves: d.leaves ?? null, biomes: d.worldgen?.biomes ?? [], maxPx: d.thickness?.maxPx ?? null,
    maturity: d.growth?.maturitySteps ?? null, vines: d.vines?.block ?? null,
    // The items that plant it (an acorn)
    plantedBy: Object.values(items).filter((i) => i.plants === id).map((i) => i.id)
  }]
}))

const arcanaDir = path.join(assets, 'data/arcana')
const readArcana = (dir) => listJson(path.join(arcanaDir, dir)).map(({ id, file }) => ({ id, ...readJson(file) }))
const aspects = readArcana('aspects')
const fusions = readArcana('fusions')
const traits = readJson(path.join(arcanaDir, 'traits.json'))
const moments = Object.values(readJson(path.join(arcanaDir, 'moments.json')))
const questPages = listJson(path.join(assets, 'data/quests/pages'))
  .map(({ id, file }) => ({ id, ...readJson(file) })).sort((a, b) => a.order - b.order)
const quests = Object.fromEntries(listJson(path.join(assets, 'data/quests')).map(({ id, file }) => [id, { id, ...readJson(file) }]))
const moltens = Object.fromEntries(listJson(path.join(assets, 'data/molten')).map(({ id, file }) => {
  const d = readJson(file)
  return [id, { id, name: d.name ?? id, color: d.color ?? [235, 130, 60], texture: d.texture ?? null }]
}))
const tags = Object.fromEntries(listJson(path.join(assets, 'data/tags')).map(({ id, file }) => [id, readJson(file).items ?? []]))
const effects = Object.fromEntries(listJson(path.join(assets, 'data/effects')).map(({ id, file }) => {
  const d = readJson(file)
  return [id, { id, name: d.name ?? id, durationSeconds: d.durationSeconds, tickSeconds: d.tickSeconds ?? null, damageShare: d.damageShare ?? null, moveFactor: d.moveFactor ?? 1, attackFactor: d.attackFactor ?? 1 }]
}))

// ---- recipes ----
const R = (r) => refKey(r, hasBlock, hasItem) ?? (warn(`unresolved ref '${r}'`), r)
const recipes = []
// What a recipe leaves besides its result (an anvil's slag, a sawmill's sawdust, a washer's flecks): extra outputs, so
// each byproduct's page lists the recipes that leave it.
const byproductsOf = (d) => [...(d.byproduct ? [d.byproduct] : []), ...(d.byproducts ?? [])]
  .map((b) => ({ ref: R(b.item), count: b.count ?? 1 }))
const rdir = path.join(assets, 'data/recipes')
for (const { id, file } of listJson(rdir)) {
  const d = readJson(file)
  const ingredients = recipeInputs(d, R)
  // `station` (the workbench) must stand within reach while crafting, `tool` is an item tag held in the inventory
  recipes.push({
    kind: 'craft', id, site: !!d.site, upgrade: d.upgrade ?? null, count: d.count ?? 1, station: d.station ? R(d.station) : null, tool: d.tool ?? null,
    outputs: [R(d.result)], inputs: ingredients.map((i) => i.ref), ingredients
  })
}
for (const { id, file } of listJson(path.join(rdir, 'cook'))) {
  const d = readJson(file)
  recipes.push({ kind: 'cook', id, count: d.count ?? 1, seconds: d.cookSeconds, outputs: [R(d.result)], inputs: recipeInputs(d, R).map((i) => i.ref) })
}
// The kiln's bake chamber: fired beside the hearth while the kiln burns
for (const { id, file } of listJson(path.join(rdir, 'bake'))) {
  const d = readJson(file)
  recipes.push({ kind: 'bake', id, count: d.count ?? 1, seconds: d.cookSeconds, outputs: [R(d.result)], inputs: recipeInputs(d, R).map((i) => i.ref) })
}
// The coke oven: whole charges char together, and each sweats out some creosote
for (const { id, file } of listJson(path.join(rdir, 'dry_burn'))) {
  const d = readJson(file)
  const ingredients = recipeInputs({ ingredients: [{ item: d.input, tag: d.tag, count: d.inputCount }] }, R)
  recipes.push({ kind: 'dry_burn', id, count: d.count ?? 1, seconds: d.seconds, ml: d.liquidMl ?? 0, outputs: [R(d.result)], inputs: ingredients.map((i) => i.ref), ingredients })
}
// The drying racks: a rack holds as many as its capacity bears of the weight, and each piece may take salt first
for (const { id, file } of listJson(path.join(rdir, 'dry'))) {
  const d = readJson(file)
  const ingredients = recipeInputs({ ingredients: [{ item: d.input, tag: d.tag, count: 1 }, ...(d.catalyst ? [d.catalyst] : [])] }, R)
  recipes.push({ kind: 'dry', id, count: 1, seconds: d.seconds, weight: d.weight, outputs: [R(d.result)], inputs: ingredients.map((i) => i.ref), ingredients })
}
// The barrel: all per unit of what soaks in it. The liquid is a world fluid or a molten material, made or used up by the ml
for (const { id, file } of listJson(path.join(rdir, 'barrel'))) {
  const d = readJson(file)
  const liquid = (name) => (moltens[name] ? 'fluid/' : 'block/') + name
  recipes.push({
    kind: 'barrel', id, count: d.count ?? 1, seconds: d.seconds, ml: d.liquidMl, resultMl: d.resultLiquid ? d.resultMl ?? d.liquidMl : null,
    outputs: [d.resultLiquid ? liquid(d.resultLiquid) : R(d.result)], inputs: [R(d.input), liquid(d.liquid)]
  })
}
// What a right-click on water wets (flour)
for (const { id, file } of listJson(path.join(rdir, 'quench'))) {
  const d = readJson(file)
  recipes.push({ kind: 'quench', id, count: d.count ?? 1, outputs: [R(d.result)], inputs: [R(d.input)] })
}
for (const c of carburizers) {
  recipes.push({ kind: 'carburize', id: c.station, count: 1, seconds: c.seconds, station: c.station, outputs: [R(c.result)], inputs: [R(c.input), R(c.carburizer)] })
}
for (const { id, file } of listJson(path.join(rdir, 'crush'))) {
  const d = readJson(file)
  const byproducts = byproductsOf(d)
  // A mix (black powder) takes several ingredients; `machineOnly` keeps a recipe off the quern
  const ingredients = recipeInputs(d, R)
  recipes.push({
    kind: 'crush', id, count: d.count ?? 1, byproducts, machineOnly: !!d.machineOnly,
    outputs: [R(d.result), ...byproducts.map((b) => b.ref)], inputs: ingredients.map((i) => i.ref), ingredients
  })
}
for (const { id, file } of listJson(path.join(rdir, 'melt'))) {
  const d = readJson(file)
  recipes.push({ kind: 'melt', id, ml: d.amountMl, outputs: ['fluid/' + d.fluid], inputs: [R(d.input)] })
}
for (const { id, file } of listJson(path.join(rdir, 'cast'))) {
  const d = readJson(file)
  recipes.push({ kind: 'cast', id, count: d.count ?? 1, ml: d.amountMl, seconds: d.coolSeconds, outputs: [R(d.result)], inputs: [R(d.mold), 'fluid/' + d.fluid] })
}
for (const { id, file } of listJson(path.join(rdir, 'alloy'))) {
  const d = readJson(file)
  recipes.push({ kind: 'alloy', id, parts: d.parts, outputs: ['fluid/' + d.result], inputs: d.parts.map((p) => 'fluid/' + p.fluid) })
}
// Work station recipes: the input stacked on the station (the anvil, the fleshing beam, the leather table, the potter's
// table), picked with its tool (an empty hand on the potter's table) and worked in `hits` blows.
for (const kind of ['forge', 'scrape', 'cut', 'shape']) {
  for (const { id, file } of listJson(path.join(rdir, kind))) {
    const d = readJson(file)
    const byproducts = byproductsOf(d)
    // What the anvil takes laid beside the stack (a lining, the frostburn in rimesteel)
    const extra = d.extra ? { ref: R(d.extra.item), count: d.extra.count ?? 1 } : null
    recipes.push({
      kind, id, count: d.count ?? 1, inputCount: d.inputCount ?? 1, hits: d.hits, extra, byproducts,
      outputs: [R(d.result), ...byproducts.map((b) => b.ref)], inputs: [R(d.input), ...(extra ? [extra.ref] : [])]
    })
  }
}
// What only the assembler makes (insulated wire)
for (const { id, file } of listJson(path.join(rdir, 'assemble'))) {
  const d = readJson(file)
  const ingredients = recipeInputs(d, R)
  recipes.push({ kind: 'assemble', id, count: d.count ?? 1, outputs: [R(d.result)], inputs: ingredients.map((i) => i.ref), ingredients })
}
// Powered machine recipes: the sawmill's logs, the ore washer's crushed ore, the spring coiler's wire and the cutter's
// plates, a unit at a time; and the spinning wheel's and the loom's, which a hand turns too
for (const [kind, folder] of [['saw', 'saw'], ['wash', 'wash'], ['coil', 'coil'], ['machinecut', 'cutter'], ['spin', 'spin'], ['weave', 'weave']]) {
  for (const { id, file } of listJson(path.join(rdir, folder))) {
    const d = readJson(file)
    const byproducts = byproductsOf(d)
    recipes.push({
      kind, id, count: d.count ?? 1, inputCount: d.inputCount ?? 1, byproducts,
      outputs: [R(d.result), ...byproducts.map((b) => b.ref)], inputs: [R(d.input)]
    })
  }
}
const tagMembers = Object.fromEntries(Object.entries(tags).map(([tag, members]) => [tag, members.map(R)]))
const recipeIndex = buildRecipeIndex(recipes, tagMembers)

// ---- output ----
// Only the generated top-level files: public/data/trees and public/data/sheets are written by the .NET exporter
// (npm run trees).
fs.mkdirSync(outData, { recursive: true })
for (const f of fs.readdirSync(outData)) if (f.endsWith('.json')) fs.rmSync(path.join(outData, f))
const writeData = (name, obj) => fs.writeFileSync(path.join(outData, name + '.json'), JSON.stringify(obj))
writeData('blocks', blocks)
writeData('structures', structures)
writeData('items', items)
writeData('entities', Object.fromEntries(Object.entries(entities).map(([id, { def, ...e }]) => [id, e])))
writeData('recipes', { recipes, ...recipeIndex })
writeData('loot', loot)
writeData('trees', trees)
writeData('effects', effects)
writeData('moltens', moltens)
writeData('tags', tags)

fs.rmSync(outAssets, { recursive: true, force: true })
const copyDir = (rel) => {
  const src = path.join(assets, rel)
  if (!fs.existsSync(src)) return
  fs.cpSync(src, path.join(outAssets, rel), {
    recursive: true,
    filter: (s) => !excluded.has(path.relative(assets, s).split(path.sep).join('/'))
  })
}
// The group folders of the tiles and sprites only sort them, and the site addresses each by its file name
const copyFlat = (rel) => {
  fs.mkdirSync(path.join(outAssets, rel), { recursive: true })
  for (const f of fs.readdirSync(path.join(assets, rel), { recursive: true }))
    if (f.endsWith('.png') && !excluded.has(`${rel}/${path.basename(f)}`))
      fs.copyFileSync(path.join(assets, rel, f), path.join(outAssets, rel, path.basename(f)))
}
copyFlat('textures/blocks')
// The tiles the game makes at load (the grass block's), which the .NET exporter wrote like the filled buckets below
if (fs.existsSync(path.join(outData, 'sheets/blocks')))
  fs.cpSync(path.join(outData, 'sheets/blocks'), path.join(outAssets, 'textures/blocks'), { recursive: true })
copyFlat('textures/items')
if (fs.existsSync(path.join(outData, 'sheets/items')))
  fs.cpSync(path.join(outData, 'sheets/items'), path.join(outAssets, 'textures/items'), { recursive: true })
copyDir('models/entity')
fs.copyFileSync(path.join(wikiRoot, '../CREDITS.md'), path.join(wikiRoot, 'credits.md'))

// ---- pages ----
const ESC = { '<': '&lt;', '>': '&gt;', '{': '&#123;', '}': '&#125;', '|': '\\|' }
const esc = (s) => String(s).replace(/[<>{}|]/g, (c) => ESC[c])
const label = (key) => {
  const [ns, id] = key.split('/')
  if (ns === 'block' && blocks[id]) return { text: blocks[id].name, link: blocks[id].hasItem ? `/game/blocks/${id}` : null }
  if (ns === 'item' && items[id]) return { text: items[id].name, link: `/game/items/${id}` }
  return { text: id ?? key, link: null }
}
const ref = (key) => {
  const l = label(key)
  return l.link ? `[${esc(l.text)}](${l.link})` : esc(l.text)
}
/** Recipe cards drawn by the RecipeCard component, which looks each recipe up by kind and id. */
const recipeCards = (list) => `<RecipeList recipes='${JSON.stringify(list.map((r) => ({ kind: r.kind, id: r.id })))}' />\n`
const recipeSection = (key) => {
  const made = recipeIndex.madeFrom[key] ?? []
  const used = recipeIndex.usedIn[key] ?? []
  let s = ''
  if (made.length) s += `\n## How to get it\n\n${recipeCards(made)}\n`
  if (used.length) s += `\n## Used in\n\n${recipeCards(used)}\n`
  if (Object.values(loot).some((es) => es.some((e) => e.item === key))) s += `\n## Dropped by\n\n<DropList item="${key}" />\n`
  return s
}
const writePage = (rel, body) => {
  const f = path.join(wikiRoot, rel)
  fs.mkdirSync(path.dirname(f), { recursive: true })
  fs.writeFileSync(f, body)
}
for (const d of ['blocks', 'items', 'mobs', 'trees', 'structures']) fs.rmSync(path.join(wikiRoot, 'game', d), { recursive: true, force: true })

// What breaking a block yields, unless it is only the block itself (no table is the same thing)
const blockDrops = (b) => {
  const rows = loot[b.loot] ?? []
  const onlySelf = rows.length === 1 && rows[0].item === 'block/' + b.id && rows[0].chance >= 1
  return rows.length && !onlySelf ? `
## Drops

<DropList table="${b.loot}" />
` : ''
}

// A loot chest's contents, rolled the first time it is opened or broken: its one table, or one per tier its worldgen
// stamp can give it (by the cave, tower floor or volcano depth it stands in)
const tableName = (t) => t.charAt(0).toUpperCase() + t.slice(1).replace(/_/g, ' ')
const chestContents = (b) => {
  if (!b.chestLoot) return ''
  if (b.chestLoot.length === 1)
    return `\n## Contents\n\nFound in the world, it fills the first time it is opened or broken:\n\n<DropList table="${b.chestLoot[0]}" />\n`
  return `\n## Contents\n\nFound in the world, it fills the first time it is opened or broken, from one of these tables, picked by where it stands:\n\n` +
    b.chestLoot.map((t) => `### ${tableName(t)}\n\n<DropList table="${t}" />\n`).join('\n')
}

const pct = (x) => `${Math.round(x * 100)}%`

// The game's own words on a block or item: what it is for, then what its book page says
const words = (x) => (x.description ? `${esc(x.description)}\n\n` : '') + (x.lore ? `${esc(x.lore)}\n\n` : '')

// Blocks only the world places that a player still meets and mines
const WORLD_BLOCKS = new Set(['old_bone'])
// Blocks with an item get a page, and so does an animated block (lava), which is never held but plays its frames
const shownBlocks = Object.values(blocks).filter((b) => b.hasItem || b.sheet || WORLD_BLOCKS.has(b.id))
for (const b of shownBlocks) {
  const tool = b.tools ? Object.entries(b.tools).map(([t, p]) => `${t} (tier ${p})`).join(', ') : null
  const note = b.renderer !== 'model'
    ? `\n::: info\nThis block's shape depends on its surroundings or state (${b.renderer}); the preview shows a representative form.\n:::\n`
    : ''
  const preview = b.sheet ? `<SheetTile block="${b.id}" />` : `<ModelViewer kind="block" id="${b.id}" />`
  writePage(`game/blocks/${b.id}.md`,
    `---\ntitle: ${JSON.stringify(b.name)}\n---\n\n# ${esc(b.name)}\n\n${words(b)}${preview}\n\n` +
    `| Property | Value |\n|---|---|\n| Hardness | ${b.hardness} |\n| Needs tool | ${b.requiresTool ? tool ?? 'yes' : 'no'} |\n| Light | ${b.emission || 'none'} |\n` +
    note + chestContents(b) + blockDrops(b) + recipeSection('block/' + b.id))
}
// The campfire has no item (it is built from branches), so it gets its own page beside the block pages
if (pile) writePage('game/blocks/branch_pile.md', `---
title: "Campfire"
---

# Campfire

<ModelViewer kind="block" id="branch_pile" />

Place up to four [branches](/game/items/branch) in one cell to build a campfire: each branch adds a stick to the pile.
A full pile of four is a firepit that a [firestarter](/game/items/firestarter) can light (each strike has a chance to catch).

## Burning

| Property | Value |
|---|---|
| Burn time | 30 s per branch |
| Light | yes, flickering |
| Cooking slots | 4 |
| Ash on burn-out | 4 |

Every 30 seconds the fire burns one branch and leaves ash; it stays lit until the last branch is gone, and you can feed it more branches while one is left. Anything that stands in the flames, you or a mob, catches fire.

## Cooking

Right-click a lit campfire with a raw item to cook it. Up to four items cook at once.

${recipeCards(recipes.filter((r) => r.kind === 'cook'))}`)
const animatedBlocks = shownBlocks.filter((b) => !b.hasItem && b.sheet).map((b) => `[${esc(b.name)}](/game/blocks/${b.id})`)
writePage('game/blocks/index.md', '# Blocks\n\n<ItemGrid kind="blocks" />\n' +
  (animatedBlocks.length ? `\nAlso animated, with no item to hold: ${animatedBlocks.join(', ')}.\n` : ''))

// What using an item in the world does, for the uses that grow trees
const treeName = (id) => id.charAt(0).toUpperCase() + id.slice(1).replace(/_/g, ' ')
const itemUse = (i) => {
  if (i.plants && trees[i.plants])
    return `\n## Use\n\nUse it on solid ground to plant a [${esc(treeName(i.plants))}](/game/trees/${i.plants}) sapling, which grows by itself to a young tree.\n`
  if (i.use === 'grow')
    return `\n## Use\n\nUse it on a tree's wood or leaves to feed it a few growth pulses: the tree grows on from the ones it has.\n`
  return ''
}

// What a worn piece does, in the words of the game's tooltips (UI/Hud/GearText)
const STATS = {
  armor: ['Armor', 'flat'], maxHealth: ['Max health', 'flat'], maxMana: ['Max mana', 'flat'], manaRegen: ['Mana regen'],
  moveSpeed: ['Move speed'], miningSpeed: ['Mining speed'], attackSpeed: ['Attack speed'], attackDamage: ['Damage'],
  undeadDamage: ['Damage against the undead'], healthRegen: ['Health a second', 'plain'], healing: ['Healing from bandages and food'],
  woundedDamage: ['Damage, the lower your health (up to)']
}
const ABILITIES = {
  air_jump: 'Double jump', no_fall_damage: 'No fall damage', extra_air: 'Longer breath', magnet: 'Pulls items in',
  bone_shrapnel: 'Bone shrapnel', clear_water_sight: 'Clear sight under water', wisp_friend: 'Fire wisps leave you be',
  ledge_climb: 'Climbs ledges', spring_jump: 'Higher jumps for no stamina', night_vision: 'Sees in the dark'
}
const SLOTS = { head: 'Head', chest: 'Chest', legs: 'Legs', feet: 'Feet', gloves: 'Hands', accessory: 'Accessory', grapple: 'Grappling hook', glider: 'Glider' }
const amount = (stat, v) => STATS[stat][1] === 'flat' ? `${v > 0 ? '+' : ''}${v}` : STATS[stat][1] === 'plain' ? `+${v}` : `${v > 0 ? '+' : ''}${Math.round(v * 100)}%`
const modifierText = (mods) => Object.entries(mods ?? {}).map(([stat, v]) => {
  if (!STATS[stat]) { warn(`gear stat '${stat}' has no text`); return stat }
  return `${STATS[stat][0]} ${amount(stat, v)}`
})
const sets = Object.fromEntries(listJson(path.join(assets, 'data/sets')).map(({ id, file }) => [id, readJson(file)]))
const passiveText = (p) => `${p.trigger === 'on_hit' ? 'On hit' : p.trigger === 'on_damaged' ? 'When hurt' : 'At low health'}: ` +
  `${effects[p.effect]?.name ?? p.effect}${(p.chance ?? 1) < 1 ? ` (${Math.round(p.chance * 100)}%)` : ''}`
const gearSection = (e) => {
  if (!e) return ''
  const does = [
    e.armor && `Armor ${e.armor}`, ...modifierText(e.modifiers),
    ...(e.abilities ?? []).map((a) => { if (!ABILITIES[a]) warn(`gear ability '${a}' has no text`); return ABILITIES[a] ?? a }),
    ...(e.passives ?? []).map(passiveText),
    e.immune && `Immune to ${e.immune.map((i) => effects[i]?.name ?? i).join(', ')}`,
    e.warmth && `Warmth ${Math.round(e.warmth * 100)}%`, e.cooling && `Cooling ${Math.round(e.cooling * 100)}%`
  ].filter(Boolean)
  const set = sets[e.set]
  const bonuses = set ? set.bonuses.map((b) => `| ${set.name} set, ${b.pieces} pieces | ${esc(modifierText(b.modifiers).join(', '))} |`) : []
  return `\n## Worn\n\n| Property | Value |\n|---|---|\n| Slot | ${SLOTS[e.slot] ?? e.slot} |\n` +
    (does.length ? `| Gives | ${esc(does.join(', '))} |\n` : '') + bonuses.join('\n') + (bonuses.length ? '\n' : '')
}
const bowRows = (i) => !i.bow ? [] : [
  `| Arrow damage | ${i.bow.damage} at a full draw |`,
  `| Shoots | ${[i.bow.ammo, ...(i.bow.alsoShoots ?? [])].map((a) => ref(R(a))).join(', ')} |`
]

for (const i of Object.values(items)) {
  const stats = [
    ...bowRows(i), i.shotDamage && `| Adds to a bow | ${i.shotDamage} damage |`,
    i.blockDamage != null && `| Block damage | ${i.blockDamage} |`,
    i.entityDamage != null && `| Mob damage | ${i.entityDamage} |`,
    i.tool && `| Mining tier | ${i.tool.power ?? 0.5} |`,
    i.fuelSeconds && `| Fuel | ${i.fuelSeconds}s |`,
    i.attack && `| Attack | ${i.attack} |`
  ].filter(Boolean)
  writePage(`game/items/${i.id}.md`,
    `---\ntitle: ${JSON.stringify(i.name)}\n---\n\n# ${esc(i.name)}\n\n${words(i)}<ModelViewer kind="item" id="${i.id}" />\n\n` +
    (stats.length ? `| Property | Value |\n|---|---|\n${stats.join('\n')}\n` : '') + gearSection(i.equip) + itemUse(i) + recipeSection('item/' + i.id))
}
writePage('game/items/index.md', '# Items\n\n<ItemGrid kind="items" />\n')

// What a mob's file tells a player: its text, temper, taming, riding and milking. Sleepers that are not wild animals (they lie
// in ambush or in a bunk) do not keep the night's hours, and neither does a dinosaur: it is always night under the jungle
const NOT_NIGHT_SLEEPERS = new Set(['goblin', 'goblin_chieftain', 'thornling'])
// Their notes help with a puzzle of the Lost Garden, so they start folded away
const HIDDEN_NOTES = new Set(['old_bloom', 'antlered_one', 'woken_statue'])
const rowsTable = (rows) => {
  const shown = rows.filter(Boolean)
  return shown.length ? `| Property | Value |\n|---|---|\n${shown.map(([k, v]) => `| ${k} | ${v} |`).join('\n')}\n` : ''
}
const effectNames = (ids) => ids.map((i) => esc(effects[i]?.name ?? i)).join(', ')
const temper = (d) => d.ambient ? 'Harmless: blows and arrows pass through it'
  : d.attitude === 'neutral' ? 'Neutral: does not attack until provoked' : 'Hostile'
const mobRows = (e) => {
  const d = e.def
  const nightSleeper = e.clips.includes('sleep') && !d.dinosaur && !NOT_NIGHT_SLEEPERS.has(e.id)
  const harder = Object.entries(d.toolDamage ?? {}).map(([tag, factor]) => `${esc(tag)} ×${factor}`)
  return [
    e.hp != null && !d.ambient && ['Health', e.hp],
    !e.boss && ['Temper', temper(d)],
    d.miniboss && ['Rank', '[Miniboss](/game/bosses#minibosses)'],
    nightSleeper && ['Sleeps', 'at night'],
    d.homeTier && ['Toughens', `only past [danger step](/game/progression#danger-by-region) ${d.homeTier}, which it is made for`],
    d.fireProof && ['Fire and lava', 'do nothing to it'],
    d.immune?.length && ['Immune to', effectNames(d.immune)],
    d.weakTo?.length && ['Weak to', effectNames(d.weakTo)],
    harder.length && ['Hit harder by', harder.join(', ')],
    d.arrowProof && ['Plain arrows', 'glance off']
  ]
}
const tagOrItems = (items) => [items].flat().flatMap((i) => String(i).startsWith('#') ? tags[i.slice(1)] ?? [] : [i])
const taming = (e) => {
  const t = e.def.tame
  if (!t) return ''
  const rows = [
    ['Food', tagOrItems(t.items).map((i) => ref(R(i))).join(', ')],
    ['Chance to tame', `${pct(t.chance)} a feeding`],
    t.onlyWornOut && ['Takes food', 'only when worn out'],
    t.companion && ['Once tame', 'cannot be hurt, and fetches what lies around'],
    t.eatsOffGround && ['Dropped food', 'it comes for it']
  ]
  return `\n## Taming\n\n${rowsTable(rows)}\nSee [Taming](/game/farming-and-fishing#taming).\n`
}
const riding = (e) => {
  const m = e.def.mount
  if (!m) return ''
  const flies = m.kind === 'flying'
  const st = m.stamina
  const rows = [
    ['Moves', flies ? 'in the air' : 'on the ground'],
    ['Seats', m.seats?.length ?? 1],
    ['Speed', m.walk ? `${m.walk} blocks a second, ${m.speed} at a run` : `${m.speed} blocks a second`],
    m.climb && ['Climbs', `${m.climb} blocks a second`],
    m.ceiling && ['Height', `up to ${m.ceiling} blocks over the ground${m.openSky ? ', no limit above the clouds' : ''}`],
    m.stepUp > 1.05 && ['Steps over', `${m.stepUp} blocks without a jump`],
    st && ['Stamina', flies ? `${st.max}: about ${Math.round(st.max / st.climb)} s of climbing` : `${st.max}: about ${Math.round(st.max / st.sprint)} s of running`],
    e.def.mireProof && ['Quicksand and deep mud', 'it does not sink'],
    m.chests && ['Chests', `one ${ref(R(m.chests.item))} loads it with a pair holding ${m.chests.slots} slots`]
  ]
  return `\n## Riding\n\n${rowsTable(rows)}\nIt needs a [saddle](/game/items/saddle). See [Riding](/game/farming-and-fishing#riding).\n`
}
const milking = (e) => {
  const m = e.def.milk
  return m ? `\n## Milking\n\nOnce tame it holds ${m.capacityMl / 1000} l of milk and fills again from empty in ${Math.round(m.refillSeconds / 60)} minutes. See [Milking and cheese](/game/farming-and-fishing#milking-and-cheese).\n` : ''
}
const notes = (e) => {
  if (!e.def.lore) return ''
  const text = esc(e.def.lore)
  return HIDDEN_NOTES.has(e.id) ? `\n::: details Notes from the Codex\n${text}\n:::\n` : `\n## Notes\n\n${text}\n`
}

for (const e of Object.values(entities)) {
  const drops = e.loot && loot[e.loot]?.length ? `<DropList table="${e.loot}" />` : null
  const summoners = Object.values(items).filter((i) => i.summons === e.id).map((i) => 'item/' + i.id)
  if (!e.def.description) warn(`entity ${e.id}: no description`)
  writePage(`game/mobs/${e.id}.md`,
    `---\ntitle: ${JSON.stringify(e.name)}\n---\n\n# ${esc(e.name)}\n\n` +
    (e.def.description ? `${esc(e.def.description)}\n\n` : '') +
    (e.boss ? `::: warning Boss\nWhere it waits, how it fights and what it drops: ${e.id === 'skeleton_king' ? '[Battle tower](/game/battle-tower#the-altar-and-the-skeleton-king)' : `[Bosses](/game/bosses#${e.id.replaceAll('_', '-')})`}.\n:::\n\n` : '') +
    `<ModelViewer kind="entity" id="${e.id}" />\n\n` +
    rowsTable(mobRows(e)) + notes(e) + taming(e) + riding(e) + milking(e) +
    (summoners.length ? `\n## Summoned with\n\n<SlotList targets='${JSON.stringify(summoners)}' />\n` : '') +
    (drops ? `\n## Drops\n\n${drops}\n` : ''))
}
writePage('game/mobs/index.md', '# Mobs\n\n<MobGrid />\n')

// ---- generated overview pages (game/reference/) ----
fs.rmSync(path.join(wikiRoot, 'game/reference'), { recursive: true, force: true })
const table = (head, rows) => `| ${head.join(' | ')} |\n|${head.map(() => '---').join('|')}|\n${rows.map((r) => `| ${r.join(' | ')} |`).join('\n')}\n`
const title = (s) => s.charAt(0).toUpperCase() + s.slice(1)

// How a structure is worked once built, for those whose use the recipe cards do not tell, as [heading, text]
const structureUse = {
  mud_brick_kiln: ['Melting and baking', `Right-click fuel into the mouth (it lies in a row at the back of the hearth), stand a crucible in front of it, charge
the crucible with anything that melts, and light the kiln with a firestarter. A lit kiln glows with a bed of embers on
its hearth and smokes from the flue on top of its dome. It keeps a crucible to one metal at a time (see the
[melting recipes](/game/reference/crafting#melting)).

Beside the hearth is a bake chamber: right-click a raw fire brick into it and it bakes while the kiln burns. It also bakes everything a
campfire does: food, raw molds, crucibles and casting basins. Collect them with an empty hand (see
[baking](/game/reference/crafting#baking)).`],
  alloy_furnace: ['The smeltery', `The alloy furnace is a smeltery: it needs no crucible, because it is its own vessel. Right-click coal into the
firemouth (it burns coal and charcoal only), light it with a firestarter, then right-click anything that melts straight into it, any
metal, as much as it holds. Whenever the molten metals inside make a full set of an alloy's parts it turns them into the
alloy on its own, the alloy with the most sets first; whatever does not make a set stays as it is (see the
[alloys](/game/reference/crafting#alloys)).

Right-click it with an empty hand to open the list of the metals it holds and pick the one to pour. Place a
[Faucet](/game/blocks/faucet) on one of its side walls, stand a cast mold or a casting basin right under the faucet and
right-click the faucet: it pours the picked metal into it until the mold is full or the metal runs out. The furnace's and
the faucet's look-at lines both show the picked metal.

It also makes steel once a [sealed retort](/game/items/sealed_retort) is fitted: right-click the retort into it, then
iron blooms and coke, and each bloom packed with a coke turns into a steel bloom
while the fire is in the bloomery's heat band. Keep it there with a [Bellows](/game/blocks/bellows) against one of the
two tuyeres (the cell beside the middle of either side wall, at the floor); a cold fire runs the work back, but never
loses a bloom. Collect the steel blooms with an empty hand, forge them on an [anvil](/game/blocks/anvil) into hot parts
and finish each by throwing it into water, which cools it.`],
  bloomery: ['Smelting', `Right-click crushed iron and coke (it burns nothing else) into it: the ore piles up in the open throat on top of the stack and the fuel beds
down on the hearth inside the tapping arch in front. Light it with a firestarter. The fire cools on its own; to keep it
hot, set a [Bellows](/game/blocks/bellows) against one of the two clay nozzles low on the side walls (the tuyeres) and
land on it (it gives under you, sinking to half a block, and swells back when you step off): every landing blows the fire, the more the farther you fell, and throws a burst of sparks out of the
throat; any walking mob works it too. The hearth and the throat glow brighter the hotter the fire, so a dull glow
means it is too cold. A fire too cold to smelt slowly loses the progress of the ore it is working (the colder, the
faster); there is no such thing as too hot. The top piece of the pile shrinks as it smelts, and the finished blooms
pile up at the front of the arch: collect them with an empty hand and forge them on an [anvil](/game/blocks/anvil):
stack them, pick a recipe with a smithing hammer, then hammer it out (see the
[anvil recipes](/game/reference/crafting#anvil)).`],
  small_pedestal: ['Fossils', `Shows the bones of a raptor, life-size. Break the [fossils](/game/places#fossils) in the rock with a pickaxe for its parts and
right-click each onto the pedestal, in any order. The first one settles which dinosaur it will be, and the brass plate says how many
are missing; while you hold one of its parts the missing ones show as a faint outline. Crouch and right-click takes every bone out.
Nothing can be built in the space over it, which must be empty when you build it. Break it and all the bones drop.`],
  medium_pedestal: ['Fossils', `Shows the bones of a pterodactyl or a triceratops, life-size. Break the [fossils](/game/places#fossils) in the rock with a pickaxe for its parts and
right-click each onto the pedestal, in any order. The first one settles which dinosaur it will be, and the brass plate says how many
are missing; while you hold one of its parts the missing ones show as a faint outline. Crouch and right-click takes every bone out.
Nothing can be built in the space over it, which must be empty when you build it. Break it and all the bones drop.`],
  large_pedestal: ['Fossils', `Shows the bones of a Tyrannosaurus Rex, life-size. Break the [fossils](/game/places#fossils) in the rock with a pickaxe for its parts and
right-click each onto the pedestal, in any order. The first one settles which dinosaur it will be, and the brass plate says how many
are missing; while you hold one of its parts the missing ones show as a faint outline. Crouch and right-click takes every bone out.
Nothing can be built in the space over it, which must be empty when you build it. Break it and all the bones drop.`],
  coke_oven: ['Dry burning', `Shut away from the air, coal chars into [coke](/game/items/coke) and wood into [charcoal](/game/items/charcoal), and
nothing else in the game makes coke. Right-click any fuel into the firebox (the bottom layer) and the batch into the
chamber (anywhere above it); crouch to put in all that fits. Light it with a firestarter. The oven takes a while to heat
through and then a few seconds a charge, so a full one is worth far more than its fire, and beats a covered pile of as
many logs. If the fuel runs out the batch waits. Take the coke or charcoal with an empty hand (see
[dry burning](/game/reference/crafting#dry-burning)).

What the batch sweats out runs down the pipe into the trough as creosote. Draw it with an empty
[iron](/game/items/iron_bucket) or [wooden bucket](/game/items/wooden_bucket), a whole bucket at a time, or pull it into
a [boiler](/game/structures/boiler) with a [fluid pipe](/game/blocks/fluid_pipe). A full trough never stops the oven: the
rest burns off. Item pipes load it (Load, Fuel) and empty it (Charred).`],
  stamp_mill: ['Crushing', `A stamp mill is a powered crusher that works every unit you put in it, a unit a second at full speed, for 8 power. A turning shaft's end against any of its
cells drives it (see the [machines guide](/game/machines)). Right-click ore into any cell, or pipe it in, and it crushes it
by the [crushing recipes](/game/reference/crafting#crushing); the results come out over the whole structure, or into the
chests and pipes against it.`],
  boiler: ['Raising steam', `The boiler is a kiln of its own: right-click fuel into it (or pipe it into its Fuel port) and light it with a
firestarter. Lit, with water against any of its cells or brought to one by a [fluid pipe](/game/blocks/fluid_pipe), it
steams a [Steam Engine](/game/blocks/steam_engine) set against it, the strongest power source (see the
[machines guide](/game/machines)). The water is never used up. Its fire also burns creosote, out of a tank that a bucket or a
fluid pipe pulling from a [coke oven](/game/structures/coke_oven) fills.`]
}

const sizeText = (st) => st.size.join('×')
const builtFrom = (st) => st.materials.map((m) => ref('block/' + m.block)).join(', ')
// A cube is a stack of one block; any other shape is read off the layers above
const howToBuild = (st) => st.cube
  ? `Stack ${st.materials[0].required} ${builtFrom(st)} into a ${sizeText(st)} cube`
  : `Build it as the layers above show, from ${st.materials.map((m) => `${m.required} ${ref('block/' + m.block)}`).join(', ')},`

for (const st of Object.values(structures)) {
  // A fuel tag note names the items it holds
  const noteValue = (v) => String(v).startsWith('tag:') ? (tags[v.slice(4)] ?? []).map((i) => ref(R(i))).join(', ') + ' only' : v
  const rows = [['Size', sizeText(st)], ...st.notes.map(([k, v]) => [k, noteValue(v)])]
  const use = structureUse[st.id]
  writePage(`game/structures/${st.id}.md`,
    `---
title: ${JSON.stringify(st.name)}
---

# ${esc(st.name)}

<StructureViewer id="${st.id}" />

` +
    `## Properties

${table(['Property', 'Value'], rows)}
## How to build

` +
    `${howToBuild(st)} and ${st.fitting
      ? `right-click a front face with the ${ref(R(st.fitting))}. Breaking the structure gives it back`
      : 'right-click a front face with a bare hand'}. The front ends up facing you.
` + (use ? `\n## ${use[0]}\n\n${use[1]}\n` : ''))
}
writePage('game/structures/index.md', `# Structures

Multiblocks are built from ordinary blocks and converted in place.

` +
  table(['Structure', 'Size', 'Built from'], Object.values(structures).map((st) => [`[${esc(st.name)}](/game/structures/${st.id})`, sizeText(st), builtFrom(st)])))


const plantedFrom = (t) => t.plantedBy.map((i) => ref('item/' + i)).join(', ')
// Where a species grows: its biomes
const growsIn = (t) => t.biomes.length ? t.biomes.map(title).join(', ') : 'special placement'
writePage('game/reference/trees.md',
  `# Trees\n\nTrees are grown, not placed from templates: each species is a data file describing how its trunk and branches grow, and every tree in the world is the deterministic result for its position and the world seed.\n\n` +
  table(['Species', 'Wood', 'Leaves', 'Grows in', 'Max trunk (px)', 'Steps to mature'],
    Object.values(trees).map((t) => [`[${title(t.id.replace(/_/g, ' '))}](/game/trees/${t.id})`, ref('block/' + String(t.wood).replace(/^block\//, '')),
      t.leaves ? ref('block/' + String(t.leaves).replace(/^block\//, '')) : '—',
      growsIn(t), t.maxPx ?? '—', t.maturity ? `${t.maturity[0]}–${t.maturity[1]}` : '—'])) +
  `\nOpen a species to watch a sample tree grow. Species with no biome are never planted by ordinary worldgen: the baobab can only be grown, the palm appears at oases and the hell and sky trees come from their realms' biomes.\n`)

const blockRef = (b) => ref('block/' + String(b).replace(/^block\//, ''))
for (const t of Object.values(trees)) {
  const name = title(t.id.replace(/_/g, ' '))
  writePage(`game/trees/${t.id}.md`,
    `---\ntitle: ${JSON.stringify(name)}\n---\n\n# ${esc(name)}\n\n<TreeViewer id="${t.id}" />\n\n` +
    table(['Property', 'Value'], [
      ['Wood', blockRef(t.wood)],
      ['Leaves', t.leaves ? blockRef(t.leaves) : 'none'],
      ['Grows in', growsIn(t)],
      ...(t.plantedBy.length && t.biomes.length ? [['Planted from', plantedFrom(t)]] : []),
      ['Largest trunk', t.maxPx ? `${t.maxPx} px across` : '—'],
      ['Steps to mature', t.maturity ? `${t.maturity[0]}–${t.maturity[1]} (depends on the tree)` : '—']
    ]) +
    `\n::: info\nThe sample is the tree the real growth engine produces for one fixed seed, standing on flat ground, and the slider replays its growth step by step. Wide-trunk bevels are drawn as plain cubes here, and every tree in the world is a little different.\n:::\n`)
}
const aspectName = Object.fromEntries([...aspects, ...fusions].map((a) => [a.id, a.name]))
const ringText = (ring) => Object.entries(ring ?? {}).map(([t, n]) => esc(traits[t]?.name ?? t) + (n > 1 ? ` ×${n}` : '')).join(', ')
const staffRows = Object.values(items).filter((i) => i.staff?.arcana).map((i) => {
  const a = i.staff.arcana
  return [ref('item/' + i.id), a.spells, a.ring, a.groups.map(title).join(', '), a.tier > 1 ? 'yes' : 'no', a.favorite ? aspectName[a.favorite] : '—']
})
const effectRows = Object.values(effects).map((e) => [
  esc(e.name), `${e.durationSeconds}s`, e.damageShare ? `${pct(e.damageShare)} of max health every ${e.tickSeconds}s` : '—', pct(e.moveFactor), pct(e.attackFactor)])
writePage('game/reference/magic.md',
  `# Arcana reference

Every aspect, fusion and staff, read from the game's data. [Arcana](/game/arcana) explains how to learn aspects, fill orbs and bind a spell.

## Aspects

An orb in the **heart** of the circle gives the spell its form; the same orb in the **ring** adds its trait to whatever the heart does. "Finds" is how many different things you must scan before the aspect is learned.

${table(['Aspect', 'Group', 'Opposite', 'Finds', 'In the heart', 'In the ring', 'Greater orb'], aspects.map((a) => [
    esc(a.name), title(a.group), a.opposite ? aspectName[a.opposite] : '—', a.studies, esc(a.heart.text), ringText(a.ring), esc(a.greater?.text ?? '—')]))}
### Cast on yourself

${table(['Aspect', 'What its spell does to you'], aspects.map((a) => [esc(a.name), esc(a.heart.self)]))}
## Fusions

Two aspects side by side in the ring, or stirred together in the alembic, become one.

${table(['Fusion', 'Made of', 'In the ring', 'Greater orb'], fusions.map((f) => [
    esc(f.name), f.parents.map((p) => aspectName[p]).join(' + '), ringText(f.ring), esc(f.greater?.text ?? '—')]))}
## Traits

${table(['Trait', 'Effect'], Object.values(traits).map((t) => [esc(t.name), esc(t.description)]))}
## Moments

Some events and places can be scanned too:

${table(['Moment', 'When'], moments.map((m) => [esc(m.name), esc(m.description)]))}
## Staffs

${table(['Staff', 'Spells', 'Ring orbs', 'Aspect groups', 'Greater orbs', 'Favorite aspect'], staffRows)}
## Status effects

${table(['Effect', 'Duration', 'Damage', 'Move speed', 'Attack speed'], effectRows)}`)

const questNeed = (r) => {
  const target = r.label ?? (r.entity ? entities[r.entity]?.name ?? title(r.entity) : null)
  const of = (key) => key ? ref(refKey(key, hasBlock, hasItem) ?? key) : esc(target ?? '')
  const many = r.count > 1 ? `${r.count} × ` : ''
  const needs = {
    obtain: () => `Get ${many}${r.tag ? esc(target) : of(r.item)}`,
    craft: () => `Craft ${many}${of(r.item)}`,
    build: () => `Build ${r.block && structures[r.block] ? `[${esc(structures[r.block].name)}](/game/structures/${r.block})` : of(r.block)}`,
    place: () => `Place ${many}${of(r.block)}`,
    break: () => `Break ${many}${r.tag ? esc(target) : of(r.block)}`,
    quench: () => `Quench ${many}${of(r.item)} in water`,
    kill: () => `Defeat ${many}[${esc(target)}](/game/mobs/${r.entity})`,
    bind: () => 'Bind a spell', discover: () => 'Cast a new spell', learn: () => 'Learn an aspect',
    selfcast: () => 'Cast a spell on yourself',
    tame: () => r.entity ? `Tame ${many}[${esc(target)}](/game/mobs/${r.entity})` : `Tame ${many || 'any '}animal`,
    ride: () => r.entity ? `Ride ${many}[${esc(target)}](/game/mobs/${r.entity})` : `Ride ${many || 'any '}mount`,
    waystone: () => r.count > 1 ? `Discover ${r.count} waystones` : 'Discover a waystone'
  }
  if (!needs[r.type]) warn(`quest requirement '${r.type}' has no text`)
  return needs[r.type]?.() ?? r.type
}
// The book keeps an unreadable quest's requirements to itself until it is done, and so does this list
const questNeeds = (q) => q.readable === false ? 'a secret until it is done' : (q.requirements ?? []).map(questNeed).join(q.anyOf ? ' or ' : '; ')
const questRow = (q) => [
  `**${esc(q.title)}**`, q.description ? esc(q.description) : '—', questNeeds(q) || '—',
  (q.parents ?? []).map((p) => esc(quests[p]?.title ?? p)).join(', ') || '—']
// Left to right, as the book draws the page
const questsOf = (page) => Object.values(quests).filter((q) => q.page === page)
  .sort((a, b) => a.pos[0] - b.pos[0] || a.pos[1] - b.pos[1])
writePage('game/reference/quests.md',
  `# Quests

Every quest of the quest book ([P]), read from the game's data. See [Map and quest book](/game/map-and-quests) for how the book works.

` + questPages.map((p) => `## ${esc(p.name)}\n\n${table(['Quest', 'What to do', 'Done when', 'After'], questsOf(p.id).map(questRow))}`).join('\n'))

const byKind = (k) => recipes.filter((r) => r.kind === k)
const kindText = {
  craft: ['Crafting', 'Shapeless recipes made in the inventory. One that says **saw**, **wirecutter** or **King\'s Jaw on the bench** needs a workbench with that laid on it. A recipe marked **Building site** is put up in the world instead, part by part (see [building sites](/game/crafting#building-sites)). A recipe marked **Workbench** is made only while you stand at a [workbench](/game/blocks/workbench) (metal tools, shields, bows, metal chests and the machines); one that names a tool needs that tool in your inventory. The [sawmill](/game/blocks/sawmill) works every recipe that needs a saw by itself.'],
  cook: ['Campfire cooking', 'Right-click a lit [campfire](/game/blocks/branch_pile) with the item. A lit [kiln](/game/structures/mud_brick_kiln) bakes all of these too, and faster.'],
  crush: ['Crushing', 'Crushing in a [quern](/game/blocks/quern), turned by hand or by the end of a spinning block (a shaft, a wheel, a crank) against it. A powered [stamp mill](/game/structures/stamp_mill) works the same recipes on its own, and is the only one that mixes black powder.'],
  saw: ['Sawmill', 'A powered [sawmill](/game/blocks/sawmill) cuts logs into planks and sawdust, a unit at a time. Pick any other woodworking recipe for it with the [wrench](/game/items/wrench); see the [machines guide](/game/machines).'],
  wash: ['Ore washing', 'A powered [ore washer](/game/blocks/ore_washer) with water against it rinses crushed ore into washed ore, which melts into more metal, and sifts out flecks of the trace metal the ore carries.'],
  coil: ['Spring coiling', 'A powered [spring coiler](/game/blocks/spring_coiler) winds wire into springs of the same metal. Nothing else makes a spring.'],
  assemble: ['Assembling', 'Only a powered [assembler](/game/blocks/assembler) makes these, from the chests around it. Pick the recipe with the [wrench](/game/items/wrench).'],
  machinecut: ['Cutter', 'A powered [cutter](/game/blocks/cutter) gets twice as much wire out of a plate as a [wirecutter](/game/items/wirecutter) in your hand, and wastes less glass, papyrus and cloth. It also cuts every stone slab, stair and panel a workbench with a saw would.'],
  spin: ['Spinning', 'On a [spinning wheel](/game/blocks/spinning_wheel), by hand or by the end of a spinning block against it.'],
  weave: ['Weaving', 'On a [loom](/game/blocks/loom), by hand or by the end of a spinning block against it.'],
  bake: ['Baking', 'Load the item into the bake chamber of a lit [kiln](/game/structures/mud_brick_kiln) and it bakes while the fire burns. The chamber also bakes everything a [campfire](#campfire-cooking) does.'],
  dry_burn: ['Dry burning', 'Only in a [coke oven](/game/structures/coke_oven): load up to sixteen charges of one kind over a fire and they char together. A batch takes 40 seconds and then the time below for each charge.'],
  dry: ['Drying', 'Hang one kind of thing on a [branch drying rack](/game/blocks/branch_drying_rack), which bears a weight of 3, or a [windcedar one](/game/blocks/windcedar_drying_rack), which bears 6, and rub the salt into each piece. It dries under the open sky while no rain falls on it.'],
  barrel: ['Barrel', 'Fill a [barrel](/game/blocks/barrel) with the liquid and right-click the item into it. Everything in it soaks in one go, as long as there is liquid for all of it; crouch and right-click with an empty hand to take the result out (see [leatherworking](/game/leatherworking)).'],
  melt: ['Melting', 'Put the item in a crucible inside a lit kiln, or straight into a lit [alloy furnace](/game/structures/alloy_furnace).'],
  cast: ['Casting', 'Pour molten metal from a crucible, or from the alloy furnace through a [faucet](/game/blocks/faucet), into a fired mold.'],
  alloy: ['Alloys', 'Only made in the [alloy furnace](/game/structures/alloy_furnace), on its own: whenever its molten metals make a full set of the parts, they become the same total amount of the result. A metal can be part of several alloys; the one with the most full sets goes first.'],
  carburize: ['Carburizing', 'Iron blooms packed with coke in a lit [alloy furnace](/game/structures/alloy_furnace), kept in the heat band with a bellows at a tuyere, become steel blooms.'],
  forge: ['Anvil', 'Stack the metal on an [anvil](/game/blocks/anvil), pick the recipe with a smithing hammer (right-click), then hammer it out (left-click) in the given number of hits. Iron is forged straight from blooms, each leaving a slag; steel parts come off the anvil hot.'],
  quench: ['Wetting', 'Right-click water with it in hand.'],
  scrape: ['Fleshing beam', 'Stack hides on a [fleshing beam](/game/blocks/fleshing_beam) and work them with a knife; each scraped hide comes off as it is done (see [leatherworking](/game/leatherworking)).'],
  cut: ['Leather table', 'Stack leather on a [leather table](/game/blocks/leather_table), pick a pattern with a knife and cut it out (see [leatherworking](/game/leatherworking)).'],
  shape: ["Potter's table", "Load a [potter's table](/game/blocks/potters_table) with mudballs, pick the piece with an empty hand (right-click), then hold the left button to shape it in the given number of hits. A raw piece right-clicked back onto the table returns its mudballs."]
}
writePage('game/reference/crafting.md',
  `# Recipes\n\n` + Object.keys(kindText).map((k) => {
    const rs = byKind(k)
    if (!rs.length) return ''
    return `## ${kindText[k][0]}\n\n${kindText[k][1]}\n\n${recipeCards(rs)}`
  }).join('\n'))

for (const w of warnings) console.warn('warn:', w)
console.log(`wiki data: ${shownBlocks.length} blocks, ${Object.keys(items).length} items, ${Object.keys(entities).length} entities, ${recipes.length} recipes, ${warnings.length} warnings`)
