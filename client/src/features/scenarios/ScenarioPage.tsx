import { lazy, Suspense, useState } from 'react'
import { Link, useParams } from 'react-router'
import { Plus } from 'lucide-react'
import { toast } from 'sonner'
import { ApiError } from '@/shared/api/apiFetch'
import type { PointRef, ScenarioPoint } from '@/shared/api/types'
import { formatDate, formatTime } from '@/shared/lib/format'
import { RateScenarioCard } from '@/features/ratings/components/RateScenarioCard'
import { BackButton } from '@/shared/ui/BackButton'
import { Button } from '@/shared/ui/button'
import { Skeleton } from '@/shared/ui/skeleton'
import { useScenario } from './api/useScenario'
import { useUpdateScenario } from './api/useUpdateScenario'
import { AddPointDialog } from './components/AddPointDialog'
import { ApproximateBanner } from './components/ApproximateBanner'
import { EditPanel } from './components/EditPanel'
import { ReplaceDialog } from './components/ReplaceDialog'
import { ScenarioActions } from './components/ScenarioActions'
import { ScenarioSummary } from './components/ScenarioSummary'
import { Timeline } from './components/Timeline'
import { move, pointRefs } from './lib/scenarioText'

const MIN_POINTS = 2
const MAX_POINTS = 6

const ScenarioMap = lazy(() => import('./components/ScenarioMap'))

/**
 * Сторінка сценарію (UI-10, UI-11): ліворуч панель дій і часова лінія, праворуч липка карта маршруту;
 * на мобільному карта під часовою лінією. Власний сценарій можна редагувати (U-11): кожна зміна одразу
 * надсилається на сервер, і часова лінія перераховується. Власник збереженого сценарію може його оцінити (UI-13).
 */
export function ScenarioPage() {
  const { id = '' } = useParams()
  const scenario = useScenario(id)
  const update = useUpdateScenario(id)
  const [replacing, setReplacing] = useState<ScenarioPoint | null>(null)
  const [hovered, setHovered] = useState<number | null>(null)
  const [editing, setEditing] = useState(false)
  const [adding, setAdding] = useState(false)

  const savePoints = (points: PointRef[], done: string, after?: () => void) =>
    update.mutate(
      { points },
      {
        onSuccess: () => {
          toast.success(done)
          after?.()
        },
        onError: (e) => toast.error(e instanceof ApiError && e.errors[0] ? e.errors[0].message : 'Не вдалося змінити сценарій'),
      },
    )

  if (scenario.isPending) {
    return (
      <div className="mx-auto grid max-w-[1200px] gap-6 px-4 py-10 sm:px-6 lg:grid-cols-2">
        <div className="flex flex-col gap-4">
          <Skeleton className="h-10 w-3/4" />
          {[0, 1, 2].map((i) => (
            <Skeleton key={i} className="h-40 rounded-card" />
          ))}
        </div>
        <Skeleton className="h-[480px] rounded-block" />
      </div>
    )
  }

  if (scenario.isError) {
    return (
      <section className="mx-auto flex max-w-[1200px] flex-col items-start gap-4 px-4 py-24 sm:px-6">
        <h1 className="text-3xl">Сценарій не знайдено</h1>
        <p className="text-muted-foreground">Гостьові сценарії зберігаються 24 години. Складіть новий — це хвилина.</p>
        <Button asChild variant="cta" className="rounded-full">
          <Link to="/plan">Створити сценарій</Link>
        </Button>
      </section>
    )
  }

  const s = scenario.data
  const isEditing = editing && s.isMine
  const refs = pointRefs(s)
  return (
    <section className="mx-auto grid max-w-[1200px] gap-8 px-4 py-10 sm:px-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
      <div className="flex flex-col gap-6">
        <BackButton />
        <header className="flex flex-col gap-3">
          <p className="text-xs font-semibold tracking-widest text-muted-foreground uppercase">
            {formatDate(s.startAt)} · старт о {formatTime(s.startAt)}
          </p>
          <h1 className="text-3xl md:text-4xl">{s.title}</h1>
          {s.atmosphereText && <p className="text-muted-foreground">{s.atmosphereText}</p>}
          <ScenarioSummary scenario={s} />
          <ScenarioActions scenario={s} editing={isEditing} onToggleEdit={() => setEditing((v) => !v)} />
        </header>
        {isEditing && <EditPanel key={`${s.title}|${s.startAt}`} scenario={s} />}
        {s.routingIsApproximate && <ApproximateBanner />}
        <Timeline
          scenario={s}
          onReplace={!s.isSaved || s.isMine ? setReplacing : undefined}
          onHover={setHovered}
          edit={
            isEditing
              ? {
                  busy: update.isPending,
                  canRemove: s.points.length > MIN_POINTS,
                  onMove: (from, to) => savePoints(move(refs, from, to), 'Порядок змінено — час перераховано'),
                  onRemove: (index) => savePoints(refs.filter((_, i) => i !== index), 'Точку прибрано'),
                }
              : undefined
          }
        />
        {isEditing && (
          <Button
            variant="outline"
            className="self-start rounded-full"
            disabled={update.isPending || s.points.length >= MAX_POINTS}
            onClick={() => setAdding(true)}
            title={s.points.length >= MAX_POINTS ? `У сценарії може бути до ${MAX_POINTS} точок` : undefined}
          >
            <Plus /> Додати місце
          </Button>
        )}
        {s.isMine && s.isSaved && <RateScenarioCard key={s.myRating?.updatedAt ?? 'new'} scenarioId={s.id} rating={s.myRating} />}
      </div>

      <div className="lg:sticky lg:top-24 lg:self-start">
        <Suspense fallback={<Skeleton className="h-[420px] rounded-block lg:h-[calc(100dvh-8rem)]" />}>
          <ScenarioMap scenario={s} activePosition={hovered} className="h-[420px] w-full lg:h-[calc(100dvh-8rem)]" />
        </Suspense>
      </div>

      <ReplaceDialog scenarioId={s.id} point={replacing} onClose={() => setReplacing(null)} />
      <AddPointDialog
        open={adding}
        busy={update.isPending}
        excludeIds={s.points.map((p) => p.place.id)}
        onClose={() => setAdding(false)}
        onPick={(item) => savePoints([...refs, { locationId: item.id }], `«${item.name}» додано`, () => setAdding(false))}
      />
    </section>
  )
}
