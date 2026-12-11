import { lazy, Suspense, useState } from 'react'
import { toast } from 'sonner'
import type { Meta } from '@/shared/api/types'
import { isInKyiv } from '@/shared/map/kyiv'
import { Skeleton } from '@/shared/ui/skeleton'
import type { Answers, StartMode } from '../questionnaire'
import { OptionCard } from './OptionCard'

const PickPointMap = lazy(() => import('./PickPointMap'))

const MODES: { mode: StartMode; label: string; icon: string }[] = [
  { mode: 'geo', label: 'Моя геопозиція', icon: 'map-pin' },
  { mode: 'map', label: 'Точка на карті', icon: 'landmark' },
  { mode: 'district', label: 'Район зі списку', icon: 'building-2' },
]

/** Крок 6 анкети: старт із геопозиції, кліком на карті або вибором району. */
export function StartStep({
  answers,
  districts,
  onChange,
}: {
  answers: Answers
  districts: Meta['districts']
  onChange: (patch: Answers) => void
}) {
  const [locating, setLocating] = useState(false)

  const locate = () => {
    onChange({ startMode: 'geo', point: null })
    if (!('geolocation' in navigator)) {
      toast.error('Браузер не підтримує геопозицію — оберіть точку на карті')
      return
    }
    setLocating(true)
    navigator.geolocation.getCurrentPosition(
      ({ coords }) => {
        setLocating(false)
        if (!isInKyiv(coords.latitude, coords.longitude)) {
          toast.error('Ви зараз не в Києві — оберіть точку на карті або район')
          onChange({ startMode: 'map', point: null })
          return
        }
        onChange({ startMode: 'geo', point: { lat: coords.latitude, lng: coords.longitude } })
      },
      () => {
        setLocating(false)
        toast.error('Не вдалося визначити геопозицію — оберіть точку на карті')
        onChange({ startMode: 'map', point: null })
      },
      { timeout: 10_000, maximumAge: 60_000 },
    )
  }

  return (
    <div className="flex flex-col gap-6">
      <div role="radiogroup" className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        {MODES.map((m) => (
          <OptionCard
            key={m.mode}
            label={m.label}
            icon={m.icon}
            selected={answers.startMode === m.mode}
            onSelect={() => (m.mode === 'geo' ? locate() : onChange({ startMode: m.mode }))}
          />
        ))}
      </div>

      {answers.startMode === 'geo' && (
        <p className="text-center text-muted-foreground" aria-live="polite">
          {locating ? 'Визначаємо ваше місце…' : answers.point ? 'Геопозицію визначено ✓' : ''}
        </p>
      )}

      {answers.startMode === 'map' && (
        <Suspense fallback={<Skeleton className="h-80 rounded-block" />}>
          <PickPointMap
            point={answers.point ?? null}
            onPick={(lat, lng) =>
              isInKyiv(lat, lng)
                ? onChange({ point: { lat, lng } })
                : toast.error('Ця точка поза межами Києва')
            }
          />
        </Suspense>
      )}

      {answers.startMode === 'district' && (
        <div className="flex flex-wrap justify-center gap-2" role="radiogroup" aria-label="Район">
          {districts.map((d) => (
            <button
              key={d.code}
              type="button"
              role="radio"
              aria-checked={answers.districtCode === d.code}
              onClick={() => onChange({ districtCode: d.code })}
              className={
                answers.districtCode === d.code
                  ? 'rounded-full bg-primary px-4 py-2 text-sm font-medium text-primary-foreground'
                  : 'rounded-full border border-border bg-card px-4 py-2 text-sm font-medium hover:bg-accent'
              }
            >
              {d.name}
            </button>
          ))}
        </div>
      )}
    </div>
  )
}
