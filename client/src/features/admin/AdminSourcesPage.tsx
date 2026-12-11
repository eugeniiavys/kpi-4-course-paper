import { useState } from 'react'
import { Pills } from '@/shared/ui/Pills'
import { ModerationPanel } from './components/ModerationPanel'
import { SourcesPanel } from './components/SourcesPanel'
import { VenuesPanel } from './components/VenuesPanel'

const TABS = [
  { value: 'sources', label: 'Джерела' },
  { value: 'moderation', label: 'Черга модерації' },
  { value: 'venues', label: 'Майданчики' },
] as const

type Tab = (typeof TABS)[number]['value']

/**
 * Адмінка «Джерела + черга модерації» (UI-14, UI-15): ручний запуск і журнал збору, схвалення подій,
 * довідник майданчиків. Доступ перевіряє {@link AdminLayout} і сервер.
 */
export function AdminSourcesPage() {
  const [tab, setTab] = useState<Tab>('sources')

  return (
    <section className="flex flex-col gap-6">
      <header className="flex flex-col gap-1">
        <h1 className="text-3xl md:text-4xl">Джерела й модерація</h1>
        <p className="text-muted-foreground">Збір подій з Telegram і Concert.ua, перевірка розпізнаних анонсів і довідник майданчиків.</p>
      </header>
      <Pills label="Розділ" value={tab} options={TABS} onChange={setTab} />
      {tab === 'sources' && <SourcesPanel />}
      {tab === 'moderation' && <ModerationPanel />}
      {tab === 'venues' && <VenuesPanel />}
    </section>
  )
}
