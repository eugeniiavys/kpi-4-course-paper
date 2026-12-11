import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { ModerationItem, VenueItem } from '@/shared/api/types'
import { renderWithProviders } from '@/test/renderWithProviders'
import { ModerationCard } from './ModerationCard'

const item: ModerationItem = {
  id: 'm1',
  reason: 'NoVenueMatch',
  status: 'Pending',
  createdAt: '2026-12-10T10:00:00Z',
  sourceName: 'Telegram: Аффішер Києва',
  postUrl: 'https://t.me/afficherkyiv/18357',
  postText: 'Вечір різдвяної музики при свічках',
  extracted: {
    title: 'Різдвяні хіти при свічках',
    startsAtUtc: '2026-12-14T16:30:00Z',
    endsAtUtc: null,
    venueName: 'Будинок архітектора',
    address: null,
    priceMinUah: 450,
    interestCode: 'culture',
    atmosphereTags: [],
    confidence: 0.85,
    ticketUrl: null,
    imageUrl: null,
    sourceUrl: 'https://t.me/afficherkyiv/18357',
    description: null,
  },
  suggestedVenue: null,
  suggestedDuplicate: null,
  eventId: null,
}

const venues: VenueItem[] = [
  { id: 'v1', name: 'Будинок архітектора', categoryName: 'Арт-простір', address: null, status: 'Published', aliases: [] },
]

afterEach(() => vi.unstubAllGlobals())

describe('ModerationCard', () => {
  it('показує причину й першоджерело, а «Схвалити» надсилає відредаговані поля', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn(async () => Response.json({ eventId: 'e1' }))
    vi.stubGlobal('fetch', fetchMock)
    renderWithProviders([{ path: '/', element: <ModerationCard item={item} venues={venues} /> }], '/')

    expect(screen.getByText('Майданчик не знайдено')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /Першоджерело/ })).toHaveAttribute('href', 'https://t.me/afficherkyiv/18357')
    expect(screen.getByLabelText('Початок (Київ)')).toHaveValue('2026-12-14T18:30')

    await user.selectOptions(screen.getByLabelText('Майданчик'), 'v1')
    await user.clear(screen.getByLabelText('Назва'))
    await user.type(screen.getByLabelText('Назва'), 'Різдво при свічках')
    await user.click(screen.getByRole('button', { name: /Схвалити/ }))

    await waitFor(() => expect(fetchMock).toHaveBeenCalled())
    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit]
    expect(url).toBe('/api/admin/moderation/m1/approve')
    expect(JSON.parse(init.body as string)).toMatchObject({
      title: 'Різдво при свічках',
      startsAt: '2026-12-14T16:30:00.000Z',
      venueId: 'v1',
      priceMin: 450,
      endsAt: null,
    })
  })

  it('не надсилає форму без назви', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)
    renderWithProviders([{ path: '/', element: <ModerationCard item={item} venues={venues} /> }], '/')

    await user.clear(screen.getByLabelText('Назва'))
    await user.click(screen.getByRole('button', { name: /Схвалити/ }))

    expect(await screen.findByText('Вкажіть назву події')).toBeInTheDocument()
    expect(fetchMock).not.toHaveBeenCalled()
  })
})
