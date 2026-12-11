import { useDeferredValue, useState } from 'react'
import { Plus, Search, X } from 'lucide-react'
import { toast } from 'sonner'
import { useLocationSearch } from '@/features/locations/api/useLocationSearch'
import type { VenueItem } from '@/shared/api/types'
import { Button } from '@/shared/ui/button'
import { ConfirmDialog } from '@/shared/ui/ConfirmDialog'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { useVenueMutations, useVenues } from '../api/useVenues'

/** Картка майданчика: альтернативні назви-«пігулки» з видаленням і поле для нової назви. */
function VenueCard({ venue }: { venue: VenueItem }) {
  const { addAlias, deleteAlias, unmark } = useVenueMutations()
  const [alias, setAlias] = useState('')
  const [confirm, setConfirm] = useState(false)

  const onAdd = () =>
    addAlias.mutate(
      { venueId: venue.id, alias: alias.trim() },
      {
        onSuccess: () => {
          setAlias('')
          toast.success('Назву додано')
        },
        onError: (error) => toast.error(error.message),
      },
    )

  return (
    <article className="flex flex-col gap-3 rounded-card bg-card p-5 shadow-soft">
      <div className="flex items-start justify-between gap-2">
        <div>
          <h3 className="text-lg leading-tight">{venue.name}</h3>
          <p className="text-sm text-muted-foreground">{[venue.categoryName, venue.address].filter(Boolean).join(' · ')}</p>
        </div>
        <Button variant="ghost" size="sm" className="rounded-full" onClick={() => setConfirm(true)}>
          Прибрати
        </Button>
      </div>
      <ul className="flex flex-wrap gap-2" aria-label="Альтернативні назви">
        {venue.aliases.length === 0 && <li className="text-sm text-muted-foreground">Альтернативних назв немає</li>}
        {venue.aliases.map((a) => (
          <li key={a.id} className="flex items-center gap-1 rounded-full bg-secondary py-1 pr-1 pl-3 text-sm">
            {a.value}
            <button
              type="button"
              aria-label={`Видалити «${a.value}»`}
              className="grid size-6 place-items-center rounded-full hover:bg-card"
              disabled={deleteAlias.isPending}
              onClick={() => deleteAlias.mutate({ venueId: venue.id, aliasId: a.id })}
            >
              <X className="size-3.5" />
            </button>
          </li>
        ))}
      </ul>
      <form
        className="flex gap-2"
        onSubmit={(e) => {
          e.preventDefault()
          if (alias.trim().length >= 2) onAdd()
        }}
      >
        <Input placeholder="Нова назва, як пишуть в анонсах" aria-label={`Нова назва для ${venue.name}`} value={alias} onChange={(e) => setAlias(e.target.value)} />
        <Button type="submit" variant="outline" size="icon" className="shrink-0 rounded-full" aria-label="Додати назву" disabled={addAlias.isPending || alias.trim().length < 2}>
          <Plus />
        </Button>
      </form>
      <ConfirmDialog
        open={confirm}
        title="Прибрати з довідника?"
        description={`Події більше не зіставлятимуться з «${venue.name}». Сама локація лишиться.`}
        confirmLabel="Прибрати"
        busy={unmark.isPending}
        onConfirm={() => unmark.mutate(venue.id, { onSuccess: () => setConfirm(false) })}
        onClose={() => setConfirm(false)}
      />
    </article>
  )
}

/** Пошук локації, яку можна позначити майданчиком подій. */
function AddVenue({ existing }: { existing: Set<string> }) {
  const [query, setQuery] = useState('')
  const deferred = useDeferredValue(query.trim())
  const search = useLocationSearch(deferred, deferred.length >= 2)
  const { mark } = useVenueMutations()

  return (
    <div className="flex flex-col gap-2 rounded-card bg-card p-5 shadow-soft">
      <h3 className="text-lg">Додати майданчик</h3>
      <Input placeholder="Знайдіть локацію за назвою" aria-label="Пошук локації" value={query} onChange={(e) => setQuery(e.target.value)} />
      {deferred.length >= 2 && (
        <ul className="flex flex-col">
          {search.data?.items.filter((l) => !existing.has(l.id)).slice(0, 6).map((l) => (
            <li key={l.id} className="flex items-center justify-between gap-2 border-b border-border py-2 last:border-0">
              <span className="text-sm">
                {l.name} <span className="text-muted-foreground">· {l.categoryName}</span>
              </span>
              <Button
                size="sm"
                variant="outline"
                className="rounded-full"
                disabled={mark.isPending}
                onClick={() => mark.mutate(l.id, { onSuccess: () => toast.success(`«${l.name}» тепер майданчик`) })}
              >
                <Plus /> Додати
              </Button>
            </li>
          ))}
          {search.data?.items.length === 0 && <li className="text-sm text-muted-foreground">Нічого не знайдено</li>}
        </ul>
      )}
    </div>
  )
}

/** Довідник майданчиків (UI-15, A-26): локації з `is_venue` та їхні альтернативні назви для зіставлення подій. */
export function VenuesPanel() {
  const [query, setQuery] = useState('')
  const venues = useVenues(useDeferredValue(query.trim()))

  return (
    <div className="flex flex-col gap-4">
      <div className="relative md:w-80">
        <Search className="absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
        <Input placeholder="Пошук за назвою або аліасом" aria-label="Пошук майданчика" className="pl-9" value={query} onChange={(e) => setQuery(e.target.value)} />
      </div>
      {venues.isPending && <Skeleton className="h-40 rounded-card" />}
      <div className="grid gap-4 md:grid-cols-2">
        <AddVenue existing={new Set(venues.data?.map((v) => v.id))} />
        {venues.data?.map((v) => <VenueCard key={v.id} venue={v} />)}
      </div>
    </div>
  )
}
