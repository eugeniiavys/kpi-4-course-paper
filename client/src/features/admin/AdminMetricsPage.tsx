import { useState } from 'react'
import { Link } from 'react-router'
import { CircleCheck, CircleHelp, CircleX, Download } from 'lucide-react'
import { toast } from 'sonner'
import type { JudgementDto, MetricDto } from '@/shared/api/types'
import { formatDate, formatTime } from '@/shared/lib/format'
import { kyivParts } from '@/shared/lib/kyivTime'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { useExportMetricsCsv, useMetrics } from './api/useMetrics'
import { AdminPageHeader } from './components/AdminPageHeader'

const CRITERIA: Record<string, string> = {
  company: 'Компанія',
  interest: 'Інтерес',
  atmosphere: 'Атмосфера',
  budget: 'Бюджет',
  time: 'Час',
}

/** Дата за Києвом у форматі `YYYY-MM-DD` для `<input type="date">`. */
function kyivDate(date: Date): string {
  const p = kyivParts(date)
  return `${p.year}-${String(p.month).padStart(2, '0')}-${String(p.day).padStart(2, '0')}`
}

/** Значення з одиницею: «86,5 %», «14 хв», «3,2 с». */
function formatMetric(value: number, unit: string): string {
  const number = new Intl.NumberFormat('uk-UA', { maximumFractionDigits: 1 }).format(value)
  return unit === '%' ? `${number} %` : `${number} ${unit}`
}

/** Картка показника (UI-16): назва, поточне значення, ціль і позначка відповідності. */
function MetricCard({ metric }: { metric: MetricDto }) {
  const status =
    metric.meetsTarget === null
      ? { icon: CircleHelp, label: 'Немає даних', className: 'text-muted-foreground' }
      : metric.meetsTarget
        ? { icon: CircleCheck, label: 'Відповідає цілі', className: 'text-success' }
        : { icon: CircleX, label: 'Нижче цілі', className: 'text-warning' }
  const Icon = status.icon
  return (
    <article className="flex flex-col gap-3 rounded-card bg-card p-5 shadow-soft">
      <div className="flex items-start justify-between gap-3">
        <h3 className="text-base font-semibold">{metric.name}</h3>
        <span className={cn('flex shrink-0 items-center gap-1 text-xs font-medium', status.className)}>
          <Icon className="size-4" aria-hidden />
          {status.label}
        </span>
      </div>
      <p className="font-heading text-4xl font-bold tabular-nums">
        {metric.value === null ? '—' : formatMetric(metric.value, metric.unit)}
      </p>
      <p className="text-sm text-muted-foreground">
        Ціль {metric.direction === 'AtLeast' ? '≥' : '≤'} {formatMetric(metric.target, metric.unit)}
        {metric.sampleSize > 0 && <span> · n = {metric.sampleSize}</span>}
      </p>
      <p className="text-xs text-muted-foreground">{metric.description}</p>
    </article>
  )
}

/** Низька оцінка LLM-судді: бал, підсумок і критерії, які сценарій не виконав. */
function LowJudgement({ judgement }: { judgement: JudgementDto }) {
  const failed = judgement.criteria.filter((c) => !c.ok)
  return (
    <li className="flex flex-col gap-2 border-b border-border py-3 last:border-0">
      <div className="flex items-center gap-3">
        <span className="flex size-8 shrink-0 items-center justify-center rounded-full bg-warning/15 font-semibold text-warning tabular-nums">
          {judgement.score}
        </span>
        <Link to={`/scenarios/${judgement.scenarioId}`} className="font-medium hover:underline">
          {judgement.scenarioTitle}
        </Link>
      </div>
      {judgement.summary && <p className="text-sm">{judgement.summary}</p>}
      {failed.length > 0 && (
        <ul className="flex flex-wrap gap-2">
          {failed.map((c) => (
            <li key={c.code} className="rounded-full bg-accent px-3 py-1 text-xs" title={c.comment}>
              <span className="font-medium">{CRITERIA[c.code] ?? c.code}:</span> {c.comment}
            </li>
          ))}
        </ul>
      )}
    </li>
  )
}

