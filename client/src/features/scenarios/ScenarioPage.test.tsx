import { screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import type { Scenario } from '@/shared/api/types'
import scenario from '@/test/fixtures/scenario.json'
import { renderWithProviders } from '@/test/renderWithProviders'
import { ScenarioPage } from './ScenarioPage'

vi.mock('./components/ScenarioMap', () => ({ default: () => <div>map</div> }))

const render = (overrides: Partial<Scenario>) =>
  renderWithProviders([{ path: '/scenarios/:id', element: <ScenarioPage /> }], `/scenarios/${scenario.id}`, (client) =>
    client.setQueryData(['scenario', scenario.id], { ...(scenario as unknown as Scenario), ...overrides }))

describe('ScenarioPage: оцінювання', () => {
  it('власник збереженого сценарію бачить картку з його оцінкою', async () => {
    render({ isSaved: true, isMine: true, myRating: { score: 5, comment: null, updatedAt: '2026-12-11T10:00:00Z' } })

    expect(await screen.findByRole('heading', { name: 'Оцінити сценарій' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Оцінка 5' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('гостьовий або чужий сценарій — без картки оцінки', async () => {
    render({ isSaved: false, isMine: false })

    expect(await screen.findByRole('heading', { level: 1 })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Оцінити сценарій' })).not.toBeInTheDocument()
  })
})
