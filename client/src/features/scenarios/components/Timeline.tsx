import { useState } from 'react'
import type * as React from 'react'
import { ArrowDown, ArrowUp, ExternalLink, Footprints, Info, MapPin, RefreshCw, Ticket, X } from 'lucide-react'
import { LocationDetailsDialog } from '@/features/locations/components/LocationDetailsDialog'
import type { Scenario, ScenarioPoint } from '@/shared/api/types'
import { formatDistance, formatDuration, formatPrice, formatTime } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { PhotoCountBadge } from '@/shared/ui/PhotoCountBadge'
import { PlacePhoto } from '@/shared/ui/PlacePhoto'
import { TagChips } from './TagChips'

/** Керування точками в режимі редагування (U-11): порядок кнопками ↑/↓ і видалення. */
export interface TimelineEdit {
  busy: boolean
  canRemove: boolean
  onMove: (index: number, to: number) => void
  onRemove: (index: number) => void
}

/**
 * Вертикальна часова лінія сценарію (UI-10): картки точок з номерованими колами на пунктирній лінії,
 * між картками — рядок пішого переходу. З `edit` — кнопки ↑/↓ і «Прибрати» на кожній картці.
 * «Детальніше» відкриває картку локації (для події — її майданчика) у модалці, не залишаючи сценарій.
 */
export function Timeline({
  scenario,
  onReplace,
  onHover,
  edit,
}: {
  scenario: Scenario
  onReplace?: (point: ScenarioPoint) => void
  onHover?: (position: number | null) => void
  edit?: TimelineEdit
}) {
  const last = scenario.points.length - 1
  const [details, setDetails] = useState<{ id: string; name: string } | null>(null)
  return (
    <>
      <ol className="relative flex flex-col">
      {scenario.points.map((point, i) => (
        <li key={point.id} className="relative pl-12" onMouseEnter={() => onHover?.(point.position)} onMouseLeave={() => onHover?.(null)}>
          <span aria-hidden className="absolute top-0 bottom-0 left-[15px] border-l-2 border-dashed border-cta/40" />
          {(i > 0 || point.walkMetersFromPrev > 0) && (
            <p className="flex items-center gap-1.5 py-3 text-sm text-muted-foreground">
              <Footprints className="size-4" aria-hidden />
              <span className="tabular-nums">
                {formatDuration(point.walkMinutesFromPrev)} · {formatDistance(point.walkMetersFromPrev)}
              </span>
              <span className="sr-only">пішки{i === 0 ? ' від старту' : ''}</span>
            </p>
          )}
          <span className="absolute left-0 mt-4 grid size-8 place-items-center rounded-full bg-cta font-heading text-sm font-extrabold text-cta-foreground shadow-soft">
            {i + 1}
          </span>
          <PointCard point={point} onReplace={onReplace}
            onDetails={point.place.locationId ? () => setDetails({ id: point.place.locationId!, name: point.place.name }) : undefined}>
            {edit && (
              <div className="flex gap-1" role="group" aria-label={`Порядок: ${point.place.name}`}>
                <Button variant="outline" size="icon" className="size-8 rounded-full" aria-label="Перемістити вище"
                  disabled={edit.busy || i === 0} onClick={() => edit.onMove(i, i - 1)}>
                  <ArrowUp />
                </Button>
                <Button variant="outline" size="icon" className="size-8 rounded-full" aria-label="Перемістити нижче"
                  disabled={edit.busy || i === last} onClick={() => edit.onMove(i, i + 1)}>
                  <ArrowDown />
                </Button>
                <Button variant="ghost" size="sm" className="rounded-full text-destructive"
                  disabled={edit.busy || !edit.canRemove} onClick={() => edit.onRemove(i)}
                  title={edit.canRemove ? undefined : 'У сценарії має бути щонайменше 2 точки'}>
                  <X /> Прибрати
                </Button>
              </div>
            )}
          </PointCard>
        </li>
      ))}
    </ol>
    <LocationDetailsDialog id={details?.id ?? null} name={details?.name} onClose={() => setDetails(null)} />
    </>
  )
}

function PointCard({
  point,
  onReplace,
  onDetails,
  children,
}: {
  point: ScenarioPoint
  onReplace?: (point: ScenarioPoint) => void
  onDetails?: () => void
  children?: React.ReactNode
}) {
  const { place } = point
  const isEvent = place.kind === 'event'
  const photoCount = place.photoUrls?.length ?? 0
  return (
    <article className="flex flex-col overflow-hidden rounded-card border border-border bg-card shadow-soft sm:flex-row">
      <div className="relative aspect-[16/9] w-full shrink-0 sm:aspect-auto sm:w-44">
        <PlacePhoto src={place.photoUrl} alt={place.name} icon={place.categoryIcon} className="absolute inset-0 size-full" />
        {photoCount > 1 && <PhotoCountBadge count={photoCount} />}
      </div>
      <div className="flex min-w-0 flex-1 flex-col gap-2 p-4">
        <p className="text-xs font-semibold tracking-widest text-muted-foreground uppercase tabular-nums">
          {formatTime(point.arriveAt)} · {formatDuration(point.stayMinutes)}
          {point.isFixedTime && <span className="ml-2 rounded-full bg-accent px-2 py-0.5 text-cta normal-case">подія</span>}
        </p>
        <h3 className="text-lg leading-tight">{place.name}</h3>
        <p className="text-sm text-muted-foreground">
          {place.categoryName} · {formatPrice(point.estCostUah)}
        </p>
        {place.address && (
          <p className="flex items-start gap-1 text-sm text-muted-foreground">
            <MapPin className="mt-0.5 size-3.5 shrink-0" aria-hidden />
            {place.address}
          </p>
        )}
        <TagChips codes={place.tags} />
        <div className="mt-1 flex flex-wrap gap-2">
          {onReplace && !isEvent && (
            <Button variant="outline" size="sm" className="rounded-full" onClick={() => onReplace(point)}>
              <RefreshCw /> Замінити
            </Button>
          )}
          {onDetails && (
            <Button variant="ghost" size="sm" className="rounded-full" onClick={onDetails}
              aria-label={isEvent ? `Детальніше про майданчик: ${place.name}` : undefined}>
              <Info /> Детальніше
            </Button>
          )}
          {isEvent && (place.ticketUrl ?? place.sourceUrl) && (
            <Button asChild variant="ghost" size="sm" className="rounded-full">
              <a href={place.ticketUrl ?? place.sourceUrl!} target="_blank" rel="noreferrer">
                <Ticket /> Першоджерело <ExternalLink />
              </a>
            </Button>
          )}
          {children}
        </div>
      </div>
    </article>
  )
}
