import { Search } from 'lucide-react'
import { Input } from '@/shared/ui/input'

/** Поле пошуку з іконкою лупи. */
export function SearchInput({ value, onChange, placeholder }: { value: string; onChange: (value: string) => void; placeholder: string }) {
  return (
    <div className="relative w-full md:w-80">
      <Search className="absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
      <Input placeholder={placeholder} aria-label={placeholder} className="pl-9" value={value} onChange={(e) => onChange(e.target.value)} />
    </div>
  )
}
