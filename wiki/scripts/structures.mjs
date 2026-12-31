// Multiblock structure layout: the cells of a structure's volume, layer by layer, as the game's MultiblockPlan reads them.

/** True for a cell touching no face of a cube (the game's MultiblockCellKind.Inside). */
export function isInterior(size, x, y, z) {
  const inner = (v) => v > 0 && v < size - 1
  return inner(x) && inner(y) && inner(z)
}

const strip = (s) => String(s).replace(/^block\//, '')

/**
 * Layers bottom to top, each its rows from the front (north) back, each row its cells from west to east: null for a cell
 * that is no part of the structure, else { block, optional } (optional: the inside of a cube, which may stay empty).
 * From a block JSON's `multiblock`: a cube (source, size) or a drawn shape (layers, key).
 */
export function layersFor({ source, size = 2, layers, key }) {
  if (layers) return layers.map((rows) => rows.map((row) => [...row].map((c) => (key?.[c] ? { block: strip(key[c]), optional: false } : null))))
  return Array.from({ length: size }, (_, y) =>
    Array.from({ length: size }, (_, z) =>
      Array.from({ length: size }, (_, x) => ({ block: strip(source), optional: isInterior(size, x, y, z) }))))
}

/** What the layers take, one { block, required, optional } per block, the lowest layer's first. */
export function materialsFor(layers) {
  const materials = new Map()
  for (const cell of layers.flat(2)) {
    if (!cell) continue
    if (!materials.has(cell.block)) materials.set(cell.block, { block: cell.block, required: 0, optional: 0 })
    materials.get(cell.block)[cell.optional ? 'optional' : 'required']++
  }
  return [...materials.values()]
}

/** The volume's cells along x, y and z; 1 each for a block that is no multiblock. */
export function sizeOf(multiblock) {
  if (!multiblock) return [1, 1, 1]
  const layers = layersFor(multiblock)
  return [layers[0][0].length, layers.length, layers[0].length]
}

/** One structure entry from a multiblock anchor block's JSON; null when it is not a multiblock. */
export function structureFrom(id, d) {
  if (d.renderer !== 'multiblock' || !d.multiblock) return null
  const layers = layersFor(d.multiblock)
  const notes = []
  if (d.kiln) {
    const k = d.kiln
    notes.push(['Fuel capacity', `${k.fuelCap ?? 4} units`], ['Melt speed', `×${k.meltSpeed ?? 1}`], ['Alloys metals', k.canAlloy ? 'yes' : 'no'])
    if (k.fuels) notes.push(['Burns', `tag:${k.fuels}`])
    notes.push(['Holds', k.vesselMl ? `${k.vesselMl} ml of metal (no crucible)` : 'one crucible'])
    if (k.carburize) notes.push(['Carburizes', `${k.carburize.cap ?? 8} blooms at a time`])
    if (k.boiler) notes.push(['Steam', 'drives a steam engine against it while lit and watered'])
  }
  if (d.power?.kind === 'machine') notes.push(['Power draw', `${d.power.draw}`], ['Works', `${d.power.machine} recipes`])
  if (d.bloomery) {
    notes.push(['Ore capacity', `${d.bloomery.oreCap ?? 4} units`], ['Fuel capacity', `${d.bloomery.fuelCap ?? 4} units`])
    if (d.bloomery.fuels) notes.push(['Burns', `tag:${d.bloomery.fuels}`])
  }
  return { id, name: d.name ?? id, size: sizeOf(d.multiblock), cube: !d.multiblock.layers, fitting: d.multiblock.fitting?.item ?? null, part: strip(d.multiblock.part), notes, layers, materials: materialsFor(layers) }
}
