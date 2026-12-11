import { useState } from 'react'
import { Link, NavLink, useLocation, useNavigate } from 'react-router'
import { AnimatePresence, motion } from 'motion/react'
import { LogOut, Map, Menu, UserRound, X } from 'lucide-react'
import { toast } from 'sonner'
import { useLogout } from '@/features/auth/api/useAuthMutations'
import { useCurrentUser } from '@/features/auth/api/useCurrentUser'
import { Button } from '@/shared/ui/button'
import { cn } from '@/shared/lib/utils'

const NAV_ITEMS = [
  { to: '/plan', label: 'Створити сценарій' },
  { to: '/catalog', label: 'Каталог' },
  { to: '/catalog?tab=scenarios', label: 'Опубліковані сценарії' },
] as const

/**
 * Липка напівпрозора шапка з blur (spec §6.1): логотип, меню, вхід або «Мої сценарії», «Адмінка» (для адміністратора), профіль з ім'ям і вихід.
 * На мобільному (< 768 px) меню ховається під кнопку-«бургер».
 */
export function SiteHeader() {
  const [open, setOpen] = useState(false)
  const { isLoggedIn, user } = useCurrentUser()
  const logout = useLogout()
  const navigate = useNavigate()
  const location = useLocation()
  // «Каталог» і «Опубліковані сценарії» — один маршрут /catalog, тому активний пункт визначаємо ще й за ?tab=.
  const isNavActive = (to: string) => {
    const [path, query] = to.split('?')
    if (location.pathname !== path) return false
    const tab = new URLSearchParams(location.search).get('tab')
    return query ? new URLSearchParams(query).get('tab') === tab : tab !== 'scenarios'
  }

  const onLogout = () => {
    setOpen(false)
    logout.mutate(undefined, {
      onSettled: () => {
        toast.success('Ви вийшли з акаунта')
        navigate('/')
      },
    })
  }

  const linkClass = ({ isActive }: { isActive: boolean }) =>
    cn(
      'rounded-full px-4 py-2 text-sm font-medium transition-colors hover:bg-accent',
      isActive ? 'bg-primary text-primary-foreground hover:bg-primary' : 'text-foreground',
    )

  return (
    <header className="sticky top-0 z-50 border-b border-border bg-surface backdrop-blur-md">
      <div className="mx-auto flex h-16 max-w-[1200px] items-center justify-between gap-4 px-4 sm:px-6">
        <Link to="/" className="flex items-center gap-2 font-heading text-lg font-extrabold tracking-[-0.02em]">
          <span className="grid size-8 place-items-center rounded-full bg-cta text-cta-foreground">
            <Map className="size-4" aria-hidden />
          </span>
          CityScript
        </Link>

        <nav aria-label="Головне меню" className="hidden items-center gap-1 md:flex">
          {NAV_ITEMS.map((item) => (
            <NavLink key={item.to} to={item.to} className={() => linkClass({ isActive: isNavActive(item.to) })}>
              {item.label}
            </NavLink>
          ))}
        </nav>

        <div className="flex items-center gap-2">
          {isLoggedIn ? (
            <div className="hidden items-center gap-1 md:flex">
              <NavLink to="/me/scenarios" className={linkClass}>
                Мої сценарії
              </NavLink>
              {user?.role === 'Admin' && (
                <NavLink to="/admin" className={linkClass}>
                  Адмінка
                </NavLink>
              )}
              <NavLink to="/profile" aria-label="Профіль" title={user?.displayName ? `Профіль: ${user.displayName}` : 'Профіль'}
                className={(state) => cn(linkClass(state), 'flex items-center gap-2 px-3')}>
                <UserRound className="size-4" aria-hidden />
                <span className="hidden max-w-32 truncate lg:inline">{user?.displayName}</span>
              </NavLink>
              <Button variant="ghost" size="icon" className="rounded-full" aria-label="Вийти" title={user?.email} onClick={onLogout}>
                <LogOut />
              </Button>
            </div>
          ) : (
            <Button asChild variant="outline" className="hidden rounded-full md:inline-flex">
              <Link to="/login">Увійти</Link>
            </Button>
          )}
          <Button
            variant="ghost"
            size="icon"
            className="md:hidden"
            aria-label={open ? 'Закрити меню' : 'Відкрити меню'}
            aria-expanded={open}
            onClick={() => setOpen((v) => !v)}
          >
            {open ? <X /> : <Menu />}
          </Button>
        </div>
      </div>

      <AnimatePresence>
        {open && (
          <motion.nav
            aria-label="Мобільне меню"
            initial={{ height: 0, opacity: 0 }}
            animate={{ height: 'auto', opacity: 1 }}
            exit={{ height: 0, opacity: 0 }}
            transition={{ duration: 0.2 }}
            className="overflow-hidden border-t border-border md:hidden"
          >
            <div className="flex flex-col gap-1 px-4 py-3">
              {NAV_ITEMS.map((item) => (
                <NavLink key={item.to} to={item.to} className={() => linkClass({ isActive: isNavActive(item.to) })} onClick={() => setOpen(false)}>
                  {item.label}
                </NavLink>
              ))}
              {isLoggedIn ? (
                <>
                  <NavLink to="/me/scenarios" className={linkClass} onClick={() => setOpen(false)}>
                    Мої сценарії
                  </NavLink>
                  {user?.role === 'Admin' && (
                    <NavLink to="/admin" className={linkClass} onClick={() => setOpen(false)}>
                      Адмінка
                    </NavLink>
                  )}
                  <NavLink to="/profile" className={linkClass} onClick={() => setOpen(false)}>
                    Профіль{user?.displayName && <span className="opacity-70"> · {user.displayName}</span>}
                  </NavLink>
                  <button type="button" className={cn(linkClass({ isActive: false }), 'text-left')} onClick={onLogout}>
                    Вийти
                  </button>
                </>
              ) : (
                <NavLink to="/login" className={linkClass} onClick={() => setOpen(false)}>
                  Увійти
                </NavLink>
              )}
            </div>
          </motion.nav>
        )}
      </AnimatePresence>
    </header>
  )
}
