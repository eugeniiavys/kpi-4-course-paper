import { ArrowLeft, ArrowRight } from 'lucide-react'
import { Button } from './button'

/** Перемикач сторінок «‹ 2 / 5 ›»; не рендериться, якщо сторінка одна. */
export function Pagination({ page, total, pageSize, onChange }: { page: number; total: number; pageSize: number; onChange: (page: number) => void }) {
  const pages = Math.max(1, Math.ceil(total / pageSize))
  if (pages <= 1) return null
  return (
    <nav aria-label="Сторінки" className="flex items-center justify-center gap-3">
      <Button variant="outline" size="icon" className="rounded-full" aria-label="Попередня сторінка" disabled={page <= 1} onClick={() => onChange(page - 1)}>
        <ArrowLeft />
      </Button>
      <span className="text-sm tabular-nums">{page} / {pages}</span>
      <Button variant="outline" size="icon" className="rounded-full" aria-label="Наступна сторінка" disabled={page >= pages} onClick={() => onChange(page + 1)}>
        <ArrowRight />
      </Button>
    </nav>
  )
}
