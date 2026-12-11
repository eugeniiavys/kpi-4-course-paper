import { useEffect, useRef, useState } from 'react'
import { Loader2, Play } from 'lucide-react'
import { toast } from 'sonner'
import { ApiError } from '@/shared/api/apiFetch'
import type { SourceRun } from '@/shared/api/types'
import { formatDate, formatTime } from '@/shared/lib/format'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { Skeleton } from '@/shared/ui/skeleton'
import { useQueryClient } from '@tanstack/react-query'
import { useRun, useRunSource, useRuns, useSources } from '../api/useSources'
import { RUN_STATUS_LABELS, SOURCE_KIND_LABELS } from '../labels'

const when = (iso: string | null) => (iso ? `${formatDate(iso)}, ${formatTime(iso)}` : '—')

/** Чип стану запуску. */
function RunStatus({ status }: { status: SourceRun['status'] }) {
  return (
    <span
      className={cn(
        'rounded-full px-2.5 py-0.5 text-xs font-medium',
        status === 'Succeeded' && 'bg-success/15 text-success',
        status === 'Failed' && 'bg-destructive/15 text-destructive',
        (status === 'Queued' || status === 'Running') && 'bg-warning/20 text-foreground',
      )}
    >
      {RUN_STATUS_LABELS[status]}
    </span>
  )
}

/**
 * Джерела даних (A-14…A-18): картки з кнопкою ручного запуску й журнал запусків з лічильниками —
 * отримано, опубліковано, у черзі модерації та відсіяно (префільтр + Haiku: реклама, фото без події, минуле).
 */
export function SourcesPanel() {
  const sources = useSources()
  const runs = useRuns()
  const runSource = useRunSource()
  const queryClient = useQueryClient()
  const [activeRunId, setActiveRunId] = useState<string | null>(null)
  const activeRun = useRun(activeRunId)

  const finished = activeRun.data?.status === 'Succeeded' || activeRun.data?.status === 'Failed'
  const announced = useRef<string | null>(null)
  // Підсумок запуску — тост і оновлення списків, коли опитування побачило завершення.
  useEffect(() => {
    const r = activeRun.data
    if (!finished || !r || announced.current === r.id) return
    announced.current = r.id
    if (r.status === 'Succeeded') {
      toast.success(`${r.sourceName}: опубліковано ${r.itemsCreated}, у черзі ${r.itemsQueued}, відсіяно ${r.itemsSkipped + r.itemsIgnored}`)
    } else {
      toast.error(`${r.sourceName}: збір не вдався`)
    }
    void queryClient.invalidateQueries({ queryKey: ['admin'] })
  }, [finished, activeRun.data, queryClient])

  const onRun = (sourceId: string) =>
    runSource.mutate(sourceId, {
      onSuccess: (result) => {
        setActiveRunId(result.runId)
        toast.success('Запуск поставлено в чергу')
      },
      onError: (error) =>
        toast.error(error instanceof ApiError && error.status === 409 ? 'Джерело вже збирається' : error.message),
    })

  return (
    <div className="flex flex-col gap-8">
      <div className="grid gap-4 md:grid-cols-3">
        {sources.isPending && [0, 1, 2].map((i) => <Skeleton key={i} className="h-44 rounded-card" />)}
        {sources.data?.map((s) => {
          const running = s.isRunning || (activeRunId !== null && !finished && activeRun.data?.sourceId === s.id)
          return (
            <article key={s.id} className="flex flex-col gap-3 rounded-card bg-card p-5 shadow-soft">
              <div className="flex items-start justify-between gap-2">
                <div>
                  <p className="text-xs font-medium tracking-wide text-muted-foreground uppercase">{SOURCE_KIND_LABELS[s.kind]}</p>
                  <h3 className="mt-1 text-lg leading-tight">{s.name}</h3>
                </div>
                {s.lastRun && <RunStatus status={s.lastRun.status} />}
              </div>
              <dl className="grid grid-cols-2 gap-x-3 gap-y-1 text-sm">
                <dt className="text-muted-foreground">Останній запуск</dt>
                <dd>{when(s.lastRun?.finishedAt ?? s.lastRun?.createdAt ?? null)}</dd>
                <dt className="text-muted-foreground">Наступний</dt>
                <dd>{s.nextRunAt ? when(s.nextRunAt) : 'після ручного'}</dd>
                <dt className="text-muted-foreground">У черзі модерації</dt>
                <dd>{s.pendingModeration}</dd>
              </dl>
              <Button
                variant="cta"
                className="mt-auto rounded-full"
                disabled={running || runSource.isPending || s.kind === 'Osm'}
                title={s.kind === 'Osm' ? 'Імпорт OSM запускається консольною командою import-osm' : undefined}
                onClick={() => onRun(s.id)}
              >
                {running ? <Loader2 className="animate-spin" /> : <Play />}
                {running ? 'Збираємо…' : 'Запустити зараз'}
              </Button>
            </article>
          )
        })}
      </div>

      <section className="flex flex-col gap-3">
        <h2 className="text-2xl">Журнал запусків</h2>
        {runs.isPending && <Skeleton className="h-40 rounded-card" />}
        {runs.data?.length === 0 && <p className="text-muted-foreground">Запусків ще не було.</p>}
        {runs.data && runs.data.length > 0 && (
          <div className="overflow-x-auto rounded-card bg-card shadow-soft">
            <table className="w-full min-w-[720px] text-sm">
              <thead className="text-left text-muted-foreground">
                <tr className="border-b border-border">
                  <th className="px-4 py-3 font-medium">Джерело</th>
                  <th className="px-4 py-3 font-medium">Початок</th>
                  <th className="px-4 py-3 font-medium">Стан</th>
                  <th className="px-4 py-3 text-right font-medium">Отримано</th>
                  <th className="px-4 py-3 text-right font-medium">Опубліковано</th>
                  <th className="px-4 py-3 text-right font-medium">На модерацію</th>
                  <th className="px-4 py-3 text-right font-medium" title="Префільтр (короткі, #реклама) + Haiku (реклама, фото без події, минуле)">
                    Відсіяно
                  </th>
                </tr>
              </thead>
              <tbody>
                {runs.data.map((r) => (
                  <tr key={r.id} className="border-b border-border last:border-0 align-top">
                    <td className="px-4 py-3">
                      {r.sourceName}
                      <span className="block text-xs text-muted-foreground">{r.triggeredBy === 'Admin' ? 'вручну' : 'за розкладом'}</span>
                    </td>
                    <td className="px-4 py-3 whitespace-nowrap">{when(r.startedAt ?? r.createdAt)}</td>
                    <td className="px-4 py-3">
                      <RunStatus status={r.status} />
                      {r.errorText && <p className="mt-1 max-w-xs text-xs text-muted-foreground">{r.errorText}</p>}
                    </td>
                    <td className="px-4 py-3 text-right">{r.itemsFetched}</td>
                    <td className="px-4 py-3 text-right">{r.itemsCreated}</td>
                    <td className="px-4 py-3 text-right">{r.itemsQueued}</td>
                    <td className="px-4 py-3 text-right" title={`префільтр ${r.itemsSkipped}, Haiku ${r.itemsIgnored}`}>
                      {r.itemsSkipped + r.itemsIgnored}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  )
}
