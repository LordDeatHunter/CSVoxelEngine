// Recipe normalization and the reverse (made-from / used-in) indexes.
export function refKey(ref, hasBlock, hasItem) {
  if (ref.startsWith('block/') || ref.startsWith('item/')) return ref
  if (hasBlock(ref)) return 'block/' + ref
  if (hasItem(ref)) return 'item/' + ref
  return null
}

/** What a recipe file takes, as { ref, count } rows: its `ingredients`, its one `tag` or its one `input`. */
export function recipeInputs(d, resolve) {
  return (d.ingredients ?? [{ item: d.input, tag: d.tag }])
    .map((i) => ({ ref: i.tag ? 'tag/' + i.tag : resolve(i.item), count: i.count ?? 1, ...(i.wear ? { wear: i.wear } : {}) }))
}

/** `tagMembers` maps a tag to its member refs: a recipe that takes a tag is used in by every member. */
export function buildRecipeIndex(recipes, tagMembers = {}) {
  const madeFrom = {}
  const usedIn = {}
  const push = (m, k, r) => { (m[k] ??= []).push(r) }
  for (const r of recipes) {
    for (const out of r.outputs) push(madeFrom, out, r)
    const taken = r.inputs.flatMap((inp) => inp.startsWith('tag/') ? [inp, ...(tagMembers[inp.slice(4)] ?? [])] : [inp])
    for (const inp of new Set(taken)) push(usedIn, inp, r)
  }
  return { madeFrom, usedIn }
}