/** Експорт CSV за період (A-28): дати за київським часом, обидві включно. */
function ExportCsv() {
  const [today] = useState(() => kyivDate(new Date()))
  const [from, setFrom] = useState(() => kyivDate(new Date(Date.now() - 29 * 24 * 3600 * 1000)))
  const [to, setTo] = useState(today)
  const exportCsv = useExportMetricsCsv()
  const invalid = !from || !to || from > to

  return (
    <form
      className="flex flex-wrap items-end gap-2"
      onSubmit={(e) => {
        e.preventDefault()
        exportCsv.mutate({ from, to }, { onSuccess: () => toast.success('CSV завантажено'), onError: (error) => toast.error(error.message) })
      }}
    >
      <label className="flex flex-col gap-1 text-xs text-muted-foreground">
        З
        <Input type="date" value={from} max={to || today} onChange={(e) => setFrom(e.target.value)} className="h-10 w-40" />
      </label>
      <label className="flex flex-col gap-1 text-xs text-muted-foreground">
        По
        <Input type="date" value={to} min={from} max={today} onChange={(e) => setTo(e.target.value)} className="h-10 w-40" />
      </label>
      <Button type="submit" variant="outline" disabled={invalid || exportCsv.isPending}>
        <Download aria-hidden />
        Експорт CSV
      </Button>
    </form>
  )
}

/**
 * Показники якості (UI-16, A-27, A-28): 9 показників у трьох блоках — продуктові, якості даних, технічні — з останнього зрізу,
 * який фонова задача сервера пише щогодини; розбір низьких оцінок LLM-судді й експорт CSV за період.
 */
export function AdminMetricsPage() {
  const metrics = useMetrics()
  const data = metrics.data

  return (
    <section>
      <AdminPageHeader
        title="Показники якості"
        description={
          data?.computedAt
            ? `Зріз від ${formatDate(data.computedAt)}, ${formatTime(data.computedAt)} · журнали за ${data.windowDays} днів`
            : 'Перший зріз з’явиться протягом хвилини після запуску сервера'
        }
        actions={<ExportCsv />}
      />

      {metrics.isPending ? (
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {Array.from({ length: 6 }, (_, i) => (
            <Skeleton key={i} className="h-44 rounded-card" />
          ))}
        </div>
      ) : metrics.isError ? (
        <p className="text-muted-foreground">Не вдалося завантажити показники: {metrics.error.message}</p>
      ) : (
        data && (
          <div className="flex flex-col gap-10">
            {data.blocks.map((block) => (
              <section key={block.block} aria-labelledby={`block-${block.block}`}>
                <h2 id={`block-${block.block}`} className="mb-4 text-2xl">
                  {block.title}
                </h2>
                <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
                  {block.metrics.map((m) => (
                    <MetricCard key={m.code} metric={m} />
                  ))}
                </div>
              </section>
            ))}

            <section aria-labelledby="low-judgements" className="rounded-card bg-card p-5 shadow-soft">
              <h2 id="low-judgements" className="text-2xl">
                Розбір низьких оцінок
              </h2>
              <p className="mt-1 text-sm text-muted-foreground">
                {data.judgedCount === 0
                  ? 'Оцінок LLM-судді ще немає — їх записує скрипт scripts/build_eval_set.py.'
                  : `Оцінено сценаріїв: ${data.judgedCount}. Нижче — оцінки 1–3 з коментарями судді за критеріями анкети.`}
              </p>
              {data.lowJudgements.length > 0 ? (
                <ul className="mt-3">
                  {data.lowJudgements.map((j) => (
                    <LowJudgement key={j.scenarioId} judgement={j} />
                  ))}
                </ul>
              ) : (
                data.judgedCount > 0 && <p className="mt-3 text-sm">Низьких оцінок немає.</p>
              )}
            </section>
          </div>
        )
      )}
    </section>
  )
}
