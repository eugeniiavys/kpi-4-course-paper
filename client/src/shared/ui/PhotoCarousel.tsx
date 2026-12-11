import { useRef, useState, type KeyboardEvent, type TouchEvent } from 'react'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { cn } from '@/shared/lib/utils'
import { PlacePhoto } from './PlacePhoto'

const SWIPE_THRESHOLD = 40

/**
 * Карусель фото місця на чистому React: фіксоване співвідношення сторін і `object-cover` (верстка не стрибає).
 * 0–1 фото — звичайне зображення (або заглушка з іконкою категорії) без керування.
 * Більше — напівпрозорі кнопки ‹ / › з циклічним гортанням, крапки-індикатори, лічильник «1 / 3»,
 * клавіші ← / → (коли карусель у фокусі) і свайп на сенсорних екранах.
 */
export function PhotoCarousel({
  photos,
  alt,
  icon,
  className,
}: {
  photos: readonly string[]
  alt: string
  icon: string
  className?: string
}) {
  const [index, setIndex] = useState(0)
  const touchX = useRef<number | null>(null)
  const count = photos.length
  const frame = cn('relative aspect-[16/9] w-full overflow-hidden rounded-block bg-muted', className)

  if (count <= 1) {
    return (
      <div className={frame}>
        <PlacePhoto src={photos[0]} alt={alt} icon={icon} className="absolute inset-0 size-full" />
      </div>
    )
  }

  const current = Math.min(index, count - 1)
  const go = (step: number) => setIndex((current + step + count) % count)

  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key === 'ArrowLeft') {
      e.preventDefault()
      go(-1)
    } else if (e.key === 'ArrowRight') {
      e.preventDefault()
      go(1)
    }
  }

  const onTouchEnd = (e: TouchEvent) => {
    if (touchX.current === null) return
    const dx = e.changedTouches[0].clientX - touchX.current
    touchX.current = null
    if (Math.abs(dx) >= SWIPE_THRESHOLD) go(dx < 0 ? 1 : -1)
  }

  const arrow =
    'absolute top-1/2 grid size-9 -translate-y-1/2 place-items-center rounded-full bg-card/70 text-foreground backdrop-blur-sm transition hover:bg-card/90 focus-visible:outline-2 focus-visible:outline-ring'

  return (
    <div
      className={cn(frame, 'touch-pan-y select-none focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring')}
      role="region"
      aria-roledescription="карусель"
      aria-label={`Фото: ${alt}`}
      tabIndex={0}
      onKeyDown={onKeyDown}
      onTouchStart={(e) => (touchX.current = e.touches[0].clientX)}
      onTouchEnd={onTouchEnd}
    >
      <PlacePhoto key={photos[current]} src={photos[current]} alt={`${alt} — фото ${current + 1} з ${count}`} icon={icon}
        className="absolute inset-0 size-full" />

      <button type="button" aria-label="Попереднє фото" className={cn(arrow, 'left-3')} onClick={() => go(-1)}>
        <ChevronLeft className="size-5" />
      </button>
      <button type="button" aria-label="Наступне фото" className={cn(arrow, 'right-3')} onClick={() => go(1)}>
        <ChevronRight className="size-5" />
      </button>

      <span className="absolute top-3 left-3 rounded-full bg-primary/60 px-2.5 py-0.5 text-xs font-medium text-primary-foreground tabular-nums backdrop-blur-sm">
        {current + 1} / {count}
      </span>

      <div className="absolute inset-x-0 bottom-3 flex justify-center gap-1.5">
        {photos.map((src, i) => (
          <button
            key={src}
            type="button"
            aria-label={`Фото ${i + 1}`}
            aria-current={i === current}
            onClick={() => setIndex(i)}
            className={cn('h-1.5 rounded-full bg-card transition-all', i === current ? 'w-5 opacity-100' : 'w-1.5 opacity-60 hover:opacity-90')}
          />
        ))}
      </div>
    </div>
  )
}
