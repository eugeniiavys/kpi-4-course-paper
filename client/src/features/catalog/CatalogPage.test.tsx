import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { EventsPage, LocationSearchPage } from '@/shared/api/types'
import { renderWithProviders } from '@/test/renderWithProviders'
import { CatalogPage } from './CatalogPage'

const locations: LocationSearchPage = {
  items: [
    {
      id: 'loc-1',
      name: 'Володимирська гірка',
      categoryCode: 'viewpoint',
      categoryName: 'Оглядовий майданчик',
      categoryIcon: 'mountain',
      districtCode: 'shevchenkivskyi',
      districtName: 'Шевченківський район',
      address: 'Володимирський узвіз, 1',
      photoUrl: '/uploads/h/1.jpg',
      photoCount: 3,
      priceLevel: 0,
      avgCheckUah: null,
      tags: ['romantic'],
      isVenue: false,
    },
  ],
  total: 1,
  page: 1,
  pageSize: 18,
}

const events: EventsPage = {
  items: [
    {
      id: 'ev-1',
      title: 'Джаз на Подолі',
      description: null,
      startsAt: '2026-12-12T17:00:00Z',
      endsAt: null,
      priceMin: 300,
      priceMax: null,
      imageUrl: null,
      ticketUrl: null,
      sourceUrl: 'https://t.me/afficherkyiv/1',
      interest: 'Culture',
      atmosphereTags: [],
      venue: null,
      venueName: 'Клуб',
      address: null,
    },
  ],
  total: 1,
  page: 1,
  pageSize: 18,
}

afterEach(() => vi.unstubAllGlobals())

function setup(path: string) {
  const fetchMock = vi.fn(async (url: string) => {
    if (url.startsWith('/api/events')) return Response.json(events)
    if (url.startsWith('/api/catalog/scenarios')) return Response.json({ items: [], total: 0, page: 1, pageSize: 12 })
    return Response.json(locations)
  })
  vi.stubGlobal('fetch', fetchMock)
  const result = renderWithProviders([{ path: '/catalog', element: <CatalogPage /> }], path)
  return { fetchMock, ...result }
}

describe('CatalogPage', () => {
  it('за замовчуванням — вкладка «Локації» з карткою, бейджем фото й «Детальніше»', async () => {
    setup('/catalog')

    expect(screen.getByRole('tab', { name: 'Локації' })).toHaveAttribute('aria-selected', 'true')
    expect(await screen.findByRole('heading', { name: 'Володимирська гірка' })).toBeInTheDocument()
    expect(screen.getByText('3 фото')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Детальніше: Володимирська гірка' })).toHaveAttribute('href', '/locations/loc-1')
    expect(screen.queryByText(/рейтинг|відгук/i)).not.toBeInTheDocument()
  })

  it('перемикає вкладки й синхронізує їх і фільтри з URL', async () => {
    const user = userEvent.setup()
    const { router, fetchMock } = setup('/catalog?categories=cafe')
    await screen.findByRole('heading', { name: 'Володимирська гірка' })
    expect(fetchMock.mock.calls[0][0]).toBe('/api/locations?categories=cafe&sort=recommended&page=1')

    await user.click(screen.getByRole('tab', { name: 'Події' }))
    expect(router.state.location.search).toBe('?tab=events')
    expect(screen.getByRole('tab', { name: 'Події' })).toHaveAttribute('aria-selected', 'true')
    expect(await screen.findByRole('heading', { name: 'Джаз на Подолі' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /Першоджерело/ })).toHaveAttribute('href', 'https://t.me/afficherkyiv/1')

    await user.click(screen.getByRole('button', { name: 'Вихідні' }))
    await waitFor(() => expect(router.state.location.search).toBe('?tab=events&when=weekend'))
    await waitFor(() => expect(fetchMock.mock.calls.some(([u]) => u === '/api/events?when=weekend&page=1')).toBe(true))

    await user.click(screen.getByRole('tab', { name: 'Сценарії' }))
    expect(router.state.location.search).toBe('?tab=scenarios')
    expect(await screen.findByText('Поки ніхто не опублікував сценарій у каталозі')).toBeInTheDocument()
  })

  it('категорії згорнуті до 8 (плюс обрані нижче) без скролу; ціна — діапазонами в гривнях', async () => {
    const user = userEvent.setup()
    setup('/catalog?categories=entertainment')
    const group = screen.getByRole('group', { name: 'Категорії' })
    const boxes = () => within(group).getAllByRole('checkbox')

    // Фікстура /meta — 24 категорії: 8 перших і обрана «Розваги» з кінця списку.
    expect(boxes()).toHaveLength(9)
    expect(within(group).getByRole('checkbox', { name: 'Розваги' })).toBeChecked()
    expect(within(group).queryByRole('checkbox', { name: "Кав'ярня" })).not.toBeInTheDocument()

    await user.click(within(group).getByRole('button', { name: 'Показати всі (+15)' }))
    expect(boxes()).toHaveLength(24)
    await user.click(within(group).getByRole('button', { name: 'Згорнути' }))
    expect(boxes()).toHaveLength(9)

    const price = screen.getByRole('group', { name: 'Ціна' })
    expect(within(price).getAllByRole('button').map((b) => b.textContent)).toEqual(['Безкоштовно', 'до 350 ₴', '350–750 ₴', '750+ ₴'])
  })
})
