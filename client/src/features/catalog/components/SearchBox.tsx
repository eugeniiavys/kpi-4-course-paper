import { useEffect, useState } from 'react'
import { Search } from 'lucide-react'
import { Input } from '@/shared/ui/input'

/** Поле пошуку з затримкою 350 мс: запит у URL і на сервер іде, коли користувач перестав друкувати. */
export function SearchBox({ value, onChange, placeholder }: { value: string; onChange: (value: string) => void; placeholder: string }) {
  const [text, setText] = useState(value)
  const [synced, setSynced] = useState(value)
  // Значення в URL змінилося ззовні («Скинути фільтри», навігація) — підхоплюємо його під час рендера.
  if (value !== synced) {
    setSynced(value)
    setText(value)
  }

  useEffect(() => {
    if (text.trim() === value) return
    const timer = setTimeout(() => onChange(text.trim()), 350)
    return () => clearTimeout(timer)
  }, [text, value, onChange])

  return (
    <label className="relative block w-full">
      <span className="sr-only">{placeholder}</span>
      <Search className="pointer-events-none absolute top-1/2 left-3.5 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
      <Input type="search" value={text} onChange={(e) => setText(e.target.value)} placeholder={placeholder} className="rounded-full pl-10" />
    </label>
  )
}
