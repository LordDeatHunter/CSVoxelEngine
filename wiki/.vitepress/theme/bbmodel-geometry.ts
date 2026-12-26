// The rest geometry of a .bbmodel element, the twin of the engine's BbmodelGeometry: a mesh's polygons, and the rest
// rotation of a mesh or a cube. Positions are in model pixels, uvs in texture pixels.
import type { Vec3 } from './animation.ts'

export interface Polygon { points: Vec3[]; uvs: [number, number][] }

const sub = (a: Vec3, b: Vec3): Vec3 => [a[0] - b[0], a[1] - b[1], a[2] - b[2]]
const add = (a: Vec3, b: Vec3): Vec3 => [a[0] + b[0], a[1] + b[1], a[2] + b[2]]
const dot = (a: Vec3, b: Vec3) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
const cross = (a: Vec3, b: Vec3): Vec3 => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]

/** An element's pivot and its rest rotation about it: degrees about X first, then Y, then Z. */
function restOf(element: any): { origin: Vec3; degrees: Vec3 } {
  const origin: Vec3 = element.origin ?? [0, 0, 0]
  const r = element.rotation
  if (!r) return { origin, degrees: [0, 0, 0] }
  if (Array.isArray(r)) return { origin, degrees: r as Vec3 }
  return {
    origin: r.origin ?? origin,
    degrees: [r.axis === 'x' ? r.angle : 0, r.axis === 'y' ? r.angle : 0, r.axis === 'z' ? r.angle : 0]
  }
}

function rotate([x, y, z]: Vec3, degrees: Vec3): Vec3 {
  const [a, b, c] = degrees.map((d) => (d * Math.PI) / 180)
  ;[y, z] = [y * Math.cos(a) - z * Math.sin(a), y * Math.sin(a) + z * Math.cos(a)]
  ;[x, z] = [x * Math.cos(b) + z * Math.sin(b), z * Math.cos(b) - x * Math.sin(b)]
  ;[x, y] = [x * Math.cos(c) - y * Math.sin(c), x * Math.sin(c) + y * Math.cos(c)]
  return [x, y, z]
}

/** Turns a cube's absolute corner by the cube's rest rotation. */
export function turnCorner(cube: any, corner: Vec3): Vec3 {
  const { origin, degrees } = restOf(cube)
  return degrees.some((d) => d) ? add(rotate(sub(corner, origin), degrees), origin) : corner
}

/** Puts a quad's corners in order around it (Blockbench's MeshFace.getSortedVertices): a file may list them crossed. */
export function sortQuad<T extends { point: Vec3 }>(q: T[]): T[] {
  const opposite = (a: number, b: number, c: number) => {
    const edge = sub(q[b].point, q[a].point)
    return dot(cross(edge, sub(q[c].point, q[a].point)), cross(edge, sub(q[3].point, q[a].point))) < 0
  }
  if (opposite(1, 2, 0)) return [q[2], q[0], q[1], q[3]]
  if (opposite(0, 1, 2)) return [q[0], q[2], q[1], q[3]]
  return q
}

/** A mesh element's drawn triangles and quads. Its vertices are relative to its origin, unlike a cube's corners. */
export function meshPolygons(mesh: any): Polygon[] {
  const { origin, degrees } = restOf(mesh)
  const polygons: Polygon[] = []
  for (const face of Object.values<any>(mesh.faces)) {
    // Two vertices are a loose edge
    if (face.texture === null || face.enabled === false || face.vertices.length < 3) continue
    const corners = (face.vertices as string[]).map((id) => ({
      point: add(rotate(mesh.vertices[id], degrees), origin), uv: face.uv[id] as [number, number]
    }))
    const sorted = corners.length === 4 ? sortQuad(corners) : corners
    polygons.push({ points: sorted.map((c) => c.point), uvs: sorted.map((c) => c.uv) })
  }
  return polygons
}
