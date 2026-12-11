import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Scenario } from '@/shared/api/types'
import scenario from '@/test/fixtures/scenario.json'
import { renderWithProviders } from '@/test/renderWithProviders'
import { setToken } from '@/shared/api/authToken'
import { ScenarioActions } from './ScenarioActions'
import { Timeline } from './Timeline'

const s = scenario as unknown as Scenario

afterEach(() => {
  vi.unstubAllGlobals()
  setToken(null)
  sessionStorage.clear()
})

describe('ScenarioActions', () => {
  it('гість тисне «Зберегти» → запам’ятовуємо сценарій і ведемо на реєстрацію', async () => {
    const user = userEvent.setup()
    const { router } = renderWithProviders(
      [
        { path: '/scenarios/:id', element: <ScenarioActions scenario={s} editing={false} onToggleEdit={() => {}} /> },
        { path: '/register', element: <p>register</p> },
      ],
      `/scenarios/${s.id}`,
    )

    await user.click(screen.getByRole('button', { name: /Зберегти/ }))

    expect(sessionStorage.getItem('pendingSaveScenarioId')).toBe(s.id)
    await waitFor(() => expect(router.state.location.pathname).toBe('/register'))
    expect(router.state.location.search).toContain('reason=save')
  })

  it('власний сценарій: видалення лише після підтвердження у вікні', async () => {
    setToken('jwt')
    const fetchMock = vi.fn(async () => new Response(null, { status: 204 }))
    vi.stubGlobal('fetch', fetchMock)
    const user = userEvent.setup()
    const { router } = renderWithProviders(
      [
        { path: '/scenarios/:id', element: <ScenarioActions scenario={{ ...s, isMine: true, isSaved: true }} editing={false} onToggleEdit={() => {}} /> },
        { path: '/me/scenarios', element: <p>mine</p> },
      ],
      `/scenarios/${s.id}`,
    )

    await user.click(screen.getByRole('button', { name: /Видалити/ }))
    expect(fetchMock).not.toHaveBeenCalled()
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Видалити' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/me/scenarios'))
    expect(fetchMock).toHaveBeenCalledWith(`/api/scenarios/${s.id}`, expect.objectContaining({ method: 'DELETE' }))
  })
})

describe('Timeline в режимі редагування', () => {
  it('кнопки ↑/↓ переставляють точки, крайні вимкнені', async () => {
    const onMove = vi.fn()
    const user = userEvent.setup()
    renderWithProviders(
      [{ path: '/', element: <Timeline scenario={s} edit={{ busy: false, canRemove: true, onMove, onRemove: () => {} }} /> }],
      '/',
    )

    const up = screen.getAllByRole('button', { name: 'Перемістити вище' })
    const down = screen.getAllByRole('button', { name: 'Перемістити нижче' })
    expect(up[0]).toBeDisabled()
    expect(down[down.length - 1]).toBeDisabled()

    await user.click(down[0])
    expect(onMove).toHaveBeenCalledWith(0, 1)
  })
})
