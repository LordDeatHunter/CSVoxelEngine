import test from 'node:test'
import assert from 'node:assert/strict'
import { readdirSync, readFileSync } from 'node:fs'
import { meshPolygons, sortQuad, turnCorner } from '../.vitepress/theme/bbmodel-geometry.ts'

const near = (a, b) => a.forEach((v, i) => assert.ok(Math.abs(v - b[i]) < 1e-9, `${a} is not ${b}`))
const face = (vertices) => ({ vertices, uv: Object.fromEntries(vertices.map((v, i) => [v, [i, 0]])), texture: 0 })
const vertices = { a: [0, 0, 0], b: [1, 0, 0], c: [1, 1, 0], d: [0, 1, 0] }

test('a mesh vertex is relative to the mesh origin', () => {
  const [p] = meshPolygons({ origin: [10, 20, 30], vertices, faces: { f: face(['a', 'b', 'c']) } })
  near(p.points[1], [11, 20, 30])
})

test('a rest rotation turns about the origin, X first, then Y, then Z', () => {
  const [p] = meshPolygons({ origin: [5, 0, 0], rotation: [90, 90, 0], vertices: { ...vertices, c: [0, 1, 0] }, faces: { f: face(['a', 'b', 'c']) } })
  // Y goes to Z about X, and that Z to X about Y
  near(p.points[2], [6, 0, 0])
  near(turnCorner({ origin: [1, 0, 0], rotation: [0, 0, 90] }, [2, 0, 0]), [1, 1, 0])
  near(turnCorner({ rotation: { angle: 90, axis: 'z', origin: [1, 0, 0] } }, [2, 0, 0]), [1, 1, 0])
})

test('a quad listed in any order comes out as a ring, each corner with its own uv', () => {
  const ring = ['a', 'b', 'c', 'd']
  const orders = ring.flatMap((p) => ring.flatMap((q) => ring.flatMap((r) => ring.map((s) => [p, q, r, s]))))
    .filter((o) => new Set(o).size === 4)
  for (const order of orders) {
    const sorted = sortQuad(order.map((id) => ({ id, point: vertices[id] }))).map((c) => c.id)
    const steps = sorted.map((id, i) => (ring.indexOf(sorted[(i + 1) % 4]) - ring.indexOf(id) + 4) % 4)
    assert.ok(steps.every((s) => s === 1) || steps.every((s) => s === 3), `${order} became ${sorted}`)
  }
})

test('a face without a texture, a disabled one and a loose edge are not drawn', () => {
  const faces = { bare: { ...face(['a', 'b', 'c']), texture: null }, off: { ...face(['a', 'b', 'c']), enabled: false }, edge: face(['a', 'b']) }
  assert.equal(meshPolygons({ vertices, faces }).length, 0)
})

test('every mob model has something to draw', () => {
  const dir = new URL('../../OpenGLTest/assets/models/entity/', import.meta.url)
  for (const file of readdirSync(dir).filter((f) => f.endsWith('.bbmodel'))) {
    const { elements } = JSON.parse(readFileSync(new URL(file, dir), 'utf8'))
    const drawn = elements.some((e) => (e.type ?? 'cube') === 'cube' || (e.type === 'mesh' && meshPolygons(e).length > 0))
    assert.ok(drawn, file)
  }
})
