import test from 'node:test'
import assert from 'node:assert/strict'
import { isInterior, layersFor, materialsFor, sizeOf, structureFrom } from './structures.mjs'

for (const size of [2, 3, 4]) {
  test(`size ${size}: a cube's layers are size x size x size and its counts cover the volume`, () => {
    const layers = layersFor({ source: 'block/s', size })
    assert.deepEqual(sizeOf({ source: 'block/s', size }), [size, size, size])
    for (const l of layers) { assert.equal(l.length, size); for (const r of l) assert.equal(r.length, size) }
    const [{ required, optional }] = materialsFor(layers)
    assert.equal(required + optional, size ** 3)
    assert.equal(optional, Math.max(0, size - 2) ** 3)
  })
}

test('interior cells never touch a face of the volume', () => {
  for (const size of [2, 3, 4])
    for (let x = 0; x < size; x++) for (let y = 0; y < size; y++) for (let z = 0; z < size; z++)
      if (isInterior(size, x, y, z)) assert.ok([x, y, z].every((v) => v > 0 && v < size - 1))
})

test('a drawn shape keeps its cells, its gaps and one count per block', () => {
  const drawn = { layers: [['SDS', 'S  '], ['.D ', 'S  ']], key: { S: 'block/s', D: 'block/d' } }
  const layers = layersFor(drawn)
  assert.deepEqual(sizeOf(drawn), [3, 2, 2])
  assert.equal(layers[1][0][0], null)
  assert.equal(layers[1][0][1].block, 'd')
  assert.deepEqual(materialsFor(layers), [{ block: 's', required: 4, optional: 0 }, { block: 'd', required: 2, optional: 0 }])
})

test('structureFrom ignores non-multiblocks and strips block/ prefixes', () => {
  assert.equal(structureFrom('stone', { renderer: 'model' }), null)
  const s = structureFrom('k', { renderer: 'multiblock', multiblock: { part: 'block/p', source: 'block/s' }, kiln: {} })
  assert.equal(s.materials[0].block, 's')
  assert.equal(s.part, 'p')
  assert.deepEqual(s.size, [2, 2, 2])
  assert.ok(s.notes.length > 0)
})
