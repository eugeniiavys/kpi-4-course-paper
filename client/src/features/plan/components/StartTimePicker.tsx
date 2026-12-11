import { useState } from 'react'
import { ArrowLeft, CalendarClock, X } from 'lucide-react'
import { formatDate, formatTime } from '@/shared/lib/format'
import { dayOf, kyivParts, kyivToIso, type KyivParts } from '@/shared/lib/kyivTime'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { Calendar } from '@/shared/ui/calendar'

/** Підвид кроку 5: основний (тривалість), вибір дати або години. */
export type TimeView = 'main' | 'date' | 'hour'

const HOURS = Array.from({ length: 16 }, (_, i) => 8 + i)
const MINUTES = [0, 15, 30, 45]
// Сервер приймає старт не далі ніж за 30 днів.
const MAX_DAYS_AHEAD = 30

/**
 * Час початку на кроці 5 анкети: рядок із поточним вибором, а після «Обрати час» — два екрани без прокрутки:
 * календар (минулі дні неактивні, за замовчуванням сьогодні), потім сітка годин 08–23 із перемикачем хвилин.
 * Усе за київським часом.
 */
export function StartTimePicker({
  value,
  onChange,
  view,
  onViewChange,
}: {
  value: string | null
  onChange: (iso: string | null) => void
  view: TimeView
  onViewChange: (view: TimeView) => void
}) {
  // «Зараз» фіксуємо на момент відкриття вибору — інакше межа минулих годин зсувалась би між рендерами.
  const [now] = useState(() => kyivParts(new Date()))
  const today = dayOf(now)
  const initial = value ? kyivParts(new Date(value)) : null
  const [date, setDate] = useState<Date>(initial ? dayOf(initial) : today)
  const [hour, setHour] = useState<number | null>(initial?.hour ?? null)
  const [minute, setMinute] = useState(initial?.minute ?? 0)

  const isToday = date.getTime() === today.getTime()
  const parts = (h: number, m: number): KyivParts => ({
    year: date.getFullYear(),
    month: date.getMonth() + 1,
    day: date.getDate(),
    hour: h,
    minute: m,
  })
  const isPast = (h: number, m: number) => isToday && h * 60 + m < now.hour * 60 + now.minute

  if (view === 'date') {
    const last = new Date(today)
    last.setDate(last.getDate() + MAX_DAYS_AHEAD)
    return (
      <div className="flex flex-col items-center gap-4">
        <div className="w-full max-w-sm rounded-card border border-border bg-card p-3 shadow-soft">
          <Calendar
            mode="single"
            required
            selected={date}
            defaultMonth={date}
            startMonth={today}
            endMonth={last}
            disabled={[{ before: today }, { after: last }]}
            onSelect={(d) => {
              setDate(d)
              setHour(null)
              onViewChange('hour')
            }}
          />
        </div>
        <Button variant="ghost" className="rounded-full" onClick={() => onViewChange('main')}>
          Скасувати
        </Button>
      </div>
    )
  }

  if (view === 'hour') {
    const pick = (h: number, m: number) => {
      setHour(h)
      setMinute(m)
      onChange(kyivToIso(parts(h, m)))
    }
    return (
      <div className="flex flex-col gap-4">
        <p className="text-center font-medium capitalize">{formatDate(kyivToIso(parts(12, 0)))}</p>
        <div className="flex gap-3">
          <div role="radiogroup" aria-label="Година" className="grid flex-1 grid-cols-4 gap-2">
            {HOURS.map((h) => (
              <button
                key={h}
                type="button"
                role="radio"
                aria-checked={hour === h}
                disabled={isPast(h, 45)}
                onClick={() => pick(h, isPast(h, minute) ? MINUTES.find((m) => !isPast(h, m))! : minute)}
                className={cn(
                  'h-11 rounded-control border text-sm font-medium tabular-nums transition-colors disabled:opacity-35',
                  hour === h ? 'border-primary bg-primary text-primary-foreground' : 'border-border bg-card hover:bg-accent',
                )}
              >
                {String(h).padStart(2, '0')}:00
              </button>
            ))}
          </div>
          <div role="radiogroup" aria-label="Хвилини" className="flex flex-col gap-2 rounded-card border border-border bg-card p-1">
            {MINUTES.map((m) => (
              <button
                key={m}
                type="button"
                role="radio"
                aria-checked={minute === m}
                disabled={hour !== null && isPast(hour, m)}
                onClick={() => (hour === null ? setMinute(m) : pick(hour, m))}
                className={cn(
                  'min-h-9 flex-1 rounded-full px-3 text-sm font-medium tabular-nums transition-colors disabled:opacity-35',
                  minute === m ? 'bg-primary text-primary-foreground' : 'hover:bg-accent',
                )}
              >
                :{String(m).padStart(2, '0')}
              </button>
            ))}
          </div>
        </div>
        <div className="flex justify-between gap-3">
          <Button variant="ghost" className="rounded-full" onClick={() => onViewChange('date')}>
            <ArrowLeft /> Дата
          </Button>
          <Button className="rounded-full" disabled={hour === null} onClick={() => onViewChange('main')}>
            Готово
          </Button>
        </div>
      </div>
    )
  }

  return (
    <div className="flex flex-wrap items-center justify-center gap-2 text-sm">
      <span className="text-muted-foreground">Початок:</span>
      <span className="font-medium">
        {value ? `${formatDate(value)}, ${formatTime(value)}` : 'зараз (найближчі 15 хв)'}
      </span>
      <Button variant="outline" size="sm" className="rounded-full" onClick={() => onViewChange('date')}>
        <CalendarClock /> {value ? 'Змінити' : 'Обрати час'}
      </Button>
      {value && (
        <Button
          variant="ghost"
          size="icon"
          className="size-8 rounded-full"
          aria-label="Почати зараз"
          onClick={() => {
            setHour(null)
            onChange(null)
          }}
        >
          <X />
        </Button>
      )}
    </div>
  )
}
