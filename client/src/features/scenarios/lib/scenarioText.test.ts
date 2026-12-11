import { describe, expect, it } from 'vitest'
import type { Scenario } from '@/shared/api/types'
import scenario from '@/test/fixtures/scenario.json'
import { addressList, move, pointRefs } from './scenarioText'

const s = scenario as unknown as Scenario

describe('scenarioText', () => {
  it('нумерує адреси в порядку проходження', () => {
    const lines = addressList(s).split('\n')
    expect(lines).toHaveLength(s.points.length)
    expect(lines[0]).toMatch(new RegExp(`^1\\. ${s.points[0].place.name}`))
  })

  it('переставляє точку вгору й униз', () => {
    expect(move(['a', 'b', 'c'], 2, 1)).toEqual(['a', 'c', 'b'])
    expect(move(['a', 'b', 'c'], 0, 1)).toEqual(['b', 'a', 'c'])
  })

  it('посилається на подію за eventId, на локацію — за locationId', () => {
    const refs = pointRefs(s)
    s.points.forEach((p, i) =>
      expect(refs[i]).toEqual(p.place.kind === 'event' ? { eventId: p.place.id } : { locationId: p.place.id }),
    )
  })
})
