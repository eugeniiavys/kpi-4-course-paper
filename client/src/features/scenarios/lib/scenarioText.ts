import type { PointRef, Scenario } from '@/shared/api/types'

/** Адреси точок у порядку проходження — для копіювання тексту (U-15). */
export function addressList(scenario: Scenario): string {
  return scenario.points
    .map((p, i) => `${i + 1}. ${p.place.name}${p.place.address ? ` — ${p.place.address}` : ''}`)
    .join('\n')
}

/** Посилання на точки для `PATCH /scenarios/{id}`: подія — за id події, решта — за id локації. */
export function pointRefs(scenario: Scenario): PointRef[] {
  return scenario.points.map((p) => (p.place.kind === 'event' ? { eventId: p.place.id } : { locationId: p.place.id }))
}

/** Переставляє елемент `from` на місце `to` (кнопки ↑/↓). */
export function move<T>(items: readonly T[], from: number, to: number): T[] {
  const next = [...items]
  const [item] = next.splice(from, 1)
  next.splice(to, 0, item)
  return next
}

/** Повна адреса публічної сторінки сценарію. */
export function publicUrl(slug: string): string {
  return `${window.location.origin}/p/${slug}`
}
