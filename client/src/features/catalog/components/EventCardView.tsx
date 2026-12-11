import { Link } from 'react-router'
import { CalendarDays, ExternalLink, MapPin, Ticket } from 'lucide-react'
import type { EventItem } from '@/shared/api/types'
import { formatDate, formatEventPrice, formatTime } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { PlacePhoto } from '@/shared/ui/PlacePhoto'

/**
 * Картка події: фото, дата й час, назва, майданчик (з переходом на його картку), ціна,
 * кнопки «Квитки» і «Першоджерело» (NFR-26) — лише якщо посилання є.
 */
export function EventCardView({ item }: { item: EventItem }) {
  const price = formatEventPrice(item.priceMin, item.priceMax)
  const venueName = item.venue?.name ?? item.venueName
  return (
    <article className="flex flex-col overflow-hidden rounded-card border border-border bg-card shadow-soft">
      <div className="relative aspect-[16/10] w-full">
        <PlacePhoto src={item.imageUrl ?? item.venue?.photoUrl} alt="" icon="ticket" className="absolute inset-0 size-full" />
        <span className="absolute top-3 left-3 flex items-center gap-1 rounded-full bg-card/85 px-2.5 py-1 text-xs font-semibold backdrop-blur-sm tabular-nums">
          <CalendarDays className="size-3.5 text-cta" aria-hidden /> {formatDate(item.startsAt)}, {formatTime(item.startsAt)}
        </span>
      </div>
      <div className="flex flex-1 flex-col gap-2 p-5">
        <h3 className="text-lg leading-tight">{item.title}</h3>
        {venueName && (
          <p className="flex items-start gap-1 text-sm text-muted-foreground">
            <MapPin className="mt-0.5 size-3.5 shrink-0" aria-hidden />
            {item.venue ? (
              <Link to={`/locations/${item.venue.id}`} className="underline-offset-4 hover:text-foreground hover:underline">
                {venueName}{item.venue.districtName && ` · ${item.venue.districtName.replace(/ район$/, '')}`}
              </Link>
            ) : (
              venueName
            )}
          </p>
        )}
        {price && <p className="text-sm font-medium">{price}</p>}
        <div className="mt-auto flex flex-wrap gap-2 pt-2">
          {item.ticketUrl && (
            <Button asChild variant="cta" size="sm" className="rounded-full">
              <a href={item.ticketUrl} target="_blank" rel="noopener noreferrer"><Ticket /> Квитки</a>
            </Button>
          )}
          {item.sourceUrl && item.sourceUrl !== item.ticketUrl && (
            <Button asChild variant="outline" size="sm" className="rounded-full">
              <a href={item.sourceUrl} target="_blank" rel="noopener noreferrer">Першоджерело <ExternalLink /></a>
            </Button>
          )}
        </div>
      </div>
    </article>
  )
}
