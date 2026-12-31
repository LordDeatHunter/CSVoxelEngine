<script setup lang="ts">
// One recipe drawn like a game wiki: input slots, an arrow through the station, and the output slot.
import { computed, onMounted, ref } from 'vue'
import GameIcon from './GameIcon.vue'
import RecipeSlot from './RecipeSlot.vue'
import { loadData } from './icons.ts'

const props = defineProps<{ kind: string; id: string }>()

interface Slot { target: string; count?: number; ml?: number }

const recipe = ref<any>(null)

const STATIONS: Record<string, { label: string; block?: string }> = {
  craft: { label: 'Crafting' },
  cook: { label: 'Campfire', block: 'branch_pile' },
  crush: { label: 'Quern or stamp mill', block: 'quern' },
  saw: { label: 'Sawmill', block: 'sawmill' },
  wash: { label: 'Ore washer', block: 'ore_washer' },
  coil: { label: 'Spring coiler', block: 'spring_coiler' },
  machinecut: { label: 'Cutter', block: 'cutter' },
  spin: { label: 'Spinning wheel', block: 'spinning_wheel' },
  weave: { label: 'Loom', block: 'loom' },
  assemble: { label: 'Assembler', block: 'assembler' },
  bake: { label: 'Bake chamber', block: 'mud_brick_kiln' },
  dry_burn: { label: 'Coke oven', block: 'coke_oven' },
  dry: { label: 'Drying rack', block: 'branch_drying_rack' },
  barrel: { label: 'Barrel', block: 'barrel' },
  melt: { label: 'Kiln', block: 'mud_brick_kiln' },
  cast: { label: 'Casting', block: 'casting_basin' },
  alloy: { label: 'Alloy furnace', block: 'alloy_furnace' },
  forge: { label: 'Anvil', block: 'anvil' },
  carburize: { label: 'Alloy furnace', block: 'alloy_furnace' },
  quench: { label: 'Water', block: 'water' },
  scrape: { label: 'Fleshing beam', block: 'fleshing_beam' },
  cut: { label: 'Leather table', block: 'leather_table' },
  shape: { label: "Potter's table", block: 'potters_table' }
}
// What must lie on the workbench for a recipe that names it
const UPGRADES: Record<string, string> = { saw: 'saw', wirecutter: 'wirecutter', jaw: "King's Jaw" }
// A craft recipe that needs the workbench draws it as its station, and a crush recipe the quern can't work the stamp mill
const station = computed(() => {
  const r = recipe.value
  if (props.kind === 'craft' && r?.site) return { label: 'Building site' }
  if (props.kind === 'craft' && r?.station) return { label: 'Workbench', block: r.station.replace(/^block\//, '') }
  if (props.kind === 'crush' && r?.machineOnly) return { label: 'Stamp mill', block: 'stamp_mill' }
  return STATIONS[props.kind] ?? { label: props.kind }
})

const inputs = computed<Slot[]>(() => {
  const r = recipe.value
  if (!r) return []
  switch (props.kind) {
    case 'craft': case 'assemble': case 'crush': case 'dry_burn': case 'dry': return r.ingredients.map((i: any) => ({ target: i.ref, count: i.count }))
    case 'cast': case 'barrel': return [{ target: r.inputs[0] }, { target: r.inputs[1], ml: r.ml }]
    case 'alloy': return r.parts.map((p: any) => ({ target: `fluid/${p.fluid}`, ml: p.ml }))
    case 'forge': return [{ target: r.inputs[0], count: r.inputCount }, ...(r.extra ? [{ target: r.extra.ref, count: r.extra.count }] : [])]
    case 'scrape': case 'cut': case 'shape': case 'saw': case 'wash': case 'coil': case 'machinecut': case 'spin': case 'weave': return [{ target: r.inputs[0], count: r.inputCount }]
    case 'carburize': return r.inputs.map((t: string) => ({ target: t, count: 1 }))
    default: return [{ target: r.inputs[0] }]
  }
})

const output = computed<Slot | null>(() => {
  const r = recipe.value
  if (!r) return null
  if (props.kind === 'melt') return { target: r.outputs[0], ml: r.ml }
  if (props.kind === 'barrel' && r.resultMl) return { target: r.outputs[0], ml: r.resultMl }
  if (props.kind === 'alloy') return { target: r.outputs[0], ml: r.parts.reduce((a: number, p: any) => a + p.ml, 0) }
  return { target: r.outputs[0], count: r.count }
})

const detail = computed(() => {
  const r = recipe.value
  if (!r) return ''
  if (props.kind === 'cook' || props.kind === 'bake' || props.kind === 'barrel') return `${r.seconds} s`
  if (props.kind === 'dry_burn') return r.ml ? `${r.seconds} s, ${r.ml} ml creosote` : `${r.seconds} s`
  if (props.kind === 'dry') return `${r.seconds} s, weight ${r.weight}`
  if (props.kind === 'carburize') return `${r.seconds} s in the heat band`
  if (props.kind === 'cast') return `${r.seconds} s cooling`
  if (props.kind === 'alloy') return 'full set'
  if (r.hits) return `${r.hits} hits`
  if (r.upgrade) return `${UPGRADES[r.upgrade] ?? r.upgrade} on the bench`
  if (r.tool) return `with any ${r.tool}`
  const worn = r.ingredients?.find((i: any) => i.wear)
  if (worn) return `wears the ${worn.ref.replace(/^\w+\//, '').replace(/_/g, ' ')}, not used up`
  return ''
})

// What the work leaves besides the result (an anvil's slag, a sawmill's sawdust), drawn beside the output
const byproducts = computed<Slot[]>(() => (recipe.value?.byproducts ?? []).map((b: any) => ({ target: b.ref, count: b.count })))

onMounted(async () => {
  const data = await loadData('recipes')
  recipe.value = data.recipes.find((r: any) => r.kind === props.kind && r.id === props.id) ?? null
})
</script>

<template>
  <div v-if="recipe && output" class="rc" :data-kind="kind">
    <div class="rc-head">
      <span class="rc-kind">{{ station.label }}</span>
      <span v-if="detail" class="rc-detail">{{ detail }}</span>
    </div>
    <div class="rc-body">
      <div class="rc-in">
        <template v-for="(s, i) in inputs" :key="i">
          <span v-if="i" class="rc-plus">+</span>
          <RecipeSlot :target="s.target" :count="s.count" :ml="s.ml" />
        </template>
      </div>
      <div class="rc-arrow" :title="station.label">
        <GameIcon v-if="station.block" :target="`block/${station.block}`" :size="30" />
        <svg v-else viewBox="0 0 24 24" class="rc-grid" aria-hidden="true">
          <g fill="none" stroke="currentColor" stroke-width="1.6"><rect x="3" y="3" width="18" height="18" rx="1.5" /><path d="M9 3v18M15 3v18M3 9h18M3 15h18" /></g>
        </svg>
        <svg viewBox="0 0 48 14" class="rc-shaft" aria-hidden="true">
          <path d="M1 7h38M32 1l9 6-9 6" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round" />
        </svg>
      </div>
      <RecipeSlot :target="output.target" :count="output.count" :ml="output.ml" big class="rc-out" />
      <template v-for="(b, i) in byproducts" :key="'b' + i">
        <span class="rc-plus">+</span>
        <RecipeSlot :target="b.target" :count="b.count" />
      </template>
    </div>
  </div>
</template>

<style scoped>
.rc {
  --accent: #b9894b; margin: 10px 0; max-width: 560px; border-radius: 8px; overflow: hidden;
  background: var(--vp-c-bg-soft); border: 1px solid var(--vp-c-divider); border-left: 4px solid var(--accent);
}
.rc[data-kind='cook'] { --accent: #e0742e; }
.rc[data-kind='crush'] { --accent: #8d949e; }
.rc[data-kind='melt'] { --accent: #e0483a; }
.rc[data-kind='cast'] { --accent: #4f8fe0; }
.rc[data-kind='alloy'] { --accent: #a65fd6; }
.rc[data-kind='forge'] { --accent: #7a8ea3; }
.rc[data-kind='bake'] { --accent: #c9633a; }
.rc[data-kind='dry_burn'] { --accent: #7a6a34; }
.rc[data-kind='dry'] { --accent: #c9a25a; }
.rc[data-kind='barrel'] { --accent: #a05824; }
.rc[data-kind='carburize'] { --accent: #5d6b7a; }
.rc[data-kind='quench'] { --accent: #3fa7c9; }
.rc[data-kind='saw'] { --accent: #a8743a; }
.rc[data-kind='wash'] { --accent: #4aa3a0; }
.rc[data-kind='coil'] { --accent: #c07a3e; }
.rc[data-kind='machinecut'] { --accent: #6f8796; }
.rc[data-kind='spin'] { --accent: #c2ab84; }
.rc[data-kind='weave'] { --accent: #a48a66; }
.rc[data-kind='assemble'] { --accent: #5f8a6a; }
.rc[data-kind='scrape'], .rc[data-kind='cut'] { --accent: #9a6a43; }
.rc[data-kind='shape'] { --accent: #8a6a52; }
.rc-head {
  display: flex; justify-content: space-between; align-items: center; padding: 5px 12px;
  font-size: 11px; font-weight: 700; letter-spacing: .08em; text-transform: uppercase;
  background: color-mix(in srgb, var(--accent) 16%, transparent); color: var(--vp-c-text-2);
}
.rc-kind { color: var(--accent); }
.rc-detail { font-variant-numeric: tabular-nums; letter-spacing: .02em; }
.rc-body { display: flex; align-items: center; flex-wrap: wrap; gap: 14px; padding: 14px 16px; }
.rc-in { display: flex; align-items: center; flex-wrap: wrap; gap: 6px; }
.rc-plus { font-weight: 700; font-size: 18px; color: var(--vp-c-text-3); width: 14px; text-align: center; }
.rc-arrow { display: flex; flex-direction: column; align-items: center; gap: 2px; color: var(--vp-c-text-2); }
.rc-grid { width: 26px; height: 26px; }
.rc-shaft { width: 48px; height: 14px; }
.rc-out { box-shadow: 0 0 0 2px color-mix(in srgb, var(--accent) 55%, transparent), 0 0 14px color-mix(in srgb, var(--accent) 35%, transparent); }
</style>
