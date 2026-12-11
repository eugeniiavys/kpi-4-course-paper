/** Складові дати-часу за Києвом. */
export interface KyivParts {
  year: number
  month: number // 1–12
  day: number
  hour: number
  minute: number
}

const PARTS = new Intl.DateTimeFormat('en-GB', {
  timeZone: 'Europe/Kyiv',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
})

/** Дата й час за Києвом незалежно від часового поясу браузера. */
export function kyivParts(date: Date): KyivParts {
  const get = (type: Intl.DateTimeFormatPartTypes) =>
    Number(PARTS.formatToParts(date).find((p) => p.type === type)!.value)
  return { year: get('year'), month: get('month'), day: get('day'), hour: get('hour'), minute: get('minute') }
}

/** Київський час → ISO у UTC (з урахуванням літнього/зимового зсуву). */
export function kyivToIso(p: KyivParts): string {
  const naive = Date.UTC(p.year, p.month - 1, p.day, p.hour, p.minute)
  let utc = naive
  // Зсув залежить від самої миті, тож уточнюємо двічі (поблизу переходу на літній час).
  for (let i = 0; i < 2; i++) {
    const k = kyivParts(new Date(utc))
    utc -= Date.UTC(k.year, k.month - 1, k.day, k.hour, k.minute) - naive
  }
  return new Date(utc).toISOString()
}

/** Календарний день як локальна `Date` (так його показує й повертає календар). */
export function dayOf(p: Pick<KyivParts, 'year' | 'month' | 'day'>): Date {
  return new Date(p.year, p.month - 1, p.day)
}

const pad = (n: number) => String(n).padStart(2, '0')

/** ISO → значення поля `datetime-local` за київським часом. */
export function toKyivInput(iso: string): string {
  const p = kyivParts(new Date(iso))
  return `${p.year}-${pad(p.month)}-${pad(p.day)}T${pad(p.hour)}:${pad(p.minute)}`
}

/** Значення поля `datetime-local` (київський час) → ISO в UTC. */
export function fromKyivInput(value: string): string {
  const [date, time] = value.split('T')
  const [year, month, day] = date.split('-').map(Number)
  const [hour, minute] = time.split(':').map(Number)
  return kyivToIso({ year, month, day, hour, minute })
}
