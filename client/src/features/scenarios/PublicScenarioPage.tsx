import { lazy, Suspense } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ClipboardList, Copy, Eye, Map as MapIcon } from 'lucide-react'
import { toast } from 'sonner'
import { useAuthToken } from '@/shared/api/authToken'
import { copyText } from '@/shared/lib/clipboard'
import { formatDate, formatTime } from '@/shared/lib/format'
import { BackButton } from '@/shared/ui/BackButton'
import { Button } from '@/shared/ui/button'
import { Skeleton } from '@/shared/ui/skeleton'
import { useCopyScenario, usePublicScenario } from './api/usePublicScenario'
import { ApproximateBanner } from './components/ApproximateBanner'
import { ScenarioSummary } from './components/ScenarioSummary'
import { Timeline } from './components/Timeline'
import { useOpenInMaps } from './hooks/useOpenInMaps'
import { addressList } from './lib/scenarioText'

const ScenarioMap = lazy(() => import('./components/ScenarioMap'))

/**
 * Публічний сценарій за посиланням `/p/:slug` (C-09, U-14): доступний без входу, лише перегляд.
 * Зареєстрований користувач може скопіювати його собі (U-27) і відкрити маршрут у картах.
 */
export function PublicScenarioPage() {
  const { slug = '' } = useParams()
  const query = usePublicScenario(slug)
  const copy = useCopyScenario()
  const token = useAuthToken()
  const navigate = useNavigate()
  const openInMaps = useOpenInMaps()

  if (query.isPending) {
    return (
      <div className="mx-auto grid max-w-[1200px] gap-6 px-4 py-10 sm:px-6 lg:grid-cols-2">
        <div className="flex flex-col gap-4">
          <Skeleton className="h-10 w-3/4" />
          {[0, 1, 2].map((i) => <Skeleton key={i} className="h-40 rounded-card" />)}
        </div>
        <Skeleton className="h-[480px] rounded-block" />
      </div>
    )
  }

  if (query.isError) {
    return (
      <section className="mx-auto flex max-w-[1200px] flex-col items-start gap-4 px-4 py-24 sm:px-6">
        <h1 className="text-3xl">Сценарій недоступний</h1>
        <p className="text-muted-foreground">Можливо, автор зняв його з публікації.</p>
        <Button asChild variant="cta" className="rounded-full">
          <Link to="/catalog?tab=scenarios">До опублікованих сценаріїв</Link>
        </Button>
      </section>
    )
  }

  const { scenario: s, authorName, viewsCount } = query.data
  const onCopy = () => {
    if (!token) {
      toast.info('Увійдіть, щоб скопіювати сценарій собі')
      navigate(`/login?next=${encodeURIComponent(`/p/${slug}`)}`)
      return
    }
    copy.mutate(slug, {
      onSuccess: (created) => {
        toast.success('Сценарій скопійовано в «Мої сценарії»')
        navigate(`/scenarios/${created.id}`)
      },
      onError: () => toast.error('Не вдалося скопіювати сценарій'),
    })
  }

  return (
    <section className="mx-auto grid max-w-[1200px] gap-8 px-4 py-10 sm:px-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
      <div className="flex flex-col gap-6">
        <BackButton />
        <header className="flex flex-col gap-3">
          <p className="text-xs font-semibold tracking-widest text-muted-foreground uppercase">
            {formatDate(s.startAt)} · старт о {formatTime(s.startAt)}
          </p>
          <h1 className="text-3xl md:text-4xl">{s.title}</h1>
          <p className="flex items-center gap-3 text-sm text-muted-foreground">
            {authorName && <span>Автор: {authorName}</span>}
            <span className="inline-flex items-center gap-1 tabular-nums">
              <Eye className="size-4" aria-hidden /> {viewsCount}
            </span>
          </p>
          {s.atmosphereText && <p className="text-muted-foreground">{s.atmosphereText}</p>}
          <ScenarioSummary scenario={s} />
          <div className="flex flex-wrap gap-2">
            {!s.isMine && (
              <Button variant="cta" className="rounded-full" onClick={onCopy} disabled={copy.isPending}>
                <Copy /> Скопіювати собі
              </Button>
            )}
            <Button variant="outline" className="rounded-full" onClick={() => openInMaps(s.id, `/p/${slug}`)}>
              <MapIcon /> Відкрити в картах
            </Button>
            <Button variant="outline" className="rounded-full" onClick={() => copyText(addressList(s), 'Адреси скопійовано')}>
              <ClipboardList /> Копіювати адреси
            </Button>
          </div>
        </header>
        {s.routingIsApproximate && <ApproximateBanner />}
        <Timeline scenario={s} />
      </div>
      <div className="lg:sticky lg:top-24 lg:self-start">
        <Suspense fallback={<Skeleton className="h-[420px] rounded-block lg:h-[calc(100dvh-8rem)]" />}>
          <ScenarioMap scenario={s} activePosition={null} className="h-[420px] w-full lg:h-[calc(100dvh-8rem)]" />
        </Suspense>
      </div>
    </section>
  )
}
