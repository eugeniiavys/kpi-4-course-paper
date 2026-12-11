import { useState } from 'react'
import { SlidersHorizontal } from 'lucide-react'
import { useLocationsCatalog } from '@/features/locations/api/useLocationsCatalog'
import { useMeta } from '@/features/meta/api/useMeta'
import { PRICE_FILTER_LABELS } from '@/shared/lib/format'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { Pagination } from '@/shared/ui/Pagination'
import { Pills } from '@/shared/ui/Pills'
import { useCatalogParams } from '../useCatalogParams'
import { Chip, FilterGroup } from './Chip'
import { CardGridSkeleton, EmptyState } from './EmptyState'
import { LocationCardView } from './LocationCardView'
import { SearchBox } from './SearchBox'

const SORT = [
  { value: 'recommended', label: 'Рекомендовані' },
  { value: 'name', label: 'За назвою' },
] as const

const FILTER_KEYS = ['query', 'categories', 'districts', 'tags', 'price'] as const

/** Скільки категорій видно до «Показати всі». */
const CATEGORIES_COLLAPSED = 8

/**
 * Вкладка «Локації» (UI-12, U-16…U-19): пошук, фільтри категорій, районів, тегів атмосфери й ціни
 * (на мобільному — у висувній панелі), сортування і сторінки. Усі значення — у query-параметрах URL.
 */
export function LocationsTab() {
  const { get, getAll, page, update, toggle } = useCatalogParams()
  const meta = useMeta()
  const [filtersOpen, setFiltersOpen] = useState(false)
  const [allCategories, setAllCategories] = useState(false)
  const sort = get('sort') === 'name' ? 'name' : 'recommended'
  const filters = {
    query: get('query'),
    categories: getAll('categories'),
    districts: getAll('districts'),
    tags: getAll('tags'),
    price: getAll('price'),
  }
  const list = useLocationsCatalog({ ...filters, sort, page })
  const activeCount = filters.categories.length + filters.districts.length + filters.tags.length + filters.price.length
  const hasFilters = activeCount > 0 || Boolean(filters.query)
  const reset = () => update(Object.fromEntries(FILTER_KEYS.map((k) => [k, null])))
  const categories = meta.data?.categories ?? []
  // Згорнутий список: перші категорії плюс обрані, що стоять нижче, — щоб активний фільтр не ховався.
  const shownCategories = allCategories
    ? categories
    : categories.filter((c, i) => i < CATEGORIES_COLLAPSED || filters.categories.includes(c.code))
  const hiddenCategories = categories.length - shownCategories.length

  return (
    <div className="flex flex-col gap-5">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
        <SearchBox value={filters.query ?? ''} onChange={(query) => update({ query })} placeholder="Пошук за назвою або адресою" />
        <Button variant="outline" className="rounded-full lg:hidden" aria-expanded={filtersOpen} onClick={() => setFiltersOpen((v) => !v)}>
          <SlidersHorizontal /> Фільтри{activeCount > 0 && ` · ${activeCount}`}
        </Button>
      </div>

      <div className="grid gap-6 lg:grid-cols-[260px_1fr]">
        <aside aria-label="Фільтри локацій" className={cn('flex-col gap-6 rounded-block border border-border bg-card/70 p-5 lg:flex lg:self-start', filtersOpen ? 'flex' : 'hidden')}>
          <FilterGroup title="Ціна">
            <div className="flex flex-wrap gap-2">
              {PRICE_FILTER_LABELS.map((label, level) => (
                <Chip key={label} active={filters.price.includes(String(level))} onClick={() => toggle('price', String(level))}>{label}</Chip>
              ))}
            </div>
          </FilterGroup>
          <FilterGroup title="Атмосфера">
            <div className="flex flex-wrap gap-2">
              {meta.data?.atmosphereTags.map((t) => (
                <Chip key={t.code} active={filters.tags.includes(t.code)} onClick={() => toggle('tags', t.code)}>{t.name}</Chip>
              ))}
            </div>
          </FilterGroup>
          <FilterGroup title="Категорії">
            <div className="flex flex-col gap-1.5">
              {shownCategories.map((c) => (
                <Checkbox key={c.code} label={c.name} checked={filters.categories.includes(c.code)} onChange={() => toggle('categories', c.code)} />
              ))}
            </div>
            {(allCategories || hiddenCategories > 0) && (
              <button
                type="button"
                aria-expanded={allCategories}
                className="self-start text-sm font-medium text-cta hover:underline"
                onClick={() => setAllCategories((v) => !v)}
              >
                {allCategories ? 'Згорнути' : `Показати всі (+${hiddenCategories})`}
              </button>
            )}
          </FilterGroup>
          <FilterGroup title="Райони">
            <div className="flex flex-col gap-1.5">
              {meta.data?.districts.map((d) => (
                <Checkbox key={d.code} label={d.name.replace(/ район$/, '')} checked={filters.districts.includes(d.code)} onChange={() => toggle('districts', d.code)} />
              ))}
            </div>
          </FilterGroup>
          {hasFilters && (
            <Button variant="ghost" size="sm" className="self-start rounded-full" onClick={reset}>Скинути фільтри</Button>
          )}
        </aside>

        <div className="flex min-w-0 flex-col gap-5">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="text-sm text-muted-foreground" aria-live="polite">
              {list.data ? `Знайдено: ${list.data.total}` : ' '}
            </p>
            <Pills label="Сортування" value={sort} options={SORT} onChange={(v) => update({ sort: v === 'recommended' ? null : v })} />
          </div>
          {list.isPending && <CardGridSkeleton />}
          {list.isError && <EmptyState title="Не вдалося завантажити локації" hint="Спробуйте оновити сторінку трохи згодом." />}
          {list.data?.total === 0 && (
            <EmptyState
              title="Нічого не знайдено"
              hint="Спробуйте іншу назву або приберіть частину фільтрів."
              action={hasFilters && <Button variant="outline" className="rounded-full" onClick={reset}>Скинути фільтри</Button>}
            />
          )}
          {list.data && list.data.items.length > 0 && (
            <div className={cn('grid gap-5 sm:grid-cols-2 xl:grid-cols-3', list.isPlaceholderData && 'opacity-60')}>
              {list.data.items.map((item) => <LocationCardView key={item.id} item={item} />)}
            </div>
          )}
          {list.data && (
            <Pagination page={page} total={list.data.total} pageSize={list.data.pageSize} onChange={(p) => update({ page: String(p) })} />
          )}
        </div>
      </div>
    </div>
  )
}

function Checkbox({ label, checked, onChange }: { label: string; checked: boolean; onChange: () => void }) {
  return (
    <label className="flex cursor-pointer items-center gap-2 text-sm">
      <input type="checkbox" checked={checked} onChange={onChange} className="size-4 accent-[var(--accent)]" />
      {label}
    </label>
  )
}
