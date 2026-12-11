import { useEvents, type EventFilters } from '@/features/events/api/useEvents'
import { useMeta } from '@/features/meta/api/useMeta'
import type { Interest } from '@/shared/api/types'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Pagination } from '@/shared/ui/Pagination'
import { useCatalogParams } from '../useCatalogParams'
import { Chip, SelectFilter } from './Chip'
import { CardGridSkeleton, EmptyState } from './EmptyState'
import { EventCardView } from './EventCardView'
import { SearchBox } from './SearchBox'

const WHEN = [
  { value: 'today', label: 'Сьогодні' },
  { value: 'weekend', label: 'Вихідні' },
] as const

const PRICE = [
  { value: 'free', label: 'Безкоштовно' },
  { value: 'paid', label: 'Платно' },
] as const

const FILTER_KEYS = ['query', 'when', 'date', 'interest', 'district', 'price'] as const

/**
 * Вкладка «Події» (U-17, U-18): лише майбутні опубліковані події з фільтрами дати (сьогодні / вихідні / день),
 * інтересу, району й ціни та пошуком; у картці — посилання на першоджерело.
 */
export function EventsTab() {
  const { get, page, update } = useCatalogParams()
  const meta = useMeta()
  const filters: EventFilters = {
    query: get('query'),
    when: get('when') as EventFilters['when'],
    date: get('date'),
    interest: get('interest') as Interest | undefined,
    district: get('district'),
    price: get('price') as EventFilters['price'],
  }
  const list = useEvents({ ...filters, page })
  const hasFilters = FILTER_KEYS.some((k) => filters[k])
  const reset = () => update(Object.fromEntries(FILTER_KEYS.map((k) => [k, null])))

  return (
    <div className="flex flex-col gap-5">
      <SearchBox value={filters.query ?? ''} onChange={(query) => update({ query })} placeholder="Пошук події або майданчика" />

      <div className="flex flex-col gap-3 rounded-block border border-border bg-card/70 p-4">
        <div className="flex flex-wrap items-center gap-2">
          {WHEN.map((w) => (
            <Chip key={w.value} active={filters.when === w.value} onClick={() => update({ when: filters.when === w.value ? null : w.value, date: null })}>
              {w.label}
            </Chip>
          ))}
          <label className="flex items-center gap-2 text-sm">
            <span className="sr-only">Дата</span>
            <Input type="date" value={filters.date ?? ''} className="h-9 w-auto rounded-full"
              onChange={(e) => update({ date: e.target.value || null, when: e.target.value ? 'date' : null })} />
          </label>
          <span className="mx-1 hidden h-6 w-px bg-border sm:block" aria-hidden />
          {PRICE.map((p) => (
            <Chip key={p.value} active={filters.price === p.value} onClick={() => update({ price: filters.price === p.value ? null : p.value })}>
              {p.label}
            </Chip>
          ))}
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {meta.data?.questionnaire.interests.map((i) => (
            <Chip key={i.value} active={filters.interest === i.value} onClick={() => update({ interest: filters.interest === i.value ? null : i.value })}>
              {i.label}
            </Chip>
          ))}
          <SelectFilter label="Район" allLabel="Усі райони" value={filters.district}
            options={meta.data?.districts.map((d) => ({ value: d.code, label: d.name })) ?? []}
            onChange={(district) => update({ district })} />
          {hasFilters && <Button variant="ghost" size="sm" className="rounded-full" onClick={reset}>Скинути фільтри</Button>}
        </div>
      </div>

      <p className="text-sm text-muted-foreground" aria-live="polite">{list.data ? `Знайдено: ${list.data.total}` : ' '}</p>
      {list.isPending && <CardGridSkeleton />}
      {list.isError && <EmptyState title="Не вдалося завантажити події" hint="Спробуйте оновити сторінку трохи згодом." />}
      {list.data?.total === 0 && (
        <EmptyState
          title="Подій не знайдено"
          hint="Найближчим часом за цими умовами нічого немає. Спробуйте інший день або приберіть фільтри."
          action={hasFilters && <Button variant="outline" className="rounded-full" onClick={reset}>Скинути фільтри</Button>}
        />
      )}
      {list.data && list.data.items.length > 0 && (
        <div className={cn('grid gap-5 sm:grid-cols-2 xl:grid-cols-3', list.isPlaceholderData && 'opacity-60')}>
          {list.data.items.map((item) => <EventCardView key={item.id} item={item} />)}
        </div>
      )}
      {list.data && <Pagination page={page} total={list.data.total} pageSize={list.data.pageSize} onChange={(p) => update({ page: String(p) })} />}
    </div>
  )
}
