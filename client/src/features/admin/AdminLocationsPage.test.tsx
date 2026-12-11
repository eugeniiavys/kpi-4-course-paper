import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { AdminLocationsPage as Page } from '@/shared/api/types'
import { renderWithProviders } from '@/test/renderWithProviders'
import { AdminLocationsPage } from './AdminLocationsPage'

const page: Page = {
  items: [
    {
      id: 'a',
      name: 'Кав’ярня «Сова»',
      categoryName: 'Кав’ярня',
      districtName: 'Подільський',
      address: null,
      status: 'Pending',
      source: 'Osm',
      isVenue: false,
      photoUrl: null,
      updatedAt: '2026-12-10T10:00:00Z',
    },
    {
      id: 'b',
      name: 'Музей води',
      categoryName: 'Музей',
      districtName: 'Шевченківський',
      address: null,
      status: 'Pending',
      source: 'Osm',
      isVenue: false,
      photoUrl: null,
      updatedAt: '2026-12-10T10:00:00Z',
    },
  ],
  total: 2,
  page: 1,
  pageSize: 30,
  counts: { pending: 2, published: 5, rejected: 1 },
}

afterEach(() => vi.unstubAllGlobals())

describe('AdminLocationsPage', () => {
  it('показує лічильники статусів і публікує вибрані локації одним запитом', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn(async (url: string) => (url.startsWith('/api/admin/locations/publish') ? Response.json({ published: 1 }) : Response.json(page)))
    vi.stubGlobal('fetch', fetchMock)
    renderWithProviders([{ path: '/', element: <AdminLocationsPage /> }], '/')

    expect(await screen.findByRole('radio', { name: 'На перевірці · 2' })).toBeChecked()
    expect(fetchMock.mock.calls[0][0]).toBe('/api/admin/locations?page=1&status=Pending')
    expect(screen.getByRole('button', { name: /Опублікувати вибрані/ })).toBeDisabled()

    await user.click(screen.getByRole('checkbox', { name: 'Обрати «Музей води»' }))
    await user.click(screen.getByRole('button', { name: 'Опублікувати вибрані (1)' }))

    await waitFor(() => expect(fetchMock.mock.calls.some(([u]) => u === '/api/admin/locations/publish')).toBe(true))
    const call = fetchMock.mock.calls.find(([u]) => u === '/api/admin/locations/publish') as unknown as [string, RequestInit]
    expect(call[1].method).toBe('POST')
    expect(JSON.parse(call[1].body as string)).toEqual({ ids: ['b'] })
  })
})
