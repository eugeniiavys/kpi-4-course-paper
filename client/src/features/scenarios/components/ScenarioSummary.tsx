import { Clock, Footprints, Wallet } from 'lucide-react'
import type { Scenario } from '@/shared/api/types'
import { formatDistance, formatDuration, formatPrice } from '@/shared/lib/format'

/** Підсумки сценарію (G-12): тривалість, вартість на людину, пішки. */
export function ScenarioSummary({ scenario }: { scenario: Scenario }) {
  return (
    <dl className="flex flex-wrap gap-x-5 gap-y-2 text-sm">
      <div className="flex items-center gap-1.5">
        <Clock className="size-4 text-cta" aria-hidden />
        <dt className="sr-only">Тривалість</dt>
        <dd className="tabular-nums">{formatDuration(scenario.totalMinutes)}</dd>
      </div>
      <div className="flex items-center gap-1.5">
        <Wallet className="size-4 text-cta" aria-hidden />
        <dt className="sr-only">Вартість на людину</dt>
        <dd className="tabular-nums">{formatPrice(scenario.totalCostUah)}</dd>
      </div>
      <div className="flex items-center gap-1.5">
        <Footprints className="size-4 text-cta" aria-hidden />
        <dt className="sr-only">Пішки</dt>
        <dd className="tabular-nums">
          {formatDistance(scenario.totalWalkMeters)} · {formatDuration(scenario.totalWalkMinutes)}
        </dd>
      </div>
    </dl>
  )
}
