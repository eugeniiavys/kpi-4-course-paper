import { NavLink, Outlet } from 'react-router'
import { CalendarDays, ChartColumn, MapPin, Radio, Route, Users } from 'lucide-react'
import { useCurrentUser } from '@/features/auth/api/useCurrentUser'
import { cn } from '@/shared/lib/utils'
import { Skeleton } from '@/shared/ui/skeleton'

const NAV = [
  { to: '/admin/locations', label: 'Локації', icon: MapPin },
  { to: '/admin/events', label: 'Події', icon: CalendarDays },
  { to: '/admin/scenarios', label: 'Сценарії', icon: Route },
  { to: '/admin/users', label: 'Користувачі', icon: Users },
  { to: '/admin/sources', label: 'Джерела й модерація', icon: Radio },
  { to: '/admin/metrics', label: 'Показники', icon: ChartColumn },
] as const

/**
 * Каркас адмінки (spec §6.1): бокова навігація між розділами (на мобільному — горизонтальна стрічка) і вміст розділу.
 * Права перевіряє сервер (`[Authorize(Roles = Admin)]`); тут лише не показуємо сторінки не-адміністраторам.
 */
export function AdminLayout() {
  const { user, isPending } = useCurrentUser()

  if (isPending) return <Skeleton className="mx-auto my-12 h-64 max-w-[1200px] rounded-card" />
  if (user?.role !== 'Admin') {
    return (
      <section className="mx-auto max-w-[1200px] px-4 py-12 sm:px-6">
        <h1 className="text-3xl">Недостатньо прав</h1>
        <p className="mt-2 text-muted-foreground">Ця сторінка доступна лише адміністраторам.</p>
      </section>
    )
  }

  return (
    <div className="mx-auto flex max-w-[1200px] flex-col gap-6 px-4 py-8 sm:px-6 md:flex-row md:py-12">
      <nav aria-label="Розділи адмінки" className="md:w-56 md:shrink-0">
        <ul className="flex gap-1 overflow-x-auto md:sticky md:top-24 md:flex-col">
          {NAV.map(({ to, label, icon: Icon }) => (
            <li key={to}>
              <NavLink
                to={to}
                className={({ isActive }) =>
                  cn(
                    'flex items-center gap-2 rounded-full px-4 py-2 text-sm font-medium whitespace-nowrap transition-colors',
                    isActive ? 'bg-primary text-primary-foreground' : 'hover:bg-accent',
                  )
                }
              >
                <Icon className="size-4" aria-hidden />
                {label}
              </NavLink>
            </li>
          ))}
        </ul>
      </nav>
      <div className="min-w-0 flex-1">
        <Outlet />
      </div>
    </div>
  )
}
