import { useDeferredValue, useState } from 'react'
import { Link } from 'react-router'
import { Search } from 'lucide-react'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { type MyScenariosFilter, useMyScenarios } from './api/useMyScenarios'
import { Pills } from '@/shared/ui/Pills'
import { ScenarioCardView } from './components/ScenarioCardView'

const PUBLISHED = [
  { value: 'all', label: 'Усі' },
  { value: 'published', label: 'Опубліковані' },
  { value: 'drafts', label: 'Неопубліковані' },
] as const

const SORT = [
  { value: 'newest', label: 'Спершу нові' },
  { value: 'oldest', label: 'Спершу старі' },
] as const

/** «Мої сценарії» (U-09, U-10): пошук за назвою, фільтр за публікацією, сортування за датою створення. */
export function MyScenariosPage() {
  const [search, setSearch] = useState('')
  const [published, setPublished] = useState<MyScenariosFilter['published']>('all')
  const [sort, setSort] = useState<MyScenariosFilter['sort']>('newest')
  const filter = { search: useDeferredValue(search), published, sort }
  const list = useMyScenarios(filter)
  const filtered = filter.search.trim() !== '' || published !== 'all'

  return (
    <section className="mx-auto flex max-w-[1200px] flex-col gap-6 px-4 py-12 sm:px-6">
      <header className="flex flex-col gap-2">
        <h1 className="text-3xl md:text-5xl">Мої сценарії</h1>
        <p className="text-muted-foreground">Збережені сценарії: редагуйте, публікуйте й відкривайте маршрут у картах.</p>
      </header>

      <div className="flex flex-col gap-3 md:flex-row md:items-center md:justify-between">
        <div className="relative md:w-80">
          <Search className="absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
          <Input placeholder="Пошук за назвою" aria-label="Пошук за назвою" className="pl-9" value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <div className="flex flex-wrap gap-3">
          <Pills label="Стан публікації" value={published} options={PUBLISHED} onChange={setPublished} />
          <Pills label="Сортування" value={sort} options={SORT} onChange={setSort} />
        </div>
      </div>

      {list.isPending && (
        <div className="grid gap-6 sm:grid-cols-2 lg:grid-cols-3">
          {[0, 1, 2].map((i) => <Skeleton key={i} className="h-80 rounded-card" />)}
        </div>
      )}
      {list.isError && <p className="text-muted-foreground">Не вдалося завантажити сценарії.</p>}
      {list.data?.length === 0 &&
        (filtered ? (
          <p className="text-muted-foreground">Нічого не знайдено за цими умовами.</p>
        ) : (
          <div className="flex flex-col items-start gap-4 rounded-card bg-card p-8 shadow-soft">
            <h2 className="text-2xl">Тут поки порожньо</h2>
            <p className="text-muted-foreground">Складіть сценарій за анкетою й натисніть «Зберегти».</p>
            <Button asChild variant="cta" className="rounded-full">
              <Link to="/plan">Створити сценарій</Link>
            </Button>
          </div>
        ))}
      {list.data && list.data.length > 0 && (
        <div className="grid gap-6 sm:grid-cols-2 lg:grid-cols-3">
          {list.data.map((card) => <ScenarioCardView key={card.id} card={card} to={`/scenarios/${card.id}`} />)}
        </div>
      )}
    </section>
  )
}
