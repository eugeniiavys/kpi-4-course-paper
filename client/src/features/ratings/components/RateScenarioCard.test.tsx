import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/renderWithProviders'
import { RateScenarioCard } from './RateScenarioCard'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

afterEach(() => vi.unstubAllGlobals())

describe('RateScenarioCard', () => {
  it('без оцінки кнопка неактивна; вибір 4 + коментар надсилає PUT', async () => {
    const fetchMock = vi.fn(async () => json({ score: 4, comment: 'Гарно', updatedAt: '2026-12-11T10:00:00Z' }))
    vi.stubGlobal('fetch', fetchMock)
    const u = userEvent.setup()
    renderWithProviders([{ path: '/', element: <RateScenarioCard scenarioId="s1" rating={null} /> }], '/')

    expect(screen.getByText('Наскільки сценарій відповідає вашому запиту?')).toBeInTheDocument()
    expect(screen.getByText('1 — зовсім не відповідає, 5 — повністю відповідає')).toBeInTheDocument()
    const save = screen.getByRole('button', { name: 'Зберегти оцінку' })
    expect(save).toBeDisabled()

    await u.click(screen.getByRole('button', { name: 'Оцінка 4' }))
    expect(screen.getByRole('button', { name: 'Оцінка 4' })).toHaveAttribute('aria-pressed', 'true')
    await u.type(screen.getByLabelText(/Коментар/), '  Гарно  ')
    await u.click(save)

    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith('/api/scenarios/s1/rating',
        expect.objectContaining({ method: 'PUT', body: JSON.stringify({ score: 4, comment: 'Гарно' }) })))
  })

  it('підставляє збережену оцінку й пропонує оновити', () => {
    renderWithProviders([{
      path: '/',
      element: <RateScenarioCard scenarioId="s1" rating={{ score: 2, comment: 'Задалеко', updatedAt: '2026-12-11T10:00:00Z' }} />,
    }], '/')

    expect(screen.getByRole('button', { name: 'Оцінка 2' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByRole('button', { name: 'Оцінка 5' })).toHaveAttribute('aria-pressed', 'false')
    expect(screen.getByLabelText(/Коментар/)).toHaveValue('Задалеко')
    expect(screen.getByRole('button', { name: 'Оновити оцінку' })).toBeEnabled()
  })

  it('блокує коментар довший за 500 символів', async () => {
    const u = userEvent.setup()
    renderWithProviders([{
      path: '/',
      element: <RateScenarioCard scenarioId="s1" rating={{ score: 3, comment: 'a'.repeat(500), updatedAt: '2026-12-11T10:00:00Z' }} />,
    }], '/')

    await u.type(screen.getByLabelText(/Коментар/), 'b')

    expect(screen.getByText('501 / 500')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Оновити оцінку' })).toBeDisabled()
  })
})
