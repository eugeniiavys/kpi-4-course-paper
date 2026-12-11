import { cn } from '@/shared/lib/utils'

/** Група чипів-«пігулок» з одним активним значенням (фільтри й сортування). */
export function Pills<T extends string>({
  label,
  value,
  options,
  onChange,
}: {
  label: string
  value: T
  options: readonly { value: T; label: string }[]
  onChange: (value: T) => void
}) {
  return (
    <div role="radiogroup" aria-label={label} className="flex flex-wrap gap-2">
      {options.map((o) => (
        <button
          key={o.value}
          type="button"
          role="radio"
          aria-checked={value === o.value}
          onClick={() => onChange(o.value)}
          className={cn(
            'rounded-full border border-border px-4 py-1.5 text-sm font-medium transition',
            value === o.value ? 'bg-primary text-primary-foreground' : 'bg-card hover:bg-accent',
          )}
        >
          {o.label}
        </button>
      ))}
    </div>
  )
}
