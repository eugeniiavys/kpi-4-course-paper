import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { getToken, setToken } from '@/shared/api/authToken'
import scenario from '@/test/fixtures/scenario.json'
import { renderWithProviders } from '@/test/renderWithProviders'
import { LoginPage } from './LoginPage'
import { rememberPendingSave } from './pendingSave'
import { RegisterPage } from './RegisterPage'

const auth = { accessToken: 'jwt-new', user: { id: 'u1', email: 'a@b.ua', displayName: 'a', role: 'User' } }
const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

const routes = [
  { path: '/login', element: <LoginPage /> },
  { path: '/register', element: <RegisterPage /> },
  { path: '/scenarios/:id', element: <p>scenario page</p> },
  { path: '/me/scenarios', element: <p>my scenarios</p> },
]

afterEach(() => {
  vi.unstubAllGlobals()
  setToken(null)
  sessionStorage.clear()
})

describe('auth', () => {
  it('показує серверну помилку входу поруч із полем пароля', async () => {
    vi.stubGlobal('fetch', vi.fn(async () =>
      json({ type: 'validation_error', title: 'Некоректні дані', status: 400,
        errors: [{ field: 'password', code: 'invalid_credentials', message: 'Невірний email або пароль' }] }, 400)))
    const user = userEvent.setup()
    renderWithProviders(routes, '/login')

    await user.type(screen.getByLabelText('Email'), 'a@b.ua')
    await user.type(screen.getByLabelText('Пароль'), 'wrong1234')
    await user.click(screen.getByRole('button', { name: 'Увійти' }))

    expect(await screen.findByText('Невірний email або пароль')).toBeInTheDocument()
    expect(screen.getByLabelText('Пароль')).toHaveAttribute('aria-invalid', 'true')
    expect(getToken()).toBeNull()
  })

  it('не надсилає реєстрацію з паролем без цифри (підказка zod)', async () => {
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)
    const user = userEvent.setup()
    renderWithProviders(routes, '/register')

    await user.type(screen.getByLabelText('Email'), 'a@b.ua')
    await user.type(screen.getByLabelText('Пароль'), 'onlyletters')
    await user.type(screen.getByLabelText('Підтвердження пароля'), 'onlyletters')
    await user.click(screen.getByRole('button', { name: 'Зареєструватися' }))

    expect(await screen.findByText('Пароль має містити літеру й цифру')).toBeInTheDocument()
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('після реєстрації зберігає відкладений гостьовий сценарій і відкриває його (G-15)', async () => {
    rememberPendingSave(scenario.id)
    const fetchMock = vi.fn(async (url: string) =>
      url === '/api/auth/register' ? json(auth) : json({ ...scenario, isSaved: true, isMine: true }))
    vi.stubGlobal('fetch', fetchMock)
    const user = userEvent.setup()
    const { router } = renderWithProviders(routes, `/register?reason=save&next=/scenarios/${scenario.id}`)

    await user.type(screen.getByLabelText('Email'), 'a@b.ua')
    await user.type(screen.getByLabelText('Пароль'), 'secret123')
    await user.type(screen.getByLabelText('Підтвердження пароля'), 'secret123')
    await user.click(screen.getByRole('button', { name: 'Зареєструватися' }))

    await waitFor(() => expect(router.state.location.pathname).toBe(`/scenarios/${scenario.id}`))
    expect(getToken()).toBe('jwt-new')
    expect(fetchMock).toHaveBeenCalledWith(`/api/scenarios/${scenario.id}/save`, expect.objectContaining({ method: 'POST' }))
    expect(sessionStorage.getItem('pendingSaveScenarioId')).toBeNull()
  })

  it('без відкладеного збереження повертає на сторінку з next', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json(auth)))
    const user = userEvent.setup()
    const { router } = renderWithProviders(routes, '/login?next=/me/scenarios')

    await user.type(screen.getByLabelText('Email'), 'a@b.ua')
    await user.type(screen.getByLabelText('Пароль'), 'secret123')
    await user.click(screen.getByRole('button', { name: 'Увійти' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/me/scenarios'))
  })
})
