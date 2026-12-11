import { fromKyivInput, kyivParts, kyivToIso, toKyivInput } from './kyivTime'

describe('kyivTime', () => {
  it('переводить київський час в UTC узимку й улітку', () => {
    expect(kyivToIso({ year: 2026, month: 12, day: 12, hour: 10, minute: 15 })).toBe('2026-12-12T08:15:00.000Z')
    expect(kyivToIso({ year: 2026, month: 7, day: 1, hour: 10, minute: 0 })).toBe('2026-07-01T07:00:00.000Z')
  })

  it('розкладає UTC-мить на київські складові', () => {
    expect(kyivParts(new Date('2026-12-31T22:30:00Z'))).toEqual({ year: 2027, month: 1, day: 1, hour: 0, minute: 30 })
  })

  it('перетворює значення datetime-local за київським часом туди й назад', () => {
    expect(toKyivInput('2026-12-12T08:15:00Z')).toBe('2026-12-12T10:15')
    expect(fromKyivInput('2026-12-12T10:15')).toBe('2026-12-12T08:15:00.000Z')
  })
})
