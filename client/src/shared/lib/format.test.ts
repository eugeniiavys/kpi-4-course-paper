import { formatDistance, formatDuration, formatPrice, formatTime } from './format'

describe('format', () => {
  it('показує час за Києвом', () => {
    expect(formatTime('2026-12-12T08:00:00Z')).toBe('10:00')
  })

  it('форматує тривалість', () => {
    expect(formatDuration(45)).toBe('45 хв')
    expect(formatDuration(120)).toBe('2 год')
    expect(formatDuration(195)).toBe('3 год 15 хв')
  })

  it('форматує відстань і ціну', () => {
    expect(formatDistance(847)).toBe('850 м')
    expect(formatDistance(1840)).toBe('1,8 км')
    expect(formatPrice(0)).toBe('безкоштовно')
    expect(formatPrice(1250)).toMatch(/^1\s250 ₴$/)
  })
})
