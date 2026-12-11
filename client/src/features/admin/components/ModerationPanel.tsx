import { Skeleton } from '@/shared/ui/skeleton'
import { useModerationQueue } from '../api/useModeration'
import { useVenues } from '../api/useVenues'
import { ModerationCard } from './ModerationCard'

/** Черга модерації (A-19…A-24): події, які не можна було опублікувати автоматично. */
export function ModerationPanel() {
  const queue = useModerationQueue()
  const venues = useVenues()

  if (queue.isPending) return <Skeleton className="h-72 rounded-card" />
  if (queue.isError) return <p className="text-muted-foreground">Не вдалося завантажити чергу.</p>
  if (queue.data.length === 0) {
    return (
      <div className="rounded-card bg-card p-8 shadow-soft">
        <h2 className="text-2xl">Черга порожня</h2>
        <p className="mt-2 text-muted-foreground">Нові події з’являться тут після наступного збору джерел.</p>
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-muted-foreground">Очікують рішення: {queue.data.length}</p>
      {queue.data.map((item) => (
        <ModerationCard key={item.id} item={item} venues={venues.data ?? []} />
      ))}
    </div>
  )
}
