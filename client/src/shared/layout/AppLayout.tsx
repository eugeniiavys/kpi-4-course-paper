import { Outlet } from 'react-router'
import { SiteHeader } from './SiteHeader'

/**
 * Загальний каркас сторінок: шапка, контент (контейнер до 1200 px задають самі сторінки) і підвал.
 */
export function AppLayout() {
  return (
    <div className="flex min-h-dvh flex-col">
      <SiteHeader />
      <main className="relative isolate flex-1">
        <Outlet />
      </main>
      <footer className="border-t border-border">
        <div className="mx-auto max-w-[1200px] px-4 py-6 text-sm text-muted-foreground sm:px-6">
          CityScript · планування дозвілля в Києві
        </div>
      </footer>
    </div>
  )
}
