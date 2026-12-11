import type * as React from 'react'
import { cn } from '@/shared/lib/utils'

/** Скелетон-заглушка на час завантаження (замість спінерів, spec §6.1). */
function Skeleton({ className, ...props }: React.ComponentProps<'div'>) {
  return <div data-slot="skeleton" className={cn('animate-pulse rounded-control bg-muted', className)} {...props} />
}

export { Skeleton }
