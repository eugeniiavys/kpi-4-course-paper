import type { ReactNode } from 'react'
import { cn } from '@/shared/lib/utils'

/** Чип-«пігулка» фільтра з перемиканням (кілька можуть бути активні одночасно). */
export function Chip({ active, onClick, children }: { active: boolean; onClick: () => void; children: ReactNode }) {
  return (
    <button
      type="button"
      aria-pressed={active}
      onClick={onClick}
      className={cn(
        'rounded-full border border-border px-3 py-1 text-sm font-medium transition',
        active ? 'bg-primary text-primary-foreground' : 'bg-card hover:bg-accent',
      )}
    >
      {children}
    </button>
  )
}

/** Заголовок і вміст групи фільтрів. */
export function FilterGroup({ title, children }: { title: string; children: ReactNode }) {
  return (
    <fieldset className="flex flex-col gap-2">
      <legend className="mb-2 text-xs font-semibold tracking-widest text-muted-foreground uppercase">{title}</legend>
      {children}
    </fieldset>
  )
}

/** Випадний список (район тощо) у стилі полів форми; порожнє значення — «усі». */
export function SelectFilter({
  label,
  value,
  options,
  onChange,
  allLabel,
}: {
  label: string
  value: string | undefined
  options: readonly { value: string; label: string }[]
  onChange: (value: string) => void
  allLabel: string
}) {
  return (
    <label className="flex flex-col gap-1 text-sm">
      <span className="sr-only">{label}</span>
      <select
        aria-label={label}
        value={value ?? ''}
        onChange={(e) => onChange(e.target.value)}
        className="h-10 rounded-full border border-border bg-card px-4 text-sm outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50"
      >
        <option value="">{allLabel}</option>
        {options.map((o) => (
          <option key={o.value} value={o.value}>{o.label}</option>
        ))}
      </select>
    </label>
  )
}
