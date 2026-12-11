import { screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { MetricsResponse } from '@/shared/api/types'
import { renderWithProviders } from '@/test/renderWithProviders'
import { AdminMetricsPage } from './AdminMetricsPage'

const metric = (code: string, name: string, value: number | null, target: number, unit: string, meetsTarget: boolean | null) => ({
  code,
  name,
  description: '',
  unit,
  value,
  target,
  direction: unit === '%' && code !== 'duplicate_events' ? ('AtLeast' as const) : ('AtMost' as const),
  meetsTarget,
  sampleSize: value === null ? 0 : 28,
})

const response: MetricsResponse = {
  computedAt: '2026-12-10T10:00:00Z',
  windowDays: 30,
  blocks: [
    {
      block: 'Product',
      title: 'Продуктові',
      metrics: [metric('relevance', 'Релевантність видачі', 85.71, 80, '%', true), metric('avg_walk_minutes', 'Середній піший перехід', 23.5, 20, 'хв', false)],
    },
    { block: 'DataQuality', title: 'Якість даних', metrics: [metric('duplicate_events', 'Частка дублікатів', null, 5, '%', null)] },
    { block: 'Technical', title: 'Технічні', metrics: [] },
  ],
  judgedCount: 28,
  lowJudgements: [
    {
      scenarioId: 's1',
      scenarioTitle: 'Вечір на Подолі',
      score: 2,
      summary: 'Бари не підходять для родини',
      criteria: [
        { code: 'company', ok: false, comment: 'нічні бари' },
        { code: 'budget', ok: true, comment: '' },
      ],
      model: 'claude-sonnet-5-5',
      createdAt: '2026-12-10T09:00:00Z',
    },
  ],
}

afterEach(() => vi.unstubAllGlobals())

describe('AdminMetricsPage', () => {
  it('показує показники за блоками з ціллю й позначкою відповідності та розбір низьких оцінок', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => Response.json(response)))
    renderWithProviders([{ path: '/', element: <AdminMetricsPage /> }], '/')

    expect(await screen.findByRole('heading', { name: 'Продуктові' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Якість даних' })).toBeInTheDocument()
    expect(screen.getByText('85,7 %')).toBeInTheDocument()
    expect(screen.getByText('Відповідає цілі')).toBeInTheDocument()
    expect(screen.getByText('Нижче цілі')).toBeInTheDocument()
    expect(screen.getByText('Немає даних')).toBeInTheDocument()
    expect(screen.getByText(/Ціль ≤ 20 хв/)).toBeInTheDocument()

    expect(screen.getByRole('link', { name: 'Вечір на Подолі' })).toHaveAttribute('href', '/scenarios/s1')
    expect(screen.getByText('Компанія:')).toBeInTheDocument()
    expect(screen.queryByText('Бюджет:')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Експорт CSV/ })).toBeEnabled()
  })
})
