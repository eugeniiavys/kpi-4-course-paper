import { useDeferredValue, useState } from 'react'
import { Link } from 'react-router'
import { Eye, EyeOff } from 'lucide-react'
import { toast } from 'sonner'
import type { AdminScenarioItem } from '@/shared/api/types'
import { formatDate } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/shared/ui/dialog'
import { Input } from '@/shared/ui/input'
import { Pills } from '@/shared/ui/Pills'
import { Skeleton } from '@/shared/ui/skeleton'
import { useAdminScenarios, useScenarioVisibility } from './api/useAdminScenarios'
import { AdminPageHeader } from './components/AdminPageHeader'
import { Pager } from './components/Pager'
import { SearchInput } from './components/SearchInput'

const FILTERS = [
  { value: 'all', label: 'Усі' },
  { value: 'visible', label: 'Видимі' },
  { value: 'hidden', label: 'Приховані' },
] as const

/** Вікно з обов'язковою причиною приховування (A-07). */
function HideDialog({ scenario, onClose }: { scenario: AdminScenarioItem | null; onClose: () => void }) {
  const { hide } = useScenarioVisibility()
  const [reason, setReason] = useState('')
  const submit = () =>
    hide.mutate(
      { id: scenario!.id, reason: reason.trim() },
      {
        onSuccess: () => {
          toast.success('Сценарій приховано')
          setReason('')
          onClose()
        },
        onError: (error) => toast.error(error.message),
      },
    )
  return (
    <Dialog open={scenario !== null} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="max-w-md">
        <DialogTitle className="pr-10 text-2xl">Приховати сценарій?</DialogTitle>
        <DialogDescription className="mt-2 text-muted-foreground">
          «{scenario?.title}» зникне з каталогу й за публічним посиланням. Запис не видаляється.
        </DialogDescription>
        <form
          className="mt-4 flex flex-col gap-4"
          onSubmit={(e) => {
            e.preventDefault()
            submit()
          }}
        >
          <label className="flex flex-col gap-1.5 text-sm font-medium">
            Причина
            <Input value={reason} maxLength={500} placeholder="Напр. реклама або образливий зміст" onChange={(e) => setReason(e.target.value)} />
          </label>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="outline" className="rounded-full" onClick={onClose} disabled={hide.isPending}>
              Скасувати
            </Button>
            <Button type="submit" variant="destructive" className="rounded-full" disabled={hide.isPending || reason.trim() === ''}>
              Приховати
            </Button>
          </div>
        </form>
      </DialogContent>
    </Dialog>
  )
}

/** Опубліковані сценарії (A-07): пошук за назвою чи автором, приховування з причиною й повернення. */
export function AdminScenariosPage() {
  const [query, setQuery] = useState('')
  const [hidden, setHidden] = useState<'all' | 'visible' | 'hidden'>('all')
  const [page, setPage] = useState(1)
  const [toHide, setToHide] = useState<AdminScenarioItem | null>(null)
  const scenarios = useAdminScenarios(useDeferredValue(query.trim()), hidden, page)
  const { unhide } = useScenarioVisibility()

  return (
    <section>
      <AdminPageHeader title="Сценарії" description="Опубліковані користувачами сценарії. Прихований не видно в каталозі й за посиланням." />
      <div className="flex flex-col gap-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Pills
            label="Видимість"
            value={hidden}
            options={FILTERS}
            onChange={(v) => {
              setHidden(v)
              setPage(1)
            }}
          />
          <SearchInput
            placeholder="Назва або email автора"
            value={query}
            onChange={(v) => {
              setQuery(v)
              setPage(1)
            }}
          />
        </div>
        <div className="rounded-card bg-card p-4 shadow-soft md:p-5">
          {scenarios.isPending ? (
            <Skeleton className="h-40 rounded-control" />
          ) : scenarios.data?.items.length === 0 ? (
            <p className="py-6 text-center text-muted-foreground">Сценаріїв не знайдено</p>
          ) : (
            <ul>
              {scenarios.data?.items.map((s) => (
                <li key={s.id} className="flex flex-wrap items-center gap-3 border-b border-border py-3 last:border-0">
                  <div className="min-w-0 flex-1">
                    {s.isHiddenByAdmin ? (
                      <p className="font-medium">{s.title}</p>
                    ) : (
                      <Link to={`/p/${s.publicSlug}`} className="font-medium hover:underline">
                        {s.title}
                      </Link>
                    )}
                    <p className="text-sm text-muted-foreground">
                      {[s.ownerEmail, s.publishedAt && formatDate(s.publishedAt), s.isInCatalog ? 'у каталозі' : 'лише за посиланням', `переглядів: ${s.viewsCount}`]
                        .filter(Boolean)
                        .join(' · ')}
                    </p>
                    {s.isHiddenByAdmin && <p className="text-sm text-destructive">Приховано: {s.hiddenReason}</p>}
                  </div>
                  {s.isHiddenByAdmin ? (
                    <Button
                      variant="outline"
                      size="sm"
                      className="rounded-full"
                      disabled={unhide.isPending}
                      onClick={() => unhide.mutate(s.id, { onSuccess: () => toast.success('Сценарій повернуто'), onError: (e) => toast.error(e.message) })}
                    >
                      <Eye /> Повернути
                    </Button>
                  ) : (
                    <Button variant="outline" size="sm" className="rounded-full" onClick={() => setToHide(s)}>
                      <EyeOff /> Приховати
                    </Button>
                  )}
                </li>
              ))}
            </ul>
          )}
        </div>
        {scenarios.data && <Pager page={page} pageSize={scenarios.data.pageSize} total={scenarios.data.total} onChange={setPage} />}
      </div>
      <HideDialog scenario={toHide} onClose={() => setToHide(null)} />
    </section>
  )
}
