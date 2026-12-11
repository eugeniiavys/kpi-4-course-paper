import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RequireAuth } from '@/features/auth/RequireAuth'
import { getToken, setToken } from '@/shared/api/authToken'
import { renderWithProviders } from '@/test/renderWithProviders'
import { ProfilePage } from './ProfilePage'

const user = { id: 'u1', email: 'olena@example.com', displayName: 'Олена', role: 'User' }
const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

const routes = [
  { path: '/profile', element: <RequireAuth><ProfilePage /></RequireAuth> },
  { path: '/login', element: <p>login page</p> },
]

beforeEach(() => setToken('jwt-old'))

afterEach(() => {
  vi.unstubAllGlobals()
  setToken(null)
})

describe('ProfilePage', () => {
  it('гостя перенаправляє на вхід', async () => {
    setToken(null)
    const { router } = renderWithProviders(routes, '/profile')

    await waitFor(() => expect(router.state.location.pathname).toBe('/login'))
    expect(router.state.location.search).toBe('?next=%2Fprofile')
  })

  it('показує дані профілю й зберігає нове ім\'я', async () => {
    const fetchMock = vi.fn(async (_url: string, init?: RequestInit) =>
      init?.method === 'PATCH' ? json({ ...user, displayName: 'Олена К.' }) : json(user))
    vi.stubGlobal('fetch', fetchMock)
    const u = userEvent.setup()
    renderWithProviders(routes, '/profile')

    const name = await screen.findByLabelText("Відображуване ім'я")
    expect(name).toHaveValue('Олена')
    expect(screen.getByLabelText('Електронна пошта')).toHaveValue('olena@example.com')
    expect(screen.getByLabelText('Електронна пошта')).toHaveAttribute('readonly')

    await u.clear(name)
    await u.type(name, 'Олена К.')
    await u.click(screen.getByRole('button', { name: 'Зберегти' }))

    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith('/api/profile', expect.objectContaining({ method: 'PATCH', body: JSON.stringify({ displayName: 'Олена К.' }) })))
    expect(await screen.findByLabelText("Відображуване ім'я")).toHaveValue('Олена К.')
  })

  it('не надсилає порожнє ім\'я', async () => {
    const fetchMock = vi.fn(async () => json(user))
    vi.stubGlobal('fetch', fetchMock)
    const u = userEvent.setup()
    renderWithProviders(routes, '/profile')

    await u.clear(await screen.findByLabelText("Відображуване ім'я"))
    await u.click(screen.getByRole('button', { name: 'Зберегти' }))

    expect(await screen.findByText("Вкажіть ім'я")).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('показує помилку невірного чинного пароля поруч із полем', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) =>
      url.endsWith('/change-password')
        ? json({ type: 'validation_error', status: 400,
          errors: [{ field: 'currentPassword', code: 'invalid_password', message: 'Невірний чинний пароль' }] }, 400)
        : json(user)))
    const u = userEvent.setup()
    renderWithProviders(routes, '/profile')

    await u.type(await screen.findByLabelText('Чинний пароль'), 'wrong1234')
    await u.type(screen.getByLabelText('Новий пароль'), 'brandNew42')
    await u.type(screen.getByLabelText('Підтвердження нового пароля'), 'brandNew42')
    await u.click(screen.getByRole('button', { name: 'Оновити пароль' }))

    expect(await screen.findByText('Невірний чинний пароль')).toBeInTheDocument()
    expect(screen.getByLabelText('Чинний пароль')).toHaveAttribute('aria-invalid', 'true')
    expect(getToken()).toBe('jwt-old')
  })

  it('перевіряє збіг підтвердження на клієнті', async () => {
    const fetchMock = vi.fn(async () => json(user))
    vi.stubGlobal('fetch', fetchMock)
    const u = userEvent.setup()
    renderWithProviders(routes, '/profile')

    await u.type(await screen.findByLabelText('Чинний пароль'), 'secret123')
    await u.type(screen.getByLabelText('Новий пароль'), 'brandNew42')
    await u.type(screen.getByLabelText('Підтвердження нового пароля'), 'brandNew43')
    await u.click(screen.getByRole('button', { name: 'Оновити пароль' }))

    expect(await screen.findByText('Паролі не збігаються')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('після зміни пароля очищає поля, показує успіх і зберігає новий токен', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) =>
      url.endsWith('/change-password') ? json({ accessToken: 'jwt-new', user }) : json(user)))
    const u = userEvent.setup()
    renderWithProviders(routes, '/profile')

    await u.type(await screen.findByLabelText('Чинний пароль'), 'secret123')
    await u.type(screen.getByLabelText('Новий пароль'), 'brandNew42')
    await u.type(screen.getByLabelText('Підтвердження нового пароля'), 'brandNew42')
    await u.click(screen.getByRole('button', { name: 'Оновити пароль' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Пароль оновлено')
    expect(screen.getByLabelText('Чинний пароль')).toHaveValue('')
    expect(screen.getByLabelText('Новий пароль')).toHaveValue('')
    expect(getToken()).toBe('jwt-new')
  })
})
