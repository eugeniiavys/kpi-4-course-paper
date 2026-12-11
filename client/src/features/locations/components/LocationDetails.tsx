import type { ReactNode } from 'react'
import { CalendarDays, Clock, ExternalLink, Hourglass, MapPin, Ticket, Wallet } from 'lucide-react'
import { TagChips } from '@/features/scenarios/components/TagChips'
import type { LocationCard, UpcomingEvent } from '@/shared/api/types'
import { formatDate, formatDuration, formatEventPrice, formatPrice, formatTime, PRICE_LEVELS } from '@/shared/lib/format'
import { PhotoCarousel } from '@/shared/ui/PhotoCarousel'
import { Skeleton } from '@/shared/ui/skeleton'
import { useLocation } from '../api/useLocation'
import { ExternalLinks } from './ExternalLinks'

/**
 * Перегляд «Детальніше» про локацію — однаковий на сторінці `/locations/:id` і в модалці зі сценарію:
 * карусель усіх фото, зовнішні посилання, опис, адреса й район, графік, середній чек, час візиту, теги атмосфери
 * та найближчі опубліковані події на майданчику. `aside` — додатковий вміст під інформацією (напр. міні-карта).
 */
export function LocationDetails({ id, heading = 'h1', aside }: { id: string; heading?: 'h1' | 'h2'; aside?: (l: LocationCard) => ReactNode }) {
  const location = useLocation(id)

  if (location.isPending) {
    return (
      <div className="flex flex-col gap-4" aria-busy="true">
        <Skeleton className="aspect-[16/9] w-full rounded-block" />
        <Skeleton className="h-8 w-2/3" />
        <Skeleton className="h-4 w-1/2" />
      </div>
    )
  }

  if (location.isError) {
    return <p className="py-16 text-center text-muted-foreground">Локацію не знайдено або її приховано.</p>
  }

  const l = location.data
  const Heading = heading
  return (
    <div className="flex flex-col gap-6">
      <PhotoCarousel photos={l.photoUrls} alt={l.name} icon={l.categoryIcon} />

      <header className="flex flex-col gap-2">
        <p className="text-xs font-semibold tracking-widest text-muted-foreground uppercase">
          {l.category.name} · {l.district.name}
        </p>
        <Heading className={heading === 'h1' ? 'text-3xl md:text-4xl' : 'text-2xl'}>{l.name}</Heading>
        <TagChips codes={l.tags.filter((t) => t.confidence >= 0.5).map((t) => t.code)} />
      </header>

      <ExternalLinks websiteUrl={l.websiteUrl} instagramUrl={l.instagramUrl} lat={l.lat} lng={l.lng} />

      {l.description && <p className="text-base leading-relaxed md:text-lg">{l.description}</p>}

      <dl className="grid gap-3 text-sm sm:grid-cols-2">
        <Fact icon={<MapPin />} label="Адреса">
          {l.address ? `${l.address}, ${l.district.name}` : l.district.name}
        </Fact>
        <Fact icon={<Clock />} label="Графік роботи">{l.openingHours ?? 'невідомий'}</Fact>
        <Fact icon={<Wallet />} label="Середній чек">
          {l.avgCheckUah ? formatPrice(l.avgCheckUah) : PRICE_LEVELS[l.priceLevel]}
        </Fact>
        <Fact icon={<Hourglass />} label="Рекомендований час візиту">{formatDuration(l.visitMinutes)}</Fact>
      </dl>

      {aside?.(l)}

      {l.upcomingEvents.length > 0 && <UpcomingEvents events={l.upcomingEvents} />}
    </div>
  )
}

function Fact({ icon, label, children }: { icon: ReactNode; label: string; children: ReactNode }) {
  return (
    <div className="flex gap-2.5">
      <span aria-hidden className="mt-0.5 text-cta [&_svg]:size-4">{icon}</span>
      <div>
        <dt className="text-xs text-muted-foreground">{label}</dt>
        <dd>{children}</dd>
      </div>
    </div>
  )
}

function UpcomingEvents({ events }: { events: UpcomingEvent[] }) {
  return (
    <section className="flex flex-col gap-3">
      <h3 className="flex items-center gap-2 text-lg">
        <CalendarDays className="size-5 text-cta" aria-hidden /> Найближчі події тут
      </h3>
      <ul className="flex flex-col gap-2">
        {events.map((e) => {
          const link = e.ticketUrl ?? e.sourceUrl
          const price = formatEventPrice(e.priceMin, e.priceMax)
          return (
            <li key={e.id} className="flex flex-wrap items-center justify-between gap-2 rounded-card border border-border bg-card px-4 py-3">
              <div className="min-w-0">
                <p className="font-medium">{e.title}</p>
                <p className="text-sm text-muted-foreground tabular-nums">
                  {formatDate(e.startsAt)}, {formatTime(e.startsAt)}
                  {price && ` · ${price}`}
                </p>
              </div>
              {link && (
                <a href={link} target="_blank" rel="noopener noreferrer"
                  className="flex items-center gap-1 text-sm font-medium text-cta underline-offset-4 hover:underline">
                  <Ticket className="size-4" aria-hidden /> {e.ticketUrl ? 'Квитки' : 'Джерело'} <ExternalLink className="size-3.5" aria-hidden />
                </a>
              )}
            </li>
          )
        })}
      </ul>
    </section>
  )
}
