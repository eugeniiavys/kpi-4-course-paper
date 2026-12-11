import { useDeferredValue, useState } from 'react'
import { ExternalLink, Eye, EyeOff } from 'lucide-react'
import { toast } from 'sonner'
import type { AdminEventItem, EventStatus } from '@/shared/api/types'
import { formatDate, formatTime } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { Pills } from '@/shared/ui/Pills'
import { Skeleton } from '@/shared/ui/skeleton'
import { useAdminEvents, useEventVisibility } from './api/useAdminEvents'
import { AdminPageHeader } from './components/AdminPageHeader'
import { Pager } from './components/Pager'
import { SearchInput } from './components/SearchInput'
import { EVENT_STATUS_LABELS } from './labels'

const FILTERS = [
  { value: 'all', label: 'Усі' },
  { value: 'Published', label: 'Опубліковані' },
  { value: 'Hidden', label: 'Приховані' },
] as const

/** Рядок події: дата, назва, майданчик, посилання на першоджерело й перемикач видимості. */
function EventRow({ item }: { item: AdminEventItem }) {
  const { hide, unhide } = useEventVisibility()
  const busy = hide.isPending || unhide.isPending
  const onToggle = () => {
    const action = item.status === 'Hidden' ? unhide : hide
    action.mutate(item.id, {
      onSuccess: () => toast.success(item.status === 'Hidden' ? 'Подію повернуто' : 'Подію приховано'),
      onError: (error) => toast.error(error.message),
    })
  }
  return (
    <li className="flex flex-wrap items-center gap-3 border-b border-border py-3 last:border-0">
      <div className="w-24 shrink-0 text-sm tabular-nums">
        <div className="font-medium">{formatDate(item.startsAt)}</div>
        <div className="text-muted-foreground">{formatTime(item.startsAt)}</div>
      </div>
      <div className="min-w-0 flex-1">
        <p className="font-medium">{item.title}</p>
        <p className="text-sm text-muted-foreground">
          {item.venueName ?? 'майданчик не вказано'} · {EVENT_STATUS_LABELS[item.status]}
        </p>
      </div>
      {item.sourceUrl && (
        <a href={item.sourceUrl} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 text-sm text-cta hover:underline">
          Джерело <ExternalLink className="size-3.5" aria-hidden />
        </a>
      )}
      {item.status !== 'Cancelled' && (
        <Button variant="outline" size="sm" className="rounded-full" disabled={busy} onClick={onToggle}>
          {item.status === 'Hidden' ? (
            <>
              <Eye /> Повернути
            </>
          ) : (
            <>
              <EyeOff /> Приховати
            </>
          )}
        </Button>
      )}
    </li>
  )
}

/** Події (A-11): майбутні події з пошуком і фільтром; приховування без видалення — прихована подія не потрапляє в сценарії. */
export function AdminEventsPage() {
  const [query, setQuery] = useState('')
  const [status, setStatus] = useState<EventStatus | 'all'>('all')
  const [page, setPage] = useState(1)
  const events = useAdminEvents(useDeferredValue(query.trim()), status, page)

  return (
    <section>
      <AdminPageHeader title="Події" description="Майбутні події з усіх джерел. Приховані не потрапляють у сценарії." />
      <div className="flex flex-col gap-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Pills
            label="Статус"
            value={status}
            options={FILTERS}
            onChange={(v) => {
              setStatus(v)
              setPage(1)
            }}
          />
          <SearchInput
            placeholder="Назва події або майданчика"
            value={query}
            onChange={(v) => {
              setQuery(v)
              setPage(1)
            }}
          />
        </div>
        <div className="rounded-card bg-card p-4 shadow-soft md:p-5">
          {events.isPending ? (
            <Skeleton className="h-40 rounded-control" />
          ) : events.data?.items.length === 0 ? (
            <p className="py-6 text-center text-muted-foreground">Подій не знайдено</p>
          ) : (
            <ul>{events.data?.items.map((e) => <EventRow key={e.id} item={e} />)}</ul>
          )}
        </div>
        {events.data && <Pager page={page} pageSize={events.data.pageSize} total={events.data.total} onChange={setPage} />}
      </div>
    </section>
  )
}
