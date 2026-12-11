import { Link, useSearchParams } from 'react-router'
import { motion } from 'motion/react'
import { ArrowRight, Info } from 'lucide-react'
import { useScenarios } from '@/features/scenarios/api/useScenario'
import { ApproximateBanner } from '@/features/scenarios/components/ApproximateBanner'
import { ScenarioSummary } from '@/features/scenarios/components/ScenarioSummary'
import type { Scenario } from '@/shared/api/types'
import { Button } from '@/shared/ui/button'
import { GradientBlobs } from '@/shared/ui/GradientBlobs'
import { PlacePhoto } from '@/shared/ui/PlacePhoto'
import { Skeleton } from '@/shared/ui/skeleton'

const NOTICES: Record<string, string> = {
  no_matching_events: 'Подій у цей час поруч не знайшлося — ось сценарії без них.',
}

/** Результати анкети: три варіанти сценарію з описом атмосфери й підсумками. */
export function ResultsPage() {
  const [params] = useSearchParams()
  const ids = (params.get('ids') ?? '').split(',').filter(Boolean)
  const notice = params.get('notice')
  const queries = useScenarios(ids)
  const scenarios = queries.flatMap((q) => (q.data ? [q.data] : []))
  const loading = queries.some((q) => q.isPending)

  return (
    <section className="relative isolate">
      <GradientBlobs className="opacity-50" />
      <div className="mx-auto flex max-w-[1200px] flex-col gap-8 px-4 py-12 sm:px-6 md:py-16">
        <header className="flex flex-col gap-3">
          <h1 className="text-3xl md:text-5xl">Ваші сценарії</h1>
          <p className="text-muted-foreground">Оберіть варіант, щоб побачити часову лінію й маршрут на карті.</p>
        </header>

        {notice && NOTICES[notice] && (
          <p role="status" className="flex items-start gap-2 rounded-card bg-accent px-4 py-3 text-sm">
            <Info className="mt-0.5 size-4 shrink-0 text-cta" aria-hidden />
            {NOTICES[notice]}
          </p>
        )}
        {scenarios.some((s) => s.routingIsApproximate) && <ApproximateBanner />}

        {!loading && scenarios.length === 0 && (
          <div className="flex flex-col items-start gap-4 rounded-card bg-card p-8 shadow-soft">
            <h2 className="text-2xl">Не вдалося скласти сценарій</h2>
            <p className="text-muted-foreground">
              Поруч замало відкритих місць під ці параметри. Спробуйте інший час, район або більший бюджет.
            </p>
            <Button asChild variant="cta" className="rounded-full">
              <Link to="/plan">Змінити анкету</Link>
            </Button>
          </div>
        )}

        <div className="grid gap-6 md:grid-cols-3">
          {loading
            ? ids.map((id) => <Skeleton key={id} className="h-96 rounded-card" />)
            : scenarios.map((s, i) => <VariantCard key={s.id} scenario={s} index={i} />)}
        </div>

        {!loading && scenarios.length > 0 && (
          <Button asChild variant="outline" className="self-center rounded-full">
            <Link to="/plan">Пройти анкету ще раз</Link>
          </Button>
        )}
      </div>
    </section>
  )
}

function VariantCard({ scenario, index }: { scenario: Scenario; index: number }) {
  const cover = scenario.points.find((p) => p.place.photoUrl) ?? scenario.points[0]
  return (
    <motion.article
      initial={{ opacity: 0, y: 16 }}
      animate={{ opacity: 1, y: 0 }}
      transition={{ duration: 0.3, delay: index * 0.08 }}
      className="flex flex-col overflow-hidden rounded-card border border-border bg-card shadow-soft transition hover:-translate-y-0.5 hover:shadow-soft-hover"
    >
      <PlacePhoto src={cover?.place.photoUrl} alt={cover?.place.name ?? scenario.title} icon={cover?.place.categoryIcon ?? 'map-pin'} className="aspect-[4/3] w-full" />
      <div className="flex flex-1 flex-col gap-3 p-5">
        <p className="text-xs font-semibold tracking-widest text-muted-foreground uppercase">
          Варіант {index + 1} · {scenario.points.length} місць
        </p>
        <h2 className="text-xl leading-tight">{scenario.title}</h2>
        {scenario.atmosphereText && <p className="text-sm text-muted-foreground">{scenario.atmosphereText}</p>}
        <ol className="flex flex-col gap-1 text-sm">
          {scenario.points.map((p, i) => (
            <li key={p.id} className="flex gap-2">
              <span className="font-bold text-cta tabular-nums">{i + 1}.</span>
              <span className="truncate">{p.place.name}</span>
            </li>
          ))}
        </ol>
        <div className="mt-auto flex flex-col gap-4 pt-2">
          <ScenarioSummary scenario={scenario} />
          <Button asChild variant="cta" className="rounded-full">
            <Link to={`/scenarios/${scenario.id}`}>
              Відкрити <ArrowRight />
            </Link>
          </Button>
        </div>
      </div>
    </motion.article>
  )
}
