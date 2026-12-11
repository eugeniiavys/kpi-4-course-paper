import { cn } from '@/shared/lib/utils'

/**
 * Мʼякі розмиті кольорові плями на фоні (помаранчевий → персиковий → мʼятний), spec §6.1.
 * Декоративні: приховані від скрінрідерів і не перехоплюють кліки.
 */
export function GradientBlobs({ className }: { className?: string }) {
  return (
    <div aria-hidden className={cn('pointer-events-none absolute inset-0 -z-10 overflow-hidden', className)}>
      <div className="absolute -top-32 -left-24 size-[28rem] rounded-full bg-blob-orange blur-3xl" />
      <div className="absolute top-10 right-[-6rem] size-[32rem] rounded-full bg-blob-peach blur-3xl" />
      <div className="absolute bottom-[-10rem] left-1/3 size-[26rem] rounded-full bg-blob-mint blur-3xl" />
    </div>
  )
}
