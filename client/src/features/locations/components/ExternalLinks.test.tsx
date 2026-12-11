import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { ExternalLinks } from './ExternalLinks'

describe('ExternalLinks', () => {
  it('показує Instagram і Сайт лише за наявності посилань, Google Maps — завжди', () => {
    const { rerender } = render(<ExternalLinks websiteUrl={null} instagramUrl={null} lat={50.4557} lng={30.5262} />)

    expect(screen.queryByRole('link', { name: /Instagram/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /Сайт/ })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: /Google Maps/ })).toHaveAttribute(
      'href',
      'https://www.google.com/maps/search/?api=1&query=50.4557,30.5262',
    )

    rerender(<ExternalLinks websiteUrl="https://museum.kyiv.ua/" instagramUrl="https://instagram.com/sens.kyiv" lat={50.45} lng={30.52} />)

    const instagram = screen.getByRole('link', { name: /Instagram/ })
    expect(instagram).toHaveAttribute('href', 'https://instagram.com/sens.kyiv')
    expect(instagram).toHaveAttribute('target', '_blank')
    expect(instagram).toHaveAttribute('rel', 'noopener noreferrer')
    expect(screen.getByRole('link', { name: /Сайт/ })).toHaveAttribute('href', 'https://museum.kyiv.ua/')
    expect(screen.getAllByRole('link')).toHaveLength(3)
  })
})
