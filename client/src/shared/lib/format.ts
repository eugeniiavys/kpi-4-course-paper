const KYIV_TIME = new Intl.DateTimeFormat('uk-UA', { timeZone: 'Europe/Kyiv', hour: '2-digit', minute: '2-digit' })
const KYIV_DATE = new Intl.DateTimeFormat('uk-UA', { timeZone: 'Europe/Kyiv', weekday: 'short', day: 'numeric', month: 'long' })

/** Час за Києвом, напр. «14:05». */
export function formatTime(iso: string): string {
  return KYIV_TIME.format(new Date(iso))
}

/** Дата за Києвом, напр. «сб, 12 грудня». */
export function formatDate(iso: string): string {
  return KYIV_DATE.format(new Date(iso))
}

/** Тривалість: «45 хв», «2 год», «3 год 15 хв». */
export function formatDuration(minutes: number): string {
  const h = Math.floor(minutes / 60)
  const m = Math.round(minutes % 60)
  if (h === 0) return `${m} хв`
  return m === 0 ? `${h} год` : `${h} год ${m} хв`
}

/** Відстань: «850 м» або «1,8 км». */
export function formatDistance(meters: number): string {
  return meters < 1000 ? `${Math.round(meters / 10) * 10} м` : `${(meters / 1000).toFixed(1).replace('.', ',')} км`
}

/** Гроші: «0 ₴» → «безкоштовно», інакше «1 250 ₴». */
export function formatPrice(uah: number): string {
  return uah === 0 ? 'безкоштовно' : `${new Intl.NumberFormat('uk-UA').format(uah)} ₴`
}

/** Ціновий рівень локації 0–3 словами. */
export const PRICE_LEVELS = ['безкоштовно', 'недорого', 'середньо', 'дорого'] as const

/**
 * Підписи рівнів 0–3 у фільтрі «Ціна». Межі — середини між оцінками вартості рівнів на сервері
 * (Scoring.PriceLevelCostUah = 0 / 200 / 500 / 1000 ₴).
 */
export const PRICE_FILTER_LABELS = ['Безкоштовно', 'до 350 ₴', '350–750 ₴', '750+ ₴'] as const

/** Ціна події: «безкоштовно», «від 300 ₴» або діапазон; null — ціна невідома. */
export function formatEventPrice(min: number | null | undefined, max: number | null | undefined): string | null {
  if (min == null && max == null) return null
  if ((min ?? 0) === 0 && (max ?? 0) === 0) return 'безкоштовно'
  if (min != null && max != null && max > min) return `${formatPrice(min)} – ${formatPrice(max)}`
  return `від ${formatPrice(min ?? max ?? 0)}`
}
