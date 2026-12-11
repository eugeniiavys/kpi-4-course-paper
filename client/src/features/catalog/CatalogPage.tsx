import type { KeyboardEvent } from 'react'
import { CalendarDays, MapPinned, Route } from 'lucide-react'
import { cn } from '@/shared/lib/utils'
import { GradientBlobs } from '@/shared/ui/GradientBlobs'
import { EventsTab } from './components/EventsTab'
import { LocationsTab } from './components/LocationsTab'
import { ScenariosTab } from './components/ScenariosTab'
import { useCatalogParams } from './useCatalogParams'

const TABS = [
  { value: 'locations', label: 'Локації', icon: MapPinned, intro: 'Кав’ярні, музеї, парки й оглядові майданчики Києва.' },
  { value: 'events', label: 'Події', icon: CalendarDays, intro: 'Концерти, вистави й виставки найближчими днями — з посиланням на першоджерело.' },
  { value: 'scenarios', label: 'Сценарії', icon: Route, intro: 'Маршрути, якими поділилися інші. Сподобався — скопіюйте собі й змініть під себе.' },
] as const

type Tab = (typeof TABS)[number]['value']

/**
 * Каталог `/catalog` (UI-12, U-16…U-19, G-16): вкладки «Локації», «Події», «Сценарії».
 * Активна вкладка (`?tab=`) і фільтри зберігаються в URL; зміна вкладки скидає фільтри попередньої.
 */
export function CatalogPage() {
  const { get, setParams } = useCatalogParams()
  const tab: Tab = TABS.find((t) => t.value === get('tab'))?.value ?? 'locations'
  const current = TABS.find((t) => t.value === tab)!
  const select = (value: Tab) => setParams(value === 'locations' ? {} : { tab: value })

  const onKeyDown = (e: KeyboardEvent) => {
    const i = TABS.findIndex((t) => t.value === tab)
    if (e.key === 'ArrowRight') select(TABS[(i + 1) % TABS.length].value)
    if (e.key === 'ArrowLeft') select(TABS[(i - 1 + TABS.length) % TABS.length].value)
  }

  return (
    <section className="relative isolate">
      <GradientBlobs className="opacity-40" />
      <div className="mx-auto flex max-w-[1200px] flex-col gap-6 px-4 py-10 sm:px-6 md:py-12">
        <header className="flex flex-col gap-2">
          <h1 className="text-3xl md:text-5xl">Каталог</h1>
          <p className="text-muted-foreground">{current.intro}</p>
        </header>

        <div role="tablist" aria-label="Розділи каталогу" className="flex gap-1 self-start overflow-x-auto rounded-full border border-border bg-card p-1" onKeyDown={onKeyDown}>
          {TABS.map(({ value, label, icon: Icon }) => (
            <button
              key={value}
              type="button"
              role="tab"
              id={`tab-${value}`}
              aria-selected={tab === value}
              aria-controls={`panel-${value}`}
              tabIndex={tab === value ? 0 : -1}
              onClick={() => select(value)}
              className={cn(
                'flex items-center gap-2 rounded-full px-4 py-2 text-sm font-medium whitespace-nowrap transition',
                tab === value ? 'bg-primary text-primary-foreground' : 'hover:bg-accent',
              )}
            >
              <Icon className="size-4" aria-hidden /> {label}
            </button>
          ))}
        </div>

        <div role="tabpanel" id={`panel-${tab}`} aria-labelledby={`tab-${tab}`}>
          {tab === 'locations' && <LocationsTab />}
          {tab === 'events' && <EventsTab />}
          {tab === 'scenarios' && <ScenariosTab />}
        </div>
      </div>
    </section>
  )
}
