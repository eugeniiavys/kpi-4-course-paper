import { useMeta } from '@/features/meta/api/useMeta'

/** Чипи-«пігулки» тегів атмосфери; коди перекладаються назвами з `/meta`. */
export function TagChips({ codes }: { codes: string[] }) {
  const meta = useMeta()
  if (codes.length === 0) return null
  const names = new Map(meta.data?.atmosphereTags.map((t) => [t.code, t.name]))
  return (
    <ul className="flex flex-wrap gap-1.5">
      {codes.map((c) => (
        <li key={c} className="rounded-full bg-accent px-2.5 py-0.5 text-xs font-medium">
          {names.get(c) ?? c}
        </li>
      ))}
    </ul>
  )
}
