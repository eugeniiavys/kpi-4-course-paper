import { Check } from 'lucide-react'
import { cn } from '@/shared/lib/utils'
import { IconByName } from '@/shared/ui/IconByName'

/**
 * Велика картка-варіант анкети: іконка + підпис; вибір одним дотиком,
 * обрана — рамка кольору `--ink` і галочка (spec §6.1).
 */
export function OptionCard({
  label,
  icon,
  selected,
  onSelect,
  multiple = false,
}: {
  label: string
  icon: string
  selected: boolean
  onSelect: () => void
  /** Мультивибір (чекбокс) замість одного варіанта (радіо). */
  multiple?: boolean
}) {
  return (
    <button
      type="button"
      role={multiple ? 'checkbox' : 'radio'}
      aria-checked={selected}
      onClick={onSelect}
      className={cn(
        'relative flex min-h-32 flex-col items-center justify-center gap-3 rounded-card border-2 bg-card p-4 text-center shadow-soft transition hover:-translate-y-0.5 hover:shadow-soft-hover',
        selected ? 'border-primary' : 'border-transparent',
      )}
    >
      {selected && (
        <span className="absolute top-3 right-3 grid size-6 place-items-center rounded-full bg-primary text-primary-foreground">
          <Check className="size-3.5" aria-hidden />
        </span>
      )}
      <span className="grid size-12 place-items-center rounded-full bg-accent text-cta">
        <IconByName name={icon} className="size-6" />
      </span>
      <span className="font-heading font-bold">{label}</span>
    </button>
  )
}
