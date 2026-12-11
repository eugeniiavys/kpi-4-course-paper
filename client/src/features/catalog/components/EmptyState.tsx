import type { ReactNode } from 'react'
import { SearchX } from 'lucide-react'
import { Skeleton } from '@/shared/ui/skeleton'

/** Порожній стан списку з підказкою й необовʼязковою дією (напр. «Скинути фільтри»). */
export function EmptyState({ title, hint, action }: { title: string; hint?: string; action?: ReactNode }) {
  return (
    <div className="flex flex-col items-center gap-3 rounded-block border border-dashed border-border bg-card/60 px-6 py-14 text-center">
      <SearchX className="size-8 text-muted-foreground" aria-hidden />
      <p className="font-heading text-lg font-bold">{title}</p>
      {hint && <p className="max-w-md text-sm text-muted-foreground">{hint}</p>}
      {action}
    </div>
  )
}

/** Скелетони сітки карток на час завантаження. */
export function CardGridSkeleton({ count = 6 }: { count?: number }) {
  return (
    <div className="grid gap-5 sm:grid-cols-2 xl:grid-cols-3" aria-busy="true" aria-label="Завантаження">
      {Array.from({ length: count }, (_, i) => <Skeleton key={i} className="h-72 rounded-card" />)}
    </div>
  )
}
