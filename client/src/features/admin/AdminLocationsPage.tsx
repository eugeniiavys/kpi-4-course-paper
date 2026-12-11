import { useDeferredValue, useState } from 'react'
import { Link } from 'react-router'
import { ImageOff, Plus } from 'lucide-react'
import { toast } from 'sonner'
import type { AdminLocationItem, LocationStatus } from '@/shared/api/types'
import { formatDate } from '@/shared/lib/format'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { Pills } from '@/shared/ui/Pills'
import { Skeleton } from '@/shared/ui/skeleton'
import { useAdminLocations, usePublishLocations, useSetLocationStatus } from './api/useAdminLocations'
import { AdminPageHeader } from './components/AdminPageHeader'
import { Pager } from './components/Pager'
import { SearchInput } from './components/SearchInput'
import { LOCATION_STATUS_LABELS } from './labels'

const STATUSES: LocationStatus[] = ['Pending', 'Published', 'Rejected']

const STATUS_STYLES: Record<LocationStatus, string> = {
  Pending: 'bg-accent text-foreground',
  Published: 'bg-primary text-primary-foreground',
  Rejected: 'bg-muted text-muted-foreground',
}

/** Рядок таблиці: позначка для масової дії, фото, назва з посиланням на редагування й вибір статусу. */
function LocationRow({ item, checked, onCheck }: { item: AdminLocationItem; checked: boolean; onCheck: (checked: boolean) => void }) {
  const setStatus = useSetLocationStatus()
  return (
    <li className="flex flex-wrap items-center gap-3 border-b border-border py-3 last:border-0 sm:flex-nowrap">
      <input type="checkbox" className="size-4 shrink-0 accent-primary" aria-label={`Обрати «${item.name}»`} checked={checked} onChange={(e) => onCheck(e.target.checked)} />
      {item.photoUrl ? (
        <img src={item.photoUrl} alt="" className="size-12 shrink-0 rounded-control object-cover" loading="lazy" />
      ) : (
        <span className="grid size-12 shrink-0 place-items-center rounded-control bg-secondary text-muted-foreground">
          <ImageOff className="size-4" aria-hidden />
        </span>
      )}
      <div className="min-w-40 flex-1">
        <Link to={`/admin/locations/${item.id}`} className="font-medium hover:underline">
          {item.name}
        </Link>
        <p className="truncate text-sm text-muted-foreground">
          {[item.categoryName, item.districtName, item.address].filter(Boolean).join(' · ')}
        </p>
        <p className="text-xs text-muted-foreground">
          {item.source === 'Manual' ? 'Вручну' : 'OSM'}
          {item.isVenue && ' · майданчик'} · змінено {formatDate(item.updatedAt)}
        </p>
      </div>
      <select
        aria-label={`Статус «${item.name}»`}
        className={cn('ml-auto h-9 shrink-0 rounded-full border-0 px-3 text-sm font-medium', STATUS_STYLES[item.status])}
        value={item.status}
        disabled={setStatus.isPending}
        onChange={(e) =>
          setStatus.mutate(
            { id: item.id, status: e.target.value as LocationStatus },
            {
              onSuccess: () => toast.success(`«${item.name}»: ${LOCATION_STATUS_LABELS[e.target.value as LocationStatus].toLowerCase()}`),
              onError: (error) => toast.error(error.message),
            },
          )
        }
      >
        {STATUSES.map((s) => (
          <option key={s} value={s}>
            {LOCATION_STATUS_LABELS[s]}
          </option>
        ))}
      </select>
    </li>
  )
}

/**
 * Локації за статусом (spec §4.4d, A-09…A-11): фільтр «На перевірці / Опубліковано / Відхилено», пошук,
 * ручна зміна статусу, масова дія «Опублікувати вибрані» й перехід до додавання місця вручну.
 */
export function AdminLocationsPage() {
  const [status, setStatus] = useState<LocationStatus | 'all'>('Pending')
  const [query, setQuery] = useState('')
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const deferred = useDeferredValue(query.trim())
  const locations = useAdminLocations({ status, query: deferred, page })
  const publish = usePublishLocations()
  const counts = locations.data?.counts

  const reset = () => {
    setPage(1)
    setSelected(new Set())
  }

  const options = [
    { value: 'Pending' as const, label: `На перевірці${counts ? ` · ${counts.pending}` : ''}` },
    { value: 'Published' as const, label: `Опубліковано${counts ? ` · ${counts.published}` : ''}` },
    { value: 'Rejected' as const, label: `Відхилено${counts ? ` · ${counts.rejected}` : ''}` },
    { value: 'all' as const, label: 'Усі' },
  ]

  const items = locations.data?.items ?? []
  const allChecked = items.length > 0 && items.every((i) => selected.has(i.id))

  const onPublish = () =>
    publish.mutate([...selected], {
      onSuccess: (r) => {
        toast.success(`Опубліковано локацій: ${r.published}`)
        setSelected(new Set())
      },
      onError: (error) => toast.error(error.message),
    })

  return (
    <section>
      <AdminPageHeader
        title="Локації"
        description="Перевірка імпортованих з OSM місць, ручні зміни статусу й картки."
        actions={
          <Button asChild className="rounded-full">
            <Link to="/admin/locations/new">
              <Plus /> Додати місце
            </Link>
          </Button>
        }
      />
      <div className="flex flex-col gap-4">
        <Pills
          label="Статус"
          value={status}
          options={options}
          onChange={(v) => {
            setStatus(v)
            reset()
          }}
        />
        <div className="flex flex-wrap items-center justify-between gap-3">
          <SearchInput
            placeholder="Пошук за назвою або адресою"
            value={query}
            onChange={(v) => {
              setQuery(v)
              reset()
            }}
          />
          <Button className="rounded-full" disabled={selected.size === 0 || publish.isPending} onClick={onPublish}>
            Опублікувати вибрані{selected.size > 0 && ` (${selected.size})`}
          </Button>
        </div>

        <div className="rounded-card bg-card p-4 shadow-soft md:p-5">
          {locations.isPending ? (
            <div className="flex flex-col gap-3">
              {[0, 1, 2, 3].map((i) => (
                <Skeleton key={i} className="h-14 rounded-control" />
              ))}
            </div>
          ) : items.length === 0 ? (
            <p className="py-6 text-center text-muted-foreground">Нічого не знайдено</p>
          ) : (
            <>
              <label className="flex items-center gap-3 border-b border-border pb-3 text-sm text-muted-foreground">
                <input
                  type="checkbox"
                  className="size-4 accent-primary"
                  checked={allChecked}
                  onChange={(e) => setSelected(e.target.checked ? new Set(items.map((i) => i.id)) : new Set())}
                />
                Обрати всі на сторінці · знайдено {locations.data?.total}
              </label>
              <ul>
                {items.map((item) => (
                  <LocationRow
                    key={item.id}
                    item={item}
                    checked={selected.has(item.id)}
                    onCheck={(checked) =>
                      setSelected((prev) => {
                        const next = new Set(prev)
                        if (checked) next.add(item.id)
                        else next.delete(item.id)
                        return next
                      })
                    }
                  />
                ))}
              </ul>
            </>
          )}
        </div>
        {locations.data && (
          <Pager
            page={page}
            pageSize={locations.data.pageSize}
            total={locations.data.total}
            onChange={(p) => {
              setPage(p)
              setSelected(new Set())
            }}
          />
        )}
      </div>
    </section>
  )
}
