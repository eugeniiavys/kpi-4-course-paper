import { Link } from 'react-router'
import { ArrowRight, MapPin } from 'lucide-react'
import { TagChips } from '@/features/scenarios/components/TagChips'
import type { LocationSearchItem } from '@/shared/api/types'
import { formatPrice, PRICE_LEVELS } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { PhotoCountBadge } from '@/shared/ui/PhotoCountBadge'
import { PlacePhoto } from '@/shared/ui/PlacePhoto'

/** Картка локації в каталозі: велике фото (з бейджем «N фото»), категорія й район, назва, адреса, теги, ціна, «Детальніше». */
export function LocationCardView({ item }: { item: LocationSearchItem }) {
  const to = `/locations/${item.id}`
  return (
    <article className="flex flex-col overflow-hidden rounded-card border border-border bg-card shadow-soft transition hover:-translate-y-0.5 hover:shadow-soft-hover">
      <Link to={to} tabIndex={-1} aria-hidden className="relative block aspect-[16/10] w-full">
        <PlacePhoto src={item.photoUrl} alt="" icon={item.categoryIcon} className="absolute inset-0 size-full" />
        {item.photoCount > 1 && <PhotoCountBadge count={item.photoCount} />}
      </Link>
      <div className="flex flex-1 flex-col gap-2 p-5">
        <p className="text-xs font-semibold tracking-widest text-muted-foreground uppercase">
          {item.categoryName} · {item.districtName.replace(/ район$/, '')}
        </p>
        <h3 className="text-lg leading-tight">{item.name}</h3>
        {item.address && (
          <p className="flex items-start gap-1 text-sm text-muted-foreground">
            <MapPin className="mt-0.5 size-3.5 shrink-0" aria-hidden /> {item.address}
          </p>
        )}
        <TagChips codes={item.tags.slice(0, 4)} />
        <div className="mt-auto flex items-center justify-between gap-2 pt-2">
          <span className="text-sm text-muted-foreground">
            {item.avgCheckUah ? `≈ ${formatPrice(item.avgCheckUah)}` : PRICE_LEVELS[item.priceLevel]}
          </span>
          <Button asChild variant="outline" size="sm" className="rounded-full">
            <Link to={to} aria-label={`Детальніше: ${item.name}`}>
              Детальніше <ArrowRight />
            </Link>
          </Button>
        </div>
      </div>
    </article>
  )
}
