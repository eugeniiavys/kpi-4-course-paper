import { MapPin } from 'lucide-react'

// Крива маршруту проходить через точки POINTS: кінці сегментів Безьє збігаються з ними.
const ROUTE = 'M40 372 C 58 310, 68 272, 96 246 C 142 204, 228 232, 274 178 C 306 140, 304 98, 346 62'

const POINTS = { start: { x: 96, y: 246 }, active: { x: 274, y: 178 }, end: { x: 346, y: 62 } }

/**
 * Декоративна картка-прев'ю маршруту для hero-секції головної: стилізована SVG-карта з пунктирним маршрутом,
 * плашками «Сьогодні» й «Наступна точка» та бейджем тривалості. Без Leaflet і мережевих запитів —
 * лише ілюстрація, тому для скрінрідерів це одне зображення з підписом.
 */
export function HeroRoutePreviewCard() {
  return (
    <div className="relative mx-auto w-full max-w-[460px]">
      <div aria-hidden className="pointer-events-none absolute top-1/4 -left-10 -z-10 size-72 rounded-full bg-map-glow blur-3xl" />

      <div
        role="img"
        aria-label="Приклад сценарію: прогулянка Києвом, 5 місць за 7 годин, наступна точка — Андріївський узвіз"
        className="relative aspect-[10/9] rounded-[28px] bg-card p-3 shadow-hero-card transition-transform duration-500 sm:rotate-[2deg] sm:hover:-translate-y-1 sm:hover:rotate-0"
      >
        <div aria-hidden className="relative size-full overflow-hidden rounded-[20px] bg-map-land">
          <svg viewBox="0 0 400 360" preserveAspectRatio="xMidYMid slice" className="absolute inset-0 size-full">
            <g className="fill-map-park">
              <path d="M228 18 L330 6 L352 92 L250 108 Z" />
              <path d="M14 136 L118 118 L132 196 L26 214 Z" />
              <path d="M262 238 L376 222 L392 318 L280 334 Z" />
            </g>
            <g className="stroke-map-road" strokeLinecap="round" fill="none">
              <path d="M-20 96 L420 22" strokeWidth="14" />
              <path d="M-20 300 L420 196" strokeWidth="16" />
              <path d="M150 -20 L210 380" strokeWidth="12" />
            </g>
            <g className="stroke-map-road-light" strokeLinecap="round" fill="none">
              <path d="M-20 226 L250 -20" strokeWidth="8" />
              <path d="M60 380 L420 120" strokeWidth="9" />
              <path d="M300 -20 L340 380" strokeWidth="7" />
              <path d="M-20 160 L420 150" strokeWidth="6" />
            </g>

            <path
              d={ROUTE}
              fill="none"
              className="stroke-map-ink"
              strokeWidth="3"
              strokeDasharray="6 7"
              strokeLinecap="round"
            />

            {[POINTS.start, POINTS.end].map(({ x, y }) => (
              <circle key={`${x}-${y}`} cx={x} cy={y} r="7" className="fill-map-ink stroke-card" strokeWidth="2.5" />
            ))}
            <circle cx={POINTS.active.x} cy={POINTS.active.y} r="22" className="fill-map-pin" opacity="0.18" />
            <circle cx={POINTS.active.x} cy={POINTS.active.y} r="12" className="fill-map-pin stroke-card" strokeWidth="2.5" />
            <circle cx={POINTS.active.x} cy={POINTS.active.y} r="4.5" className="fill-card" />
          </svg>

          <div className="absolute top-4 left-4 rounded-2xl bg-card/95 px-4 py-3 shadow-sm">
            <p className="text-[10px] font-semibold tracking-wider text-neutral-400 uppercase">Сьогодні</p>
            <p className="text-sm font-bold text-map-ink sm:text-base">Прогулянка Києвом</p>
          </div>

          <div className="absolute inset-x-3.5 bottom-3.5 flex items-center justify-between gap-3 rounded-2xl bg-map-ink px-4 py-3">
            <div className="flex min-w-0 items-center gap-3">
              <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-map-pin">
                <MapPin className="size-5 text-primary-foreground" />
              </span>
              <div className="min-w-0">
                <p className="text-[11px] text-primary-foreground/60">Наступна точка</p>
                <p className="truncate text-sm font-bold text-primary-foreground sm:text-base">Андріївський узвіз</p>
              </div>
            </div>
            <span className="shrink-0 text-xs font-semibold text-primary-foreground/90">12 хв</span>
          </div>
        </div>

        <span
          aria-hidden
          className="absolute bottom-[76px] -left-1 z-20 -rotate-6 rounded-full bg-map-badge px-4 py-1.5 text-xs font-bold whitespace-nowrap text-map-ink shadow-md sm:-left-3"
        >
          5 місць · 7 годин
        </span>
      </div>
    </div>
  )
}
