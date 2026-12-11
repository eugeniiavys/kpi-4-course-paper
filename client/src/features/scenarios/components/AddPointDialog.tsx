import { useDeferredValue, useState } from 'react'
import { Search } from 'lucide-react'
import { useLocationSearch } from '@/features/locations/api/useLocationSearch'
import type { LocationSearchItem } from '@/shared/api/types'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/shared/ui/dialog'
import { Input } from '@/shared/ui/input'
import { PlacePhoto } from '@/shared/ui/PlacePhoto'
import { Skeleton } from '@/shared/ui/skeleton'

/** Додавання точки з каталогу локацій (U-11): пошук за назвою, вибір — точка стає останньою в сценарії. */
export function AddPointDialog({
  open,
  excludeIds,
  busy,
  onPick,
  onClose,
}: {
  open: boolean
  excludeIds: string[]
  busy: boolean
  onPick: (item: LocationSearchItem) => void
  onClose: () => void
}) {
  const [query, setQuery] = useState('')
  const deferred = useDeferredValue(query)
  const search = useLocationSearch(deferred, open)
  const items = search.data?.items.filter((i) => !excludeIds.includes(i.id)) ?? []

  return (
    <Dialog open={open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent>
        <DialogTitle className="pr-10 text-2xl">Додати місце</DialogTitle>
        <DialogDescription className="mt-1 text-muted-foreground">
          Місце стане останньою точкою; час переходів і підсумки перерахуються.
        </DialogDescription>
        <div className="relative mt-4">
          <Search className="absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
          <Input autoFocus placeholder="Назва місця" aria-label="Пошук місця" className="pl-9" value={query} onChange={(e) => setQuery(e.target.value)} />
        </div>
        <div className="mt-4 -mr-2 flex min-h-40 flex-col gap-2 overflow-y-auto pr-2">
          {search.isPending && [0, 1, 2].map((i) => <Skeleton key={i} className="h-16 rounded-card" />)}
          {search.isError && <p className="text-muted-foreground">Не вдалося виконати пошук.</p>}
          {search.isSuccess && items.length === 0 && <p className="text-muted-foreground">Нічого не знайдено.</p>}
          {items.map((item) => (
            <button
              key={item.id}
              type="button"
              disabled={busy}
              onClick={() => onPick(item)}
              className="flex items-center gap-3 rounded-card border border-border bg-card p-2 text-left transition hover:bg-accent disabled:opacity-50"
            >
              <PlacePhoto src={item.photoUrl} alt={item.name} icon={item.categoryIcon} className="size-14 shrink-0 rounded-control" />
              <span className="flex min-w-0 flex-col">
                <span className="truncate font-medium">{item.name}</span>
                <span className="truncate text-sm text-muted-foreground">
                  {item.categoryName} · {item.districtName}
                  {item.address ? ` · ${item.address}` : ''}
                </span>
              </span>
            </button>
          ))}
        </div>
      </DialogContent>
    </Dialog>
  )
}
