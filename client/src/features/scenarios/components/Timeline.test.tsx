import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { Scenario } from '@/shared/api/types'
import scenarioJson from '@/test/fixtures/scenario.json'
import { renderWithProviders } from '@/test/renderWithProviders'
import { Timeline } from './Timeline'

const scenario = scenarioJson as unknown as Scenario

describe('Timeline', () => {
  it('показує точки по порядку з часом і переходами', () => {
    renderWithProviders([{ path: '/', element: <Timeline scenario={scenario} onReplace={() => {}} /> }], '/')

    const items = screen.getAllByRole('listitem').filter((li) => li.querySelector('article'))
    expect(items).toHaveLength(scenario.points.length)
    scenario.points.forEach((p, i) => {
      const item = within(items[i])
      expect(item.getByRole('heading', { name: p.place.name })).toBeInTheDocument()
      expect(item.getByText(String(i + 1))).toBeInTheDocument()
      if (i > 0) expect(item.getByText(new RegExp(`${p.walkMinutesFromPrev} хв ·`))).toBeInTheDocument()
    })
  })

  it('«Детальніше» відкриває картку локації в модалці з посиланням на окрему сторінку', async () => {
    const place = scenario.points[0].place
    vi.stubGlobal('fetch', vi.fn(async () => Response.json({
      id: place.locationId, name: place.name, description: 'Опис місця', category: { code: 'museum', name: 'Музей' }, interest: 'Culture',
      categoryIcon: 'building-2', district: { code: 'podilskyi', name: 'Подільський район' }, address: 'вул. Сагайдачного, 1',
      lat: 50.46, lng: 30.52, openingHours: 'Mo-Su 10:00-18:00', priceLevel: 1, avgCheckUah: null, visitMinutes: 60, tags: [],
      photoUrls: ['/uploads/a/1.jpg', '/uploads/a/2.jpg'], photoSource: 'upload', sourceUrl: null, websiteUrl: 'https://museum.kyiv.ua/',
      instagramUrl: null, isVenue: false, upcomingEvents: [],
    })))
    renderWithProviders([{ path: '/', element: <Timeline scenario={scenario} /> }], '/')

    await userEvent.click(within(screen.getAllByRole('article')[0]).getByRole('button', { name: /Детальніше/ }))

    const dialog = await screen.findByRole('dialog')
    expect(await within(dialog).findByRole('heading', { name: place.name })).toBeInTheDocument()
    expect(within(dialog).getByText('1 / 2')).toBeInTheDocument()
    expect(within(dialog).getByRole('link', { name: /Сайт/ })).toHaveAttribute('href', 'https://museum.kyiv.ua/')
    expect(within(dialog).queryByRole('link', { name: /Instagram/ })).not.toBeInTheDocument()
    expect(within(dialog).getByRole('link', { name: /Відкрити на окремій сторінці/ })).toHaveAttribute('href', `/locations/${place.locationId}`)
    vi.unstubAllGlobals()
  })

  it('«Замінити» передає точку', async () => {
    const onReplace = vi.fn()
    renderWithProviders([{ path: '/', element: <Timeline scenario={scenario} onReplace={onReplace} /> }], '/')

    await userEvent.click(screen.getAllByRole('button', { name: /Замінити/ })[1])

    expect(onReplace).toHaveBeenCalledWith(scenario.points[1])
  })
})
