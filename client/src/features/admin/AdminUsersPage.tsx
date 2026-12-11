import { useDeferredValue, useState } from 'react'
import { formatDate } from '@/shared/lib/format'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/shared/ui/dialog'
import { Pills } from '@/shared/ui/Pills'
import { Skeleton } from '@/shared/ui/skeleton'
import { useAdminUser, useAdminUsers } from './api/useAdminUsers'
import { AdminPageHeader } from './components/AdminPageHeader'
import { Pager } from './components/Pager'
import { SearchInput } from './components/SearchInput'

const ROLES = [
  { value: 'all', label: 'Усі' },
  { value: 'User', label: 'Користувачі' },
  { value: 'Admin', label: 'Адміністратори' },
] as const

const ROLE_LABELS = { User: 'Користувач', Admin: 'Адміністратор' } as const

/** Картка облікового запису (A-04): дата реєстрації, лічильники й останні збережені сценарії. */
function UserCardDialog({ id, onClose }: { id: string | null; onClose: () => void }) {
  const user = useAdminUser(id)
  const u = user.data
  return (
    <Dialog open={id !== null} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="max-w-lg">
        <DialogTitle className="pr-10 text-2xl">{u?.displayName ?? 'Користувач'}</DialogTitle>
        <DialogDescription className="text-muted-foreground">{u?.email}</DialogDescription>
        {user.isPending ? (
          <Skeleton className="mt-4 h-32 rounded-control" />
        ) : (
          u && (
            <div className="mt-4 flex flex-col gap-4">
              <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
                <dt className="text-muted-foreground">Роль</dt>
                <dd>{ROLE_LABELS[u.role]}</dd>
                <dt className="text-muted-foreground">Зареєстровано</dt>
                <dd>{formatDate(u.createdAt)}</dd>
                <dt className="text-muted-foreground">Збережених сценаріїв</dt>
                <dd className="tabular-nums">{u.savedCount}</dd>
                <dt className="text-muted-foreground">Опублікованих</dt>
                <dd className="tabular-nums">{u.publishedCount}</dd>
              </dl>
              {u.scenarios.length > 0 && (
                <div>
                  <h3 className="mb-2 text-sm font-medium">Останні сценарії</h3>
                  <ul className="flex flex-col gap-1 text-sm">
                    {u.scenarios.map((s) => (
                      <li key={s.id} className="flex justify-between gap-2 border-b border-border py-1.5 last:border-0">
                        <span>{s.title}</span>
                        <span className="shrink-0 text-muted-foreground">
                          {s.isHiddenByAdmin ? 'приховано' : s.publicSlug ? 'опубліковано' : formatDate(s.createdAt)}
                        </span>
                      </li>
                    ))}
                  </ul>
                </div>
              )}
            </div>
          )
        )}
      </DialogContent>
    </Dialog>
  )
}

/** Користувачі (A-02…A-04): список з пошуком за ім'ям чи email і фільтром за роллю — лише перегляд. */
export function AdminUsersPage() {
  const [query, setQuery] = useState('')
  const [role, setRole] = useState<'all' | 'User' | 'Admin'>('all')
  const [page, setPage] = useState(1)
  const [openId, setOpenId] = useState<string | null>(null)
  const users = useAdminUsers(useDeferredValue(query.trim()), role, page)

  return (
    <section>
      <AdminPageHeader title="Користувачі" description="Зареєстровані акаунти та їхні сценарії." />
      <div className="flex flex-col gap-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Pills
            label="Роль"
            value={role}
            options={ROLES}
            onChange={(v) => {
              setRole(v)
              setPage(1)
            }}
          />
          <SearchInput
            placeholder="Ім'я або email"
            value={query}
            onChange={(v) => {
              setQuery(v)
              setPage(1)
            }}
          />
        </div>
        <div className="overflow-x-auto rounded-card bg-card p-4 shadow-soft md:p-5">
          {users.isPending ? (
            <Skeleton className="h-40 rounded-control" />
          ) : users.data?.items.length === 0 ? (
            <p className="py-6 text-center text-muted-foreground">Нікого не знайдено</p>
          ) : (
            <table className="w-full text-sm">
              <thead className="text-left text-muted-foreground">
                <tr className="border-b border-border">
                  <th className="py-2 pr-3 font-medium">Користувач</th>
                  <th className="py-2 pr-3 font-medium">Роль</th>
                  <th className="hidden py-2 pr-3 font-medium sm:table-cell">Реєстрація</th>
                  <th className="py-2 pr-3 text-right font-medium">Збережено</th>
                  <th className="py-2 text-right font-medium">Опубліковано</th>
                </tr>
              </thead>
              <tbody>
                {users.data?.items.map((u) => (
                  <tr key={u.id} className="border-b border-border last:border-0">
                    <td className="py-2.5 pr-3">
                      <button type="button" className="text-left hover:underline" onClick={() => setOpenId(u.id)}>
                        <span className="block font-medium">{u.displayName}</span>
                        <span className="block text-muted-foreground">{u.email}</span>
                      </button>
                    </td>
                    <td className="py-2.5 pr-3">{ROLE_LABELS[u.role]}</td>
                    <td className="hidden py-2.5 pr-3 sm:table-cell">{formatDate(u.createdAt)}</td>
                    <td className="py-2.5 pr-3 text-right tabular-nums">{u.savedCount}</td>
                    <td className="py-2.5 text-right tabular-nums">{u.publishedCount}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
        {users.data && <Pager page={page} pageSize={users.data.pageSize} total={users.data.total} onChange={setPage} />}
      </div>
      <UserCardDialog id={openId} onClose={() => setOpenId(null)} />
    </section>
  )
}
