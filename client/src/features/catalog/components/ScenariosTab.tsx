import { useMeta } from '@/features/meta/api/useMeta'
import { type CatalogSort, type ScenarioCatalogFilters, useCatalog } from '@/features/scenarios/api/useCatalog'
import { ScenarioCardView } from '@/features/scenarios/components/ScenarioCardView'
import type { Interest } from '@/shared/api/types'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { Pagination } from '@/shared/ui/Pagination'
import { Pills } from '@/shared/ui/Pills'
import { useCatalogParams } from '../useCatalogParams'
import { SelectFilter } from './Chip'
import { CardGridSkeleton, EmptyState } from './EmptyState'

const SORT = [
  { value: 'date', label: 'Нові' },
  { value: 'popular', label: 'Популярні' },
] as const

const FILTER_KEYS = ['district', 'maxBudget', 'duration', 'interest'] as const

/**
 * Вкладка «Сценарії» (G-16): опубліковані в каталог сценарії з сортуванням за датою чи популярністю
 * та фільтрами району, бюджету, тривалості й інтересу. Картка веде на `/p/:slug`, де є «Скопіювати собі».
 */
export function ScenariosTab() {
  const { get, page, update } = useCatalogParams()
  const meta = useMeta()
  const sort: CatalogSort = get('sort') === 'popular' ? 'popular' : 'date'
  const filters: ScenarioCatalogFilters = {
    district: get('district'),
    maxBudget: get('maxBudget'),
    duration: get('duration'),
    interest: get('interest') as Interest | undefined,
  }
  const list = useCatalog(sort, page, filters)
  const hasFilters = FILTER_KEYS.some((k) => filters[k])
  const reset = () => update(Object.fromEntries(FILTER_KEYS.map((k) => [k, null])))
  const q = meta.data?.questionnaire

  return (
    <div className="flex flex-col gap-5">
      <div className="flex flex-col gap-3 rounded-block border border-border bg-card/70 p-4 sm:flex-row sm:flex-wrap sm:items-center">
        <Pills label="Сортування" value={sort} options={SORT} onChange={(v) => update({ sort: v === 'date' ? null : v })} />
        <SelectFilter label="Район" allLabel="Усі райони" value={filters.district}
          options={meta.data?.districts.map((d) => ({ value: d.code, label: d.name })) ?? []} onChange={(district) => update({ district })} />
        <SelectFilter label="Бюджет" allLabel="Будь-який бюджет" value={filters.maxBudget}
          options={q?.budgets.filter((b) => b.value != null).map((b) => ({ value: String(b.value), label: b.label })) ?? []}
          onChange={(maxBudget) => update({ maxBudget })} />
        <SelectFilter label="Тривалість" allLabel="Будь-яка тривалість" value={filters.duration}
          options={q?.durations.map((d) => ({ value: String(d.value), label: d.label })) ?? []} onChange={(duration) => update({ duration })} />
        <SelectFilter label="Інтерес" allLabel="Усі інтереси" value={filters.interest}
          options={q?.interests.map((i) => ({ value: i.value, label: i.label })) ?? []} onChange={(interest) => update({ interest })} />
        {hasFilters && <Button variant="ghost" size="sm" className="rounded-full" onClick={reset}>Скинути фільтри</Button>}
      </div>

      {list.isPending && <CardGridSkeleton count={3} />}
      {list.isError && <EmptyState title="Не вдалося завантажити сценарії" hint="Спробуйте оновити сторінку трохи згодом." />}
      {list.data?.total === 0 && (
        <EmptyState
          title={hasFilters ? 'Немає сценаріїв за цими умовами' : 'Поки ніхто не опублікував сценарій у каталозі'}
          hint="Створіть власний сценарій за анкетою й поділіться ним — він з’явиться тут."
          action={hasFilters && <Button variant="outline" className="rounded-full" onClick={reset}>Скинути фільтри</Button>}
        />
      )}
      {list.data && list.data.items.length > 0 && (
        <div className={cn('grid gap-5 sm:grid-cols-2 xl:grid-cols-3', list.isPlaceholderData && 'opacity-60')}>
          {list.data.items.map((card) => <ScenarioCardView key={card.id} card={card} to={`/p/${card.publicSlug}`} showStats />)}
        </div>
      )}
      {list.data && <Pagination page={page} total={list.data.total} pageSize={list.data.pageSize} onChange={(p) => update({ page: String(p) })} />}
    </div>
  )
}
