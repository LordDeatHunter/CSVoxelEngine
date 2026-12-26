import test from 'node:test'
import assert from 'node:assert/strict'
import { buildRecipeIndex, recipeInputs } from './recipes.mjs'

const same = (ref) => ref

test('a recipe takes its one input, its one tag or its list of ingredients', () => {
  assert.deepEqual(recipeInputs({ input: 'item/a' }, same), [{ ref: 'item/a', count: 1 }])
  assert.deepEqual(recipeInputs({ tag: 'logs' }, same), [{ ref: 'tag/logs', count: 1 }])
  assert.deepEqual(recipeInputs({ ingredients: [{ item: 'item/a', count: 3 }, { tag: 'logs' }] }, same),
    [{ ref: 'item/a', count: 3 }, { ref: 'tag/logs', count: 1 }])
})

test('a recipe that takes a tag is listed once on every member', () => {
  const recipe = { outputs: ['item/c'], inputs: ['tag/logs', 'block/oak'] }
  const { usedIn } = buildRecipeIndex([recipe], { logs: ['block/oak', 'block/palm'] })
  assert.deepEqual(usedIn['block/oak'], [recipe])
  assert.deepEqual(usedIn['block/palm'], [recipe])
})
