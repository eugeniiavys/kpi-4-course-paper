import { useState } from 'react'
import { toast } from 'sonner'
import { ApiError } from '@/shared/api/apiFetch'
import type { ScenarioRating } from '@/shared/api/types'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { useRateScenario } from '../api/useRateScenario'

const SCORES = [1, 2, 3, 4, 5] as const
const MAX_COMMENT = 500

/**
 * Компактна картка «Оцінити сценарій» (UI-13, U-23, U-25, U-26) для власника збереженого сценарію:
 * відповідність запиту 1–5 і необов'язковий коментар. Збережена оцінка підставляється й доступна для зміни.
 */
export function RateScenarioCard({ scenarioId, rating }: { scenarioId: string; rating: ScenarioRating | null | undefined }) {
  const rate = useRateScenario(scenarioId)
  const [score, setScore] = useState<number | null>(rating?.score ?? null)
  const [comment, setComment] = useState(rating?.comment ?? '')
  const [error, setError] = useState<string | null>(null)
  const tooLong = comment.trim().length > MAX_COMMENT

  const onSave = () => {
    if (score === null || tooLong) return
    setError(null)
    rate.mutate(
      { score, comment: comment.trim() || null },
      {
        onSuccess: () => toast.success(rating ? 'Оцінку оновлено' : 'Дякуємо за оцінку!'),
        onError: (e) => setError(e instanceof ApiError && e.errors[0] ? e.errors[0].message : 'Не вдалося зберегти оцінку'),
      },
    )
  }

  return (
    <section aria-labelledby="rate-title" className="flex flex-col gap-4 rounded-card bg-surface p-5">
      <div className="flex flex-col gap-1">
        <h2 id="rate-title" className="text-lg">
          Оцінити сценарій
        </h2>
        <p className="text-sm text-muted-foreground">Наскільки сценарій відповідає вашому запиту?</p>
      </div>

      <div className="flex flex-col gap-2">
        <div role="group" aria-label="Оцінка від 1 до 5" className="flex gap-2">
          {SCORES.map((value) => (
            <button
              key={value}
              type="button"
              aria-pressed={score === value}
              aria-label={`Оцінка ${value}`}
              onClick={() => setScore(value)}
              className={cn(
                'grid size-11 shrink-0 place-items-center rounded-full border text-base font-semibold transition-colors focus-visible:ring-[3px] focus-visible:ring-ring/50 focus-visible:outline-none',
                score === value
                  ? 'border-cta bg-cta text-cta-foreground'
                  : 'border-primary/20 bg-card text-foreground hover:border-cta hover:text-cta',
              )}
            >
              {value}
            </button>
          ))}
        </div>
        <p className="text-xs text-muted-foreground">1 — зовсім не відповідає, 5 — повністю відповідає</p>
      </div>

      <div className="flex flex-col gap-1.5">
        <label htmlFor="rate-comment" className="text-sm font-medium">
          Коментар <span className="font-normal text-muted-foreground">(необов'язково)</span>
        </label>
        <textarea
          id="rate-comment"
          rows={3}
          value={comment}
          onChange={(e) => setComment(e.target.value)}
          aria-invalid={tooLong}
          aria-describedby="rate-comment-count"
          placeholder="Що сподобалося або що варто змінити?"
          className="w-full rounded-control border border-primary/20 bg-card px-3 py-2 text-base outline-none placeholder:text-muted-foreground focus-visible:ring-[3px] focus-visible:ring-ring/50 aria-invalid:border-destructive md:text-sm"
        />
        <p id="rate-comment-count" className={cn('self-end text-xs', tooLong ? 'text-destructive' : 'text-muted-foreground')}>
          {comment.trim().length} / {MAX_COMMENT}
        </p>
      </div>

      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <Button
        type="button"
        variant="cta"
        className="self-start rounded-full"
        disabled={score === null || tooLong || rate.isPending}
        onClick={onSave}
      >
        {rate.isPending ? 'Зберігаємо…' : rating ? 'Оновити оцінку' : 'Зберегти оцінку'}
      </Button>
    </section>
  )
}
