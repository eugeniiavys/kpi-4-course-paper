import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { AdminLocation } from '@/shared/api/types'
import { renderWithProviders } from '@/test/renderWithProviders'
import { LocationForm } from './LocationForm'

vi.mock('./PickLocationMap', () => ({ default: () => <div data-testid="map" /> }))

const location: AdminLocation = {
  id: 'l1',
  name: 'Кав’ярня «Сова»',
  description: null,
  categoryCode: 'viewpoint',
  districtCode: 'podilskyi',
  districtName: 'Подільський',
  address: 'вул. Сагайдачного, 1',
  lat: 50.465,
  lng: 30.515,
  openingHours: null,
  priceLevel: 1,
  avgCheckUah: null,
  visitMinutes: 40,
  tags: [],
  photos: [],
  isVenue: false,
  status: 'Pending',
  source: 'Osm',
  sourceUrl: null,
}

afterEach(() => vi.unstubAllGlobals())

describe('LocationForm', () => {
  it('не надсилає нове місце без точки на карті', async () => {
    const user = userEvent.setup()
    const onSubmit = vi.fn()
    renderWithProviders([{ path: '/', element: <LocationForm busy={false} onSubmit={onSubmit} /> }], '/')

    await user.type(screen.getByLabelText('Назва'), 'Сова')
    await user.selectOptions(screen.getByLabelText('Категорія'), 'viewpoint')
    await user.click(screen.getByRole('button', { name: 'Додати місце' }))

    expect(await screen.findByText('Клікніть на карті, де знаходиться місце')).toBeInTheDocument()
    expect(onSubmit).not.toHaveBeenCalled()
  })

  it('«Запропонувати» підставляє теги від LLM, і вони йдуть у запит разом з іншими полями', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn(async () => Response.json({ tags: ['romantic', 'introvert'], confidence: 0.9 }))
    vi.stubGlobal('fetch', fetchMock)
    const onSubmit = vi.fn()
    renderWithProviders([{ path: '/', element: <LocationForm location={location} busy={false} onSubmit={onSubmit} /> }], '/')

    await user.click(screen.getByRole('button', { name: /Запропонувати/ }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Романтично' })).toHaveAttribute('aria-pressed', 'true'))
    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit]
    expect(url).toBe('/api/admin/locations/suggest-tags')
    expect(JSON.parse(init.body as string)).toMatchObject({ name: 'Кав’ярня «Сова»', categoryCode: 'viewpoint' })

    await user.click(screen.getByRole('button', { name: 'Цілодобово' }))
    await user.click(screen.getByRole('button', { name: 'Зберегти зміни' }))

    await waitFor(() => expect(onSubmit).toHaveBeenCalled())
    expect(onSubmit.mock.calls[0][0]).toMatchObject({
      lat: 50.465,
      lng: 30.515,
      openingHours: '24/7',
      priceLevel: 1,
      visitMinutes: 40,
      avgCheckUah: null,
      tags: ['romantic', 'introvert'],
      isVenue: false,
    })
  })
})
