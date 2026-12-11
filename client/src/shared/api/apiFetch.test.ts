import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, apiFetch } from './apiFetch'
import { getToken, setToken } from './authToken'

describe('apiFetch', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    setToken(null)
  })

  it('повертає JSON при успіху', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => Response.json({ status: 'ok' })))

    await expect(apiFetch('/health')).resolves.toEqual({ status: 'ok' })
    expect(fetch).toHaveBeenCalledWith('/api/health', expect.anything())
  })

  it('повертає Blob, якщо запитано файл', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('metric,value\n', { headers: { 'Content-Type': 'text/csv' } })))

    const blob = await apiFetch<Blob>('/admin/metrics.csv', { responseType: 'blob' })

    expect(await blob.text()).toBe('metric,value\n')
  })

  it('перетворює ProblemDetails на ApiError з помилками полів', async () => {
    const problem = {
      type: 'validation_error',
      title: 'Некоректні дані',
      status: 400,
      errors: [{ field: 'budgetPerPerson', code: 'out_of_range', message: 'Бюджет має бути від 0 до 20 000 грн' }],
    }
    vi.stubGlobal('fetch', vi.fn(async () => Response.json(problem, { status: 400 })))

    const error = await apiFetch('/x', { method: 'POST', body: {} }).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).type).toBe('validation_error')
    expect((error as ApiError).errors[0].field).toBe('budgetPerPerson')
  })

  it('додає Bearer-токен, якщо користувач увійшов', async () => {
    setToken('jwt-1')
    const fetchMock = vi.fn(async () => Response.json({}))
    vi.stubGlobal('fetch', fetchMock)

    await apiFetch('/auth/me')

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/auth/me',
      expect.objectContaining({ headers: expect.objectContaining({ Authorization: 'Bearer jwt-1' }) }),
    )
  })

  it('забуває відкликаний токен після 401', async () => {
    setToken('revoked')
    vi.stubGlobal('fetch', vi.fn(async () => Response.json({ status: 401 }, { status: 401 })))

    await expect(apiFetch('/auth/me')).rejects.toBeInstanceOf(ApiError)
    expect(getToken()).toBeNull()
  })
})
