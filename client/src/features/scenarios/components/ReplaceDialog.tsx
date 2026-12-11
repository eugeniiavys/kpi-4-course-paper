import { Footprints } from 'lucide-react'
import { toast } from 'sonner'
import type { ScenarioPoint } from '@/shared/api/types'
import { formatDuration, formatPrice } from '@/shared/lib/format'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/shared/ui/dialog'
import { PlacePhoto } from '@/shared/ui/PlacePhoto'
import { Skeleton } from '@/shared/ui/skeleton'
import { useAlternatives } from '../api/useAlternatives'
import { useReplacePoint } from '../api/useReplacePoint'

/** Вікно заміни точки (G-13, G-14): до 5 альтернатив поруч за тими ж параметрами анкети. */
export function ReplaceDialog({
  scenarioId,
  point,
  onClose,
}: {
  scenarioId: string
  point: ScenarioPoint | null
  onClose: () => void
}) {
  const alternatives = useAlternatives(scenarioId, point?.position ?? null)
  const replace = useReplacePoint(scenarioId)

  const pick = (locationId: string, name: string) => {
    if (!point) return
    replace.mutate(
      { position: point.position, locationId },
      {
        onSuccess: () => {
          toast.success(`Замінено на «${name}»`)
          onClose()
        },
        onError: () => toast.error('Не вдалося замінити точку'),
      },
    )
  }

  return (
    <Dialog open={point !== null} onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogTitle className="pr-10 text-2xl">Замінити «{point?.place.name}»</DialogTitle>
        <DialogDescription className="mt-1 text-muted-foreground">
          Місця поруч, що пасують до вашої анкети. Час і маршрут перерахуються.
        </DialogDescription>
        <div className="mt-5 -mr-2 flex flex-col gap-3 overflow-y-auto pr-2">
          {alternatives.isPending &&
            [0, 1, 2].map((i) => <Skeleton key={i} className="h-20 rounded-card" />)}
          {alternatives.isError && <p className="text-muted-foreground">Не вдалося завантажити альтернативи.</p>}
          {alternatives.data?.length === 0 && (
            <p className="text-muted-foreground">Поруч немає інших відкритих місць, що пасують за бюджетом і часом.</p>
          )}
          {alternatives.data?.map((a) => (
            <button
              key={a.place.id}
              type="button"
              disabled={replace.isPending}
              onClick={() => pick(a.place.id, a.place.name)}
              className="flex items-center gap-3 rounded-card border border-border bg-card p-2 text-left transition hover:bg-accent disabled:opacity-50"
            >
              <PlacePhoto src={a.place.photoUrl} alt={a.place.name} icon={a.place.categoryIcon} className="size-16 shrink-0 rounded-control" />
              <span className="flex min-w-0 flex-col">
                <span className="font-heading font-bold">{a.place.name}</span>
                <span className="text-sm text-muted-foreground">
                  {a.place.categoryName} · {formatPrice(a.estCostUah)}
                </span>
                <span className="flex items-center gap-1 text-xs text-muted-foreground tabular-nums">
                  <Footprints className="size-3.5" aria-hidden /> {formatDuration(a.walkMinutesFromPrev)} від попередньої
                  {a.walkMinutesToNext !== null && ` · ${formatDuration(a.walkMinutesToNext)} до наступної`}
                </span>
              </span>
            </button>
          ))}
        </div>
      </DialogContent>
    </Dialog>
  )
}
