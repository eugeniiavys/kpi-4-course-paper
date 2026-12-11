import { Link } from 'react-router'
import { Clock, Copy, Eye, Globe, Wallet } from 'lucide-react'
import type { ScenarioCard } from '@/shared/api/types'
import { formatDate, formatDuration, formatPrice } from '@/shared/lib/format'
import { PlacePhoto } from '@/shared/ui/PlacePhoto'

/** Картка сценарію в списках «Мої сценарії» і каталозі: велике фото, назва, точки, підсумки. */
export function ScenarioCardView({ card, to, showStats }: { card: ScenarioCard; to: string; showStats?: boolean }) {
  return (
    <Link
      to={to}
      className="group flex flex-col overflow-hidden rounded-card border border-border bg-card shadow-soft transition hover:-translate-y-0.5 hover:shadow-soft-hover focus-visible:ring-[3px] focus-visible:ring-ring/50 focus-visible:outline-none"
    >
      <PlacePhoto src={card.coverPhotoUrl} alt="" icon={card.coverIcon} className="aspect-[16/9] w-full" />
      <div className="flex flex-1 flex-col gap-2 p-5">
        <p className="flex items-center gap-2 text-xs font-semibold tracking-widest text-muted-foreground uppercase">
          {formatDate(card.publishedAt ?? card.createdAt)}
          {!showStats && card.publicSlug && (
            <span className="inline-flex items-center gap-1 rounded-full bg-accent px-2 py-0.5 text-cta normal-case">
              <Globe className="size-3" aria-hidden /> {card.isInCatalog ? 'у каталозі' : 'за посиланням'}
            </span>
          )}
        </p>
        <h2 className="text-xl leading-tight">{card.title}</h2>
        {card.atmosphereText && <p className="line-clamp-2 text-sm text-muted-foreground">{card.atmosphereText}</p>}
        <p className="line-clamp-2 text-sm">{card.placeNames.join(' → ')}</p>
        <dl className="mt-auto flex flex-wrap gap-x-4 gap-y-1 pt-2 text-sm text-muted-foreground">
          <div className="flex items-center gap-1.5">
            <Clock className="size-4 text-cta" aria-hidden />
            <dt className="sr-only">Тривалість</dt>
            <dd className="tabular-nums">{formatDuration(card.totalMinutes)}</dd>
          </div>
          <div className="flex items-center gap-1.5">
            <Wallet className="size-4 text-cta" aria-hidden />
            <dt className="sr-only">Вартість на людину</dt>
            <dd className="tabular-nums">{formatPrice(card.totalCostUah)}</dd>
          </div>
          {showStats && (
            <>
              <div className="flex items-center gap-1.5">
                <Eye className="size-4" aria-hidden />
                <dt className="sr-only">Перегляди</dt>
                <dd className="tabular-nums">{card.viewsCount}</dd>
              </div>
              <div className="flex items-center gap-1.5">
                <Copy className="size-4" aria-hidden />
                <dt className="sr-only">Копіювання</dt>
                <dd className="tabular-nums">{card.copiesCount}</dd>
              </div>
            </>
          )}
        </dl>
      </div>
    </Link>
  )
}
