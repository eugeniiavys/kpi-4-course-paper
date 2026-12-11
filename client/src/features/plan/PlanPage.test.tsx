import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import scenario from '@/test/fixtures/scenario.json'
import { formatDate } from '@/shared/lib/format'
import { kyivParts, kyivToIso } from '@/shared/lib/kyivTime'
import { renderWithProviders } from '@/test/renderWithProviders'
import { PlanPage } from './PlanPage'

const routes = [
  { path: '/plan', element: <PlanPage /> },
  { path: '/plan/results', element: <p>results</p> },
]

afterEach(() => vi.unstubAllGlobals())

describe('PlanPage', () => {
  it('проходить 6 кроків і надсилає анкету', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      new Response(JSON.stringify({ variants: [scenario], notice: 'no_matching_events' }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      }),
    )
    vi.stubGlobal('fetch', fetchMock)
    const user = userEvent.setup()
    const { router } = renderWithProviders(routes, '/plan')

    expect(screen.getByRole('progressbar')).toHaveAttribute('aria-valuenow', '1')
    await user.click(screen.getByRole('radio', { name: 'Пара' }))
    expect(await screen.findByRole('heading', { name: 'Що вас цікавить?' })).toBeInTheDocument()
    await user.click(screen.getByRole('checkbox', { name: /Культура/ }))
    await user.click(screen.getByRole('checkbox', { name: /Природа/ }))
    expect(screen.getByRole('checkbox', { name: /Культура/ })).toHaveAttribute('aria-checked', 'true')
    await user.click(screen.getByRole('button', { name: /Далі/ }))
    await user.click(await screen.findByRole('radio', { name: 'Романтика' }))
    await user.click(await screen.findByRole('radio', { name: 'Без обмежень' }))
    await user.click(await screen.findByRole('radio', { name: '4 год' }))
    await user.click(screen.getByRole('radio', { name: 'Так' }))
    await user.click(screen.getByRole('button', { name: /Далі/ }))

    expect(await screen.findByRole('heading', { name: 'Звідки починаємо?' })).toBeInTheDocument()
    const submit = screen.getByRole('button', { name: /Скласти сценарії/ })
    expect(submit).toBeDisabled()
    await user.click(screen.getByRole('radio', { name: 'Район зі списку' }))
    await user.click(screen.getByRole('radio', { name: 'Голосіївський район' }))
    await user.click(submit)

    await waitFor(() => expect(router.state.location.pathname).toBe('/plan/results'))
    expect(router.state.location.search).toBe(`?ids=${scenario.id}&notice=no_matching_events`)
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/scenarios/generate')
    expect(JSON.parse(init.body as string)).toMatchObject({
      company: 'Couple',
      interests: ['Culture', 'Nature'],
      atmosphere: 'Romantic',
      budgetPerPerson: null,
      durationHours: 4,
      wantEvent: 'Yes',
      start: { districtCode: 'holosiivskyi' },
    })
  })

  it('не дає обрати більше 3 інтересів', async () => {
    const user = userEvent.setup()
    renderWithProviders(routes, '/plan')
    await user.click(screen.getByRole('radio', { name: 'Пара' }))

    for (const name of [/Культура/, /Природа/, /Архітектура/, /Історичні/]) {
      await user.click(await screen.findByRole('checkbox', { name }))
    }

    expect(screen.getAllByRole('checkbox', { checked: true })).toHaveLength(3)
  })

  it('обирає дату в календарі, потім годину й хвилини за Києвом', async () => {
    const user = userEvent.setup()
    renderWithProviders(routes, '/plan')
    await user.click(screen.getByRole('radio', { name: 'Пара' }))
    await user.click(await screen.findByRole('checkbox', { name: /Культура/ }))
    await user.click(screen.getByRole('button', { name: /Далі/ }))
    await user.click(await screen.findByRole('radio', { name: 'Романтика' }))
    await user.click(await screen.findByRole('radio', { name: 'Без обмежень' }))
    await user.click(await screen.findByRole('radio', { name: '4 год' }))

    await user.click(screen.getByRole('button', { name: /Обрати час/ }))
    expect(screen.getByRole('heading', { name: 'Коли починаємо?' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Далі/ })).not.toBeInTheDocument()

    const tomorrow = kyivParts(new Date(Date.now() + 24 * 3600 * 1000))
    const day = screen
      .getAllByRole('button')
      .find((b) => b.textContent === String(tomorrow.day) && !(b as HTMLButtonElement).disabled)!
    await user.click(day)
    await user.click(screen.getByRole('radio', { name: '12:00' }))
    await user.click(screen.getByRole('radio', { name: ':30' }))
    await user.click(screen.getByRole('button', { name: 'Готово' }))

    const iso = kyivToIso({ ...tomorrow, hour: 12, minute: 30 })
    expect(screen.getByText(`${formatDate(iso)}, 12:30`)).toBeInTheDocument()
  })

  it('кнопка «Назад» повертає на попередній крок зі збереженим вибором', async () => {
    const user = userEvent.setup()
    renderWithProviders(routes, '/plan')

    await user.click(screen.getByRole('radio', { name: 'Друзі' }))
    await screen.findByRole('heading', { name: 'Що вас цікавить?' })
    await user.click(screen.getByRole('button', { name: /Назад/ }))

    expect(await screen.findByRole('radio', { name: 'Друзі' })).toHaveAttribute('aria-checked', 'true')
  })
})
