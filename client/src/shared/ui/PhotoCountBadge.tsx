import { Images } from 'lucide-react'

/** Ненавʼязливий бейдж «3 фото» на обкладинці картки. */
export function PhotoCountBadge({ count }: { count: number }) {
  return (
    <span className="absolute bottom-2 left-2 flex items-center gap-1 rounded-full bg-primary/60 px-2 py-0.5 text-xs font-medium text-primary-foreground backdrop-blur-sm">
      <Images className="size-3.5" aria-hidden /> {count} фото
    </span>
  )
}
