import { useState } from 'react'
import { cn } from '@/shared/lib/utils'
import { IconByName } from './IconByName'

/**
 * Фото місця з `object-cover`; якщо фото немає або воно не завантажилось — мʼяка градієнтна заглушка
 * з іконкою категорії.
 */
export function PlacePhoto({
  src,
  alt,
  icon,
  className,
}: {
  src: string | null | undefined
  alt: string
  icon: string
  className?: string
}) {
  const [failed, setFailed] = useState(false)

  if (!src || failed) {
    return (
      <div
        className={cn(
          'grid place-items-center bg-gradient-to-br from-blob-peach via-accent to-blob-mint text-primary/50',
          className,
        )}
        role="img"
        aria-label={alt}
      >
        <IconByName name={icon} className="size-8" />
      </div>
    )
  }

  return (
    <img src={src} alt={alt} loading="lazy" onError={() => setFailed(true)} className={cn('object-cover', className)} />
  )
}
