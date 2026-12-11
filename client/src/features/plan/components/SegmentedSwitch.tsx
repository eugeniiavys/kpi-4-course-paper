import { cn } from '@/shared/lib/utils'

/** Сегментований перемикач-«пігулка» (напр. «Хочете потрапити на подію?» на кроці 5). */
export function SegmentedSwitch<T extends string>({
  label,
  options,
  value,
  onChange,
}: {
  label: string
  options: { value: T; label: string }[]
  value: T
  onChange: (value: T) => void
}) {
  return (
    <div className="flex flex-col items-center gap-3 sm:flex-row sm:justify-center">
      <span className="font-medium">{label}</span>
      <div role="radiogroup" aria-label={label} className="inline-flex rounded-full border border-border bg-card p-1">
        {options.map((o) => (
          <button
            key={o.value}
            type="button"
            role="radio"
            aria-checked={value === o.value}
            onClick={() => onChange(o.value)}
            className={cn(
              'rounded-full px-4 py-1.5 text-sm font-medium transition-colors',
              value === o.value ? 'bg-primary text-primary-foreground' : 'hover:bg-accent',
            )}
          >
            {o.label}
          </button>
        ))}
      </div>
    </div>
  )
}
